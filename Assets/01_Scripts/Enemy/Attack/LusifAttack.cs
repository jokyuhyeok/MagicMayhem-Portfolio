using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifAttackPattern
    {
        Melee1,
        Melee2,
        Ranged,
        Approach,
        // 체력이 정한 비율 아래로 처음 떨어진 뒤 다음 공격으로 한 번 고르는 페이즈 전환 공격. 기믹 실행은 LusifPhaseTransition이 한다
        PhaseTransition,
        // 2페이즈(번개 속성) 패턴. 진행은 LusifPhase2Patterns가 맡는다
        Phase2Melee1,
        Phase2Melee2,
        Phase2Ranged1,
        Phase2Ranged2,
        // 2페이즈에서 체력이 정한 비율 아래로 처음 떨어진 뒤 다음 공격으로 한 번 고르는 마지막 전환. 진행은 LusifFinalTransition이 맡는다
        FinalTransition,
        // 3페이즈 강화 패턴. 진행은 LusifPhase3Patterns가 맡는다 (강화 근거리 1·2, 강화 원거리)
        Phase3Melee1,
        Phase3Melee2,
        Phase3Ranged
    }

    /// <summary>
    /// 보스 Lusif의 공격. 공격을 시작할 때 대상과의 수평 거리로 구간을 나누고 구간 안에서 확률로 패턴을 고른다.
    /// 근거리 사거리 안이면 근거리 1(두 번 타격)·근거리 2(내리치기), 근거리 밖이면 원거리(창 투사체)를 쓴다.
    /// 대상이 접근 거리 이상 멀어지면 페이즈와 관계없이 반드시 접근(돌진 후 내리치기)을 쓴다. 타격 시점은 각 모션 클립에 맞춘 시간으로 정한다.
    /// 패링 신호는 근거리 1의 두 번째(오른쪽) 타격 직전에만 보내고, 구간은 그 타격 순간에 닫힌다.
    /// 하위 코루틴으로 나누지 않는다. 경직 등으로 공격이 꺼지면 바깥 코루틴만 멈추므로 남은 동작이 이어지지 않게 하기 위해서다.
    /// 체력이 정한 비율 아래로 처음 떨어지면 페이즈 전환을 예약하고, 다음 공격에서 거리와 관계없이 전환 공격을 고른다.
    /// 전환의 시간 흐름은 여기서 이끌고, 양초·무적·판정은 LusifPhaseTransition에 단계별로 요청한다.
    /// 2페이즈에서 체력이 두 번째 비율 아래로 떨어지면 마지막 전환을 예약하고, 마치면 3페이즈가 된다.
    /// 3페이즈에서는 거리 구간마다 강화 패턴(LusifPhase3Patterns)과 강화 설정의 2페이즈 패턴 중에서 같은 확률로 고른다 (멀면 접근).
    /// 3페이즈의 모든 피해에는 피해 배율을 곱하고, 패턴 클래스에 배율을 넘겨 판정과 생성물에도 적용하게 한다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector), typeof(NavMeshAgent), typeof(EnemyHealth))]
    [RequireComponent(typeof(LusifPhaseTransition), typeof(LusifPhase2Patterns), typeof(LusifFinalTransition))]
    [RequireComponent(typeof(LusifPhase3Patterns))]
    public class LusifAttack : MonoBehaviour, IEnemyAttack, IEnemyAttackMotion
    {
        // 근접 타격 한 번의 피해와 판정 박스
        [Serializable]
        private class MeleeHit
        {
            [Min(0f)] public float Damage = 20f;
            [Min(0.1f)] public float Reach = 4f;
            [Min(0.1f)] public float Width = 4f;
            [Min(0.1f)] public float Height = 4f;
        }

        private static readonly int s_attackTrigger = Animator.StringToHash("Attack");
        private static readonly int s_attackBTrigger = Animator.StringToHash("AttackB");
        private static readonly int s_attackApproachTrigger = Animator.StringToHash("AttackApproach");
        private static readonly int s_phaseTransitionTrigger = Animator.StringToHash("PhaseTransition");
        private static readonly int s_p2Melee1Trigger = Animator.StringToHash("P2Melee1");
        private static readonly int s_p2Melee2Trigger = Animator.StringToHash("P2Melee2");
        private static readonly int s_p2Ranged1Trigger = Animator.StringToHash("P2Ranged1");
        private static readonly int s_p2Ranged2Trigger = Animator.StringToHash("P2Ranged2");
        private static readonly int s_finalTransitionTrigger = Animator.StringToHash("FinalTransition");
        private static readonly int s_p3Melee2Trigger = Animator.StringToHash("P3Melee2");
        private static readonly int s_p3RangedTrigger = Animator.StringToHash("P3Ranged");
        private static readonly int s_p3StabTrigger = Animator.StringToHash("P3Stab");
        private static readonly int s_p3Melee1Trigger = Animator.StringToHash("P3Melee1");
        private static readonly List<LusifAttackPattern> s_candidates = new List<LusifAttackPattern>();
        private static readonly int[] s_motionTriggers =
        {
            s_attackTrigger, s_attackBTrigger, s_attackApproachTrigger, s_phaseTransitionTrigger,
            s_p2Melee1Trigger, s_p2Melee2Trigger, s_p2Ranged1Trigger, s_p2Ranged2Trigger, s_finalTransitionTrigger,
            s_p3Melee2Trigger, s_p3RangedTrigger, s_p3StabTrigger, s_p3Melee1Trigger
        };

        [Header("Common")]
        // 공격이 끝난 뒤 다음 공격까지 쉬는 시간(초). 페이즈가 오를수록 짧게 해 템포를 올린다
        [SerializeField, Min(0f)] private float _cooldown = 1.2f;
        [SerializeField, Min(0f)] private float _phase2Cooldown = 0.9f;
        [SerializeField, Min(0f)] private float _phase3Cooldown = 0.6f;
        // 3페이즈에서 공격이 끝나면 이 확률로 쉬지 않고 바로 다음 패턴으로 잇는다. 연달아 두 번은 잇지 않는다 (전환 패턴 뒤에는 잇지 않는다)
        [SerializeField, Range(0f, 1f)] private float _phase3ChainChance = 0.4f;
        // 전환 패턴(페이즈 전환, 마지막 전환)을 마친 뒤 쉬는 시간. 전환을 예약한 채 끝난 공격 뒤에는 쉬지 않고 바로 전환에 들어간다
        [SerializeField, Min(0f)] private float _transitionCooldown = 1f;
        // 대상이 이 거리 안이면 근거리 패턴을 쓴다. EnemyChase의 공격 시작 거리 이하로 둔다
        [SerializeField, Min(0f), ValidateInput(nameof(IsMeleeRangeValid), "근거리 사거리는 EnemyChase의 공격 시작 거리 이하여야 한다")]
        private float _meleeRange = 4f;
        // 대상이 이 거리 이상 멀어지면 모든 페이즈에서 반드시 접근(돌진 후 내리치기)을 쓴다
        [SerializeField, Min(0f)] private float _approachMinDistance = 8f;
        // 근거리에서 근거리 1을 고를 확률. 나머지는 근거리 2다
        [SerializeField, Range(0f, 1f)] private float _melee1Chance = 0.5f;
        [SerializeField] private LayerMask _targetLayers = ~0;
        // 근거리 1에서 타격보다 이만큼 앞서 휘두르기 시작을 알린다. 모션에서 발톱을 휘두르기 시작하는 시점이며, 할퀴기 이펙트가 여기서 재생된다
        [SerializeField, Min(0f)] private float _swingLeadTime = 0.12f;

        [Header("Melee 1 (Lusif_Attack)")]
        // 시간은 공격 시작(모션 시작)부터 잰다. Lusif_Attack 클립: 왼쪽 0.583초, 오른쪽 1.15초에 내리치고 1.825초에 끝난다
        [SerializeField, Min(0f)] private float _melee1LeftHitTime = 0.583f;
        [SerializeField, Min(0f)] private float _melee1RightHitTime = 1.15f;
        [SerializeField, Min(0f)] private float _melee1Duration = 1.825f;
        [SerializeField] private MeleeHit _melee1LeftHit = new MeleeHit { Damage = 18f };
        [SerializeField] private MeleeHit _melee1RightHit = new MeleeHit { Damage = 24f };
        // 패링 입력을 받아 주는 시간(초). 오른쪽 타격까지 이만큼 남았을 때 신호를 보낸다
        [SerializeField, Min(0f), ValidateInput(nameof(IsParryWindowValid), "패링 구간은 왼쪽 타격 뒤에 열려야 한다 (오른쪽 타격 시각 - 구간 > 왼쪽 타격 시각)")]
        private float _parryWindowDuration = 0.4f;
        // 공격이 부딪칠 지점. 비워 두면 플레이어 쪽이 정한다
        [SerializeField] private Transform _parryPoint;

        [Header("Melee 2 (Lusif_AttackB)")]
        [SerializeField, Min(0f)] private float _melee2HitTime = 0.48f;
        // 근거리 2의 휘두르기 알림 선행 시간. Lusif_AttackB는 타격 0.08초 전에 양 발톱을 내리치기 시작한다
        [SerializeField, Min(0f)] private float _melee2SwingLeadTime = 0.08f;
        [SerializeField, Min(0f)] private float _melee2Duration = 1.275f;
        [SerializeField] private MeleeHit _melee2Hit = new MeleeHit { Damage = 26f, Reach = 4.5f, Width = 5f };

        [Header("Ranged (Lusif_AttackB)")]
        [SerializeField, Min(0f)] private float _rangedFireTime = 0.48f;
        [SerializeField, Min(0f)] private float _rangedDuration = 1.275f;
        [SerializeField, Min(0f)] private float _rangedDamage = 22f;
        [SerializeField, Required] private Transform _muzzle;
        [SerializeField, Required, AssetsOnly] private EnemyProjectile _spearPrefab;

        [Header("Approach (Lusif_AttackApproach)")]
        // 젖히기가 끝나 돌진을 시작하는 시각. 클립의 젖히기 길이와 같다
        [SerializeField, Min(0f)] private float _approachDashStartTime = 0.4f;
        // 돌진 시간. 접근 전용 클립은 이 시간 동안 휘두르기를 재생하고 돌진이 끝나는 순간 내리친다
        [SerializeField, Min(0f)] private float _approachDashDuration = 0.35f;
        // 한 번 돌진으로 이동하는 최대 거리
        [SerializeField, Min(0f)] private float _approachMaxDashDistance = 11f;
        // 돌진을 시작할 때 대상과의 거리에서 이만큼 남기고 멈추도록 이동 거리를 정한다. 내리치기는 클립 시점을 따른다
        [SerializeField, Min(0f)] private float _approachStopDistance = 3f;
        // 돌진이 끝나는 순간(돌진 시작 + 돌진 시간)과 같게 둔다
        [SerializeField, Min(0f)] private float _approachHitTime = 0.75f;
        [SerializeField, Min(0f)] private float _approachDuration = 1.545f;
        [SerializeField] private MeleeHit _approachHit = new MeleeHit { Damage = 28f, Reach = 4.5f, Width = 5f };

        [Header("Phase Transition (Lusif_PhaseTransition)")]
        // 체력 비율이 이 값 이하로 처음 떨어지면 전환을 예약한다
        [SerializeField, Range(0f, 1f)] private float _phaseTransitionHealthRatio = 0.7f;
        // 시간은 전환 공격 시작부터 잰다. 포효가 끝나고 충전이 시작되는 시각
        [SerializeField, Min(0f)] private float _transitionChargeTime = 2f;
        // 전환을 시작하면 포효하는 동안 이만큼 뒤로 물러난다(easeOutCubic). 양초 링 중앙에 떨어지는 구체가 보스 몸을 지나지 않게 한다
        [SerializeField, Min(0f)] private float _transitionRetreatDistance = 3f;
        [SerializeField, Min(0f), ValidateInput(nameof(IsRetreatTimeValid), "물러나기는 충전 시작 전에 끝나야 한다")]
        private float _transitionRetreatDuration = 0.5f;
        // 충전 도중 이 시각에 클립을 건너뛴 길이만큼 앞으로 넘긴다. 충전 자세가 거의 멈춰 있는 구간이라 넘겨도 자세가 튀지 않는다.
        // 이 뒤의 시각(낙하·폭발·정리·전체 길이)은 클립 시각에서 건너뛴 길이를 뺀 값으로 둔다 (예: 클립 11.4초 낙하 → 8초)
        [SerializeField, Min(0f)] private float _transitionClipSkipTime = 3f;
        [SerializeField, Min(0f)] private float _transitionClipSkipLength = 3.4f;
        // 충전을 마친 구체가 떨어지기 시작하는 시각. 구체는 폭발 시각에 맞춰 땅에 닿으며 그대로 터진다
        [SerializeField, Min(0f)] private float _transitionDropTime = 11.4f;
        // 필드 전체 공격이 터지는 시각. 충전 시작부터 이 시각까지가 양초를 켤 시간이다
        [SerializeField, Min(0f), ValidateInput(nameof(IsTransitionTimingValid), "전환 시각은 충전 <= 클립 건너뛰기 < 구체 낙하 < 폭발 < 양초 정리 <= 전체 길이 순서여야 한다")]
        private float _transitionBlastTime = 12f;
        // 양초를 치우고 무적을 끄는 시각
        [SerializeField, Min(0f)] private float _transitionEndTime = 13f;
        // 전환 공격이 끝나는 시각. 클립 끝(폭발 뒤 멈춘 자세와 일어서기)을 기다리지 않고, 연출 쪽이 이때 Idle로 넘긴다
        [SerializeField, Min(0f)] private float _transitionDuration = 14.5f;
        // 폭발부터 2페이즈 첫 공격까지의 시간. 폭발 화면 효과(약 3초)가 완전히 끝나고 3초 뒤에 공격하도록 둔다.
        // 전환 공격이 끝난 뒤의 쉬는 시간(_transitionCooldown) 대신 쓴다
        [SerializeField, Min(0f)] private float _transitionRestAfterBlast = 6f;

        [Header("Final Transition (LusifFinalTransition)")]
        // 2페이즈에서 체력 비율이 이 값 이하로 처음 떨어지면 마지막 전환을 예약한다
        [SerializeField, Range(0f, 1f), ValidateInput(nameof(IsFinalRatioValid), "마지막 전환 비율은 첫 전환 비율보다 낮아야 한다")]
        private float _finalTransitionHealthRatio = 0.4f;

        [Header("Phase 2 (LusifPhase2Patterns)")]
        // 2페이즈 근거리 구간에서 근거리 1을, 원거리 구간에서 원거리 1을 고를 확률. 나머지는 각각 근거리 2, 원거리 2다
        [SerializeField, Range(0f, 1f)] private float _phase2Melee1Chance = 0.5f;
        [SerializeField, Range(0f, 1f)] private float _phase2Ranged1Chance = 0.5f;

        [Header("Phase 3")]
        // 3페이즈의 모든 공격 피해에 곱하는 배율
        [SerializeField, Min(0f)] private float _phase3DamageMultiplier = 1.2f;

        private EnemyPlayerDetector _detector;
        private NavMeshAgent _agent;
        private EnemyHealth _health;
        private LusifPhaseTransition _transition;
        private LusifPhase2Patterns _phase2;
        private LusifFinalTransition _final;
        private LusifPhase3Patterns _phase3;
        // 없으면 회피 예고를 띄우지 않는다. 2·3페이즈 패턴 클래스도 같은 컴포넌트를 쓴다
        private EnemyDodgeCue _dodgeCue;
        private Coroutine _attackRoutine;
        // 체력 조건을 넘어 전환을 기다리는 중인가 / 전환을 끝까지 마쳤는가
        private bool _isTransitionPending;
        private bool _isTransitionDone;
        // 마지막 전환을 기다리는 중인가 / 마쳤는가
        private bool _isFinalPending;
        private bool _isFinalDone;
        private Vector3 _attackDirection;
        // 공격을 시작할 때 고정한 대상의 몸 중심. 원거리 창은 총구에서 이 지점을 향해 쏜다
        private Vector3 _aimPoint;
        private float _nextAttackTime;
        // 페이즈 전환의 필드 전체 공격이 터진 시각. 2페이즈 첫 공격 시각을 이 시각부터 잰다
        private float _transitionBlastAt;
        private bool _chainedLast;      // 바로 앞 공격 뒤에 쉬지 않고 이었는가

        // 마지막으로 끝난 공격 뒤에 쉬지 않고 바로 이었는가 (확인·연출용)
        public bool LastFinishChained { get; private set; }

        public bool CanAttack => Time.time >= _nextAttackTime;

        [ShowInInspector, ReadOnly] public LusifAttackPattern CurrentPattern { get; private set; }

        // 보스 페이즈. 전환 공격을 마치면 2, 마지막 전환을 마치면 3이 된다
        [ShowInInspector, ReadOnly] public int BossPhase { get; private set; } = 1;

        // 지금 페이즈의 피해 배율. 3페이즈에서만 1보다 크다
        public float DamageMultiplier => BossPhase >= 3 ? _phase3DamageMultiplier : 1f;

        public int CurrentMotionTrigger => CurrentPattern switch
        {
            LusifAttackPattern.Melee1 => s_attackTrigger,
            LusifAttackPattern.Approach => s_attackApproachTrigger,
            LusifAttackPattern.PhaseTransition => s_phaseTransitionTrigger,
            LusifAttackPattern.Phase2Melee1 => s_p2Melee1Trigger,
            // 사라졌다 찌르기는 2페이즈 1회, 3페이즈 3회라 클립이 다르다
            LusifAttackPattern.Phase2Melee2 => BossPhase >= 3 ? s_p3StabTrigger : s_p2Melee2Trigger,
            LusifAttackPattern.Phase2Ranged1 => s_p2Ranged1Trigger,
            LusifAttackPattern.Phase2Ranged2 => s_p2Ranged2Trigger,
            LusifAttackPattern.FinalTransition => s_finalTransitionTrigger,
            // 강화 근거리 1은 1페이즈 근거리 1의 좌·우 휘두르기 뒤 양손 내려치기로 이어지는 전용 클립을 쓴다
            LusifAttackPattern.Phase3Melee1 => s_p3Melee1Trigger,
            LusifAttackPattern.Phase3Melee2 => s_p3Melee2Trigger,
            LusifAttackPattern.Phase3Ranged => s_p3RangedTrigger,
            _ => s_attackBTrigger
        };

        // 모든 클립에 준비 동작이 들어 있으므로 공격이 시작될 때 바로 재생한다
        public EnemyAttackMotionTiming CurrentMotionTiming => EnemyAttackMotionTiming.AtStart;
        public IReadOnlyList<int> MotionTriggers => s_motionTriggers;

        public event Action<EnemyAttackPhase> OnPhaseChanged;
        public event Action OnFinished;
        // 패링 신호를 실제로 보낸 순간 구간 길이(초)와 함께 알린다
        public event Action<float> OnParrySignalSent;
        // 타격(근접 판정, 창 발사) 순간 패턴과 그 패턴 안의 타격 순서(0부터)를 알린다. 근거리 1은 왼쪽 0, 오른쪽 1이다
        public event Action<LusifAttackPattern, int> OnStrike;
        // 휘두르기를 시작하는 순간 패턴과 타격 순서를 알린다. 근거리는 타격 시각 - 휘두르기 선행 시간, 접근은 돌진 시작이다
        public event Action<LusifAttackPattern, int> OnSwing;
        // 보스 페이즈가 바뀌었을 때 새 페이즈를 알린다
        public event Action<int> OnBossPhaseChanged;
        // 페이즈 전환 충전 도중 클립을 넘길 때 넘어갈 클립 시각(초)을 알린다
        public event Action<float> OnTransitionClipSkip;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<EnemyHealth>();
            _transition = GetComponent<LusifPhaseTransition>();
            _phase2 = GetComponent<LusifPhase2Patterns>();
            _final = GetComponent<LusifFinalTransition>();
            _phase3 = GetComponent<LusifPhase3Patterns>();
            TryGetComponent(out _dodgeCue);
            // 공격은 공격할 때만 켜지므로 체력 알림은 켜짐과 관계없이 받는다
            _health.OnHealthChanged += OnHealthChanged;
            _health.OnHealthRestored += OnHealthRestored;
            enabled = false;
        }

        private void OnDestroy()
        {
            _health.OnHealthChanged -= OnHealthChanged;
            _health.OnHealthRestored -= OnHealthRestored;
        }

        private void OnEnable()
        {
            _attackRoutine = StartCoroutine(AttackRoutine());
        }

        private void OnDisable()
        {
            if (_dodgeCue != null)
                _dodgeCue.Cancel();

            // 이미 발사된 창은 날아가게 둔다. 진행 중에 꺼졌으면(끝나기 전) 2페이즈 패턴의 숨김·무적·레이저를 되돌린다
            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
                _phase2.Cancel();
                _phase3.Cancel();
            }

            // 끊긴 전환은 양초를 치우고 무적을 끈다. 완료로 표시하지 않았으므로 예약은 남아 다음 공격에서 다시 시작한다
            _transition.Cancel();
            _final.Cancel();
        }

        private void OnHealthChanged(float ratio)
        {
            if (!_isTransitionDone && ratio > 0f && ratio <= _phaseTransitionHealthRatio)
                _isTransitionPending = true;

            if (!_isFinalDone && ratio > 0f && ratio <= _finalTransitionHealthRatio)
                _isFinalPending = true;
        }

        // 복구(재등장·체크포인트)는 공격 리셋 뒤에 온다. 복구된 체력이 기준보다 높으면 1페이즈로, 아니면 전환 진행 상태를 체력에 맞춘다
        private void OnHealthRestored(float ratio)
        {
            if (ratio > _phaseTransitionHealthRatio)
            {
                _isTransitionPending = false;
                _isTransitionDone = false;
                _isFinalPending = false;
                _isFinalDone = false;
                SetBossPhase(1);
                return;
            }

            _isTransitionPending = !_isTransitionDone && ratio > 0f;

            // 마지막 전환 기준보다 높으면 마지막 전환을 다시 발동할 수 있게 2페이즈로 되돌린다
            if (ratio > _finalTransitionHealthRatio)
            {
                _isFinalPending = false;
                _isFinalDone = false;

                if (BossPhase > 2)
                    SetBossPhase(2);

                return;
            }

            _isFinalPending = !_isFinalDone && ratio > 0f;
        }

        public void ResetAttack()
        {
            enabled = false;
            _nextAttackTime = 0f;
            CurrentPattern = default;
#if UNITY_EDITOR
            _forcedPattern = null;
#endif
        }

        private IEnumerator AttackRoutine()
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
            {
                Finish();
                yield break;
            }

            CurrentPattern = ChoosePattern(target);
            LockDirection(target);

            float start = Time.time;
            OnPhaseChanged?.Invoke(EnemyAttackPhase.Windup);
            ScheduleDodgeCue();

            switch (CurrentPattern)
            {
                case LusifAttackPattern.Melee1:
                    yield return WaitUntilTime(start, _melee1LeftHitTime - _swingLeadTime);
                    OnSwing?.Invoke(CurrentPattern, 0);
                    yield return WaitUntilTime(start, _melee1LeftHitTime);
                    Strike(_melee1LeftHit, 0);

                    float signalTime = _melee1RightHitTime - _parryWindowDuration;
                    yield return WaitUntilTime(start, signalTime);

                    // 대기는 프레임 단위로 끝나 예정보다 늦게 깨므로, 타격까지 실제로 남은 시간을 보내야 플레이어의 구간과 판정 시각이 맞는다
                    if (_parryWindowDuration > 0f)
                        SendParrySignal(Mathf.Max(0.01f, _melee1RightHitTime - (Time.time - start)));

                    yield return WaitUntilTime(start, _melee1RightHitTime - _swingLeadTime);
                    OnSwing?.Invoke(CurrentPattern, 1);
                    // 부딪치는 순간(예고 원이 겹치는 순간) 뒤 허용 시간까지 패링을 받은 뒤 피해를 판정한다
                    yield return WaitUntilTime(start, _melee1RightHitTime + (_parryWindowDuration > 0f ? ParrySignal.DefaultAcceptTime : 0f));
                    Strike(_melee1RightHit, 1, comboFinisher: true);

                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    yield return WaitUntilTime(start, _melee1Duration);
                    break;

                case LusifAttackPattern.Melee2:
                    yield return WaitUntilTime(start, _melee2HitTime - _melee2SwingLeadTime);
                    OnSwing?.Invoke(CurrentPattern, 0);
                    yield return WaitUntilTime(start, _melee2HitTime);
                    Strike(_melee2Hit, 0);

                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    yield return WaitUntilTime(start, _melee2Duration);
                    break;

                case LusifAttackPattern.Ranged:
                    yield return WaitUntilTime(start, _rangedFireTime);
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                    OnStrike?.Invoke(CurrentPattern, 0);
                    FireSpear();

                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    yield return WaitUntilTime(start, _rangedDuration);
                    break;

                case LusifAttackPattern.Approach:
                    yield return WaitUntilTime(start, _approachDashStartTime);

                    // 돌진을 시작하는 순간 대상 방향과 이동 거리(멈출 거리를 남긴 거리, 최대 거리 이하)를 고정하고,
                    // 돌진 시간 동안 easeOutCubic으로 그 거리를 이동한다. 막히면 그 자리에 머물고, 내리치기는 클립 시점을 따른다
                    target = _detector.CurrentTarget;
                    float dashDistance = 0f;
                    // 접근 전용 클립은 돌진하는 동안 휘두르므로 돌진 시작을 휘두르기 시작으로 알린다
                    OnSwing?.Invoke(CurrentPattern, 0);

                    if (target != null)
                    {
                        LockDirection(target);
                        dashDistance = Mathf.Clamp(GetFlatDistance(target) - _approachStopDistance, 0f, _approachMaxDashDistance);
                    }

                    float dashStart = Time.time;
                    float travelled = 0f;

                    while (travelled < dashDistance)
                    {
                        float progress = _approachDashDuration > 0f ? Mathf.Clamp01((Time.time - dashStart) / _approachDashDuration) : 1f;
                        float next = dashDistance * EaseOutCubic(progress);
                        _agent.Move(_attackDirection * (next - travelled));
                        travelled = next;

                        if (progress >= 1f)
                            break;

                        yield return null;
                    }

                    yield return WaitUntilTime(start, _approachHitTime);
                    Strike(_approachHit, 0);

                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    yield return WaitUntilTime(start, _approachDuration);
                    break;

                case LusifAttackPattern.Phase2Melee1:
                case LusifAttackPattern.Phase2Melee2:
                case LusifAttackPattern.Phase2Ranged1:
                case LusifAttackPattern.Phase2Ranged2:
                    // 같은 코루틴 안에서 이어 돌리므로 공격이 꺼지면 함께 멈춘다. 3페이즈에서는 강화 설정으로 진행한다
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                    yield return _phase2.Run(CurrentPattern, target, BossPhase >= 3, DamageMultiplier);
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    break;

                case LusifAttackPattern.Phase3Melee1:
                case LusifAttackPattern.Phase3Melee2:
                case LusifAttackPattern.Phase3Ranged:
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                    yield return _phase3.Run(CurrentPattern, target, DamageMultiplier);
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    break;

                case LusifAttackPattern.PhaseTransition:
                    // 포효와 함께 양초가 생기고 보스는 무적이 된다
                    _transition.Begin();

                    // 양초와 중앙 이펙트가 지금 자리에 놓인 뒤 바라보는 방향의 반대로 물러난다. 막히면 그 자리에 머문다
                    Vector3 retreatDirection = -transform.forward;
                    retreatDirection.y = 0f;
                    retreatDirection.Normalize();
                    float retreatStart = Time.time;
                    float retreated = 0f;

                    while (retreated < _transitionRetreatDistance)
                    {
                        float progress = _transitionRetreatDuration > 0f ? Mathf.Clamp01((Time.time - retreatStart) / _transitionRetreatDuration) : 1f;
                        float next = _transitionRetreatDistance * EaseOutCubic(progress);
                        _agent.Move(retreatDirection * (next - retreated));
                        retreated = next;

                        if (progress >= 1f)
                            break;

                        yield return null;
                    }

                    yield return WaitUntilTime(start, _transitionChargeTime);
                    _transition.Charge();

                    yield return WaitUntilTime(start, _transitionClipSkipTime);
                    OnTransitionClipSkip?.Invoke(_transitionClipSkipTime + _transitionClipSkipLength);

                    yield return WaitUntilTime(start, _transitionDropTime);
                    _transition.Drop(_transitionBlastTime - _transitionDropTime);

                    yield return WaitUntilTime(start, _transitionBlastTime);
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                    _transition.Blast(_detector.CurrentTarget);
                    _transitionBlastAt = Time.time;

                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    yield return WaitUntilTime(start, _transitionEndTime);
                    _transition.End();
                    _isTransitionPending = false;
                    _isTransitionDone = true;
                    SetBossPhase(2);

                    yield return WaitUntilTime(start, _transitionDuration);
                    break;

                case LusifAttackPattern.FinalTransition:
                    // 같은 코루틴 안에서 이어 돌리므로 공격이 꺼지면 함께 멈추고, 끝까지 가지 않으면 완료로 표시하지 않는다
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
                    yield return _final.Run(target);
                    OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
                    _isFinalPending = false;
                    _isFinalDone = true;
                    SetBossPhase(3);
                    break;
            }

            bool finishedFinal = CurrentPattern == LusifAttackPattern.FinalTransition;
            Finish();

            // 참격을 패링했으면 완료 처리와 공격 끝 알림 뒤에 보상 경직을 건다 (경직은 공격을 끄므로 그 전에 걸면 끊긴 것으로 처리된다)
            if (finishedFinal)
                _final.ApplyParryReward();
        }

        // 1페이즈 패턴의 회피 예고에 첫 타격(원거리는 발사)까지 남은 시간을 넘긴다. 근거리 1은 왼쪽 타격 기준이다(오른쪽은 패링 타).
        // 2·3페이즈 패턴은 각 패턴 클래스가 직접 넘긴다. 페이즈 전환(양초 보호막 기믹)과 마지막 전환(찌르기·참격 모두 패링)은 띄우지 않는다
        private void ScheduleDodgeCue()
        {
            if (_dodgeCue == null)
                return;

            switch (CurrentPattern)
            {
                case LusifAttackPattern.Melee1:
                    _dodgeCue.Schedule(_melee1LeftHitTime);
                    break;
                case LusifAttackPattern.Melee2:
                    _dodgeCue.Schedule(_melee2HitTime);
                    break;
                case LusifAttackPattern.Ranged:
                    _dodgeCue.Schedule(_rangedFireTime);
                    break;
                case LusifAttackPattern.Approach:
                    _dodgeCue.Schedule(_approachHitTime);
                    break;
            }
        }

        // 공격 시작부터 time초가 될 때까지 기다린다. 이미 지났으면 기다리지 않는다
        private static WaitForSeconds WaitUntilTime(float start, float time)
        {
            float remaining = time - (Time.time - start);
            return remaining > 0f ? new WaitForSeconds(remaining) : null;
        }

        private LusifAttackPattern ChoosePattern(Transform target)
        {
#if UNITY_EDITOR
            if (_forcedPattern.HasValue)
            {
                LusifAttackPattern forced = _forcedPattern.Value;
                _forcedPattern = null;
                return forced;
            }
#endif
            if (_isTransitionPending)
                return LusifAttackPattern.PhaseTransition;

            if (_isFinalPending && BossPhase == 2)
                return LusifAttackPattern.FinalTransition;

            float distance = GetFlatDistance(target);

            // 멀어지면 페이즈와 관계없이 반드시 돌진해 붙는다 (원거리로 버티는 플레이를 막는다)
            if (distance >= _approachMinDistance)
                return LusifAttackPattern.Approach;

            if (BossPhase >= 3)
                return ChoosePhase3Pattern(distance);

            if (BossPhase >= 2)
            {
                if (distance <= _meleeRange)
                    return UnityEngine.Random.value < _phase2Melee1Chance ? LusifAttackPattern.Phase2Melee1 : LusifAttackPattern.Phase2Melee2;

                return UnityEngine.Random.value < _phase2Ranged1Chance ? LusifAttackPattern.Phase2Ranged1 : LusifAttackPattern.Phase2Ranged2;
            }

            if (distance <= _meleeRange)
                return UnityEngine.Random.value < _melee1Chance ? LusifAttackPattern.Melee1 : LusifAttackPattern.Melee2;

            return LusifAttackPattern.Ranged;
        }

        // 강화 패턴과 강화 설정의 2페이즈 패턴 중에서 같은 확률로 고른다 (접근 거리 이상이면 그 전에 접근을 고른다)
        private LusifAttackPattern ChoosePhase3Pattern(float distance)
        {
            s_candidates.Clear();

            if (distance <= _meleeRange)
            {
                s_candidates.Add(LusifAttackPattern.Phase3Melee1);
                s_candidates.Add(LusifAttackPattern.Phase3Melee2);
                s_candidates.Add(LusifAttackPattern.Phase2Melee1);
                s_candidates.Add(LusifAttackPattern.Phase2Melee2);
            }
            else
            {
                s_candidates.Add(LusifAttackPattern.Phase3Ranged);
                s_candidates.Add(LusifAttackPattern.Phase2Ranged1);
                s_candidates.Add(LusifAttackPattern.Phase2Ranged2);
            }

            return s_candidates[UnityEngine.Random.Range(0, s_candidates.Count)];
        }

        // comboFinisher는 콤보 마지막 타인지다 (근거리 1의 두 번째 타격)
        private void Strike(MeleeHit hit, int hitIndex, bool comboFinisher = false)
        {
            OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
            OnStrike?.Invoke(CurrentPattern, hitIndex);

            using (EnemyComboFinisher.Begin(comboFinisher))
                EnemyMeleeHitBox.Apply(transform, _attackDirection, hit.Reach, hit.Width, hit.Height, _targetLayers, hit.Damage * DamageMultiplier);
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 보낸다. 실제 근접 판정이 들어오므로 막는 순간 알리는 기본 방식이다
        private void SendParrySignal(float duration)
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
                return;

            IParryReceiver receiver = target.GetComponentInChildren<IParryReceiver>();

            if (receiver == null)
                return;

            Vector3? point = _parryPoint != null ? _parryPoint.position : (Vector3?)null;
            receiver.ReceiveParrySignal(new ParrySignal(duration, gameObject, point));
            OnParrySignalSent?.Invoke(duration);
        }

        private void FireSpear()
        {
            Vector3 toAim = _aimPoint - _muzzle.position;
            Vector3 direction = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : _attackDirection;

            EnemyProjectile spear = Instantiate(_spearPrefab, _muzzle.position, Quaternion.LookRotation(direction, Vector3.up));
            spear.Launch(direction, gameObject, _rangedDamage * DamageMultiplier);
        }

        // 처음에 빠르고 끝으로 갈수록 느려진다. f(x) = 1 - (1 - x)^3
        private static float EaseOutCubic(float x)
        {
            float inverse = 1f - x;
            return 1f - inverse * inverse * inverse;
        }

        private void LockDirection(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
            _aimPoint = EnemyPlayerDetector.GetAimPoint(target);
        }

        private void Finish()
        {
            _attackRoutine = null;
            _nextAttackTime = Time.time + NextCooldown();
            OnFinished?.Invoke();
        }

        // 페이즈별 쉬는 시간. 3페이즈는 확률로 바로 다음 패턴으로 잇는다 (바로 앞 공격을 이었으면 이번에는 잇지 않는다).
        // 전환이 예약돼 있으면 쉬지 않고 바로 전환에 들어가고, 전환을 마친 뒤에는 짧게만 쉰다.
        // 페이즈 전환 뒤에는 폭발 화면 효과가 끝날 때까지 기다리도록 폭발 시각부터 정한 시간 뒤에 다음 공격을 한다
        private float NextCooldown()
        {
            bool wasTransition = CurrentPattern is LusifAttackPattern.PhaseTransition or LusifAttackPattern.FinalTransition;
            bool transitionNext = _isTransitionPending || (_isFinalPending && BossPhase == 2);

            if (transitionNext || wasTransition)
            {
                _chainedLast = false;
                LastFinishChained = false;

                if (transitionNext)
                    return 0f;

                if (CurrentPattern == LusifAttackPattern.PhaseTransition)
                    return Mathf.Max(0f, _transitionBlastAt + _transitionRestAfterBlast - Time.time);

                return _transitionCooldown;
            }

            if (BossPhase >= 3 && !wasTransition && !_chainedLast && UnityEngine.Random.value < _phase3ChainChance)
            {
                _chainedLast = true;
                LastFinishChained = true;
                return 0f;
            }

            _chainedLast = false;
            LastFinishChained = false;

            if (BossPhase >= 3)
                return _phase3Cooldown;

            return BossPhase >= 2 ? _phase2Cooldown : _cooldown;
        }

        private float GetFlatDistance(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            return toTarget.magnitude;
        }

        private void SetBossPhase(int phase)
        {
            if (BossPhase == phase)
                return;

            BossPhase = phase;
            OnBossPhaseChanged?.Invoke(phase);
        }

        private bool IsTransitionTimingValid(float value)
        {
            return _transitionChargeTime <= _transitionClipSkipTime && _transitionClipSkipTime < _transitionDropTime && _transitionDropTime < value && value < _transitionEndTime && _transitionEndTime <= _transitionDuration;
        }

        private bool IsRetreatTimeValid(float value)
        {
            return value <= _transitionChargeTime;
        }

        private bool IsFinalRatioValid(float value)
        {
            return value < _phaseTransitionHealthRatio;
        }

        private bool IsParryWindowValid(float value)
        {
            return _melee1RightHitTime - value > _melee1LeftHitTime;
        }

        private bool IsMeleeRangeValid(float value)
        {
            var chase = GetComponent<EnemyChase>();
            return chase == null || value <= chase.AttackStartRange;
        }

#if UNITY_EDITOR
        // 테스트 버튼으로 예약한 패턴. 다음 공격 한 번만 거리·확률과 관계없이 이 패턴을 쓴다
        private LusifAttackPattern? _forcedPattern;

        // 다음 공격을 고른 패턴으로 예약하고 쿨다운을 끝낸다. 추적 중이고 공격 시작 거리 안이면 바로 시작한다
        [Button("다음 공격 패턴 예약", ButtonSizes.Large), HideInEditorMode]
        private void TestPattern(LusifAttackPattern pattern)
        {
            _forcedPattern = pattern;
            _nextAttackTime = 0f;
        }
#endif

        private void OnDrawGizmosSelected()
        {
            Vector3 direction = Application.isPlaying && _attackDirection != Vector3.zero ? _attackDirection : transform.forward;
            EnemyMeleeHitBox.DrawGizmo(transform.position, direction, _melee2Hit.Reach, _melee2Hit.Width, _melee2Hit.Height);
        }
    }
}
