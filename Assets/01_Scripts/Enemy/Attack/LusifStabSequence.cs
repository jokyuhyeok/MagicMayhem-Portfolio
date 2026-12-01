using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifStabStep
    {
        // 회차에 나타난 순간 (길이: 등장 뒤 대기)
        Appear,
        // 돌진을 시작한 순간 (길이: 돌진 시간)
        Dash,
        // 찌르기 판정 순간 (길이: 회복)
        Stab,
        // 패링을 받은 순간
        Clash,
        // 중간에 끊긴 순간
        Cancel
    }

    /// <summary>
    /// 보스 Lusif의 사라졌다 찌르기 회차 진행. 마지막 전환(3회), 2페이즈 근거리 2(1회), 3페이즈 근거리 2(3회)가 같이 쓴다.
    /// 회차마다 숨어 있다가 플레이어 정면 기준 임의 방향의 먼 위치에 나타나, 잠깐 멈췄다가 가속 이징 돌진으로 찌른다.
    /// 찌르기마다 입력 판정 패링 신호를 보내고, 구간 안에 패링을 받았으면 판정 대신 뒤로 튕겨난다. 회차가 오를수록 템포가 빨라진다.
    /// 진행은 부르는 쪽의 코루틴 안에서 이어 돌린다(스스로 코루틴을 시작하지 않는다). 시작할 때 보스는 숨어 있어야 하고,
    /// 마지막 회차를 마치면 보이는 채로 끝난다. 숨김과 조준 제외만 다루고, 무적과 패링 처리 넘겨받기는 부르는 쪽이 정한다.
    /// 패링 알림은 패링 처리를 넘겨받은 부르는 쪽이 NotifyParried로 전달한다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector), typeof(NavMeshAgent))]
    public class LusifStabSequence : MonoBehaviour
    {
        // 찌르기 한 회차의 템포. 회차가 오를수록 짧아지고 돌진이 급해진다
        [Serializable]
        public class StabRound
        {
            [Min(0f)] public float HiddenDuration = 1f;
            // 나타난 뒤 돌진을 시작하기까지
            [Min(0f)] public float AppearWindup = 0.5f;
            [Min(0.01f)] public float DashDuration = 0.3f;
            // 돌진 이징의 지수. 클수록 처음에 느리고 끝에 급해진다
            [Min(1f)] public float DashPower = 2f;
            // 찌르기까지 이만큼 남았을 때 패링 신호를 보낸다. 나타난 뒤에 열리도록 (대기 + 돌진) 이하로 둔다
            [Min(0f)] public float ParryWindow = 0.4f;
            // 찌르기(또는 튕겨남) 뒤 다시 사라지거나 끝나기까지
            [Min(0f)] public float Recovery = 0.35f;
        }

        [Serializable]
        private class MeleeHit
        {
            [Min(0f)] public float Damage = 30f;
            [Min(0.1f)] public float Reach = 3.5f;
            [Min(0.1f)] public float Width = 2.5f;
            [Min(0.1f)] public float Height = 4f;
        }

        [SerializeField] private LayerMask _targetLayers = ~0;
        // 공격이 부딪칠 지점. 비워 두면 플레이어 쪽이 정한다
        [SerializeField] private Transform _parryPoint;
        [SerializeField]
        private StabRound[] _rounds =
        {
            new StabRound { HiddenDuration = 1f, AppearWindup = 0.55f, DashDuration = 0.3f, DashPower = 2f, ParryWindow = 0.4f, Recovery = 0.4f },
            new StabRound { HiddenDuration = 0.7f, AppearWindup = 0.4f, DashDuration = 0.22f, DashPower = 3f, ParryWindow = 0.35f, Recovery = 0.32f },
            new StabRound { HiddenDuration = 0.45f, AppearWindup = 0.28f, DashDuration = 0.16f, DashPower = 5f, ParryWindow = 0.3f, Recovery = 0.26f }
        };
        [SerializeField] private MeleeHit _stabHit = new MeleeHit();
        // 나타날 때 플레이어와의 거리. 플레이어 정면 기준 이 각도 범위 안의 임의 방향에 나타난다
        [SerializeField, Min(0f)] private float _appearDistance = 14f;
        [SerializeField, Range(0f, 180f)] private float _appearHalfAngle = 60f;
        // 돌진을 마쳤을 때 플레이어와 남길 거리
        [SerializeField, Min(0f)] private float _dashStopDistance = 1.9f;
        // 패링당했을 때 뒤로 튕겨나는 거리. 회복 시간 동안 넘쳤다 돌아오는 이징으로 움직인다
        [SerializeField, Min(0f)] private float _knockbackDistance = 3f;

        private EnemyPlayerDetector _detector;
        private NavMeshAgent _agent;
        private TargetableEnemy _targetable;
        private Vector3 _attackDirection;
        // 지금 열려 있는 패링 구간의 회차(없으면 -1)와 그 구간에 패링을 받았는지
        private int _openWindow = -1;
        private bool _parriedInWindow;

        [ShowInInspector, ReadOnly] public bool IsRunning { get; private set; }
        [ShowInInspector, ReadOnly] public bool IsHidden { get; private set; }

        public int RoundCount => _rounds.Length;

        // 숨김이 바뀐 순간 새 상태와, 숨을 때는 숨어 있을 시간(연출 페이드용, 모르면 0)을 알린다
        public event Action<bool, float> OnHiddenChanged;
        // 단계, 회차, 그 단계의 길이(초, 연출 이징용)를 알린다
        public event Action<LusifStabStep, int, float> OnStep;
        // 패링 신호를 실제로 보낸 순간 회차와 구간 길이(초)를 알린다
        public event Action<int, float> OnParrySignalSent;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _agent = GetComponent<NavMeshAgent>();
            TryGetComponent(out _targetable);
        }

        public StabRound GetRound(int index)
        {
            return _rounds[Mathf.Clamp(index, 0, _rounds.Length - 1)];
        }

        // 튕겨나는 시간은 회복 시간에서 이만큼(초) 뺀 값의 KnockbackRecoveryShare배다. 패링 허용 시간과 따로 둬서
        // 허용 시간을 바꿔도 튕김 길이가 바뀌지 않게 한다 (0.4/0.32/0.26 회복이면 0.24/0.176/0.128초)
        private const float KnockbackRecoveryOffset = 0.1f;
        // 튕긴 뒤 회차가 끝나기 전에 남겨 두는 여유 비율 (튕김 시간 = 쓸 수 있는 시간의 이 배)
        private const float KnockbackRecoveryShare = 0.8f;

        private static float GetKnockbackDuration(StabRound round)
        {
            return Mathf.Max(0.05f, round.Recovery - KnockbackRecoveryOffset) * KnockbackRecoveryShare;
        }

        // 한 회차가 숨기 시작부터 회복을 마칠 때까지 걸리는 시간 (패링당하면 튕김 때문에 조금 길어질 수 있다)
        public float GetRoundDuration(int index)
        {
            StabRound round = GetRound(index);
            return round.HiddenDuration + round.AppearWindup + round.DashDuration + round.Recovery;
        }

        // 숨김을 바꾸고 조준 대상 여부를 맞춘다. 부르는 쪽도 회차 앞뒤의 사라짐·나타남에 쓴다.
        // 타겟 컴포넌트를 끄지 않고 숨김으로만 표시해서, 숨어서 풀린 락온이 나타날 때 다시 걸리게 한다
        public void SetHidden(bool hidden, float duration = 0f)
        {
            if (IsHidden == hidden)
                return;

            IsHidden = hidden;

            if (_targetable != null)
                _targetable.SetHidden(hidden);

            OnHiddenChanged?.Invoke(hidden, duration);
        }

        // 1회차부터 count회차까지 이어서 진행한다. 시작할 때 보스는 숨어 있어야 하고, 마지막 회차를 마치면 보이는 채로 끝난다
        public IEnumerator Run(int count, float damageMultiplier)
        {
            IsRunning = true;
            count = Mathf.Clamp(count, 1, _rounds.Length);

            for (int i = 0; i < count; i++)
            {
                StabRound round = _rounds[i];
                float start = Time.time;
                float appear = round.HiddenDuration;
                float dashStart = appear + round.AppearWindup;
                float stab = dashStart + round.DashDuration;
                float end = stab + round.Recovery;

                // 플레이어 정면 기준 임의 방향, 일정 거리에 나타나 플레이어를 바라본다
                yield return WaitUntilTime(start, appear);
                Transform target = _detector.CurrentTarget;

                if (target != null)
                {
                    _agent.Warp(GetGroundPoint(target));
                    LockDirection(target);
                }

                SetHidden(false);
                OnStep?.Invoke(LusifStabStep.Appear, i, round.AppearWindup);

                yield return WaitUntilTime(start, stab - round.ParryWindow);
                // 대기는 프레임 단위로 끝나 예정보다 늦게 깨므로, 찌르기까지 실제로 남은 시간을 보내야 플레이어의 구간과 판정 시각이 맞는다
                SendParrySignal(Mathf.Max(0.01f, stab - (Time.time - start)), i);

                // 돌진 거리는 돌진을 시작할 때 고정하고, 회차마다 더 급해지는 가속 이징으로 움직인다
                yield return WaitUntilTime(start, dashStart);
                target = _detector.CurrentTarget;
                float dashDistance = 0f;

                if (target != null)
                {
                    LockDirection(target);
                    dashDistance = Mathf.Max(0f, FlatDistance(target) - _dashStopDistance);
                }

                OnStep?.Invoke(LusifStabStep.Dash, i, round.DashDuration);
                yield return Move(_attackDirection, dashDistance, round.DashDuration, x => EnemyEasing.InPower(x, round.DashPower));

                // 찌르는 순간(예고 원이 겹치는 순간) 뒤 허용 시간까지 패링을 받은 뒤 판정한다
                yield return WaitUntilTime(start, stab + ParrySignal.DefaultAcceptTime);
                bool parried = CloseWindow();

                // 마지막 회차의 찌르기는 콤보 마지막 타로 표시한다
                if (!parried)
                {
                    using (EnemyComboFinisher.Begin(i == count - 1))
                        EnemyMeleeHitBox.Apply(transform, _attackDirection, _stabHit.Reach, _stabHit.Width, _stabHit.Height, _targetLayers, _stabHit.Damage * damageMultiplier, DamageElement.Lightning);
                }

                // 패링당했으면 튕겨날 시간을 온전히 쓰도록 이 회차의 끝만 늦춘다. 패링하지 않으면 회차 리듬은 그대로다
                float knockbackDuration = 0f;

                if (parried)
                {
                    knockbackDuration = GetKnockbackDuration(round);
                    end = Mathf.Max(end, stab + ParrySignal.DefaultAcceptTime + knockbackDuration / KnockbackRecoveryShare);
                }

                OnStep?.Invoke(LusifStabStep.Stab, i, end - stab);

                // 패링당했으면 넘쳤다 돌아오는 이징으로 뒤로 튕겨난다
                if (parried)
                    yield return Move(-_attackDirection, _knockbackDistance, knockbackDuration, EnemyEasing.OutBack);

                yield return WaitUntilTime(start, end);

                // 다음 회차가 있으면 사라진다. 마지막 회차 뒤에는 부르는 쪽이 정한다
                if (i + 1 < count)
                    SetHidden(true, _rounds[i + 1].HiddenDuration);
            }

            IsRunning = false;
        }

        // 패링 처리를 넘겨받은 부르는 쪽이 전달한다. 열린 구간이 없거나 이미 받았으면 무시한다
        public void NotifyParried()
        {
            if (_openWindow < 0 || _parriedInWindow)
                return;

            _parriedInWindow = true;
            OnStep?.Invoke(LusifStabStep.Clash, _openWindow, 0f);
        }

        // 끊긴 경우. 숨김·조준 불가가 남으면 보스를 잡을 수 없으므로 반드시 되돌린다
        public void Cancel()
        {
            if (!IsRunning && !IsHidden)
                return;

            IsRunning = false;
            _openWindow = -1;
            _parriedInWindow = false;
            SetHidden(false);
            OnStep?.Invoke(LusifStabStep.Cancel, 0, 0f);
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 입력 판정 신호로 보낸다. 패링 입력이 성공하는 순간 패링 알림이 부르는 쪽을 거쳐 온다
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

        // 정한 시간 동안 이징으로 거리만큼 옮긴다. 막히면 그 자리에 머문다
        private IEnumerator Move(Vector3 direction, float distance, float duration, Func<float, float> ease)
        {
            if (distance <= 0f)
                yield break;

            float moveStart = Time.time;
            float travelled = 0f;

            while (true)
            {
                float progress = Mathf.Clamp01((Time.time - moveStart) / duration);
                float next = distance * ease(progress);
                _agent.Move(direction * (next - travelled));
                travelled = next;

                if (progress >= 1f)
                    yield break;

                yield return null;
            }
        }

        // 플레이어 정면 기준 각도 범위 안 임의 방향, 등장 거리의 NavMesh 위 지점
        private Vector3 GetGroundPoint(Transform target)
        {
            Vector3 forward = target.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
                forward = (transform.position - target.position).normalized;

            float angle = UnityEngine.Random.Range(-_appearHalfAngle, _appearHalfAngle);
            Vector3 point = target.position + Quaternion.AngleAxis(angle, Vector3.up) * forward.normalized * _appearDistance;
            return NavMesh.SamplePosition(point, out NavMeshHit hit, _appearDistance, NavMesh.AllAreas) ? hit.position : transform.position;
        }

        private void LockDirection(Transform target)
        {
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

        private static WaitForSeconds WaitUntilTime(float start, float time)
        {
            float remaining = time - (Time.time - start);
            return remaining > 0f ? new WaitForSeconds(remaining) : null;
        }
    }
}
