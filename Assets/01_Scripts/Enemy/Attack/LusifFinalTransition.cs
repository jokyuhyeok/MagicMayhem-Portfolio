using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifFinalStep
    {
        // 전기 구름이 퍼지기 시작한 순간
        Begin,
        // 보스가 사라진 순간 (순서: 찌르기 회차, 3이면 공중 등장 전)
        Vanish,
        // 찌르기 회차에 나타난 순간
        Appear,
        // 돌진을 시작한 순간
        Dash,
        // 찌르기 판정 순간
        Stab,
        // 패링을 받은 순간 (순서: 찌르기 회차 0~2, 참격은 3)
        Clash,
        // 공중에 나타나 기를 모으기 시작한 순간
        AerialAppear,
        // 왼손을 휘두르기 시작한 순간
        Swing,
        // 거대한 참격이 플레이어에게 닿은 순간 = 참격 판정 순간 (순서: 패링했으면 1, 아니면 0)
        Slash,
        // 땅으로 내려오기 시작한 순간
        Land,
        // 정상적으로 끝난 순간
        End,
        // 중간에 끊긴 순간
        Cancel,
        // 휘두르기를 마쳐 거대한 참격이 날아가기 시작한 순간 (길이: 닿을 때까지의 비행 시간)
        Release
    }

    /// <summary>
    /// 보스 Lusif의 마지막 페이즈 전환(2→3). 전기 구름과 함께 사라졌다가 회차마다 빨라지는 찌르기 3번을 하고,
    /// 공중에 나타나 기를 모은 뒤 거대한 참격을 날리고, 참격이 플레이어에게 닿는 순간 판정한다(화면이 갈라진다). 찌르기와 참격은 모두 패링할 수 있고, 참격은 패링으로만 막는다.
    /// 진행은 LusifAttack 코루틴 안에서 이어 돌린다(스스로 코루틴을 시작하지 않는다). 전환 내내 무적이고, 숨은 동안은 조준 대상에서 빠진다.
    /// 진행 중에는 패링 처리를 넘겨 받아 경직 대신 튕겨남(찌르기)과 보상 경직 예약(참격)으로 바꾼다.
    /// 찌르기 3회의 진행(등장·돌진·패링 구간·튕겨남)은 2·3페이즈와 같이 쓰는 LusifStabSequence에 맡기고, 찌르기 구간의 패링 알림을 그쪽에 전달한다.
    /// 연출은 단계 알림을 받는 LusifFinalTransitionVfx가, 찌르기 연출과 몸 페이드는 LusifStabVfx가 맡는다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector), typeof(NavMeshAgent), typeof(EnemyHealth))]
    [RequireComponent(typeof(EnemyParryReaction), typeof(EnemyStateMachine), typeof(LusifStabSequence))]
    public class LusifFinalTransition : MonoBehaviour
    {
        // 마지막 전환의 주요 시각(전환 시작부터 잰 초). 진행과 클립 제작이 같은 값을 쓴다
        public struct Timeline
        {
            public float OpeningVanish;
            public float[] Appear;
            public float[] DashStart;
            public float[] Stab;
            public float[] Vanish;
            public float AerialAppear;
            public float Swing;
            // 휘두르기를 마치고 참격이 날아가기 시작하는 시각
            public float Slash;
            // 참격이 플레이어에게 닿는 시각(판정)
            public float Impact;
            public float Land;
            public float End;
            public float Duration;
        }

        [Header("Common")]
        // 공격이 부딪칠 지점. 비워 두면 플레이어 쪽이 정한다
        [SerializeField] private Transform _parryPoint;

        [Header("Opening")]
        // 전기 구름이 퍼지고 보스가 사라지는 시각
        [SerializeField, Min(0f)] private float _openingVanishTime = 0.9f;

        [Header("Aerial Slash")]
        // 세 번째 찌르기 뒤 사라져 있다가 공중에 나타나기까지
        [SerializeField, Min(0f)] private float _aerialHiddenDuration = 0.6f;
        // 공중에 나타날 때 플레이어와의 수평 거리와 높이(에이전트 높이 보정에 더하는 값)
        [SerializeField, Min(0f)] private float _aerialDistance = 16f;
        [SerializeField, Min(0f)] private float _aerialHeight = 0.7f;
        [SerializeField, Min(0.01f)] private float _riseDuration = 0.6f;
        // 나타난 뒤 휘두르기 시작까지(기 모으기), 휘두르기 시작부터 참격 판정까지
        [SerializeField, Min(0f)] private float _chargeDuration = 1.7f;
        [SerializeField, Min(0f)] private float _swingDuration = 0.35f;
        // 거대한 참격이 보스에게서 플레이어에게 닿기까지 날아가는 시간
        [SerializeField, Min(0.1f), ValidateInput(nameof(IsWaveTravelValid), "비행 시간은 참격 패링 구간보다 길어야 한다 (구간이 날아가는 동안 열린다)")]
        private float _waveTravelDuration = 1.2f;
        // 참격이 닿기까지 이만큼 남았을 때 패링 신호를 보낸다
        [SerializeField, Min(0f)] private float _slashParryWindow = 0.5f;
        // 패링하지 못하면 받는 피해. 플레이어 최대 체력(기본 100)에 가까운 값
        [SerializeField, Min(0f)] private float _slashDamage = 95f;
        // 참격이 닿은 뒤 내려오기 시작까지, 내려오는 시간, 내려온 뒤 끝나기까지
        [SerializeField, Min(0f)] private float _landDelay = 0.8f;
        [SerializeField, Min(0.01f)] private float _landDuration = 0.4f;
        [SerializeField, Min(0f)] private float _endDelay = 0.6f;

        [Header("Parry Reward")]
        // 참격을 패링했을 때 전환이 끝난 뒤 거는 경직
        [SerializeField, Min(0f)] private float _rewardStaggerDuration = 4f;
        [SerializeField, Min(0f)] private float _rewardAttackDelay = 1f;

        private EnemyPlayerDetector _detector;
        private NavMeshAgent _agent;
        private EnemyHealth _health;
        private EnemyParryReaction _parryReaction;
        private EnemyStateMachine _stateMachine;
        private LusifStabSequence _stab;
        private Action<GameObject> _parryHandler;
        private Vector3 _attackDirection;
        private float _baseOffset;
        // 참격 패링 구간이 열려 있는가(참격 3, 없으면 -1)와 그 구간에 패링을 받았는지. 찌르기 구간은 LusifStabSequence가 갖는다
        private int _openWindow = -1;
        private bool _parriedInWindow;

        [ShowInInspector, ReadOnly] public bool IsRunning { get; private set; }
        public bool IsHidden => _stab.IsHidden;
        // 마지막 진행에서 참격을 패링했는가. 보상 경직은 LusifAttack이 완료 처리를 마친 뒤 요청한다
        [ShowInInspector, ReadOnly] public bool SlashParried { get; private set; }
        // 날아가는 참격이 향하는 대상. 참격을 날린 순간의 조작 중인 캐릭터다 (연출이 참격을 이 대상까지 옮긴다)
        public Transform SlashTarget { get; private set; }

        // 단계, 순서, 그 단계의 길이(초, 연출 이징용. 없으면 0)를 알린다
        public event Action<LusifFinalStep, int, float> OnStep;
        // 참격 패링 신호를 실제로 보낸 순간 구간(참격 3)과 구간 길이(초)를 알린다. 찌르기 신호는 LusifStabSequence가 알린다
        public event Action<int, float> OnParrySignalSent;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<EnemyHealth>();
            _parryReaction = GetComponent<EnemyParryReaction>();
            _stateMachine = GetComponent<EnemyStateMachine>();
            _stab = GetComponent<LusifStabSequence>();
            _parryHandler = OnParried;
            _baseOffset = _agent.baseOffset;
        }

        public Timeline ComputeTimeline()
        {
            int count = _stab.RoundCount;
            var timeline = new Timeline
            {
                Appear = new float[count],
                DashStart = new float[count],
                Stab = new float[count],
                Vanish = new float[count]
            };

            float t = _openingVanishTime;
            timeline.OpeningVanish = t;

            for (int i = 0; i < count; i++)
            {
                LusifStabSequence.StabRound round = _stab.GetRound(i);
                t += round.HiddenDuration;
                timeline.Appear[i] = t;
                t += round.AppearWindup;
                timeline.DashStart[i] = t;
                t += round.DashDuration;
                timeline.Stab[i] = t;
                t += round.Recovery;
                timeline.Vanish[i] = t;
            }

            t += _aerialHiddenDuration;
            timeline.AerialAppear = t;
            t += _chargeDuration;
            timeline.Swing = t;
            t += _swingDuration;
            timeline.Slash = t;
            t += _waveTravelDuration;
            timeline.Impact = t;
            t += _landDelay;
            timeline.Land = t;
            t += _landDuration;
            timeline.End = t;
            timeline.Duration = t + _endDelay;
            return timeline;
        }

        public IEnumerator Run(Transform target)
        {
            Timeline timeline = ComputeTimeline();
            float start = Time.time;

            IsRunning = true;
            SlashParried = false;
            _openWindow = -1;
            _health.SetInvulnerable(true);
            _parryReaction.TakeOver(_parryHandler);
            LockDirection(target);
            OnStep?.Invoke(LusifFinalStep.Begin, 0, timeline.OpeningVanish);

            yield return WaitUntilTime(start, timeline.OpeningVanish);
            _stab.SetHidden(true, _stab.GetRound(0).HiddenDuration);

            // 찌르기 3회. 마지막 회차의 회복을 마치면 다시 사라졌다가 공중에 나타난다
            yield return _stab.Run(_stab.RoundCount, 1f);
            yield return WaitUntilTime(start, timeline.Vanish[_stab.RoundCount - 1]);
            _stab.SetHidden(true, _aerialHiddenDuration);
            OnStep?.Invoke(LusifFinalStep.Vanish, _stab.RoundCount, _aerialHiddenDuration);

            // 플레이어 정면 멀리, 공중에 나타나 떠오르며 기를 모은다
            yield return WaitUntilTime(start, timeline.AerialAppear);
            target = _detector.CurrentTarget;

            if (target != null)
            {
                _agent.Warp(GetGroundPoint(target, _aerialDistance, 15f));
                LockDirection(target);
            }

            _stab.SetHidden(false);
            OnStep?.Invoke(LusifFinalStep.AerialAppear, 0, _chargeDuration);
            yield return ChangeHeight(_aerialHeight, _riseDuration, EnemyEasing.OutCubic);

            yield return WaitUntilTime(start, timeline.Swing);
            target = _detector.CurrentTarget;

            if (target != null)
                LockDirection(target);

            OnStep?.Invoke(LusifFinalStep.Swing, 0, _swingDuration);

            // 휘두르기를 마치면 거대한 참격이 날아가기 시작하고, 닿기 직전에 패링 구간이 열린다
            yield return WaitUntilTime(start, timeline.Slash);
            SlashTarget = _detector.CurrentTarget;
            OnStep?.Invoke(LusifFinalStep.Release, 0, _waveTravelDuration);

            yield return WaitUntilTime(start, timeline.Impact - _slashParryWindow);
            // 대기는 프레임 단위로 끝나 예정보다 늦게 깨므로, 부딪치는 순간까지 실제로 남은 시간을 보내야 플레이어의 구간과 판정 시각이 맞는다
            SendParrySignal(Mathf.Max(0.01f, timeline.Impact - (Time.time - start)), 3);

            // 참격이 닿는 순간 뒤 허용 시간까지 패링을 받은 뒤 판정한다
            yield return WaitUntilTime(start, timeline.Impact + ParrySignal.DefaultAcceptTime);
            SlashParried = CloseWindow();

            if (!SlashParried)
                DamageSlashTarget(_detector.CurrentTarget);

            OnStep?.Invoke(LusifFinalStep.Slash, SlashParried ? 1 : 0, _landDelay);

            yield return WaitUntilTime(start, timeline.Land);
            OnStep?.Invoke(LusifFinalStep.Land, 0, _landDuration);
            yield return ChangeHeight(0f, _landDuration, EnemyEasing.InOutCubic);

            yield return WaitUntilTime(start, timeline.End);
            Release();
            OnStep?.Invoke(LusifFinalStep.End, 0, 0f);

            yield return WaitUntilTime(start, timeline.Duration);
        }

        // 참격을 패링했으면 보상 경직을 건다. LusifAttack이 전환 완료 처리(페이즈 3)와 공격 끝 알림을 마친 뒤 부른다
        public void ApplyParryReward()
        {
            if (!SlashParried)
                return;

            SlashParried = false;
            _stateMachine.Stagger(_rewardStaggerDuration, _rewardAttackDelay);
        }

        // 끊긴 경우. 무적·조준 불가·패링 넘기기·높이가 남으면 보스를 잡을 수 없거나 패링 반응이 사라지므로 반드시 되돌린다
        public void Cancel()
        {
            if (!IsRunning)
                return;

            SlashParried = false;
            _stab.Cancel();
            Release();
            OnStep?.Invoke(LusifFinalStep.Cancel, 0, 0f);
        }

        private void Release()
        {
            IsRunning = false;
            _openWindow = -1;
            _stab.SetHidden(false);
            _agent.baseOffset = _baseOffset;
            _health.SetInvulnerable(false);
            _parryReaction.Release(_parryHandler);
        }

        // 참격 구간이면 여기서 기록하고, 아니면 찌르기 구간으로 보고 LusifStabSequence에 전달한다
        private void OnParried(GameObject parrier)
        {
            if (_openWindow < 0)
            {
                _stab.NotifyParried();
                return;
            }

            if (_parriedInWindow)
                return;

            _parriedInWindow = true;
            OnStep?.Invoke(LusifFinalStep.Clash, _openWindow, 0f);
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 입력 판정 신호로 보낸다. 패링 입력이 성공하는 순간 패링 알림이 넘겨 받은 처리로 온다
        private void SendParrySignal(float duration, int window)
        {
            _openWindow = window;
            _parriedInWindow = false;
            Transform target = _detector.CurrentTarget;

            if (target == null)
                return;

            IParryReceiver receiver = target.GetComponentInChildren<IParryReceiver>();

            if (receiver == null)
                return;

            Vector3? point = _parryPoint != null ? _parryPoint.position : (Vector3?)null;
            receiver.ReceiveParrySignal(new ParrySignal(duration, gameObject, point, resolveOnInput: true));
            OnParrySignalSent?.Invoke(window, duration);
        }

        // 구간을 닫고 그 구간에 패링을 받았는지 돌려준다
        private bool CloseWindow()
        {
            bool parried = _openWindow >= 0 && _parriedInWindow;
            _openWindow = -1;
            _parriedInWindow = false;
            return parried;
        }

        // 위치와 관계없이 대상에게 직접 준다. 패링으로만 막을 수 있는 공격으로 표시해 대시·무적으로 막히지 않게 한다
        private void DamageSlashTarget(Transform target)
        {
            if (target == null)
                return;

            IDamageable damageable = target.GetComponentInChildren<IDamageable>();

            damageable?.TakeDamage(new DamageInfo
            {
                Amount = EnemyAttackDamage.Calculate(_slashDamage),
                Element = DamageElement.Lightning,
                Point = target.position,
                Direction = _attackDirection,
                Source = gameObject,
                ParryOnly = true
            });
        }

        // 에이전트 높이 보정을 원래 값 + height까지 이징으로 바꾼다
        private IEnumerator ChangeHeight(float height, float duration, Func<float, float> ease)
        {
            float from = _agent.baseOffset;
            float to = _baseOffset + height;
            float changeStart = Time.time;

            while (true)
            {
                float progress = Mathf.Clamp01((Time.time - changeStart) / duration);
                _agent.baseOffset = Mathf.LerpUnclamped(from, to, ease(progress));

                if (progress >= 1f)
                    yield break;

                yield return null;
            }
        }

        // 플레이어 정면 기준 halfAngle 범위 안 임의 방향, distance 거리의 NavMesh 위 지점
        private Vector3 GetGroundPoint(Transform target, float distance, float halfAngle)
        {
            Vector3 forward = target.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
                forward = (transform.position - target.position).normalized;

            float angle = UnityEngine.Random.Range(-halfAngle, halfAngle);
            Vector3 point = target.position + Quaternion.AngleAxis(angle, Vector3.up) * forward.normalized * distance;
            return NavMesh.SamplePosition(point, out NavMeshHit hit, distance, NavMesh.AllAreas) ? hit.position : transform.position;
        }

        private void LockDirection(Transform target)
        {
            if (target == null)
                return;

            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
        }

        private float FlatDistance(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            return toTarget.magnitude;
        }

        private bool IsWaveTravelValid(float value)
        {
            return value > _slashParryWindow;
        }

        private static WaitForSeconds WaitUntilTime(float start, float time)
        {
            float remaining = time - (Time.time - start);
            return remaining > 0f ? new WaitForSeconds(remaining) : null;
        }

        private void OnDestroy()
        {
            if (_parryReaction != null)
                _parryReaction.Release(_parryHandler);
        }
    }
}
