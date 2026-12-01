using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    public enum EliteAttackPattern
    {
        Melee,
        Ranged,
        Combo,
        // 충전 구체 여러 개를 하나씩 띄운 뒤 베지어 곡선으로 쏜다 (발사 간격이 0이면 한 번에, 아니면 하나씩)
        Volley
    }

    // 콤보 한 타가 피해를 주는 방식
    public enum EliteComboHitDelivery
    {
        // 전방 판정 박스
        Melee,
        // 원거리 패턴의 총구와 투사체로 직선 발사
        Projectile,
        // 던지기 지점에서 콤보 투사체를 포물선으로 던짐
        ArcProjectile,
        // 루트 기준 바닥 지점을 중심으로 한 원형(구) 판정. 내리치기처럼 정한 자리에 충격을 주는 타가 쓴다
        GroundCircle
    }

    /// <summary>
    /// 엘리트 공격. 공격을 시작할 때 대상이 근거리 사거리 밖이면 원거리, 안이면 일정 확률로 콤보, 아니면 근거리 패턴을 쓴다.
    /// 근거리와 원거리는 예고(Windup) → 타격(Strike) → 빈틈(Recovery) 한 번이고, 콤보는 이 흐름이 여러 타 이어진다. 쿨다운 하나를 같이 쓴다.
    /// 근거리 타 목록(_meleeHits)을 채우면 근거리도 콤보처럼 여러 타로 진행한다(다타 근거리).
    /// 각 타는 타마다 정한 방식(근접 판정, 직선 투사체, 포물선 투사체, 바닥 원형)으로 피해를 준다.
    /// 패링 신호는 콤보의 마지막 타와, 설정을 켠 다타 근거리의 마지막 타에서만 보내고, 패링 구간은 그 타격 순간에 닫힌다. 패링은 입력 순간에 판정하므로, 성공하면 경직으로 타격 전에 공격이 끊긴다.
    /// 단발 근거리·원거리 패턴과 투사체는 패링 신호를 보내지 않는다.
    /// 구체 일제 발사(Volley)는 거리와 관계없이 일정 확률로 먼저 고른다. 예고 동안 구체를 하나씩 띄우고, 타격 순간부터 발사 간격마다 하나씩(간격 0이면 모두 한 번에) 대상을 향해 베지어 곡선으로 쏜다. 패링 신호는 보내지 않는다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector))]
    public class EliteAttack : MonoBehaviour, IEnemyAttack, IEnemyAttackMotion
    {
        // 콤보·다타 근거리 한 타의 공격 방식, 시간과 피해, 판정 크기. 예고 → 타격 → 빈틈 순서다.
        // 판정 박스 값은 근접 판정 방식에서만, 원 중심·반경은 바닥 원형 방식에서만 쓴다
        [Serializable]
        private class ComboHit
        {
            public EliteComboHitDelivery Delivery = EliteComboHitDelivery.Melee;
            [Min(0f)] public float Windup = 0.375f;
            [Min(0f)] public float Strike = 0.1f;
            [Min(0f)] public float Recovery = 0.4f;
            [Min(0f)] public float Damage = 15f;
            [Min(0.1f)] public float Reach = 7.5f;
            [Min(0.1f)] public float Width = 4.5f;
            [Min(0.1f)] public float Height = 6f;
            // 바닥 원형 판정의 중심(루트 기준, 회전만 적용, 미터)과 반경
            public Vector3 CircleOffset = new Vector3(0f, 0f, 4.5f);
            [Min(0.1f)] public float Radius = 2.5f;
        }

        [Header("Common")]
        [SerializeField, Min(0f)] private float _startDelay = 0.3f;
        [SerializeField, Min(0f)] private float _cooldown = 1f;
        // 대상이 이 거리 안이면 근거리 패턴을 쓴다. EnemyChase의 정지 거리(허용 오차 포함) 이상, 공격 시작 거리 이하로 둔다
        [SerializeField, Min(0f), ValidateInput(nameof(IsMeleeRangeValid), "근거리 사거리는 EnemyChase의 정지 거리(허용 오차 포함) 이상, 공격 시작 거리 이하여야 한다")]
        private float _meleeRange = 6.5f;

        [Header("Melee")]
        [SerializeField, Min(0f)] private float _meleeWindupDuration = 0.7f;
        [SerializeField, Min(0f)] private float _meleeStrikeDuration = 0.15f;
        [SerializeField, Min(0f)] private float _meleeRecoveryDuration = 0.6f;
        [SerializeField, Min(0f)] private float _meleeDamage = 20f;
        [SerializeField, Min(0.1f)] private float _hitReach = 7.5f;
        [SerializeField, Min(0.1f)] private float _hitWidth = 4.5f;
        [SerializeField, Min(0.1f)] private float _hitHeight = 6f;
        [SerializeField] private LayerMask _targetLayers = ~0;
        // 비어 있지 않으면 근거리 패턴을 위 단발 대신 이 타들로 진행한다. 모션은 공격 시작 순간에 한 번 요청한다(클립에 모든 타가 들어 있다)
        [SerializeField] private ComboHit[] _meleeHits = Array.Empty<ComboHit>();
        // 다타 근거리의 마지막 타에서 패링 신호를 보낼지. 구간 길이는 콤보와 같은 _parryWindowDuration을 쓴다
        [SerializeField] private bool _meleeParryOnLastHit;
        [Tooltip("다타 근거리 마지막 타의 패링 지점. 비워 두면 콤보와 같은 패링 지점을 쓴다")]
        [SerializeField] private Transform _meleeParryPoint;

        [Header("Combo")]
        // 근거리 사거리 안에서 공격을 시작할 때 콤보를 고를 확률. 나머지는 기존 근거리 공격이다
        [SerializeField, Range(0f, 1f)] private float _comboChance = 0.25f;
        // 타 순서대로. 마지막 타(3타)에서만 패링 신호를 보낸다. 시간은 모션 클립 길이(1타 0.875초, 2타 0.875초, 3타 1.54초)에 맞춘다
        [SerializeField]
        private ComboHit[] _comboHits =
        {
            new ComboHit { Windup = 0.375f, Strike = 0.1f, Recovery = 0.4f, Damage = 15f },
            new ComboHit { Windup = 0.375f, Strike = 0.1f, Recovery = 0.4f, Damage = 15f },
            new ComboHit { Delivery = EliteComboHitDelivery.ArcProjectile, Windup = 0.75f, Strike = 0.1f, Recovery = 0.692f, Damage = 25f }
        };
        // 패링 입력을 받아 주는 시간(초). 마지막 타의 타격까지 이만큼 남았을 때 신호를 보낸다. 다타 근거리의 마지막 타도 같은 값을 쓴다
        [SerializeField, Min(0f), ValidateInput(nameof(IsParryWindowValid), "패링 구간은 패링 신호를 보내는 마지막 타의 예고 시간보다 길 수 없다")]
        private float _parryWindowDuration = 0.4f;
        [Tooltip("공격이 부딪칠 지점. 패링 예고 이펙트를 여기에 두면 패링 성공 이펙트도 같은 곳에 생긴다. 비워 두면 플레이어 쪽이 정한다")]
        [SerializeField] private Transform _parryPoint;
        // 포물선 투사체 타에서 던지는 지점(손 쪽)과 투사체. 원거리 패턴의 총구와 따로 둔다. 포물선 타가 없으면 비워 둔다
        [SerializeField, ValidateInput(nameof(IsArcSetupValid), "포물선 투사체 타가 있으면 던지기 지점이 필요하다")]
        private Transform _comboThrowPoint;
        [SerializeField, AssetsOnly, ValidateInput(nameof(IsArcSetupValid), "포물선 투사체 타가 있으면 콤보 투사체가 필요하다")]
        private EnemyProjectile _comboProjectilePrefab;

        [Header("Ranged")]
        [SerializeField, Min(0f)] private float _rangedWindupDuration = 0.7f;
        [SerializeField, Min(0f)] private float _rangedStrikeDuration = 0.15f;
        [SerializeField, Min(0f)] private float _rangedRecoveryDuration = 0.6f;
        [SerializeField, Min(0f)] private float _rangedDamage = 20f;
        [SerializeField, Required] private Transform _muzzle;
        [SerializeField, Required, AssetsOnly] private EnemyProjectile _projectilePrefab;

        [Header("Volley")]
        // 공격을 시작할 때 거리와 관계없이 이 확률로 구체 일제 발사를 고른다. 0이면 쓰지 않는다
        [SerializeField, Range(0f, 1f)] private float _volleyChance;
        // 예고 전체 길이. 구체를 모두 띄우고 충전한 뒤 이 시간에 쏘기 시작한다. 모션(VolleyAim → Volley)의 발사 순간과 맞춘다
        [SerializeField, Min(0f)] private float _volleyWindupDuration = 1.6f;
        [SerializeField, Min(0f)] private float _volleyStrikeDuration = 0.1f;
        [SerializeField, Min(0f)] private float _volleyRecoveryDuration = 0.7f;
        // 첫 구체가 뜨는 시각(예고 시작 기준)과 다음 구체까지의 간격
        [SerializeField, Min(0f)] private float _volleySpawnStart = 0.2f;
        [SerializeField, Min(0f)] private float _volleySpawnInterval = 0.15f;
        [SerializeField, Min(0f)] private float _volleyDamage = 12f;
        // 발사 순간부터 구체를 띄운 순서대로 이 간격(초)마다 하나씩 쏜다. 0이면 모두 한 번에 쏜다.
        // 플레이어 피격 무적(0.6초)보다 길게 둬야 구체마다 따로 맞는다
        [SerializeField, Min(0f)] private float _volleyFireInterval;
        // 구체 자리. 루트 기준(회전만 적용, 미터)이며 순서대로 뜬다. 개수가 곧 구체 수다
        [SerializeField]
        private Vector3[] _volleyOrbOffsets =
        {
            new Vector3(-2.2f, 3.2f, -0.4f),
            new Vector3(-1.1f, 4.2f, -0.6f),
            new Vector3(1.1f, 4.2f, -0.6f),
            new Vector3(2.2f, 3.2f, -0.4f)
        };
        // 구체가 곡선을 그리는 기준점(루트 기준). 구체는 이 점에서 바깥쪽으로 부풀었다가 대상에게 휘어 들어간다
        [SerializeField] private Vector3 _volleyCurveCenter = new Vector3(0f, 3.2f, 0f);
        // 바깥쪽으로 부푸는 정도(미터)와, 조절점을 대상 쪽으로 당기는 비율(0~1)
        [SerializeField, Min(0f)] private float _volleyCurveOut = 4f;
        [SerializeField, Range(0f, 1f)] private float _volleyCurveToward = 0.35f;
        [SerializeField, AssetsOnly, ValidateInput(nameof(IsVolleySetupValid), "구체 일제 발사 확률이 0보다 크면 구체 투사체가 필요하다")]
        private EnemyProjectile _volleyOrbPrefab;

        private static readonly int s_attackTrigger = Animator.StringToHash("Attack");
        private static readonly int s_attackRangedTrigger = Animator.StringToHash("AttackRanged");
        private static readonly int s_attackComboTrigger = Animator.StringToHash("AttackCombo");
        private static readonly int s_attackVolleyTrigger = Animator.StringToHash("AttackVolley");
        private static readonly int[] s_motionTriggers = { s_attackTrigger, s_attackRangedTrigger, s_attackComboTrigger, s_attackVolleyTrigger };

        // 띄워 두고 아직 쏘지 않은 구체. 공격이 끊기면 지운다
        private readonly List<EnemyProjectile> _heldOrbs = new List<EnemyProjectile>();

        private EnemyPlayerDetector _detector;
        // 없으면 회피 예고를 띄우지 않는다
        private EnemyDodgeCue _dodgeCue;
        private Coroutine _attackRoutine;
        private Vector3 _attackDirection;
        // 예고 시작 순간에 고정한 대상의 몸 중심. 원거리 패턴은 총구에서 이 지점을 향해 쏜다 (총구가 높아도 대상에 닿게)
        private Vector3 _aimPoint;
        private float _nextAttackTime;

        public bool CanAttack => Time.time >= _nextAttackTime;

        // 콤보·다타 근거리·구체 일제 발사는 클립에 예고가 들어 있어 공격이 시작될 때 바로 재생한다. 단발 근거리·원거리는 애니메이션 쪽 단계·지연 설정을 따른다
        public int CurrentMotionTrigger => CurrentPattern switch
        {
            EliteAttackPattern.Combo => s_attackComboTrigger,
            EliteAttackPattern.Ranged => s_attackRangedTrigger,
            EliteAttackPattern.Volley => s_attackVolleyTrigger,
            _ => s_attackTrigger
        };
        public EnemyAttackMotionTiming CurrentMotionTiming => IsMultiHit || CurrentPattern == EliteAttackPattern.Volley
            ? EnemyAttackMotionTiming.AtStart
            : EnemyAttackMotionTiming.ControllerPhase;
        public IReadOnlyList<int> MotionTriggers => s_motionTriggers;

        [ShowInInspector, ReadOnly] public EliteAttackPattern CurrentPattern { get; private set; }
        // 콤보·다타 근거리 중 진행 중인 타(0부터). 아니면 -1
        [ShowInInspector, ReadOnly] public int CurrentComboHit { get; private set; } = -1;

        // 진행 중인 패턴이 타별 단계 알림(OnComboPhaseChanged)으로 진행하는지. 콤보와 다타 근거리가 그렇다
        public bool IsMultiHit => CurrentPattern == EliteAttackPattern.Combo || (CurrentPattern == EliteAttackPattern.Melee && HasMeleeHits);

        private bool HasMeleeHits => _meleeHits != null && _meleeHits.Length > 0;

        // 단계 알림. 콤보·다타 근거리는 공격 전체에서 시작할 때 Windup을 한 번만 낸다 (타마다 내면 애니메이션 트리거가 반복돼 모션이 다시 시작된다)
        public event Action<EnemyAttackPhase> OnPhaseChanged;
        // 콤보·다타 근거리의 타별 단계 알림(타 번호와 단계). 타별 이펙트를 붙일 때 쓴다. 어느 패턴인지는 CurrentPattern으로 구분한다
        public event Action<int, EnemyAttackPhase> OnComboPhaseChanged;
        public event Action OnFinished;
        // 패링 신호를 실제로 보낸 순간 구간 길이(초)와 함께 알린다. 받는 쪽이 없어 구간이 열리지 않았으면 알리지 않는다
        public event Action<float> OnParrySignalSent;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            TryGetComponent(out _dodgeCue);
            enabled = false;
        }

        private void OnEnable()
        {
            _attackRoutine = StartCoroutine(AttackRoutine());
        }

        private void OnDisable()
        {
            if (_dodgeCue != null)
                _dodgeCue.Cancel();

            // 이미 발사된 투사체는 날아가게 둔다. 띄워 두고 쏘지 않은 구체는 지운다
            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
            }

            ClearHeldOrbs();
        }

        // 꺼지면 OnDisable이 진행 중인 공격 루틴(예약된 타격·패링 신호 포함)을 멈춘다. 날아간 투사체는 건드리지 않는다
        public void ResetAttack()
        {
            enabled = false;
            _nextAttackTime = 0f;
            CurrentPattern = default;
            CurrentComboHit = -1;
        }

        private IEnumerator AttackRoutine()
        {
            if (_startDelay > 0f)
                yield return new WaitForSeconds(_startDelay);

            Transform target = _detector.CurrentTarget;

            if (target == null)
            {
                Finish();
                yield break;
            }

            CurrentPattern = ChoosePattern(target);
            CurrentComboHit = -1;
            LockDirection(target);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Windup);
            ScheduleDodgeCue();

            if (IsMultiHit)
            {
                // 콤보와 다타 근거리. 타마다 예고 → 타격 → 빈틈을 이어 간다. 2타부터는 예고를 시작할 때 대상 방향을 다시 잡는다.
                // 패링으로 경직이 걸리면 공격이 꺼져 이 코루틴이 멈추므로, 타격(피해) 뒤에는 다음 대기까지 다른 일을 하지 않는다.
                // 하위 코루틴(yield return IEnumerator)으로 나누지 않는다. 바깥 코루틴만 멈추면 하위 코루틴이 계속 진행되기 때문이다
                // 대기는 패턴 시작부터 쌓은 예정 시각(clock)까지 기다린다. 단계마다 따로 기다리면 프레임 단위 초과분이 쌓여
                // 뒤쪽 타일수록 모션 클립의 타격 순간보다 늦어지기 때문이다
                bool isCombo = CurrentPattern == EliteAttackPattern.Combo;
                ComboHit[] hits = isCombo ? _comboHits : _meleeHits;
                bool parryOnLastHit = isCombo || _meleeParryOnLastHit;
                Transform parryPoint = !isCombo && _meleeParryPoint != null ? _meleeParryPoint : _parryPoint;
                float clock = Time.time;

                for (int i = 0; i < hits.Length; i++)
                {
                    ComboHit hit = hits[i];

                    if (i > 0)
                    {
                        target = _detector.CurrentTarget;

                        if (target == null)
                        {
                            Finish();
                            yield break;
                        }

                        LockDirection(target);
                    }

                    CurrentComboHit = i;
                    OnComboPhaseChanged?.Invoke(i, EnemyAttackPhase.Windup);

                    if (parryOnLastHit && i == hits.Length - 1)
                    {
                        // 마지막 타: 예고 끝 구간에 패링 신호를 보내 구간이 타격 순간에 닫히게 한다
                        float parryWindow = Mathf.Min(_parryWindowDuration, hit.Windup);
                        float beforeSignal = hit.Windup - parryWindow;

                        clock += beforeSignal;

                        if (TryWaitUntil(clock, out WaitForSeconds wait))
                            yield return wait;

                        if (parryWindow > 0f)
                        {
                            // 대기는 프레임 단위로 끝나 예정보다 늦게 깨므로, 부딪치는 순간까지 실제로 남은 시간을 보내야 플레이어의 구간과 판정 시각이 맞는다
                            float impact = clock + parryWindow;
                            SendParrySignal(Mathf.Max(0.01f, impact - Time.time), parryPoint);
                            // 부딪치는 순간 뒤 허용 시간까지 패링을 받은 뒤 공격을 판정한다
                            clock = impact + ParrySignal.DefaultAcceptTime;

                            if (TryWaitUntil(clock, out wait))
                                yield return wait;
                        }
                    }
                    else
                    {
                        clock += hit.Windup;

                        if (TryWaitUntil(clock, out WaitForSeconds wait))
                            yield return wait;
                    }

                    OnComboPhaseChanged?.Invoke(i, EnemyAttackPhase.Strike);

                    // 마지막 타의 피해는 콤보 마지막 타로 표시한다 (투사체는 날아가 맞을 때 표시가 켜진다)
                    bool isFinisher = i == hits.Length - 1;

                    switch (hit.Delivery)
                    {
                        case EliteComboHitDelivery.Projectile:
                            Fire(hit.Damage, isFinisher);
                            break;
                        case EliteComboHitDelivery.ArcProjectile:
                            ThrowComboProjectile(hit.Damage, isFinisher);
                            break;
                        case EliteComboHitDelivery.GroundCircle:
                            using (EnemyComboFinisher.Begin(isFinisher))
                                EnemyMeleeHitBox.ApplySphere(transform, RootPoint(hit.CircleOffset), hit.Radius, _targetLayers, hit.Damage, _attackDirection);
                            break;
                        default:
                            using (EnemyComboFinisher.Begin(isFinisher))
                                EnemyMeleeHitBox.Apply(transform, _attackDirection, hit.Reach, hit.Width, hit.Height, _targetLayers, hit.Damage);
                            break;
                    }

                    clock += hit.Strike;

                    if (TryWaitUntil(clock, out WaitForSeconds strikeWait))
                        yield return strikeWait;

                    OnComboPhaseChanged?.Invoke(i, EnemyAttackPhase.Recovery);
                    clock += hit.Recovery;

                    if (TryWaitUntil(clock, out WaitForSeconds recoveryWait))
                        yield return recoveryWait;
                }
            }
            else if (CurrentPattern == EliteAttackPattern.Volley)
            {
                // 구체를 정한 시각마다 하나씩 띄우고, 예고가 끝나면 발사 간격마다 하나씩(간격 0이면 한 번에) 쏜다.
                // 하위 코루틴으로 나누지 않는다 (공격이 꺼지면 바깥 코루틴만 멈추기 때문이다)
                float start = Time.time;

                for (int i = 0; i < _volleyOrbOffsets.Length; i++)
                {
                    float wait = start + _volleySpawnStart + _volleySpawnInterval * i - Time.time;

                    if (wait > 0f)
                        yield return new WaitForSeconds(wait);

                    _heldOrbs.Add(SpawnVolleyOrb(i));
                }

                float untilFire = start + _volleyWindupDuration - Time.time;

                if (untilFire > 0f)
                    yield return new WaitForSeconds(untilFire);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);

                // 쏜 구체는 목록에서 빼서, 중간에 끊겨도 아직 쏘지 않은 구체만 지운다
                while (_heldOrbs.Count > 0)
                {
                    FireVolleyOrb(_heldOrbs[0]);
                    _heldOrbs.RemoveAt(0);

                    if (_heldOrbs.Count > 0 && _volleyFireInterval > 0f)
                        yield return new WaitForSeconds(_volleyFireInterval);
                }

                yield return new WaitForSeconds(_volleyStrikeDuration);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                yield return new WaitForSeconds(_volleyRecoveryDuration);
            }
            else if (CurrentPattern == EliteAttackPattern.Melee)
            {
                yield return new WaitForSeconds(_meleeWindupDuration);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                EnemyMeleeHitBox.Apply(transform, _attackDirection, _hitReach, _hitWidth, _hitHeight, _targetLayers, _meleeDamage);
                yield return new WaitForSeconds(_meleeStrikeDuration);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                yield return new WaitForSeconds(_meleeRecoveryDuration);
            }
            else
            {
                yield return new WaitForSeconds(_rangedWindupDuration);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                Fire(_rangedDamage);
                yield return new WaitForSeconds(_rangedStrikeDuration);

                OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                yield return new WaitForSeconds(_rangedRecoveryDuration);
            }

            Finish();
        }

        // 회피 예고에 패턴의 첫 타격(원거리·구체는 발사)까지 남은 시간을 넘긴다. 콤보·다타 근거리는 1타 기준이며,
        // 1타가 곧 패링 신호를 보내는 마지막 타(한 타짜리)면 패링 예고 원과 겹치지 않게 띄우지 않는다
        private void ScheduleDodgeCue()
        {
            if (_dodgeCue == null)
                return;

            float firstHit;

            if (IsMultiHit)
            {
                bool isCombo = CurrentPattern == EliteAttackPattern.Combo;
                ComboHit[] hits = isCombo ? _comboHits : _meleeHits;
                bool firstHitIsParry = (isCombo || _meleeParryOnLastHit) && hits.Length == 1;

                if (firstHitIsParry)
                    return;

                firstHit = hits[0].Windup;
            }
            else
            {
                firstHit = CurrentPattern switch
                {
                    EliteAttackPattern.Volley => _volleyWindupDuration,
                    EliteAttackPattern.Melee => _meleeWindupDuration,
                    _ => _rangedWindupDuration
                };
            }

            _dodgeCue.Schedule(firstHit);
        }

        // 거리와 관계없이 일정 확률로 구체 일제 발사. 아니면 근거리 사거리 밖이면 원거리, 안이면 일정 확률로 콤보, 아니면 근거리다
        private EliteAttackPattern ChoosePattern(Transform target)
        {
#if UNITY_EDITOR
            if (_forcedPattern.HasValue)
            {
                EliteAttackPattern forced = _forcedPattern.Value;
                _forcedPattern = null;
                return forced;
            }
#endif

            if (CanVolley && UnityEngine.Random.value < _volleyChance)
                return EliteAttackPattern.Volley;

            if (GetFlatDistance(target) > _meleeRange)
                return EliteAttackPattern.Ranged;

            bool canCombo = _comboHits != null && _comboHits.Length > 0;
            return canCombo && UnityEngine.Random.value < _comboChance ? EliteAttackPattern.Combo : EliteAttackPattern.Melee;
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 보낸다 (예고 중에 교체했다면 새 캐릭터가 받는다).
        // 입력 순간 판정 신호다: 패링에 성공하면 그 순간 경직이 걸려 던지기 전에 공격이 끊긴다
        private void SendParrySignal(float duration, Transform parryPoint)
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
                return;

            IParryReceiver receiver = target.GetComponentInChildren<IParryReceiver>();

            if (receiver == null)
                return;

            Vector3? point = parryPoint != null ? parryPoint.position : (Vector3?)null;
            receiver.ReceiveParrySignal(new ParrySignal(duration, gameObject, point, resolveOnInput: true));
            OnParrySignalSent?.Invoke(duration);
        }

        // 예고를 시작하는 순간 한 번만 읽는다. 이후 대상이 움직이거나 교체돼도 다시 읽지 않는다
        private void LockDirection(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
            _aimPoint = EnemyPlayerDetector.GetAimPoint(target);
        }

        // 예고를 시작할 때 고정한 조준 지점을 향해 총구에서 쏜다. 원거리 패턴과 콤보의 직선 투사체 타가 같이 쓴다
        // comboFinisher는 콤보 마지막 타로 쏘는지다
        private void Fire(float damage, bool comboFinisher = false)
        {
            Vector3 toAim = _aimPoint - _muzzle.position;
            Vector3 direction = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : _attackDirection;

            EnemyProjectile projectile = Instantiate(
                _projectilePrefab,
                _muzzle.position,
                Quaternion.LookRotation(direction, Vector3.up));

            projectile.Launch(direction, gameObject, damage);

            if (comboFinisher)
                projectile.MarkComboFinisher();
        }

        // 그 타의 예고를 시작할 때 고정한 조준 지점으로 포물선을 그리며 던진다
        private void ThrowComboProjectile(float damage, bool comboFinisher)
        {
            EnemyProjectile projectile = Instantiate(_comboProjectilePrefab, _comboThrowPoint.position, transform.rotation);
            projectile.LaunchArc(_aimPoint, gameObject, damage);

            if (comboFinisher)
                projectile.MarkComboFinisher();
        }

        // 예정 시각까지 남은 시간이 있으면 그만큼 기다리는 명령을 준다. 이미 지났으면 기다리지 않는다
        private static bool TryWaitUntil(float time, out WaitForSeconds wait)
        {
            float remaining = time - Time.time;
            wait = remaining > 0f ? new WaitForSeconds(remaining) : null;
            return wait != null;
        }

        private bool CanVolley => _volleyOrbPrefab != null && _volleyOrbOffsets != null && _volleyOrbOffsets.Length > 0;

        // 루트 기준 자리를 월드로 옮긴다. 루트 크기 배율은 쓰지 않는다. 구체 자리와 바닥 원형 판정 중심이 같이 쓴다
        private Vector3 RootPoint(Vector3 offset) => transform.position + transform.rotation * offset;

        // index번째 자리에 구체를 띄운다. 쏘기 전까지는 날지 않는다
        private EnemyProjectile SpawnVolleyOrb(int index)
        {
            return Instantiate(_volleyOrbPrefab, RootPoint(_volleyOrbOffsets[index]), transform.rotation);
        }

        // 띄운 구체 하나를 쏜다. 목표는 쏘는 순간 대상의 몸 중심이고, 곡선 기준점에서 바깥쪽으로 부풀었다가 휘어 들어간다
        private void FireVolleyOrb(EnemyProjectile orb)
        {
            if (orb == null)
                return;

            Transform target = _detector.CurrentTarget;
            Vector3 end = target != null ? EnemyPlayerDetector.GetAimPoint(target) : _aimPoint;
            Vector3 start = orb.transform.position;
            Vector3 outward = start - RootPoint(_volleyCurveCenter);
            outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.up;
            Vector3 control = start + outward * _volleyCurveOut + (end - start) * _volleyCurveToward;

            orb.LaunchBezier(control, end, gameObject, _volleyDamage);
        }

        private void ClearHeldOrbs()
        {
            foreach (EnemyProjectile orb in _heldOrbs)
            {
                if (orb != null)
                    Destroy(orb.gameObject);
            }

            _heldOrbs.Clear();
        }

        private void Finish()
        {
            _attackRoutine = null;
            _nextAttackTime = Time.time + _cooldown;
            OnFinished?.Invoke();
        }

        private float GetFlatDistance(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            return toTarget.magnitude;
        }

#if UNITY_EDITOR
        // 테스트 버튼으로 예약한 패턴. 다음 공격 한 번만 거리·확률과 관계없이 이 패턴을 쓴다
        private EliteAttackPattern? _forcedPattern;

        // 다음 공격을 콤보로 예약하고 쿨다운을 끝낸다. 엘리트가 플레이어를 쫓는 중이고 공격 시작 거리 안이면 바로 시작한다
        [Button("콤보 공격 실행", ButtonSizes.Large), HideInEditorMode]
        private void TestCombo()
        {
            if (_comboHits == null || _comboHits.Length == 0)
                return;

            _forcedPattern = EliteAttackPattern.Combo;
            _nextAttackTime = 0f;
        }

        // 다음 공격을 구체 일제 발사로 예약하고 쿨다운을 끝낸다
        [Button("구체 일제 발사 실행", ButtonSizes.Large), HideInEditorMode]
        private void TestVolley()
        {
            if (!CanVolley)
                return;

            _forcedPattern = EliteAttackPattern.Volley;
            _nextAttackTime = 0f;
        }

        // 다음 공격을 근거리로 예약하고 쿨다운을 끝낸다
        [Button("근거리 공격 실행", ButtonSizes.Large), HideInEditorMode]
        private void TestMelee()
        {
            _forcedPattern = EliteAttackPattern.Melee;
            _nextAttackTime = 0f;
        }
#endif

        private bool IsVolleySetupValid(EnemyProjectile value)
        {
            return value != null || _volleyChance <= 0f;
        }

        // 패링 신호를 보내는 마지막 타(콤보, 설정을 켠 다타 근거리)의 예고보다 길면 안 된다
        private bool IsParryWindowValid(float value)
        {
            bool comboOk = _comboHits == null || _comboHits.Length == 0 || value <= _comboHits[_comboHits.Length - 1].Windup;
            bool meleeOk = !_meleeParryOnLastHit || !HasMeleeHits || value <= _meleeHits[_meleeHits.Length - 1].Windup;
            return comboOk && meleeOk;
        }

        private bool IsArcSetupValid(UnityEngine.Object value)
        {
            return value != null || (!HasArcHit(_comboHits) && !HasArcHit(_meleeHits));
        }

        private static bool HasArcHit(ComboHit[] hits)
        {
            if (hits == null)
                return false;

            foreach (ComboHit hit in hits)
            {
                if (hit.Delivery == EliteComboHitDelivery.ArcProjectile)
                    return true;
            }

            return false;
        }

        private bool IsMeleeRangeValid(float value)
        {
            var chase = GetComponent<EnemyChase>();
            return chase == null || (value >= chase.ArrivalRange && value <= chase.AttackStartRange);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 direction = Application.isPlaying && _attackDirection != Vector3.zero
                ? _attackDirection
                : transform.forward;

            if (HasMeleeHits)
            {
                // 다타 근거리의 바닥 원형 판정. 1타부터 빨강 → 노랑으로 색을 바꿔 순서를 보인다
                Gizmos.matrix = Matrix4x4.identity;

                for (int i = 0; i < _meleeHits.Length; i++)
                {
                    if (_meleeHits[i].Delivery != EliteComboHitDelivery.GroundCircle)
                        continue;

                    Gizmos.color = Color.Lerp(Color.red, Color.yellow, _meleeHits.Length > 1 ? i / (_meleeHits.Length - 1f) : 0f);
                    Gizmos.DrawWireSphere(RootPoint(_meleeHits[i].CircleOffset), _meleeHits[i].Radius);
                }
            }
            else
            {
                EnemyMeleeHitBox.DrawGizmo(transform.position, direction, _hitReach, _hitWidth, _hitHeight);
                Gizmos.matrix = Matrix4x4.identity;
            }

            if (_volleyOrbOffsets == null)
                return;

            Gizmos.color = new Color(0.7f, 0.4f, 1f);

            foreach (Vector3 offset in _volleyOrbOffsets)
                Gizmos.DrawWireSphere(RootPoint(offset), 0.3f);
        }
    }
}
