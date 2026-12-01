using Enemy;
using Unity.Cinemachine;
using UnityEngine;

// B 평소 카메라의 상황(탐험·전투·보스)을 판단해 거리 배율과 FOV를 정한다 (카메라는 하나, 수치만 바꾼다)
// 거리와 FOV만 바꾼다. 화면 중심 옮기기는 PlayerBCameraFraming이 이 상태와 보스(Boss)를 읽어 한다
//   1. 일정 간격(CheckInterval)마다 B 주변의 적을 본다
//      - 보스: BossEnterRange 안에 보스가 있으면 (지금 보스는 Lusif뿐이라 LusifAttack이 있는 적을 보스로 본다)
//      - 전투: CombatEnterRange 안에 공격할 수 있는 적이 있으면
//      - 들어갈 때는 바로. 나올 때는 더 넓은 거리(ExitRange) 밖으로 나간 채
//        지연 시간(전투 ExitDelay 3초, 보스 BossExitDelay 5초)이 지나야 한 단계 내려간다 (경계에서 깜빡이지 않게)
//   2. 상태에 맞는 거리 배율·FOV로 BlendTime 동안 부드럽게 옮긴다
//   3. 거리 배율은 PlayerBFollowPositionOnly가 (기본 거리 + 휠 줌)에 곱한다. FOV는 여기서 평소 카메라 렌즈에 넣는다
// 시간은 실제 시간으로 진행한다 (히트스톱·슬로 중에도 일정하게)
// TODO(팀): 보스가 늘어나면 적 쪽에 보스 표시(예: IBossTarget)를 만들어 IsBoss를 그것으로 바꾼다
public class PlayerBCameraState : MonoBehaviour
{
    // 카메라 상황
    public enum CameraMode
    {
        Exploration, // 탐험: 기본 구도
        Combat,      // 전투: 조금 멀리, 조금 넓게
        Boss         // 보스: 더 멀리, 더 넓게
    }

    [Header("References")]
    [Tooltip("B 몸 (적과의 거리를 잰다)")]
    [SerializeField] private Transform _body;
    [Tooltip("FOV를 바꿀 평소 카메라 (PlayerBFollowCamera)")]
    [SerializeField] private CinemachineCamera _followCamera;

    [Header("Detect")]
    [Tooltip("적을 다시 살피는 간격(초)")]
    [SerializeField, Min(0.02f)] private float _checkInterval = 0.2f;
    [Tooltip("이 거리(m) 안에 적이 있으면 전투")]
    [SerializeField, Min(0f)] private float _combatEnterRange = 15f;
    [Tooltip("전투에서 나오려면 적이 이 거리(m) 밖에 있어야 한다 (들어오는 거리보다 크게)")]
    [SerializeField, Min(0f)] private float _combatExitRange = 20f;
    [Tooltip("이 거리(m) 안에 보스가 있으면 보스")]
    [SerializeField, Min(0f)] private float _bossEnterRange = 30f;
    [Tooltip("보스에서 나오려면 보스가 이 거리(m) 밖에 있어야 한다")]
    [SerializeField, Min(0f)] private float _bossExitRange = 35f;
    [Tooltip("전투에서 나오는 조건이 이 시간(초) 계속돼야 탐험으로 내려간다")]
    [SerializeField, Min(0f)] private float _exitDelay = 3f;
    [Tooltip("보스에서 나오는 조건이 이 시간(초) 계속돼야 한 단계 내려간다")]
    [SerializeField, Min(0f)] private float _bossExitDelay = 5f;

    [Header("Distance (기본 거리 + 휠 줌에 곱한다)")]
    [SerializeField, Min(0.1f)] private float _explorationDistance = 1f;
    [SerializeField, Min(0.1f)] private float _combatDistance = 1.15f;
    [SerializeField, Min(0.1f)] private float _bossDistance = 1.3f;

    [Header("FOV")]
    [SerializeField, Range(10f, 120f)] private float _explorationFov = 45f;
    [SerializeField, Range(10f, 120f)] private float _combatFov = 50f;
    [SerializeField, Range(10f, 120f)] private float _bossFov = 55f;

    [Header("Blend")]
    [Tooltip("상태가 바뀔 때 거리·FOV가 옮겨 가는 시간(초)")]
    [SerializeField, Min(0f)] private float _blendTime = 1f;

    private CameraMode _mode = CameraMode.Exploration;
    private float _nextCheckTime;    // 다음에 적을 살필 실제 시간
    private float _exitStartTime = -1f; // 나오는 조건이 시작된 실제 시간 (-1 = 아님)
    private float _distanceScale = 1f;
    private float _fov;
    private float _distanceVelocity;
    private float _fovVelocity;
    private ITargetable _boss;       // 나가는 거리 안의 보스 (없으면 null)

    // 지금 적용 중인 거리 배율 (PlayerBFollowPositionOnly가 읽는다)
    public float DistanceScale => _distanceScale;

    public CameraMode Mode => _mode;

    // 보스 상태에서 바라볼 보스 (PlayerBCameraFraming이 읽는다). 살아 있지 않으면 null
    public ITargetable Boss => PlayerBTargetFinder.IsValid(_boss) ? _boss : null;

    // 전투를 유지하는 거리 (PlayerBCameraFraming이 전투 대상을 이 안에서 고른다)
    public float CombatExitRange => _combatExitRange;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_body == null)
        {
            Debug.LogError("PlayerBCameraState에 B 몸(Body)을 연결해주세요.", this);
            enabled = false;
        }
    }

    // 켜질 때 탐험 구도에서 바로 시작한다 (교체로 들어올 때 이전 상태가 남지 않게)
    private void OnEnable()
    {
        _mode = CameraMode.Exploration;
        _boss = null;
        _exitStartTime = -1f;
        _nextCheckTime = 0f;
        _distanceScale = _explorationDistance;
        _fov = _explorationFov;
        _distanceVelocity = 0f;
        _fovVelocity = 0f;
        ApplyFov();
    }

    private void Update()
    {
        float now = Time.unscaledTime;

        if (now >= _nextCheckTime)
        {
            _nextCheckTime = now + _checkInterval;
            UpdateMode(now);
        }

        float deltaTime = Time.unscaledDeltaTime;
        _distanceScale = Mathf.SmoothDamp(_distanceScale, GetDistance(_mode), ref _distanceVelocity, _blendTime * 0.35f, Mathf.Infinity, deltaTime);
        _fov = Mathf.SmoothDamp(_fov, GetFov(_mode), ref _fovVelocity, _blendTime * 0.35f, Mathf.Infinity, deltaTime);
        ApplyFov();
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 주변 적을 보고 상태를 정한다. 올라갈 때는 바로, 내려갈 때는 ExitDelay를 기다린다
    private void UpdateMode(float now)
    {
        Vector3 origin = _body.position;
        CameraMode wanted = CameraMode.Exploration;

        _boss = FindBoss(origin, _bossExitRange);

        if (_boss != null && IsWithin(_boss, origin, _bossEnterRange)) wanted = CameraMode.Boss;
        else if (FindNearestEnemy(origin, _combatEnterRange) != null) wanted = CameraMode.Combat;

        // 더 높은 상태: 바로 들어간다
        if (wanted > _mode)
        {
            _mode = wanted;
            _exitStartTime = -1f;
            return;
        }

        // 지금 상태를 유지할 이유가 남아 있는가 (나가는 거리는 더 넓게 본다)
        if (IsStillValid(_mode, origin))
        {
            _exitStartTime = -1f;
            return;
        }

        if (_exitStartTime < 0f) _exitStartTime = now;

        float delay = _mode == CameraMode.Boss ? _bossExitDelay : _exitDelay;

        if (now - _exitStartTime < delay) return;

        // 한 단계 내려간다 (보스 → 전투 조건 확인, 전투 → 탐험)
        _mode = wanted;
        _exitStartTime = -1f;
    }

    // 지금 상태를 계속할 만큼 적이 가까이 있는가 (탐험은 늘 유지)
    private bool IsStillValid(CameraMode mode, Vector3 origin)
    {
        if (mode == CameraMode.Boss) return _boss != null; // UpdateMode가 방금 나가는 거리로 찾았다
        if (mode == CameraMode.Combat) return FindNearestEnemy(origin, _combatExitRange) != null;

        return true;
    }

    // 카메라가 적으로 볼 대상인가: 살아 있고, 속성 반응 오브젝트(캐비닛·문 등 ElementSourceTargetable)가 아님
    // 타겟 목록에는 속성 오브젝트도 들어 있어, 그대로 쓰면 적이 없어도 전투 구도가 된다
    public static bool IsEnemy(ITargetable target)
    {
        return PlayerBTargetFinder.IsValid(target) && !(target is ElementSourceTargetable);
    }

    // 수평 거리 range(m) 안의 가장 가까운 적. 없으면 null
    public static ITargetable FindNearestEnemy(Vector3 origin, float range)
    {
        ITargetable nearest = null;
        float nearestSqr = range * range;

        for (int i = 0; i < TargetRegistry.All.Count; i++)
        {
            ITargetable target = TargetRegistry.All[i];

            if (!IsEnemy(target)) continue;

            Vector3 offset = target.AimPosition - origin;
            offset.y = 0f;

            if (offset.sqrMagnitude <= nearestSqr)
            {
                nearestSqr = offset.sqrMagnitude;
                nearest = target;
            }
        }

        return nearest;
    }

    // range(m) 안의 보스 (지금은 LusifAttack이 있는 적). 없으면 null
    private static ITargetable FindBoss(Vector3 origin, float range)
    {
        // foreach 대신 for: 인터페이스 목록을 foreach로 돌면 매번 메모리가 새로 잡힌다
        for (int i = 0; i < TargetRegistry.All.Count; i++)
        {
            ITargetable target = TargetRegistry.All[i];

            if (!PlayerBTargetFinder.IsValid(target) || !IsBoss(target)) continue;

            if (IsWithin(target, origin, range)) return target;
        }

        return null;
    }

    // 수평 거리 range(m) 안에 있는가
    private static bool IsWithin(ITargetable target, Vector3 origin, float range)
    {
        Vector3 offset = target.AimPosition - origin;
        offset.y = 0f;

        return offset.sqrMagnitude <= range * range;
    }

    // 보스인가 (지금 보스는 Lusif뿐)
    private static bool IsBoss(ITargetable target)
    {
        Component component = target as Component;

        return component != null && component.GetComponentInParent<LusifAttack>() != null;
    }

    private float GetDistance(CameraMode mode)
    {
        if (mode == CameraMode.Boss) return _bossDistance;
        if (mode == CameraMode.Combat) return _combatDistance;

        return _explorationDistance;
    }

    private float GetFov(CameraMode mode)
    {
        if (mode == CameraMode.Boss) return _bossFov;
        if (mode == CameraMode.Combat) return _combatFov;

        return _explorationFov;
    }

    // 평소 카메라 렌즈에 FOV를 넣는다
    private void ApplyFov()
    {
        if (_followCamera == null) return;

        LensSettings lens = _followCamera.Lens;
        lens.FieldOfView = _fov;
        _followCamera.Lens = lens;
    }
}
