using System;
using UnityEngine;

// 캐릭터 모델(눈에 보이는 몸)을 기울이거나 눕힌다. 스킬 이펙트(TiltBody, ResetBodyTilt)가 부른다.
// 충돌 캡슐과 이동은 그대로 두고 모델만 돌리므로, 서서 쏘는 모션을 땅 쪽으로 쏘는 자세로 바꾸는 식으로 쓴다.
//
//   기울기:  몸 방향 기준의 회전값이다. X + = 앞으로 숙임(앞이 땅 쪽), Z = 옆으로 기울임, Y = 몸통 비틀기.
//   중심:    발에서 이 높이(m)의 점을 중심으로 돈다. 몸 중심(약 1m)이면 제자리에서 돌고, 0이면 발을 축으로 쓰러진다.
//   조준:    AimAt은 기울기를 고정값이 아니라 "지금 점을 향해 모델이 똑바로 바라보는 자세"로 매 프레임 다시 계산한다 (위아래까지 완전히 돌린다).
//   복귀:    스킬이 끝나거나 끊기면 이펙트가 등록한 정리 작업이 자동으로 되돌린다.
//
// 이 컴포넌트는 플레이어에 붙이고, 돌릴 모델을 연결한다. 모델은 Animator가 붙은 오브젝트(또는 그 부모)여야 하고,
// CharacterController가 붙은 오브젝트(몸 전체)는 안 된다 (충돌 캡슐까지 기울어진다).
// 비워 두면 플레이어 아래의 Animator 오브젝트를 쓴다.
public class PlayerABodyTilt : MonoBehaviour
{
    [Tooltip("기울일 모델 Transform. 비워 두면 플레이어 아래의 Animator 오브젝트를 쓴다. CharacterController가 붙은 오브젝트는 쓰지 않는다")]
    [SerializeField] private Transform _model;

    [Tooltip("스킬이 끝나거나 끊겼을 때 원래 자세로 돌아오는 시간(초)")]
    [SerializeField, Min(0f)] private float _endReleaseTime = 0.2f;

    private Vector3 _baseLocalPosition;
    private Quaternion _baseLocalRotation;

    private Quaternion _fromTilt = Quaternion.identity;
    private Quaternion _toTilt = Quaternion.identity;
    private Quaternion _currentTilt = Quaternion.identity;
    private float _pivotHeight;
    private float _duration;
    private float _elapsed;
    private AnimationCurve _ease;
    private bool _moving;
    private bool _tilted;

    // 조준 모드: 비어 있지 않으면 매 프레임 이 점을 향하는 자세로 목표를 다시 계산한다
    private Func<Vector3> _aimPoint;
    private Quaternion _aimExtra = Quaternion.identity;

    // 스킬이 끝났을 때 되돌리는 시간
    public float EndReleaseTime => _endReleaseTime;

    private void Awake()
    {
        if (_model == null)
        {
            Animator animator = transform.root.GetComponentInChildren<Animator>(true);

            if (animator != null)
                _model = animator.transform;
        }

        if (_model == null || _model.GetComponent<CharacterController>() != null)
        {
            Debug.LogError("PlayerABodyTilt에 모델을 연결해주세요 (CharacterController가 붙은 오브젝트는 안 됩니다).", this);
            enabled = false;
            return;
        }

        _baseLocalPosition = _model.localPosition;
        _baseLocalRotation = _model.localRotation;
    }

    private void OnDisable()
    {
        if (_model != null)
        {
            _model.localPosition = _baseLocalPosition;
            _model.localRotation = _baseLocalRotation;
        }

        _tilted = false;
        _moving = false;
        _aimPoint = null;
        _currentTilt = Quaternion.identity;
    }

    // 몸 방향 기준의 기울기(오일러 각)로 duration초에 걸쳐 기울인다. duration이 0이면 바로 기울인다.
    // 이미 기울어 있으면 지금 자세에서 이어서 움직인다
    public void TiltTo(Vector3 eulerAngles, float duration, float pivotHeight, AnimationCurve ease)
    {
        MoveTo(Quaternion.Euler(eulerAngles), duration, pivotHeight, ease);
    }

    // 모델이 aimPoint(월드 위치를 매 프레임 돌려주는 함수)를 똑바로 바라보도록 duration초에 걸쳐 돌린다. 위아래까지 완전히 돌며,
    // 점이 움직이면 따라간다. extraEuler는 바라본 자세에 더하는 기울기(0이면 그냥 바라본다). 되돌리려면 Release를 쓴다
    public void AimAt(Func<Vector3> aimPoint, Vector3 extraEuler, float duration, float pivotHeight, AnimationCurve ease)
    {
        _aimPoint = aimPoint;
        _aimExtra = Quaternion.Euler(extraEuler);
        _pivotHeight = pivotHeight;

        MoveTo(ComputeAimTilt(), duration, pivotHeight, ease);

        // MoveTo는 조준 모드를 풀므로 다시 켠다
        _aimPoint = aimPoint;
    }

    // 원래 자세로 duration초에 걸쳐 돌아온다
    public void Release(float duration, AnimationCurve ease = null)
    {
        if (!_tilted)
            return;

        MoveTo(Quaternion.identity, duration, _pivotHeight, ease);
    }

    private void MoveTo(Quaternion target, float duration, float pivotHeight, AnimationCurve ease)
    {
        _aimPoint = null;
        _fromTilt = _currentTilt;
        _toTilt = target;
        _pivotHeight = pivotHeight;
        _duration = Mathf.Max(0f, duration);
        _elapsed = 0f;
        _ease = ease;
        _moving = true;
        _tilted = true;

        if (_duration <= 0f)
            Apply(1f);
    }

    // 애니메이터가 포즈를 정한 뒤에 덮어써야 하므로 LateUpdate에서 한다
    private void LateUpdate()
    {
        // 조준 중이면 점이 움직였을 수 있으니 목표 자세를 매 프레임 다시 구한다
        if (_aimPoint != null)
        {
            _toTilt = ComputeAimTilt();

            if (!_moving)
                _currentTilt = _toTilt;
        }

        if (!_moving)
        {
            // 움직임이 끝나도 기울어 있는 동안에는 매 프레임 자세를 유지한다 (다른 스크립트가 덮어쓰지 않도록)
            if (_tilted)
                ApplyPose();

            return;
        }

        _elapsed += PlayerTime.DeltaTime;
        Apply(_duration > 0f ? Mathf.Clamp01(_elapsed / _duration) : 1f);
    }

    private void Apply(float progress)
    {
        float eased = _ease != null && _ease.length > 0 ? Mathf.Clamp01(_ease.Evaluate(progress)) : progress;
        _currentTilt = Quaternion.Slerp(_fromTilt, _toTilt, eased);

        if (progress >= 1f)
        {
            _moving = false;

            // 원래 자세로 돌아왔으면 모델을 원래 값 그대로 돌려놓고 더 건드리지 않는다
            if (_toTilt == Quaternion.identity && _aimPoint == null)
            {
                _tilted = false;
                _currentTilt = Quaternion.identity;
                _model.localPosition = _baseLocalPosition;
                _model.localRotation = _baseLocalRotation;
                return;
            }
        }

        ApplyPose();
    }

    // 모델의 중심(회전 중심)에서 조준점을 똑바로 바라보는 자세 (몸 방향 기준 기울기). 너무 가까우면 지금 자세를 유지한다
    private Quaternion ComputeAimTilt()
    {
        Transform parent = _model.parent;
        Vector3 pivotWorld = parent != null ? parent.TransformPoint(Vector3.up * _pivotHeight) : _model.position;
        Vector3 direction = _aimPoint() - pivotWorld;

        if (direction.sqrMagnitude < 0.0025f)
            return _currentTilt;

        Vector3 local = parent != null ? parent.InverseTransformDirection(direction.normalized) : direction.normalized;
        Quaternion look = Quaternion.LookRotation(local, Vector3.up);

        // 모델의 원래 자세가 몸 정면(+Z)을 보는 것이라고 보고, 거기서 look 자세까지 가는 회전을 구한다
        return look * _aimExtra * Quaternion.Inverse(_baseLocalRotation);
    }

    // 중심점 기준으로 기울기를 모델의 원래 자세에 적용한다
    private void ApplyPose()
    {
        Vector3 pivot = Vector3.up * _pivotHeight;

        _model.localPosition = pivot + _currentTilt * (_baseLocalPosition - pivot);
        _model.localRotation = _currentTilt * _baseLocalRotation;
    }
}
