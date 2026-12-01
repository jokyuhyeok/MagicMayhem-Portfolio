using System;
using UnityEngine;

// 총격. 애니메이션 이벤트가 부르면 한 발을 쏜다 (이벤트는 PlayerAAnimController가 받아서 넘겨 준다).
//
//   조준점:  PlayerAAim이 정한다. 타겟을 쓰라고 하면 그 점, 아니면 카메라가 바라보는 지점 (락온 해제도 PlayerAAim이 한다)
//   발사:    총구에서 조준점 방향으로 투사체(PlayerAProjectile)를 만든다. 락온 중이면 투사체가 타겟 쪽으로 약하게 꺾인다
//   피해:    투사체가 처음 막힌 곳(벽, 지면, 적)을 중심으로 한 구 범위 안의 IDamageable 모두에게 한 번씩 (PlayerAProjectile이 준다)
//
// 쏘는 타이밍은 애니메이션 클립의 이벤트 OnFire(int)에 직접 묶는다 (정수 인자 = 쏠 총구):
//   0 = 왼쪽 총구(_leftFirePoint), 1 = 오른쪽 총구(_rightFirePoint)
// 총구 위치는 총 메시 아래에 만든 빈 GameObject를 연결해서 정한다.
public class PlayerAFire : MonoBehaviour, IFeelMuzzles
{
    [Header("References")]
    [Tooltip("조준점(타겟을 쓸지, 카메라를 쓸지)과 락온 해제를 정해 주는 곳")]
    [SerializeField] private PlayerAAim _aim;
    [SerializeField] private PlayerAAnimController _animController;
    [Tooltip("조작 중인 본체일 때만 발사 연출을 내기 위해 읽는다")]
    [SerializeField] private PlayerAState _playerState;

    [Header("Projectile")]
    [Tooltip("총알 프리팹 (PlayerAProjectile이 붙어 있어야 한다). 비워 두면 눈에 보이는 모양 없이 날아가는 임시 총알을 쓴다")]
    [SerializeField] private PlayerAProjectile _projectilePrefab;

    [Header("Fire Points")]
    [Tooltip("왼쪽 총구 (OnFire(0)). 총 메시 아래에 만든 빈 GameObject를 연결한다")]
    [SerializeField] private Transform _leftFirePoint;
    [Tooltip("오른쪽 총구 (OnFire(1))")]
    [SerializeField] private Transform _rightFirePoint;

    [Header("Game Feel")]
    [Tooltip("총을 한 발 쏠 때마다 재생할 게임필 (미세한 카메라 흔들림 등). 비워 두면 연출 없음")]
    [SerializeField] private GameFeelProfile _fireFeel;

    [Header("Area Pulse")]
    [Tooltip("아래 애니메이션 상태에서 총을 쏠 때마다 시전자 주변 전체에 방사 피해를 한 번 더 준다 (사미라 궁처럼). 비워 두면 없음")]
    [SerializeField] private AreaPulseEffect _areaPulse;
    [Tooltip("방사 피해를 낼 애니메이션 상태 이름들 (TwoGun_attack05를 쓰는 상태)")]
    [SerializeField] private string[] _areaPulseStates = { "BulletRainSkill4", "PerfectDodge" };

    [Tooltip("방사 피해 상태에서 총알 대신 시전자 위치에서 내는 이펙트 (사방으로 퍼지는 번개 탄환). 비워 두면 총알을 그대로 쏜다")]
    [SerializeField] private GameObject _burstEffect;
    [Tooltip("이펙트를 낼 높이(발 기준, m)")]
    [SerializeField] private float _burstHeight = 1.1f;
    [Tooltip("이펙트를 지우는 시간(초)")]
    [SerializeField] private float _burstLifetime = 2f;

    [Header("Debug")]
    [SerializeField] private bool _drawDebug = true;

    // (총구 번호, 총구 위치, 조준 끝점). 총을 쏜 순간 연출(총구 이펙트 등)이 구독한다.
    // 조준 끝점은 이 방향으로 사거리까지 갔을 때(조준점이 더 가까우면 조준점)의 위치이고, 실제 착탄 지점이 아니다
    public event Action<int, Vector3, Vector3> Fired;

    // 방사 피해(총알 대신 번개 탄환 이펙트)가 터진 지점. 착탄 이펙트는 이 이벤트를 쓰지 않는다 (몸 한가운데에 착탄 이펙트가 겹쳐 터지지 않게)
    public event Action<Vector3> AreaBursted;

    // 투사체가 무언가에 맞아 터진 지점. 착탄 이펙트가 구독한다
    public event Action<Vector3> ProjectileImpacted;

    // 지금 쏘는 총알의 피해에 곱하는 배율. 1이 평소. 강화 공격 같은 모션 동안만 바깥(PlayerAEmpower)이 올려 둔다
    public float DamageMultiplier { get; set; } = 1f;

    private static readonly string[] s_groundEffectNames = { "GroundGlow", "GroundFlash" };

    private Action<Vector3> _onProjectileImpact;
    private Vector3 _lastImpact;
    private float _lastImpactTime = -100f;
    private bool _warnedNoPrefab;
    private PlayerAMotor _motor;
    private PlayerASkill _skill;   // 스킬이 단계마다 정한 탄 프리팹을 물어보기 위해 (없으면 기본 총알만 쓴다)

    private void Awake()
    {
        Transform root = transform.root;

        if (_aim == null) _aim = root.GetComponentInChildren<PlayerAAim>(true);
        if (_animController == null) _animController = root.GetComponentInChildren<PlayerAAnimController>(true);
        if (_playerState == null) _playerState = root.GetComponentInChildren<PlayerAState>(true);

        _skill = root.GetComponentInChildren<PlayerASkill>(true);
        _motor = root.GetComponentInChildren<PlayerAMotor>(true);

        // 투사체마다 델리게이트를 새로 만들지 않도록 한 번만 만든다
        _onProjectileImpact = OnProjectileImpact;

        if (_aim == null || _animController == null)
        {
            Debug.LogError("PlayerAFire에 PlayerAAim, PlayerAAnimController를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_animController == null)
            return;

        _animController.FireRequested += Fire;
    }

    private void OnDisable()
    {
        if (_animController == null)
            return;

        _animController.FireRequested -= Fire;
    }

    // 0 = 왼쪽 총구, 1 = 오른쪽 총구
    public void Fire(int muzzleIndex)
    {
        Vector3 origin = GetMuzzlePosition(muzzleIndex);
        Vector3 aimPoint = GetAimPoint(out ITargetable homingTarget);

        Vector3 toAim = aimPoint - origin;
        float aimDistance = toAim.magnitude;

        if (aimDistance < 0.01f)
        {
            // 조준점이 총구와 겹치면 방향을 정할 수 없어 쏘지 못한다 (조용히 사라지지 않게 알려 준다)
            Debug.LogWarning($"PlayerAFire: 조준점이 총구 {muzzleIndex}번과 겹쳐 발사하지 못했습니다 (조준점 {aimPoint}, 총구 {origin}).", this);
            return;
        }

        Vector3 direction = ApplySpread(toAim / aimDistance);
        Vector3 aimEnd = origin + direction * Mathf.Min(aimDistance, PlayerAStat.Combat.FireRange);

        // 방사 피해 상태(TwoGun_attack05)에서는 총알을 쏘지 않고, 시전자 주변에 번개 탄환 이펙트를 내며 방사 피해만 준다
        if (!TryAreaBurst())
            SpawnProjectile(origin, direction, homingTarget);

        if (_drawDebug)
            Debug.DrawLine(origin, aimEnd, Color.yellow, 0.3f);

        GameFeel.Play(_playerState, _fireFeel);

        Fired?.Invoke(muzzleIndex, origin, aimEnd);
    }

    // 정해진 지점을 향해 한 발 쏜다 (패링 반격처럼 조준 규칙을 거치지 않는 발사). 총구에서 aimPoint로 곧장 날아가고, homingTarget이 있으면 약하게 꺾인다.
    // damageMultiplier는 이 한 발의 피해에 곱한다. 쏘지 못하면(조준점이 총구와 겹침) false
    public bool FireAt(int muzzleIndex, Vector3 aimPoint, ITargetable homingTarget, float damageMultiplier)
    {
        Vector3 origin = GetMuzzlePosition(muzzleIndex);
        Vector3 toAim = aimPoint - origin;
        float aimDistance = toAim.magnitude;

        if (aimDistance < 0.01f)
            return false;

        Vector3 direction = toAim / aimDistance;
        PlayerAProjectile projectile = SpawnProjectile(origin, direction, homingTarget);
        projectile.ScaleDamage(damageMultiplier);

        Fired?.Invoke(muzzleIndex, origin, origin + direction * Mathf.Min(aimDistance, PlayerAStat.Combat.FireRange));
        return true;
    }

    // 방사 피해 상태이면 이펙트를 내고 피해를 준 뒤 true (총알을 대신한다). 이펙트가 없으면 피해만 주고 false (총알도 쏜다)
    private bool TryAreaBurst()
    {
        if (!IsAreaPulseState())
            return false;

        Transform caster = _motor != null ? _motor.transform : transform.root;

        TryAreaPulse();

        if (_burstEffect == null)
            return false;

        Quaternion yaw = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        GameObject burst = PlayerACombatPool.Instance.SpawnEffect(
            _burstEffect, caster.position + Vector3.up * _burstHeight, yaw, null, _burstLifetime);

        // 바닥 이펙트(GroundGlow, GroundFlash)는 발 아래 바닥에 붙인다 (공중에서 쏴도 바닥에 생긴다)
        if (Physics.Raycast(caster.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, 40f, ~0, QueryTriggerInteraction.Ignore))
        {
            foreach (string childName in s_groundEffectNames)
            {
                Transform child = burst.transform.Find(childName);

                if (child != null)
                    child.position = new Vector3(child.position.x, ground.point.y + 0.04f, child.position.z);
            }
        }

        // 총알이 없으니 착탄 이펙트는 내지 않고, 방사 피해가 터졌다는 것만 알린다 (강화 공격 슬로우가 횟수로 풀린다)
        AreaBursted?.Invoke(caster.position + Vector3.up * _burstHeight);
        return true;
    }

    private bool IsAreaPulseState()
    {
        if (_areaPulse == null || _areaPulseStates == null)
            return false;

        for (int i = 0; i < _areaPulseStates.Length; i++)
        {
            if (_animController.IsPlayingState(_areaPulseStates[i]))
                return true;
        }

        return false;
    }

    private void TryAreaPulse()
    {
        if (_areaPulse == null || _areaPulseStates == null)
            return;

        for (int i = 0; i < _areaPulseStates.Length; i++)
        {
            if (_animController.IsPlayingState(_areaPulseStates[i]))
            {
                Transform caster = _motor != null ? _motor.transform : transform.root;

                _areaPulse.Pulse(caster, gameObject, _playerState, _skill != null ? _skill.CurrentFeelScale : 1f, DamageMultiplier);
                return;
            }
        }
    }

    // 조준 방향을 중심으로 한 원뿔 안에서 무작위로 살짝 비튼다 (FireSpreadAngle)
    private static Vector3 ApplySpread(Vector3 direction)
    {
        float angle = PlayerAStat.Combat.FireSpreadAngle;

        if (angle <= 0f)
            return direction;

        Vector2 offset = UnityEngine.Random.insideUnitCircle * angle;
        return Quaternion.LookRotation(direction) * Quaternion.Euler(-offset.y, offset.x, 0f) * Vector3.forward;
    }

    private PlayerAProjectile SpawnProjectile(Vector3 origin, Vector3 direction, ITargetable homingTarget)
    {
        Quaternion rotation = Quaternion.LookRotation(direction);
        PlayerAProjectile projectile;

        // 스킬이 이 단계의 탄 프리팹을 정해 뒀으면 그것을, 아니면 기본 총알을 쓴다
        PlayerAProjectile prefab = _skill != null ? _skill.CurrentBulletPrefab : null;

        if (prefab == null)
            prefab = _projectilePrefab;

        if (prefab != null)
        {
            projectile = PlayerACombatPool.Instance.SpawnProjectile(prefab, origin, rotation);
        }
        else
        {
            // 프리팹이 없어도 쏠 수 있게 보이지 않는 임시 총알을 만든다 (한 번만 알려 준다)
            if (!_warnedNoPrefab)
            {
                Debug.LogWarning("PlayerAFire: 총알 프리팹(_projectilePrefab)이 비어 있어 모양 없는 임시 총알을 씁니다.", this);
                _warnedNoPrefab = true;
            }

            var go = new GameObject("PlayerAProjectile (Temp)");
            go.transform.SetPositionAndRotation(origin, rotation);
            projectile = go.AddComponent<PlayerAProjectile>();
        }

        // 스킬 단계에 "탄이 맞을 때 발동" 큐가 있으면, 이 탄이 실제로 맞아 터지는 순간 그 지점에서 낸다 (쏜 순간의 세기로)
        FeelCue[] cues = _skill != null ? _skill.CurrentCues : null;
        Action<Vector3> onImpact = _onProjectileImpact;

        if (FeelCue.HasImpact(cues))
        {
            IFeelSource feelSource = _playerState;
            float feelScale = _skill.CurrentFeelScale;

            onImpact = point =>
            {
                OnProjectileImpact(point);
                FeelCue.PlayImpact(cues, feelSource, point, direction, feelScale);
            };
        }

        projectile.Launch(direction, gameObject, homingTarget, onImpact, _skill != null && _skill.IsCasting);

        if (!Mathf.Approximately(DamageMultiplier, 1f))
            projectile.ScaleDamage(DamageMultiplier);

        return projectile;
    }

    private void OnProjectileImpact(Vector3 point)
    {
        _lastImpact = point;
        _lastImpactTime = Time.time;

        ProjectileImpacted?.Invoke(point);
    }

    // 타겟을 쓸지는 PlayerAAim이 정한다. 쓰지 않으면 카메라가 바라보는 지점.
    // 타겟을 썼으면 homingTarget에 그 타겟을 돌려준다 (투사체 유도용)
    private Vector3 GetAimPoint(out ITargetable homingTarget)
    {
        // 스킬 중이면 시전 때 정한 타겟을 쓴다 (스킬 효과, 카메라와 같은 기준)
        if (_skill != null && _skill.TryGetSkillAim(out Vector3 skillPoint, out homingTarget))
            return skillPoint;

        return _aim.TryGetFireAimPoint(out Vector3 targetPoint, out homingTarget)
            ? targetPoint
            : GetCameraAimPoint();
    }

    // 카메라 중앙이 가리키는 지점. 카메라와 계산은 PlayerAAim이 한다 (스킬의 연출 기준도 같은 규칙).
    // 카메라가 연결되지 않았으면 몸 정면으로 쏜다 (PlayerATarget의 카메라 연결 경고가 먼저 뜬다)
    private Vector3 GetCameraAimPoint()
    {
        return _aim.TryGetCameraAimPoint(out Vector3 point)
            ? point
            : transform.position + transform.forward * PlayerAStat.Combat.FireRange;
    }

    // 총구 번호(0 = 왼쪽, 1 = 오른쪽)의 Transform. 연결되지 않았거나 잘못된 번호면 null.
    // 총구 이펙트를 총에 붙여 따라다니게 할 때 쓴다 (총구를 이펙트 쪽에 또 연결하지 않아도 된다)
    public Transform GetFirePoint(int index)
    {
        return index == 0 ? _leftFirePoint : index == 1 ? _rightFirePoint : null;
    }

    private Vector3 GetMuzzlePosition(int index)
    {
        Transform point = GetFirePoint(index);

        if (point != null)
            return point.position;

        // 총구가 연결되지 않았거나 잘못된 번호면 가슴 높이에서 쏘고 한 번 알려 준다
        Debug.LogWarning($"PlayerAFire: 총구 {index}번이 연결되지 않았거나 잘못된 번호입니다 (0 = 왼쪽, 1 = 오른쪽). 가슴 높이에서 쏩니다.", this);
        return transform.position + Vector3.up * 1.3f;
    }

    // 마지막 착탄 지점과 피해 범위를 잠깐 보여 준다 (조정할 때 확인용)
    private void OnDrawGizmos()
    {
        if (!_drawDebug || Time.time - _lastImpactTime > 0.5f)
            return;

        Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(_lastImpact, PlayerAStat.Combat.DamageRadius);
    }
}
