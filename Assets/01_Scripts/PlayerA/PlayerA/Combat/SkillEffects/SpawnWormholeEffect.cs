using UnityEngine;

// 총구 위쪽 랜덤한 자리에 공허 웜홀을 열고, 타겟을 바라보며 레이저를 쏘게 한다 (증강용).
// 웜홀 VFX(예: VFX_TooManyPlusAttack)는 웜홀이 열리고 레이저가 투두두 나가는 것까지 한 프리팹이 다 한다.
// 이 효과는 "어디에 어느 방향으로 몇 개 열지"와 "레이저가 닿을 때 줄 피해"만 정한다 (WormholeVfxInstance가 실제로 돌린다).
//
// 외부 에셋 프리팹은 "원점 위 6m에서 원점으로 내리꽂는" 구조라서, 아래 두 값으로 프리팹의 웜홀 위치와 발사 방향을 알려 준다.
//   웜홀 위치(프리팹 로컬): 웜홀과 레이저가 나오는 점. 이 점이 위에서 고른 자리에 온다
//   발사 축(프리팹 로컬):   레이저가 나가는 방향. 이 방향이 타겟을 향한다
// 기본값(0,6,0)과 (0,-1,0)은 Laser attack 프리팹 파일을 읽고 추정한 값이라, 레이저가 엉뚱한 쪽으로 나가면 여기서 고친다.
//
// 상태는 필드에 저장하지 않는다 (에셋이라 여러 단계가 같이 쓴다). 이번 시전의 정보는 모두 SkillContext에서 읽는다.
// 쓰는 법: 스킬 단계의 스킬 효과에 직접 넣거나, 증강 데이터(PlayerAAugmentData)의 단계 효과로 넣는다.
[CreateAssetMenu(fileName = "SpawnWormhole", menuName = "PlayerA/Skill Effect/Spawn Wormhole")]
public class SpawnWormholeEffect : SkillEffect
{
    private const int RaycastBufferSize = 8;
    private const int MaxPickAttempts = 8;
    // 총구에서 이보다 가까운 자리는 쓰지 않는다 (벽에 막혀 총구 바로 앞에 붙는 것을 막는다)
    private const float MinPlacementDistance = 0.75f;

    private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[RaycastBufferSize];

    [Header("웜홀 VFX")]
    [Label("웜홀 프리팹", "웜홀이 열리고 레이저가 나가는 VFX 프리팹 (예: VFX_TooManyPlusAttack). 프리팹에 따로 컴포넌트를 붙일 필요 없다")]
    [SerializeField] private GameObject _wormholePrefab;

    [Label("웜홀 위치(프리팹 로컬)", "프리팹 안에서 웜홀과 레이저가 나오는 점. 이 점이 고른 자리에 오도록 프리팹을 옮긴다")]
    [SerializeField] private Vector3 _emitterLocalOffset = new Vector3(0f, 6f, 0f);

    [Label("발사 축(프리팹 로컬)", "프리팹 안에서 레이저가 나가는 방향. 이 방향이 타겟을 향하도록 돌린다")]
    [SerializeField] private Vector3 _fireAxisLocal = Vector3.down;

    [Label("수명(초)", "웜홀이 열려 있는 시간. 이 시간이 지나면 새 입자를 멈추고 지운다. VFX의 마지막 레이저가 나가는 시간보다 길게 둔다")]
    [SerializeField] private float _lifetime = 1.8f;

    [Label("타겟 추적 속도(도/초)", "웜홀이 타겟을 따라 도는 최대 속도. 0이면 처음 본 방향 그대로")]
    [SerializeField] private float _turnSpeed = 360f;

    [Header("생성")]
    [Label("웜홀 수", "이 효과가 한 번 실행될 때 여는 웜홀 수")]
    [SerializeField] private int _count = 2;

    [Label("동시 상한", "화면에 동시에 열려 있을 수 있는 웜홀 수. 넘으면 더 열지 않는다")]
    [SerializeField] private int _maxConcurrent = 6;

    [Label("열리는 간격(초)", "웜홀을 하나씩 열 때의 간격. 0이면 한꺼번에 연다")]
    [SerializeField] private float _stagger = 0.12f;

    [Label("전방 거리 범위(m)", "카메라가 보는 방향(수평)으로 총구에서 앞으로 떨어진 거리의 최소(x)와 최대(y)")]
    [SerializeField] private Vector2 _forwardRange = new Vector2(0.8f, 2.5f);

    [Label("좌우 거리 범위(m)", "카메라 기준 좌우로 떨어진 거리의 최소(x)와 최대(y). 왼쪽과 오른쪽은 랜덤으로 고른다")]
    [SerializeField] private Vector2 _sideRange = new Vector2(0.8f, 2.2f);

    [Label("높이 범위(m)", "총구에서 위로 떨어진 높이의 최소(x)와 최대(y)")]
    [SerializeField] private Vector2 _heightRange = new Vector2(1.5f, 3.5f);

    [Label("웜홀 간 최소 간격(m)", "이미 열린 웜홀과 이보다 가까운 자리는 쓰지 않는다 (겹쳐서 하나처럼 보이는 것을 막는다)")]
    [SerializeField] private float _minSpacing = 1.2f;

    [Label("막힘 확인 반지름(m)", "총구에서 고른 자리까지 이 굵기로 쏴서 벽이나 천장에 막히면 그 앞에 연다")]
    [SerializeField] private float _clearanceRadius = 0.4f;

    [Label("VFX 크기 배율", "웜홀 VFX 전체 크기 배율. 0.5면 절반 크기. 웜홀 위치와 발사 축은 그대로 두고 크기만 바꾼다")]
    [SerializeField] private float _vfxScale = 0.25f;

    [Header("속도")]
    [Label("재생 속도 배율", "웜홀 VFX(웜홀 열림과 레이저 발사)를 몇 배 빠르게 재생할지. 수명과 같은 대상 최소 간격도 이 배율만큼 줄어든다")]
    [SerializeField] private float _playbackSpeed = 2f;

    [Label("발사 이벤트 이름", "비워 두면 웜홀이 열린 직후 레이저가 나간다. 적으면 웜홀만 먼저 열고, 클립의 Animation Event OnFeel(이 이름)이 불리는 순간 레이저를 발사한다 (예: Shot). 총알이 나가는 순간과 맞출 때 쓴다")]
    [SerializeField] private string _fireEventName = "";

    [Label("이벤트 최대 대기(초)", "발사 이벤트를 이만큼 기다려도 안 오면 발사하지 않고 웜홀을 닫는다")]
    [SerializeField] private float _maxEventWait = 2f;

    [Label("레이저 속도(m/s)", "레이저가 날아가는 월드 속도. 총알과 맞출 때 쓴다 (Sniping 샷은 150). 0이면 VFX 원래 속도")]
    [SerializeField] private float _laserSpeed = 0f;

    [Label("집탄율(타겟 수렴)", "0이면 VFX 원래 방향으로 퍼지고, 1이면 레이저가 전부 타겟 지점으로 향한다. 높일수록 많이 맞는다")]
    [Range(0f, 1f)]
    [SerializeField] private float _aimConvergence = 0.85f;

    [Header("웜홀 연출 (열려서 대기하는 동안)")]
    [Label("커지는 시간(초)", "웜홀이 작게 시작해 원래 크기까지 커지는 시간. 0이면 처음부터 원래 크기. 발사 이벤트를 기다릴 때 쓴다")]
    [SerializeField] private float _portalGrowTime = 0f;

    [Label("시작 크기 배율", "커지기 시작할 때의 크기 (원래 크기의 몇 배). 0.1이면 10%에서 시작")]
    [SerializeField] private float _portalStartScale = 0.1f;

    [Label("회전 속도(도/초)", "웜홀이 발사 축을 중심으로 한 방향으로 도는 처음 속도. 시간이 지나면서 줄어 멈춘다. 0이면 회전 없음")]
    [SerializeField] private float _portalSpinSpeed = 0f;

    [Label("회전 멈추는 시간(초)", "처음 속도에서 서서히 줄어 완전히 멈출 때까지 걸리는 시간")]
    [SerializeField] private float _portalSpinTime = 0.9f;

    [Header("맞은 곳 이펙트")]
    [Label("적 피격 이펙트", "레이저가 적(피해를 주는 대상)에 맞았을 때 그 지점에 띄울 이펙트 프리팹. 땅, 벽에 맞으면 원래 프리팹의 이펙트(Laser hit)가 그대로 뜬다. 비워 두면 모든 곳에 원래 이펙트가 뜬다")]
    [SerializeField] private GameObject _enemyHitPrefab;

    [Label("적 피격 이펙트 유지 시간(초)", "띄운 적 피격 이펙트를 이 시간 뒤에 지운다. 이펙트가 끝나는 시간보다 길게 둔다")]
    [SerializeField] private float _enemyHitLifetime = 2f;

    [Header("레이저 번개")]
    [Label("레이저 번개 수", "레이저 입자 하나가 나올 때마다 그 둘레에 함께 나가는 번개 트레일 수. 0이면 번개 없음. 웜홀 프리팹에 LaserLightning라는 이름의 파티클이 있어야 나온다")]
    [SerializeField, Min(0)] private int _laserLightningCount = 2;

    [Header("피해")]
    [Label("입자 한 발 피해 배율", "평소 총알 한 발 피해량의 몇 배인지. 레이저가 닿을 때마다 이만큼 들어간다")]
    [SerializeField] private float _damageMultiplier = 0.5f;

    [Label("같은 대상 최소 간격(초)", "같은 대상이 이 시간 안에 또 맞아도 피해를 주지 않는다. 레이저 발사 간격(0.1초)보다 조금 짧게 둔다")]
    [SerializeField] private float _hitInterval = 0.08f;

    [Header("디버그")]
    [Label("웜홀 방향 선 그리기", "켜면 웜홀 자리에서 바라보는 지점까지 씬 뷰에 선을 그린다 (방향 보정 확인용)")]
    [SerializeField] private bool _debugDraw;

    private void OnValidate()
    {
        _lifetime = Mathf.Max(0.1f, _lifetime);
        _turnSpeed = Mathf.Max(0f, _turnSpeed);
        _count = Mathf.Clamp(_count, 1, 8);
        _maxConcurrent = Mathf.Max(1, _maxConcurrent);
        _stagger = Mathf.Max(0f, _stagger);
        _forwardRange.y = Mathf.Max(_forwardRange.x, _forwardRange.y);
        _sideRange.x = Mathf.Max(0f, _sideRange.x);
        _sideRange.y = Mathf.Max(_sideRange.x, _sideRange.y);
        _playbackSpeed = Mathf.Max(0.1f, _playbackSpeed);
        _vfxScale = Mathf.Max(0.05f, _vfxScale);
        _aimConvergence = Mathf.Clamp01(_aimConvergence);
        _maxEventWait = Mathf.Max(0.1f, _maxEventWait);
        _laserSpeed = Mathf.Max(0f, _laserSpeed);
        _enemyHitLifetime = Mathf.Max(0.1f, _enemyHitLifetime);
        _portalGrowTime = Mathf.Max(0f, _portalGrowTime);
        _portalStartScale = Mathf.Clamp(_portalStartScale, 0.01f, 1f);
        _portalSpinSpeed = Mathf.Max(0f, _portalSpinSpeed);
        _portalSpinTime = Mathf.Max(0.01f, _portalSpinTime);
        _heightRange.y = Mathf.Max(_heightRange.x, _heightRange.y);
        _minSpacing = Mathf.Max(0f, _minSpacing);
        _clearanceRadius = Mathf.Max(0f, _clearanceRadius);
        _damageMultiplier = Mathf.Max(0f, _damageMultiplier);
        _hitInterval = Mathf.Max(0f, _hitInterval);

        if (_fireAxisLocal.sqrMagnitude < 0.0001f)
            _fireAxisLocal = Vector3.down;
    }

    public override void Execute(SkillContext context)
    {
        if (_wormholePrefab == null)
        {
            Debug.LogWarning("SpawnWormholeEffect에 웜홀 프리팹이 없어 웜홀을 열지 못했습니다.", this);
            return;
        }

        PlayerAFire fire = context.Fire;
        Transform leftMuzzle = fire != null ? fire.GetFirePoint(0) : null;
        Transform rightMuzzle = fire != null ? fire.GetFirePoint(1) : null;

        // 좌우 위치는 몸 중심(시전자 위치), 높이는 총구 높이를 기준으로 한다.
        // 총구 위치는 총을 든 손과 동작에 따라 좌우로 치우칠 수 있어서 중심으로 쓰지 않는다.
        // 총구를 찾지 못하면 가슴 높이를 쓴다
        Vector3 origin = context.Caster.position;
        float muzzleHeight = 1.3f;

        if (leftMuzzle != null && rightMuzzle != null)
            muzzleHeight = (leftMuzzle.position.y + rightMuzzle.position.y) * 0.5f - origin.y;
        else if (leftMuzzle != null || rightMuzzle != null)
            muzzleHeight = (leftMuzzle != null ? leftMuzzle : rightMuzzle).position.y - origin.y;

        origin.y += muzzleHeight;

        Transform owner = context.Caster.root;
        GameObject source = fire != null ? fire.gameObject : context.Caster.gameObject;

        // 타겟이 없으면 평소 총알처럼 카메라 중앙이 가리키는 지점을 바라본다
        Vector3 fallbackAim = context.AnchorPosition;

        if (!context.HasTarget)
        {
            PlayerAAim aim = context.Aim;

            if (aim != null && aim.TryGetCameraAimPoint(out Vector3 cameraPoint))
                fallbackAim = cameraPoint;
        }

        // 카메라가 보는 수평 방향을 앞으로 삼는다 (카메라가 없으면 시전자의 앞)
        Transform cam = Camera.main != null ? Camera.main.transform : null;
        Vector3 forward = cam != null ? cam.forward : context.Caster.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        float damage = CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.SkillPower, PlayerAStat.Combat.AttackDamage * _damageMultiplier));
        LayerMask obstacleMask = PlayerAStat.Combat.FireHitMask;
        LayerMask damageMask = PlayerAStat.Combat.DamageMask;

        // 타겟이 살아 있는 동안은 따라가고, 죽으면 마지막으로 정한 지점을 바라본다
        System.Func<Vector3> getAimPoint = () => context.HasTarget ? context.AnchorPosition : fallbackAim;

        for (int i = 0; i < _count; i++)
        {
            if (WormholeVfxInstance.ActiveCount >= _maxConcurrent)
                break;

            if (!TryPickPoint(origin, forward, right, owner, obstacleMask, out Vector3 point))
                continue;

            var holder = new GameObject("AugmentWormhole");
            holder.transform.position = point;

            WormholeVfxInstance instance = holder.AddComponent<WormholeVfxInstance>();

            instance.Begin(new WormholeVfxInstance.Config
            {
                VfxPrefab = _wormholePrefab,
                EmitterLocalOffset = _emitterLocalOffset,
                FireAxisLocal = _fireAxisLocal,
                GetAimPoint = getAimPoint,
                TurnSpeed = _turnSpeed,
                StartDelay = i * _stagger,
                Lifetime = _lifetime / _playbackSpeed,
                PlaybackSpeed = _playbackSpeed,
                VfxScale = _vfxScale,
                Damage = damage,
                Element = DamageElement.Lightning,
                HitInterval = _hitInterval / _playbackSpeed,
                Source = source,
                Owner = owner,
                DamageMask = damageMask,
                CollisionMask = obstacleMask,
                AimConvergence = _aimConvergence,
                TriggerEvent = _fireEventName,
                MaxWait = _maxEventWait,
                LaserSpeed = _laserSpeed,
                EnemyHitPrefab = _enemyHitPrefab,
                EnemyHitLifetime = _enemyHitLifetime,
                LaserLightningCount = _laserLightningCount,
                PortalGrowTime = _portalGrowTime,
                PortalStartScale = _portalStartScale,
                PortalSpinSpeed = _portalSpinSpeed,
                PortalSpinTime = _portalSpinTime
            });

            if (_debugDraw)
                Debug.DrawLine(point, getAimPoint(), Color.magenta, _lifetime / _playbackSpeed + i * _stagger);
        }
    }

    // 총구 기준 카메라 전방, 위쪽, 좌우 중 한쪽의 랜덤한 자리를 고른다. 벽에 막히거나 다른 웜홀과 너무 가까우면 다시 고르고, 계속 안 되면 포기한다
    private bool TryPickPoint(Vector3 origin, Vector3 forward, Vector3 right, Transform owner, LayerMask obstacleMask, out Vector3 point)
    {
        for (int attempt = 0; attempt < MaxPickAttempts; attempt++)
        {
            float ahead = UnityEngine.Random.Range(_forwardRange.x, _forwardRange.y);
            float side = UnityEngine.Random.Range(_sideRange.x, _sideRange.y) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            float height = UnityEngine.Random.Range(_heightRange.x, _heightRange.y);

            Vector3 desired = origin + forward * ahead + right * side + Vector3.up * height;
            Vector3 candidate = ClampToObstacle(origin, desired, owner, obstacleMask);

            if ((candidate - origin).sqrMagnitude < MinPlacementDistance * MinPlacementDistance)
                continue;

            if (WormholeVfxInstance.IsTooClose(candidate, _minSpacing))
                continue;

            point = candidate;
            return true;
        }

        point = default;
        return false;
    }

    // origin에서 desired로 가다가 처음 막히는 곳 앞까지만 간다 (시전자 자신은 장애물로 보지 않는다)
    private Vector3 ClampToObstacle(Vector3 origin, Vector3 desired, Transform owner, LayerMask obstacleMask)
    {
        Vector3 delta = desired - origin;
        float distance = delta.magnitude;

        if (distance < 0.01f)
            return desired;

        Vector3 direction = delta / distance;

        int count = Physics.SphereCastNonAlloc(
            origin, _clearanceRadius, direction, s_hitBuffer, distance,
            obstacleMask, QueryTriggerInteraction.Ignore);

        return CombatHit.TryGetNearest(s_hitBuffer, count, owner, out RaycastHit hit)
            ? origin + direction * hit.distance
            : desired;
    }
}
