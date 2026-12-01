using UnityEngine;

// "어느 방향을 향할지"를 정하는 단일 창구. 공격(이후 스킬)은 방향이 필요할 때 이것만 부른다.
//
//   락온 중 + 화면 중앙 근처에 다른 적       -> 그 적으로 타겟 전환 후 타겟 방향 (규칙 4)
//   락온 중 + 카메라가 타겟에서 크게 벗어남  -> 카메라 방향 (규칙 4: 땅바닥을 보고 있어도 수평으로 투영)
//   락온 중                                  -> 타겟 방향
//   락온 없음 + 공격 시작 + 시야 안 후보 있음 -> 그 타겟을 락온하고 타겟 방향 (규칙 1)
//   그 외                                    -> 지금과 같다 (이동 입력 방향, 없으면 정면)
//
// 방향은 항상 수평(y = 0)이다. 공격 이동이 수평이기 때문이다.
//
// 총을 쏠 때의 조준점도 여기서 정한다 (TryGetFireAimPoint).
//   락온 중 + 화면 중앙 근처               -> 타겟 조준점 근처의 무작위 위치 (오토에임)
//   락온 중 + 카메라가 타겟에서 크게 벗어남 -> 락온을 풀고, 호출한 쪽이 카메라 조준점을 쓴다 (규칙 6)
//   락온 없음                              -> 호출한 쪽이 카메라 조준점을 쓴다
// "카메라에서 벗어났는가"의 기준은 IsLookingAway 하나뿐이라 몸 방향과 조준점이 같은 규칙을 쓴다.
public class PlayerAAim : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerATarget _target;
    [SerializeField] private PlayerALook _look;
    [SerializeField] private PlayerAMove _playerMove;

    // 락온 중 카메라가 타겟에서 이 각도 이상 벗어나 있는지 (화면 중앙 기준)
    // 휠클릭으로 잡은 락온은 카메라가 타겟을 따라가고 시점 입력도 막혀 일부러 눈을 돌릴 수 없으므로 판정하지 않는다
    // (보스가 숨었다 멀리 나타날 때처럼 카메라가 따라잡기 전에 쏘면 풀려 버리던 문제).
    // 자동 락온도 막 잡은 직후 잠깐은 카메라가 따라오기 전이므로 판정하지 않는다
    private bool IsLookingAway
    {
        get
        {
            if (!_target.HasTarget || _target.IsManualLock)
                return false;

            if (Time.unscaledTime - _target.LockedAt < PlayerAStat.Targeting.BreakGraceTime)
                return false;

            // 카메라 중심선에서 타겟이 벗어난 각도로 판정한다 (오토에임 범위처럼 화면 기준으로 넓게 잡힌다)
            if (_target.TryGetAngleFromCameraCenter(out float angleFromCenter))
                return angleFromCenter > PlayerAStat.Targeting.BreakAngle;

            // 카메라를 못 찾으면 예전처럼 수평 방향끼리 비교한다
            if (!TryGetTargetDirection(out Vector3 toTarget))
                return false;

            Vector3 cameraDirection = _look.LookDirection;

            if (cameraDirection.sqrMagnitude < 0.001f)
                return false;

            return Vector3.Angle(cameraDirection, toTarget) > PlayerAStat.Targeting.BreakAngle;
        }
    }

    private void Awake()
    {
        if (_target == null || _look == null || _playerMove == null)
        {
            Debug.LogError("PlayerAAim에 PlayerATarget, PlayerALook, PlayerAMove를 연결해주세요.", this);
            enabled = false;
        }
    }

    // 공격이 시작될 때 쓴다.
    //   락온이 없으면: 시야 안 후보를 잡아 보고, 잡히면 그 방향을 우선한다
    //   락온 중이면: 화면 중앙 근처의 다른 적을 보고 있으면 그 적으로 타겟을 바꾸고 그 방향을 우선한다
    // 방금 잡거나 바꾼 타겟은 카메라 이탈 판정 없이 항상 타겟 방향으로 나간다
    public Vector3 GetAttackDirection(Vector3 fallback)
    {
        bool changed = _target.HasTarget
            ? _target.TrySwitchToCenter()
            : _target.TryAcquire();

        if (changed && TryGetTargetDirection(out Vector3 toTarget))
            return toTarget;

        return GetActionDirection(fallback);
    }

    // 한 발을 쏠 때 부른다. 타겟 조준점을 쓰면 true와 함께 점을 돌려준다 (탄착 분산 포함).
    // false면 호출한 쪽이 카메라가 바라보는 지점을 쓴다. 카메라가 타겟에서 크게 벗어나 있으면 이때 락온을 푼다
    public bool TryGetFireAimPoint(out Vector3 point)
    {
        return TryGetFireAimPoint(out point, out _);
    }

    // 위와 같고, 타겟 조준점을 쓸 때 그 타겟도 돌려준다 (투사체 유도용). 쓰지 않으면 target은 null
    public bool TryGetFireAimPoint(out Vector3 point, out ITargetable target)
    {
        point = Vector3.zero;
        target = null;

        if (!_target.HasTarget)
            return false;

        if (IsLookingAway)
        {
            _target.Clear();
            return false;
        }

        point = _target.CurrentAimPosition + Random.insideUnitSphere * PlayerAStat.Combat.FireSpreadAtTarget;
        target = _target.Current;
        return true;
    }

    // 손목 조준처럼 "지금 총이 향할 곳"만 알고 싶을 때 쓴다. TryGetFireAimPoint와 달리 락온을 풀거나 탄착 분산을 더하지 않는다.
    // 락온 중이고 카메라가 타겟에서 크게 벗어나지 않았으면 타겟 조준점, 아니면 카메라 중앙 지점. 카메라가 없으면 false
    public bool TryGetLookAimPoint(out Vector3 point)
    {
        if (_target.HasTarget && !IsLookingAway)
        {
            point = _target.CurrentAimPosition;
            return true;
        }

        return TryGetCameraAimPoint(out point);
    }

    // 몸이 봐야 할 수평 방향 = 총알이 실제로 나가는 쪽 (TryGetLookAimPoint가 정한 점을 from에서 본 방향).
    // 이동/밀기 방향(GetAttackDirection, GetActionDirection)과 다르다: 락온이 없으면 그쪽은 이동 입력 방향이고 이쪽은 십자선 방향이다.
    // 몸과 총알이 같은 쪽을 보게 하려면 몸 방향은 항상 이것을 쓴다. 구하지 못하면(카메라 없음, 조준점이 발밑) false
    public bool TryGetFacingDirection(Vector3 from, out Vector3 direction)
    {
        direction = Vector3.zero;

        if (!TryGetLookAimPoint(out Vector3 point))
            return false;

        Vector3 flat = Vector3.ProjectOnPlane(point - from, Vector3.up);

        if (flat.sqrMagnitude <= 0.01f)
            return false;

        direction = flat.normalized;
        return true;
    }

    // 스킬의 기준점. 락온 타겟이 있으면 그 타겟, 없으면 카메라 수평 정면 distance(m) 앞의 가상 지점.
    // GetAttackDirection 뒤에 부르면 방금 자동으로 잡은 타겟도 반영된다
    public void GetSkillAnchor(float distance, out ITargetable target, out Vector3 virtualPoint)
    {
        target = _target.Current;

        Vector3 forward = _look.LookDirection;

        if (forward.sqrMagnitude < 0.001f)
            forward = transform.forward;

        // 가슴 높이쯤에 둔다 (타겟의 조준 위치와 비슷한 높이)
        virtualPoint = transform.position + Vector3.up + forward.normalized * distance;
    }

    // 카메라 중앙(십자선)이 가리키는 지점. 총의 조준점과 같은 규칙이다 (사거리 안에서 처음 막히는 곳, 없으면 사거리 끝).
    // 카메라는 PlayerATarget에 연결한 하나를 쓴다 (총, 스킬, 연출이 모두 같은 카메라). 연결되지 않았으면 false
    public bool TryGetCameraAimPoint(out Vector3 point)
    {
        point = Vector3.zero;

        Camera viewCamera = _target.ViewCamera;

        if (viewCamera == null)
            return false;

        point = CombatHit.GetCameraAimPoint(
            viewCamera, transform.root, PlayerAStat.Combat.FireRange, PlayerAStat.Combat.FireHitMask);
        return true;
    }

    // 타겟 기준 연출(FeelVfx의 기준 = Target)이 쓸 기준. 락온 타겟이 있으면 그 Transform, 없으면 카메라 중앙 지점 (스킬과 같은 규칙).
    // 타겟도 카메라도 없으면 default (타겟 기준 VFX는 만들지 않는다). 카메라 지점은 레이캐스트를 하므로 필요할 때만 부른다
    public FeelTarget GetFeelTarget()
    {
        if (_target.Current is Component component && component != null)
            return new FeelTarget(component.transform);

        return TryGetCameraAimPoint(out Vector3 point) ? new FeelTarget(null, point) : default;
    }

    // 락온이 있으면 위 규칙대로, 없으면 이동 입력 방향(없으면 fallback)
    public Vector3 GetActionDirection(Vector3 fallback)
    {
        if (_target.HasTarget)
        {
            if (IsLookingAway)
            {
                Vector3 cameraDirection = _look.LookDirection;

                if (cameraDirection.sqrMagnitude >= 0.001f)
                    return cameraDirection.normalized;
            }
            else if (TryGetTargetDirection(out Vector3 toTarget))
            {
                return toTarget;
            }
        }

        return _playerMove.GetActionDirection(fallback);
    }

    // 플레이어에서 타겟으로 향하는 수평 방향. 타겟이 없거나 거의 같은 위치면 false
    public bool TryGetTargetDirection(out Vector3 direction)
    {
        direction = Vector3.zero;

        if (!_target.HasTarget)
            return false;

        Vector3 delta = _target.CurrentAimPosition - transform.position;
        delta.y = 0f;

        if (delta.sqrMagnitude < 0.001f)
            return false;

        direction = delta.normalized;
        return true;
    }

    // 타겟 주위를 도는 이동(AddForce 궤도)의 중심. 락온 중이 아니면 false (호출한 쪽이 직선/곡선으로 대신 간다)
    public bool TryGetOrbitCenter(out Vector3 center)
    {
        center = Vector3.zero;

        if (!_target.HasTarget)
            return false;

        center = _target.CurrentAimPosition;
        return true;
    }
}
