using UnityEngine;

// 몸(모델)을 기울이거나 눕힌다. 서서 옆으로 쏘는 모션을 땅 쪽으로 쏘는 자세로 바꾸는 식으로 쓴다.
// 충돌 캡슐과 이동은 그대로이고 눈에 보이는 모델만 돈다. 스킬이 끝나거나 끊기면 자동으로 원래 자세로 돌아온다.
//
// 기울기(rotation)는 몸 방향 기준이다: X + = 앞으로 숙임(앞이 땅 쪽), X - = 뒤로 젖힘, Z = 옆으로 기울임(부호로 좌우), Y = 몸통 비틀기.
// 예) (90, 0, 0) = 엎드린 자세로 앞을 땅에 향함.   (0, 0, 90) = 옆으로 누움.   방향이 반대면 부호를 바꾼다.
//
// 타겟 바라보기를 켜면 기울기를 고정값으로 쓰지 않고, 모델이 타겟(없으면 가상 지점)을 위아래까지 똑바로 바라보도록 완전히 돌린다. 이때 기울기 값은 바라본 자세에 더하는 추가 기울기가 된다.
//
// 플레이어에 PlayerABodyTilt 컴포넌트가 있어야 한다. 중간에 되돌리려면 ResetBodyTilt 이펙트를 쓴다.
[CreateAssetMenu(fileName = "TiltBody", menuName = "PlayerA/Skill Effect/Tilt Body")]
public class TiltBodyEffect : SkillEffect
{
    [Label("타겟 바라보기", "켜면 모델이 타겟(없으면 가상 지점)을 위아래까지 똑바로 바라본다. 타겟이 움직이면 따라가고, 이때 아래 기울기는 바라본 자세에 더하는 추가 기울기라서 그냥 바라보려면 (0, 0, 0)으로 둔다")]
    [SerializeField] private bool _aimAtTarget = false;

    [Label("기울기(X 숙임, Y 비틀기, Z 옆 기울임)", "몸 방향 기준의 회전 각도(도). X + = 앞으로 숙임. 타겟 바라보기를 켜면 바라본 자세에 더하는 추가 기울기")]
    [SerializeField] private Vector3 _rotation = new Vector3(90f, 0f, 0f);

    [Label("기울기 랜덤 범위(±)", "기울기의 X, Y, Z에 매번 -값~+값(도) 사이의 무작위 값을 더한다. 0이면 항상 같은 기울기")]
    [SerializeField] private Vector3 _randomRange = Vector3.zero;

    [Label("걸리는 시간(초)", "0이면 바로 기울인다")]
    [SerializeField] private float _duration = 0.15f;

    [Label("회전 중심 높이(m)", "발에서 이 높이의 점을 중심으로 돈다. 몸 중심(약 1)이면 제자리에서 돌고, 0이면 발을 축으로 쓰러진다")]
    [SerializeField] private float _pivotHeight = 1f;

    [Tooltip("기울어지는 진행 곡선 (가로 = 시간, 세로 = 진행). 비워 두면 직선")]
    [SerializeField] private AnimationCurve _ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private void OnValidate()
    {
        _duration = Mathf.Max(0f, _duration);
        _randomRange = Vector3.Max(_randomRange, Vector3.zero);
    }

    // 설정한 기울기에 무작위 차이를 더한다 (매번 조금씩 다른 자세가 되게 한다)
    private Vector3 PickRotation()
    {
        return _rotation + new Vector3(
            Random.Range(-_randomRange.x, _randomRange.x),
            Random.Range(-_randomRange.y, _randomRange.y),
            Random.Range(-_randomRange.z, _randomRange.z));
    }

    public override void Execute(SkillContext context)
    {
        PlayerABodyTilt tilt = context.Caster.root.GetComponentInChildren<PlayerABodyTilt>(true);

        if (tilt == null)
        {
            Debug.LogWarning("TiltBody: 플레이어에 PlayerABodyTilt 컴포넌트가 없어 몸을 기울일 수 없습니다.", this);
            return;
        }

        // 반복 구간에서 단계가 빨라지면 같은 비율로 짧게 돈다
        float duration = _duration / Mathf.Max(0.1f, context.StepSpeed);

        if (_aimAtTarget)
            tilt.AimAt(() => context.AnchorPosition, PickRotation(), duration, _pivotHeight, _ease);
        else
            tilt.TiltTo(PickRotation(), duration, _pivotHeight, _ease);

        // 스킬이 끝나거나 끊기면 원래 자세로 돌아온다 (이미 돌아왔으면 아무 일도 없다)
        context.OnEnd(tilt, interrupted => tilt.Release(tilt.EndReleaseTime));
    }
}
