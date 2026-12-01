using UnityEngine;

// 전투·보스 구도: 카메라 기준점을 B에서 대상 쪽으로 조금 옮겨 B와 대상이 함께 보이게 한다 (B 70 : 대상 30)
// 카메라 회전은 하지 않는다. 각도는 마우스만 정하고, 여기서는 화면 중심만 옮긴다 (플레이어 의도 우선)
//   1. 대상 고르기 (상태는 PlayerBCameraState)
//      - 탐험: 없음 (옮기지 않는다)
//      - 보스: 보스 고정
//      - 전투: 최근에 때린 적(RecentTime초 안) → 없으면 가장 가까운 적 (속성 오브젝트는 빼고 적만. PlayerBCameraState.IsEnemy)
//              가까운 적이 바뀌어도 지금 대상보다 SwitchMargin(m) 이상 가까워야 바꾼다 (구도가 툭 튀지 않게)
//   2. 옮기는 양 = (대상 - B) × 비율(전투 Weight, 보스 BossWeight), 수평만. 카메라 쪽(B 뒤)으로 향하는 성분은 뺀다 (기준점이 카메라에 붙지 않게)
//      최대 전투 CombatMaxOffset, 보스 BossMaxOffset(m)
//      보스는 키(콜라이더 높이) × BossHeightRatio만큼 기준점을 올린다 (최대 BossMaxHeight). 각도는 그대로라 B는 화면 아래로 내려간다
//   3. 대상 쪽으로는 EnterTime, 돌아올 때는 ReturnTime초에 걸쳐 부드럽게 옮긴다
//   4. 옮기는 동안 룩어헤드를 LookAheadScale배로 줄인다 (적 방향 + 이동 방향이 겹쳐 B가 밀려나지 않게)
// PlayerBFollowPositionOnly가 매 프레임 Tick을 불러 기준점에 더한다 (히트스톱 프레임에는 부르지 않으므로 같이 멈춘다)
public class PlayerBCameraFraming : MonoBehaviour
{
    private const float SettleRatio = 3f; // 지수 보간에서 시간의 1/3을 시정수로 쓰면 그 시간에 95%쯤 도착한다

    [Header("References")]
    [Tooltip("상황(탐험·전투·보스)과 보스를 알려 준다. 비어 있으면 같은 오브젝트에서 찾는다")]
    [SerializeField] private PlayerBCameraState _state;
    [Tooltip("카메라 앞 방향을 읽을 Transform. 비어 있으면 Main Camera")]
    [SerializeField] private Transform _view;

    [Header("Framing")]
    [Tooltip("전투: B에서 대상까지 중 얼마만큼 옮길지 (0.3 = B 70 : 대상 30)")]
    [SerializeField, Range(0f, 1f)] private float _weight = 0.3f;
    [Tooltip("보스: B에서 보스까지 중 얼마만큼 옮길지 (0.4 = B 60 : 보스 40)")]
    [SerializeField, Range(0f, 1f)] private float _bossWeight = 0.4f;
    [Tooltip("전투에서 옮기는 최대 거리(m)")]
    [SerializeField, Min(0f)] private float _combatMaxOffset = 2f;
    [Tooltip("보스에서 옮기는 최대 거리(m)")]
    [SerializeField, Min(0f)] private float _bossMaxOffset = 2f;

    [Header("Boss Height")]
    [Tooltip("보스 키(콜라이더 높이)의 이만큼 기준점을 올린다. 카메라가 통째로 올라가 B는 화면 아래로, 보스 위에 여유가 생긴다")]
    [SerializeField, Range(0f, 1f)] private float _bossHeightRatio = 0.3f;
    [Tooltip("보스 때문에 올리는 최대 높이(m)")]
    [SerializeField, Min(0f)] private float _bossMaxHeight = 1.5f;

    [Header("Combat Target")]
    [Tooltip("이 시간(초) 안에 때린 적을 먼저 본다")]
    [SerializeField, Min(0f)] private float _recentTime = 3f;
    [Tooltip("가장 가까운 적이 지금 대상보다 이만큼(m) 더 가까워야 대상을 바꾼다")]
    [SerializeField, Min(0f)] private float _switchMargin = 2f;

    [Header("Blend")]
    [Tooltip("대상 쪽으로 옮겨 가는 시간(초)")]
    [SerializeField, Min(0f)] private float _enterTime = 0.35f;
    [Tooltip("B 중심으로 돌아오는 시간(초)")]
    [SerializeField, Min(0f)] private float _returnTime = 1f;
    [Tooltip("옮기는 동안 룩어헤드 배율")]
    [SerializeField, Range(0f, 1f)] private float _lookAheadScale = 0.5f;

    private ITargetable _combatTarget; // 전투에서 보고 있는 적
    private ITargetable _measuredBoss; // 키를 잰 보스 (바뀌면 다시 잰다)
    private float _bossHeight;         // 그 보스의 키(m, 콜라이더 높이)
    private Vector3 _offset;           // 지금 적용 중인 이동량
    private float _active;             // 옮기는 중인 정도 (0 = 안 옮김, 1 = 옮김). 룩어헤드 배율에 쓴다

    // 지금 룩어헤드에 곱할 배율 (PlayerBFollowPositionOnly가 읽는다)
    public float LookAheadScale => Mathf.Lerp(1f, _lookAheadScale, _active);

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_state == null) _state = GetComponent<PlayerBCameraState>();
    }

    // 교체로 다시 들어올 때 이전 구도가 남지 않게
    private void OnEnable()
    {
        _combatTarget = null;
        _offset = Vector3.zero;
        _active = 0f;
    }

    // --------------------- 다른 스크립트가 부르는 함수 -------------------------------------

    // 이번 프레임 기준점에 더할 이동량. body = B 위치
    public Vector3 Tick(Vector3 body, float deltaTime)
    {
        Vector3 goal = GetGoal(body, out bool hasTarget);
        float time = hasTarget ? _enterTime : _returnTime;
        float blend = time > 0f ? 1f - Mathf.Exp(-deltaTime * SettleRatio / time) : 1f;

        _offset = Vector3.Lerp(_offset, goal, blend);
        _active = Mathf.Lerp(_active, hasTarget ? 1f : 0f, blend);
        return _offset;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 상태에 맞는 대상 쪽 목표 이동량. 대상이 없으면 0
    private Vector3 GetGoal(Vector3 body, out bool hasTarget)
    {
        hasTarget = false;

        if (_state == null) return Vector3.zero;

        ITargetable target;
        float maxOffset;
        float weight;

        if (_state.Mode == PlayerBCameraState.CameraMode.Boss)
        {
            target = _state.Boss;
            maxOffset = _bossMaxOffset;
            weight = _bossWeight;
        }
        else if (_state.Mode == PlayerBCameraState.CameraMode.Combat)
        {
            target = PickCombatTarget(body);
            maxOffset = _combatMaxOffset;
            weight = _weight;
        }
        else
        {
            _combatTarget = null;
            return Vector3.zero;
        }

        if (target == null) return Vector3.zero;

        hasTarget = true;

        Vector3 offset = (target.AimPosition - body) * weight;
        offset.y = 0f;

        // 카메라 쪽으로 향하는 성분은 뺀다 (적이 B 뒤에 있으면 옆으로만 조금 옮긴다)
        Vector3 forward = GetViewForward();
        float along = Vector3.Dot(offset, forward);

        if (along < 0f) offset -= forward * along;

        offset = Vector3.ClampMagnitude(offset, maxOffset);

        // 보스: 키에 맞춰 기준점을 올린다 (카메라 각도는 그대로)
        if (_state.Mode == PlayerBCameraState.CameraMode.Boss)
        {
            offset.y = Mathf.Min(GetBossHeight(target) * _bossHeightRatio, _bossMaxHeight);
        }

        return offset;
    }

    // 보스 키 = 보스(피해를 받는 몸 전체) 아래 트리거가 아닌 콜라이더를 합친 높이. 보스가 바뀔 때만 잰다
    // 렌더러는 이펙트까지 포함해 커지므로 쓰지 않는다
    private float GetBossHeight(ITargetable boss)
    {
        if (boss == _measuredBoss) return _bossHeight;

        _measuredBoss = boss;
        _bossHeight = 0f;

        Component component = boss as Component;

        if (component == null) return 0f;

        IDamageable owner = component.GetComponentInParent<IDamageable>();
        Transform root = owner is Component ownerComponent ? ownerComponent.transform : component.transform;
        bool found = false;
        Bounds bounds = default;

        foreach (Collider collider in root.GetComponentsInChildren<Collider>())
        {
            if (collider.isTrigger) continue;

            if (!found) bounds = collider.bounds;
            else bounds.Encapsulate(collider.bounds);

            found = true;
        }

        _bossHeight = found ? bounds.size.y : 0f;
        return _bossHeight;
    }

    // 전투 대상: 최근에 때린 적 → 지금 대상 유지 → 가장 가까운 적 (SwitchMargin 이상 가까울 때만 교체)
    private ITargetable PickCombatTarget(Vector3 body)
    {
        float range = _state.CombatExitRange;
        ITargetable recent = PlayerBRecentTarget.Get(_recentTime);

        // 캐비닛·문 같은 속성 오브젝트를 때렸으면 적이 아니므로 건너뛴다
        if (PlayerBCameraState.IsEnemy(recent) && PlayerBTargetFinder.IsInRange(recent, body, range))
        {
            _combatTarget = recent;
            return _combatTarget;
        }

        ITargetable nearest = PlayerBCameraState.FindNearestEnemy(body, range);

        if (!PlayerBCameraState.IsEnemy(_combatTarget) || !PlayerBTargetFinder.IsInRange(_combatTarget, body, range))
        {
            _combatTarget = nearest;
            return _combatTarget;
        }

        if (nearest != null && nearest != _combatTarget
            && HorizontalDistance(nearest, body) + _switchMargin < HorizontalDistance(_combatTarget, body))
        {
            _combatTarget = nearest;
        }

        return _combatTarget;
    }

    // 카메라 앞 방향 (수평, 길이 1)
    private Vector3 GetViewForward()
    {
        if (_view == null && Camera.main != null) _view = Camera.main.transform;

        if (_view == null) return Vector3.forward;

        Vector3 forward = _view.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    private static float HorizontalDistance(ITargetable target, Vector3 body)
    {
        Vector3 offset = target.AimPosition - body;
        offset.y = 0f;
        return offset.magnitude;
    }
}
