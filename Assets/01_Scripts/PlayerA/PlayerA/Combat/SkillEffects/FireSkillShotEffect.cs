using UnityEngine;

// 스킬 전용 탄을 한 발 쏜다 (저격탄 등). 총구에서 타겟을 향해 나간다.
// 타겟이 없으면 평소 총알과 같이 쏘는 순간 카메라 중앙(십자선)이 가리키는 지점을 향한다.
// 평소 총알(PlayerAFire)과 같은 PlayerAProjectile을 쓰되, 속도/피해/범위를 이 에셋의 값으로 덮어쓴다.
// 쏘는 프레임에 정확히 맞추려면 스킬 효과 큐에서 "애니메이션 이벤트로 발동"을 켜고 클립의 OnFeel 이벤트 이름을 적는다.
//
// 탄의 모양(메시, 트레일)은 탄 프리팹이 정한다. 비워 두면 눈에 보이지 않는 임시 탄이 나가서 피해와 착탄 연출만 나온다.
// 총구 위치는 플레이어의 PlayerAFire에 연결된 총구를 쓴다 (0 = 왼쪽, 1 = 오른쪽).
[CreateAssetMenu(fileName = "FireSkillShot", menuName = "PlayerA/Skill Effect/Fire Skill Shot")]
public class FireSkillShotEffect : SkillEffect
{
    [Header("탄")]
    [Label("탄 프리팹", "PlayerAProjectile이 붙은 프리팹 (저격탄, 레이저 모양 등). 비워 두면 모양 없는 임시 탄을 쓴다")]
    [SerializeField] private PlayerAProjectile _projectilePrefab;

    [Label("총구 번호", "0 = 왼쪽 총구, 1 = 오른쪽 총구 (PlayerAFire에 연결된 총구)")]
    [SerializeField] private int _muzzleIndex = 0;

    [Label("탄 속도(m/s)", "평소 총알보다 훨씬 빠르게 둔다. 0이면 평소 총알 속도")]
    [SerializeField] private float _speed = 150f;

    [Label("피해 배율", "평소 총알 한 발 피해량의 몇 배인지")]
    [SerializeField] private float _damageMultiplier = 3f;

    [Label("피해 범위(m)", "착탄 지점에서 이 반지름 안의 적이 모두 맞는다. 0이면 평소 총알 범위")]
    [SerializeField] private float _damageRadius = 1.5f;

    [Label("탄 굵기(m)", "충돌 판정의 반지름. 0이면 평소 총알 굵기")]
    [SerializeField] private float _radius = 0.15f;

    [Label("사거리(m)", "0이면 평소 총알 사거리")]
    [SerializeField] private float _range = 0f;

    [Label("타겟 유도", "켜면 타겟이 있을 때 타겟 쪽으로 약하게 꺾인다 (평소 총알과 같은 유도)")]
    [SerializeField] private bool _homing = true;

    [Label("유도 회전 속도(도/초)", "높을수록 타겟 방향으로 더 빠르게 꺾인다. 0이면 플레이어 기본 유도 속도를 쓴다")]
    [SerializeField, Min(0f)] private float _homingTurnRate;

    [Header("지속 피해 (착탄 지점에 머무는 범위 도트)")]
    [Label("지속 시간(초)", "탄이 터진 자리에 범위 지속 피해 구역을 이 시간만큼 남긴다. 0이면 없음 (착탄 연출 VFX의 지속 시간에 맞춘다)")]
    [SerializeField] private float _dotDuration = 0f;

    [Label("틱 간격(초)", "지속 피해가 들어가는 간격. 플로팅 데미지는 같은 대상의 틱을 한 숫자로 합쳐 보여 준다")]
    [SerializeField] private float _dotInterval = 0.25f;

    [Label("틱당 피해 배율", "평소 총알 한 발 피해량의 몇 배가 한 틱마다 들어가는지")]
    [SerializeField] private float _dotDamageMultiplier = 0.5f;

    [Label("지속 피해 범위(m)", "구역의 반지름. 0이면 위 피해 범위와 같다")]
    [SerializeField] private float _dotRadius = 0f;

    [Header("연출")]
    [Label("착탄 연출", "탄이 맞아 터지는 순간, 그 지점에서 낼 연출 (히트스톱, 흔들림, 착탄 VFX, 소리). 비워 두면 없음")]
    [SerializeField] private GameFeelProfile _impactFeel;

    private void OnValidate()
    {
        _muzzleIndex = Mathf.Clamp(_muzzleIndex, 0, 1);
        _speed = Mathf.Max(0f, _speed);
        _damageMultiplier = Mathf.Max(0f, _damageMultiplier);
        _damageRadius = Mathf.Max(0f, _damageRadius);
        _radius = Mathf.Max(0f, _radius);
        _range = Mathf.Max(0f, _range);
        _homingTurnRate = Mathf.Max(0f, _homingTurnRate);
        _dotDuration = Mathf.Max(0f, _dotDuration);
        _dotInterval = Mathf.Max(0.05f, _dotInterval);
        _dotDamageMultiplier = Mathf.Max(0f, _dotDamageMultiplier);
        _dotRadius = Mathf.Max(0f, _dotRadius);
    }

    public override void Execute(SkillContext context)
    {
        PlayerAFire fire = context.Fire;
        Transform muzzle = fire != null ? fire.GetFirePoint(_muzzleIndex) : null;

        // 총구를 찾지 못하면 가슴 높이에서 쏜다
        Vector3 origin = muzzle != null ? muzzle.position : context.Caster.position + Vector3.up * 1.3f;
        Vector3 aimPoint = context.AnchorPosition;

        // 타겟이 없으면 평소 총알처럼 지금 카메라 중앙이 가리키는 지점으로 쏜다 (카메라를 못 찾으면 스킬의 가상 지점)
        if (!context.HasTarget)
        {
            PlayerAAim aim = context.Aim;

            if (aim != null && aim.TryGetCameraAimPoint(out Vector3 cameraPoint))
                aimPoint = cameraPoint;
        }

        Vector3 toAim = aimPoint - origin;

        if (toAim.sqrMagnitude < 0.0001f)
            return;

        Vector3 direction = toAim.normalized;
        Quaternion rotation = Quaternion.LookRotation(direction);
        PlayerAProjectile projectile;

        if (_projectilePrefab != null)
        {
            projectile = PlayerACombatPool.Instance.SpawnProjectile(_projectilePrefab, origin, rotation);
        }
        else
        {
            var go = new GameObject("SkillShot (Temp)");
            go.transform.SetPositionAndRotation(origin, rotation);
            projectile = go.AddComponent<PlayerAProjectile>();
        }

        // 피해를 준 오브젝트: 자기 자신 판정은 그 루트 아래 콜라이더를 모두 제외한다
        GameObject source = fire != null ? fire.gameObject : context.Caster.gameObject;
        float damage = CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.SkillPower, PlayerAStat.Combat.AttackDamage * _damageMultiplier));

        // 착탄 연출은 쏜 순간의 세기(반복 구간에서 뒤로 갈수록 커진다)로, 탄이 날아온 방향으로 흔든다
        System.Action<Vector3> onImpact = null;

        if (_impactFeel != null)
        {
            IFeelSource feelSource = context.FeelSource;
            GameFeelProfile impactFeel = _impactFeel;
            float scale = context.FeelScale;

            onImpact = point => GameFeel.Play(feelSource, impactFeel, direction, scale, point);
        }

        // 지속 피해: 탄이 터진 자리에 구역을 남긴다 (첫 일격은 탄이 이미 줬다). 틱은 IsDot이라 플로팅 데미지가 한 숫자로 합쳐 보여 준다
        if (_dotDuration > 0f && _dotDamageMultiplier > 0f)
        {
            float tickDamage = CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.SkillPower, PlayerAStat.Combat.AttackDamage * _dotDamageMultiplier));
            float zoneRadius = _dotRadius > 0f ? _dotRadius : _damageRadius;
            float duration = _dotDuration;
            float interval = _dotInterval;
            Transform owner = source.transform.root;
            LayerMask damageMask = PlayerAStat.Combat.DamageMask;
            System.Action<Vector3> feelImpact = onImpact;

            onImpact = point =>
            {
                feelImpact?.Invoke(point);
                SkillDotZone.Spawn(point, zoneRadius, duration, interval, tickDamage, DamageElement.Lightning, source, owner, damageMask);
            };
        }

        projectile.Launch(direction, source, _homing ? context.Target : null, onImpact,
            _speed, damage, _damageRadius, _radius, _range, _homingTurnRate);
    }
}
