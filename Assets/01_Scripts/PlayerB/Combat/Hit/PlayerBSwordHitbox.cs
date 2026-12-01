using System;
using System.Collections.Generic;
using UnityEngine;

// 칼 판정: 칼날을 따라 보이지 않는 캡슐을 두고, 켜져 있는 동안 닿은 적(IDamageable)에게 피해를 준다
// 켜고 끄는 시점은 PlayerBPiecePlayer가 조각의 판정 구간(HitWindows)으로 정한다
//
// 같은 적: 한 번 휘두르기(BeginSwing부터 다음 BeginSwing까지) 동안 한 번만 맞는다 (기획서: 중복 피해 금지)
// 여러 적: 범위 안이면 모두 맞는다
// 빠른 칼: 한 프레임에 크게 움직여도 놓치지 않게, 지난 위치→지금 위치를 몸 중심 기준 호로 나눠 여러 번 검사한다
// 검사 시점: LateUpdate (Animator가 이번 프레임 칼 위치를 정한 뒤)
// 모양(SetShape)은 판정 구간에 들어설 때 조각이 정한다
//   Sword  = 칼날 캡슐 (칼이 닿아야 맞는다)
//   Path   = 칼날 대신 B가 지난 프레임 → 이번 프레임에 지나간 길을 굵은 캡슐로 검사한다 (돌진 베기)
//   Sector = B 앞 부채꼴 안의 적 (판정 구간의 반경·각도·높이, 계산은 PlayerBSector). 매 프레임 검사하고 같은 적은 한 번만
//
// 피해 정보: 피해량, 위치, 방향, 공격자 + 불 속성
//   불 양 = 지금 판정 구간의 ElementAmount, 폭발 가능 = 지금 B를 조작 중일 때만 (PlayerBElement)
//   축적·폭발 처리는 피해를 받는 쪽(적)이 한다
public class PlayerBSwordHitbox : MonoBehaviour
{
    private const int OverlapBufferSize = 32;
    private const int MaxSubSteps = 16;

    [Header("Blade")]
    [Tooltip("칼날이 붙어 있는 뼈 (Sword 아래 Bone_Sword)")]
    [SerializeField] private Transform _blade;
    [Tooltip("칼날 시작점 (손잡이 쪽). _blade 기준 로컬 좌표")]
    [SerializeField] private Vector3 _bladeStart = new Vector3(-0.15f, 0f, 0f);
    [Tooltip("칼날 끝점 (칼끝). _blade 기준 로컬 좌표")]
    [SerializeField] private Vector3 _bladeEnd = new Vector3(-1.42f, 0f, 0f);
    [Tooltip("판정 굵기 (월드 반지름, m). 크게 하면 잘 맞고, 작게 하면 정확해진다")]
    [SerializeField, Min(0.01f)] private float _radius = 0.15f;
    [Tooltip("칼이 몸 주위를 도는 중심 높이 (이 오브젝트 위치 기준, m. 지금 PlayerB 위치는 몸 가운데). 프레임 사이의 칼 위치를 이 점을 중심으로 한 호로 메운다")]
    [SerializeField] private float _arcPivotHeight = 0.2f;

    [Header("Target")]
    [Tooltip("맞힐 수 있는 레이어")]
    [SerializeField] private LayerMask _hitMask = ~0;

    [Header("Wall")]
    [Tooltip("이 레이어의 콜라이더가 B와 적 사이를 막으면 피해가 없게 한다")]
    [SerializeField] private LayerMask _wallMask = ~0;
    [Tooltip("벽 검사를 시작하는 높이 (이 오브젝트 위치 기준, m). 가슴 높이. 칼끝에서 검사하면 벽을 뚫은 칼이 벽을 못 잡는다")]
    [SerializeField] private float _wallCheckHeight = 0.5f;

    [Header("Debug")]
    [Tooltip("켜면 판정이 켜진 동안 Scene 뷰에 캡슐을 그린다")]
    [SerializeField] private bool _drawGizmos = true;

    // 적을 맞힌 순간 (게임필·속성 처리 등이 구독한다)
    public event Action<DamageInfo> Hit;

    private readonly Collider[] _overlapBuffer = new Collider[OverlapBufferSize];
    private readonly HashSet<IDamageable> _hitThisSwing = new HashSet<IDamageable>();

    private bool _active;           // 판정이 켜져 있나
    private bool _hasPrevious;      // 지난 프레임 칼 위치가 있나 (켜진 첫 프레임에는 없다)
    private Vector3 _previousStart; // 지난 프레임 칼날 시작점 (호 중심 기준)
    private Vector3 _previousEnd;   // 지난 프레임 칼끝 (호 중심 기준)
    private float _damage;          // 이번 휘두르기의 피해량
    private float _elementAmount;   // 이번 휘두르기에 맞은 적마다 쌓을 불
    private PlayerBInputHandler _input; // 조작 중인지 읽는다 (퇴장 중 공격은 폭발 불가)
    private PlayerBPieceHitShape _shape; // 지금 판정 모양
    private float _pathRadius;      // 길 판정 굵기(반지름, m)
    private PlayerBHitWindow _sector; // 부채꼴 크기 (Sector일 때 판정 구간)
    private Vector3 _previousBody;  // 지난 프레임 B 위치 (길 모드)

    public bool IsActive => _active;

    // 칼날이 붙은 뼈와, 그 뼈 기준 칼날 가운데 (칼에 빛을 붙일 때)
    public Transform Blade => _blade;
    public Vector3 BladeCenter => (_bladeStart + _bladeEnd) * 0.5f;

    // 지금 칼끝의 월드 위치 (칼끝에서 이펙트를 낼 때)
    public Vector3 BladeTip => _blade.TransformPoint(_bladeEnd);

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_blade == null)
        {
            Debug.LogError("PlayerBSwordHitbox에 칼날 뼈(_blade)를 연결해주세요.", this);
            enabled = false;
        }

        _input = PlayerBElement.FindInput(transform);
    }

    private void OnDisable()
    {
        SetActive(false);
    }

    // 새 휘두르기를 시작한다: 이번에 맞은 적 목록을 비운다 (새 판정 구간에 들어설 때 부른다)
    // elementAmount = 맞은 적마다 쌓을 불
    public void BeginSwing(float damage, float elementAmount)
    {
        _hitThisSwing.Clear();
        _damage = CommonStatManager.Apply(CommonStat.AttackPower, damage);
        _elementAmount = elementAmount;
    }

    // 무엇으로 맞힐지 정한다 (판정 구간에 들어설 때 부른다)
    // pathRadius = Path 굵기, window = Sector 크기를 읽을 판정 구간
    public void SetShape(PlayerBPieceHitShape shape, float pathRadius, PlayerBHitWindow window)
    {
        _shape = shape;
        _pathRadius = pathRadius;
        _sector = window;
    }

    // 판정을 켜고 끈다 (판정 구간 안이면 true)
    public void SetActive(bool active)
    {
        if (_active == active)
            return;

        _active = active;
        _hasPrevious = false;
    }

    private void LateUpdate()
    {
        if (!_active) return;

        if (_shape == PlayerBPieceHitShape.Path)
        {
            CheckPath();
            return;
        }

        if (_shape == PlayerBPieceHitShape.Sector && _sector != null)
        {
            CheckSector();
            return;
        }

        // 칼 위치를 "몸 중심에서 본 방향과 거리"로 기억한다
        // 칼은 몸 주위를 돌며 베므로, 프레임 사이를 직선으로 메우면 호의 안쪽을 지나가 적을 놓친다
        // 그래서 몸 중심을 기준으로 방향을 돌려 가며(Slerp) 호를 따라 메운다
        Vector3 pivot = transform.position + Vector3.up * _arcPivotHeight;
        Vector3 start = _blade.TransformPoint(_bladeStart) - pivot;
        Vector3 end = _blade.TransformPoint(_bladeEnd) - pivot;

        // 벽 검사 기준점
        // 이번 프레임 한 번만 계산해서 모든 검사에 사용
        Vector3 wallCheckOrigin = transform.position + Vector3.up * _wallCheckHeight;

        if (!_hasPrevious)
        {
            _previousStart = start;
            _previousEnd = end;
            _hasPrevious = true;
        }

        // 칼끝이 이번 프레임에 움직인 거리만큼 나눠서 검사한다 (반지름보다 띄엄띄엄 검사하지 않게)
        float angle = Vector3.Angle(_previousEnd, end) * Mathf.Deg2Rad;
        float moved = Mathf.Max(angle * end.magnitude, (end - _previousEnd).magnitude);
        int steps = Mathf.Clamp(Mathf.CeilToInt(moved / _radius), 1, MaxSubSteps);

        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            CheckCapsule(pivot + Vector3.Slerp(_previousStart, start, t), pivot + Vector3.Slerp(_previousEnd, end, t), _radius, wallCheckOrigin);
        }

        _previousStart = start;
        _previousEnd = end;
    }

    // 길 모드: 지난 프레임 B 위치 → 지금 B 위치를 가슴 높이의 굵은 캡슐 하나로 검사한다
    // 켜진 첫 프레임은 지금 위치만 (구 하나) 검사한다
    private void CheckPath()
    {
        Vector3 body = transform.position + Vector3.up * _wallCheckHeight;

        if (!_hasPrevious)
        {
            _previousBody = body;
            _hasPrevious = true;
        }

        CheckCapsule(_previousBody, body, _pathRadius, body);
        _previousBody = body;
    }

    // 부채꼴 모드: 몸 중심 둘레 반경 안의 콜라이더를 모으고, 부채꼴(각도·높이) 안에 걸친 적에게 피해를 준다
    private void CheckSector()
    {
        Vector3 center = transform.position;
        Vector3 direction = PlayerBSector.GetDirection(transform, _sector.SectorYawOffset);
        Vector3 wallCheckOrigin = transform.position + Vector3.up * _wallCheckHeight;

        // 부채꼴 높이까지 덮도록 반지름을 넉넉히 잡고, 정확한 거리·각도·높이는 PlayerBSector가 본다
        float searchRadius = Mathf.Max(_sector.SectorRange, _sector.SectorHeight);
        int count = Physics.OverlapSphereNonAlloc(center, searchRadius, _overlapBuffer, _hitMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider other = _overlapBuffer[i];

            if (!PlayerBSector.Contains(center, direction, other, _sector.SectorRange, _sector.SectorAngle, _sector.SectorHeight, out Vector3 point)) continue;

            TryDamage(other, point, wallCheckOrigin);
        }
    }

    // 캡슐 하나에 닿은 콜라이더 중 맞혀도 되는 적에게 피해를 준다
    private void CheckCapsule(Vector3 start, Vector3 end, float radius, Vector3 wallCheckOrigin)
    {
        int count = Physics.OverlapCapsuleNonAlloc(start, end, radius, _overlapBuffer, _hitMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider other = _overlapBuffer[i];
            TryDamage(other, PlayerBHitRule.ClosestPoint(other, (start + end) * 0.5f), wallCheckOrigin);
        }
    }

    // 맞혀도 되는 적(HitRule 통과)이면 피해를 주고 알린다. point = 맞은 자리
    private void TryDamage(Collider other, Vector3 point, Vector3 wallCheckOrigin)
    {
        // HitRule에 통과 못한 것들은 건너뛴다 (자기 몸, 적 아님, 이번 휘두르기에 이미 맞음, 벽 뒤)
        if (!PlayerBHitRule.TryHit(other, transform, wallCheckOrigin, _hitThisSwing, _wallMask,
                out IDamageable target)) return;

        Vector3 direction = other.transform.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;

        DamageInfo info = new DamageInfo
        {
            Amount = _damage,
            Element = DamageElement.Fire,
            Point = point,
            Direction = direction.normalized,
            Source = gameObject,
            ElementAmount = _elementAmount,
            CanTriggerBurst = PlayerBElement.IsControlled(_input)
        };

        target.TakeDamage(info);

        // 판정 구간이 정하면 맞은 적만 잠깐 굳힌다 (3타: 화면 전체 히트스톱 대신)
        if (_sector != null && _sector.TargetFreeze > 0f) PlayerBHitFreeze.Freeze(other, _sector.TargetFreeze);

        Hit?.Invoke(info);
    }

    private void OnDrawGizmos()
    {
        if (!_drawGizmos || _blade == null)
            return;

        // 부채꼴 판정이 켜져 있으면 노란 부채꼴
        if (_active && _shape == PlayerBPieceHitShape.Sector && _sector != null)
        {
            Gizmos.color = Color.yellow;
            PlayerBSector.DrawGizmo(transform.position, PlayerBSector.GetDirection(transform, _sector.SectorYawOffset), _sector.SectorRange, _sector.SectorAngle);
        }

        // 칼날: 꺼져 있으면 흐린 색, 칼 판정이 켜져 있으면 빨간색
        Gizmos.color = _active && _shape == PlayerBPieceHitShape.Sword ? Color.red : new Color(1f, 1f, 1f, 0.15f);

        Vector3 start = _blade.TransformPoint(_bladeStart);
        Vector3 end = _blade.TransformPoint(_bladeEnd);
        Gizmos.DrawWireSphere(start, _radius);
        Gizmos.DrawWireSphere(end, _radius);
        Gizmos.DrawLine(start, end);
    }
}
