using System;
using System.Collections.Generic;
using UnityEngine;

// 스킬 한 번의 시전 스냅샷. 시전하는 순간 만들어져서 스킬이 끝날 때까지 이펙트들이 같이 읽는다.
// 이펙트(SkillEffect)는 에셋이라 상태를 가질 수 없으므로, "이번 시전의 상태"는 전부 여기에 둔다.
//
//   기준점(Anchor): 타겟이 있으면 그 조준 위치(살아 있는 동안 따라간다), 타겟이 없으면 시전할 때 정한 가상 지점
//   축(Axis):       시전 순간 플레이어에서 기준점으로 향하는 수평 방향. 타겟이 움직이거나 카메라가 돌아도 변하지 않는다
//                   (좌/우 순간이동이 "처음 보던 방향 기준"으로 일정하게 나오게 한다)
//   바라볼 방향:    몸이 향할 방향. 이펙트가 바꿀 수 있고, 이후 단계도 이 값을 이어 쓴다
public class SkillContext
{
    private ITargetable _target;
    private Vector3 _lastAnchor;
    private int _slowId;
    private int _visualId;
    private int _moodId;

    // 스킬이 끝나거나 끊길 때 정리해야 하는 일들 (이펙트가 OnEnd로 등록한다). 같은 키는 한 번만 등록된다
    private readonly List<Action<bool>> _endActions = new List<Action<bool>>();
    private readonly HashSet<object> _endKeys = new HashSet<object>();
    private readonly Action<SkillShot> _shotRequested;

    // 스킬이 끝났는데도 풀리지 않은 슬로우를 정리할 때의 복귀 시간(초)
    private const float SlowSafetyBlendOut = 0.1f;

    // 슬로우를 거는 쪽. 본체가 아니면(교체돼 빠졌으면) 슬로우가 걸리지 않는다
    public IFeelSource FeelSource { get; set; }

    public Transform Caster { get; }
    public PlayerAMotor Motor { get; }

    // 지금 단계의 재생 속도 배율 (반복 구간의 가속). 1이 원래 속도. 시간이 걸리는 효과가 이만큼 빠르게 진행하는 데 쓴다
    public float StepSpeed { get; set; } = 1f;

    // 지금 단계에서 게임필 큐와 착탄 연출에 곱하는 세기 (반복 구간에서 뒤로 갈수록 커진다). 1이 원래 세기
    public float FeelScale { get; set; } = 1f;

    // 시전 순간의 수평 축 (정규화)
    public Vector3 Axis { get; }

    // 시전 순간 시전자의 발 위치. 스킬 끝에서 처음 자리로 돌아오게 할 때 쓴다
    public Vector3 StartPosition { get; }

    // 지금 누르고 있는 이동 입력 방향 (카메라 기준, 수평, 크기 0~1). 시전 순간의 입력을 읽는 효과가 쓴다
    public Vector3 InputDirection => _move != null ? _move.InputDirection : Vector3.zero;

    // 이동 입력이 있는지
    public bool HasMoveInput => _move != null && _move.HasMoveInput;

    // 몸이 향할 방향 (수평, 정규화). SetFacing으로만 바꾼다
    public Vector3 Facing { get; private set; }

    // 돌진 효과가 정한 실제 이동 방향 (수평, 정규화). 몸은 타겟을 보면서 옆으로 날아갈 수 있어서 Facing과 다르다.
    // 돌진 뒤 "날아온 방향"으로 미끄러지는 효과가 읽는다. 정하지 않았으면 null
    public Vector3? TravelDirection { get; set; }

    private readonly PlayerAMove _move;

    // 시전자의 조준과 총. PlayerASkill이 시전할 때 넣어 준다. 쏘는 효과가 씬을 뒤지지 않고 여기서 읽는다 (없으면 null)
    public PlayerAAim Aim { get; set; }
    public PlayerAFire Fire { get; set; }

    // target이 null이면 virtualPoint가 기준점이다
    public SkillContext(Transform caster, PlayerAMotor motor, PlayerAMove move,
        ITargetable target, Vector3 virtualPoint, Vector3 facing, Action<SkillShot> shotRequested = null)
    {
        _shotRequested = shotRequested;
        Caster = caster;
        StartPosition = caster.position;
        Motor = motor;
        _move = move;
        _target = target;
        _lastAnchor = target != null ? target.AimPosition : virtualPoint;

        Facing = Flatten(facing, caster.forward);

        // 기준점이 발밑 바로 위처럼 너무 가까우면 몸이 향한 방향을 축으로 쓴다
        Axis = Flatten(_lastAnchor - caster.position, Facing);
    }

    // 타겟이 살아 있는지는 읽을 때마다 확인한다 (어떤 프로퍼티를 먼저 읽어도 같은 답이 나온다)
    public bool HasTarget
    {
        get
        {
            RefreshTarget();
            return _target != null;
        }
    }

    // 시전 때 정한 타겟 (죽거나 사라졌으면 null). 순간이동이 타겟 몸에 막히지 않게 제외할 때 쓴다
    public ITargetable Target
    {
        get
        {
            RefreshTarget();
            return _target;
        }
    }

    // 시전 순간 카메라 중앙이 가리킨 지점 (총의 조준점과 같은 규칙). PlayerASkill가 시전할 때 정해 준다. 없으면 null
    public Vector3? CameraAimPoint { get; set; }

    // 타겟 기준 VFX(FeelVfx의 기준 = Target)가 쓸 기준. 타겟이 있으면 그 Transform, 없거나 사라졌으면 카메라 중앙 지점
    public FeelTarget VfxTarget
    {
        get
        {
            ITargetable current = Target;
            Transform target = current is Component component && component != null ? component.transform : null;

            return new FeelTarget(target, target == null ? CameraAimPoint : null);
        }
    }

    // 지금의 기준점. 타겟이 죽거나 사라지면 마지막으로 알던 위치에 머문다
    public Vector3 AnchorPosition
    {
        get
        {
            RefreshTarget();
            return _lastAnchor;
        }
    }

    // 타겟이 살아 있으면 기준점을 그 위치로 갱신하고, 죽었거나 사라졌으면 타겟을 버린다 (기준점은 마지막 위치에 머문다)
    private void RefreshTarget()
    {
        if (_target == null)
            return;

        // 파괴된 오브젝트가 남아 있을 수 있으므로 UnityEngine.Object 비교를 먼저 한다
        bool destroyed = _target is UnityEngine.Object unityObject && unityObject == null;

        if (!destroyed && _target.IsTargetable)
            _lastAnchor = _target.AimPosition;
        else
            _target = null;
    }

    // 카메라 샷을 바꿔 달라고 요청한다 (이 스킬을 찍는 카메라가 있으면 받는다)
    public void RequestShot(SkillShot shot)
    {
        _shotRequested?.Invoke(shot);
    }

    // 스킬이 끝나거나 끊길 때 불릴 정리 작업을 등록한다. interrupted는 중간에 끊겼는지(true) 끝까지 갔는지(false).
    // key(보통 이펙트 자신)가 같으면 한 번만 등록된다. 같은 효과가 반복 실행돼도 정리는 한 번만 한다
    public void OnEnd(object key, Action<bool> cleanup)
    {
        if (cleanup != null && _endKeys.Add(key))
            _endActions.Add(cleanup);
    }

    // 스킬이 끝났을 때 PlayerASkill이 부른다. 등록된 정리 작업을 실행하고 풀리지 않은 슬로우를 푼다
    public void End(bool interrupted)
    {
        for (int i = 0; i < _endActions.Count; i++)
            _endActions[i](interrupted);

        _endActions.Clear();
        _endKeys.Clear();

        EndMood();
        EndSlow(SlowSafetyBlendOut);
    }

    // 스킬이 진행되는 동안 유지되는 분위기 연출(후처리, 안개 등)을 켠다. 스킬이 끝나거나 끊기면 서서히 사라진다
    public void BeginMood(GameFeelProfile mood)
    {
        if (mood == null || _moodId != 0)
            return;

        _moodId = GameFeel.HoldVisual(FeelSource, mood, VfxTarget, sticky: true);   // 타격 연출이 "이전 연출 끄기"를 켜 둬도 스킬이 끝날 때까지 유지한다
    }

    // 분위기 연출을 푼다. 켜져 있지 않으면 아무 일도 없다
    public void EndMood()
    {
        if (_moodId == 0)
            return;

        GameFeel.ReleaseVisual(_moodId);
        _moodId = 0;
    }

    // 월드를 느리게 한다 (플레이어는 정상 속도). 이미 걸려 있으면 무시한다
    // visual이 있으면 슬로우가 유지되는 동안 그 프로필의 눈에 보이는 연출(후처리, 셰이더, VFX, 머티리얼)을 함께 켠다
    public void BeginSlow(float scale, int priority, GameFeelProfile visual = null)
    {
        if (_slowId != 0 || _visualId != 0)
            return;

        _visualId = GameFeel.HoldVisual(FeelSource, visual, VfxTarget);
        _slowId = GameFeel.HoldTime(FeelSource, scale, priority);

        if (_slowId != 0)
            PlayerTime.BeginExempt();
    }

    // 건 슬로우를 푼다. 걸려 있지 않으면 아무 일도 없다. 스킬이 끝나거나 끊길 때도 PlayerASkill이 부른다
    public void EndSlow(float blendOut)
    {
        if (_visualId != 0)
        {
            GameFeel.ReleaseVisual(_visualId);
            _visualId = 0;
        }

        if (_slowId == 0)
            return;

        GameFeel.ReleaseTime(_slowId, blendOut);
        _slowId = 0;
        PlayerTime.EndExempt();
    }

    // 몸이 향할 방향을 바꾼다. 지금 진행 중인 단계의 이동 제어와 이후 단계 모두에 적용된다
    public void SetFacing(Vector3 direction)
    {
        Vector3 flat = Flatten(direction, Facing);

        Facing = flat;
        _move.SetFacing(flat);
    }

    // 지금 단계의 중력을 켜거나 끈다 (끄면 공중에 멈춘다). 다음 단계가 시작되면 그 단계의 "중력 적용" 설정으로 돌아간다
    public void SetGravity(bool apply)
    {
        _move.SetVertical(apply
            ? PlayerAMoveControl.VerticalMode.Gravity
            : PlayerAMoveControl.VerticalMode.Hold);
    }

    private static Vector3 Flatten(Vector3 direction, Vector3 fallback)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);

        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.ProjectOnPlane(fallback, Vector3.up);

        return flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized;
    }
}
