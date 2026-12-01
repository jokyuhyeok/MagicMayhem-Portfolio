using Enemy;
using UnityEngine;

namespace UI
{
    // 튜토리얼용 마물에 붙인다. 체력 수치와 상관없이 정해진 횟수만 맞으면 죽고,
    // 죽는 순간 TutorialFlow에 완료 신호(ReportKey)를 보낸다.
    // EnemyHealth 등 다른 담당자의 코드는 건드리지 않고, 이벤트(OnHealthChanged / OnDied)만 듣는다.
    [RequireComponent(typeof(EnemyHealth))]
    public class TutorialEnemy : MonoBehaviour
    {
        [Tooltip("이만큼 맞으면 체력과 상관없이 죽는다.")]
        [SerializeField, Min(1)] private int _hitsToKill = 6;

        [Tooltip("죽을 때 TutorialFlow.Report로 보낼 키. 단계의 ReportKey와 같아야 한다. 예: EnemyKilled, BAttackAndDodge, RangedKilled")]
        [SerializeField] private string _reportKey = "EnemyKilled";

        private EnemyHealth _health;
        private int _hits;
        private bool _killing;

        [Tooltip("죽고 나서 이 시간(초) 뒤에 오브젝트를 끈다. 0 이하면 끄지 않는다.")]
        [SerializeField] private float _hideDelay = 2.5f;

        [Tooltip("비워 두지 않으면, 정해진 횟수를 맞아도 죽지 않고 ReportKey만 보낸다. 이 키를 기다리는 단계가 끝나면 그때 쓰러진다. 공격 단계에서 바로 죽으면 뒤의 회피·교체·공격 연습 단계에 상대가 없어서 쓴다. 예: BAttackAndDodge")]
        [SerializeField] private string _keepAliveUntilKey;

        [Tooltip("살려 두는 동안 이만큼 맞으면 ReportKey를 보낸다. 체력이 1에서 멈추면 더 맞아도 체력이 줄지 않아 횟수가 안 오르므로 작게 둔다")]
        [SerializeField, Min(1)] private int _hitsToReport = 1;

        [Header("마지막 연습 (부장 일반 공격으로 처치)")]
        [Tooltip("살려 두는 키의 단계에서 부장으로 이만큼 맞히면 그 자리에서 쓰러지고 그 단계를 끝낸다")]
        [SerializeField, Min(1)] private int _finishHits = 2;
        [Tooltip("이 번호의 파티원(0 대리, 1 부장)으로 맞힌 것만 센다")]
        [SerializeField, Min(0)] private int _finishMemberIndex = 1;
        [SerializeField] private string _finishLine = "부장으로 일반 공격 2대!";
        [SerializeField] private string _finishObjective = "부장 일반 공격 2회";
        [SerializeField] private string _finishPrompt = "마우스 왼쪽 클릭으로 공격";

        private TutorialFlow _flow;
        private PartyManager _party;
        private string _lastStepKey;
        private bool _reported;
        private int _finishHitCount;
        private bool _finishAnnounced;

        private bool KeepsAlive => !string.IsNullOrEmpty(_keepAliveUntilKey);

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();

            // 웨이브 몬스터 프리팹을 웨이브 없이 직접 놓으면, 죽은 뒤 돌아갈 풀이 없어 오류가 난다. 풀 반환을 끄고 이 스크립트가 직접 숨긴다.
            if (TryGetComponent(out Spawn.Wave.WaveMonster waveMonster))
            {
                waveMonster.enabled = false;
            }
        }

        private void Start()
        {
            _flow = FindFirstObjectByType<TutorialFlow>();
            _party = FindFirstObjectByType<PartyManager>();
            if (_flow != null && KeepsAlive) _flow.StepStarted += OnStepStarted;
        }

        private void Update()
        {
            // 마지막 연습 단계의 대사가 끝나면 말풍선·목표를 "부장 일반 공격 2대"로 바꾼다
            if (!_finishAnnounced && KeepsAlive && _flow != null && _flow.IsWaitingFor(_keepAliveUntilKey))
            {
                _finishAnnounced = true;
                _flow.SetGuideLine(_finishLine, _finishObjective, _finishPrompt);
            }
        }

        private bool IsFinishHit() =>
            KeepsAlive && _flow != null && _flow.IsWaitingFor(_keepAliveUntilKey)
            && _party != null && _party.CurrentIndex == _finishMemberIndex;

        // 마지막 연습을 마쳤다: 그 자리에서 쓰러지고(사망 모션) 단계를 끝낸다
        private void Finish()
        {
            _health.MinimumHealth = 0f;
            _killing = true;
            _health.ApplyDamage(_health.CurrentHealth);
            _flow.Report(_keepAliveUntilKey);
        }

        private void OnDestroy()
        {
            if (_flow != null) _flow.StepStarted -= OnStepStarted;
        }

        // 살려 두던 키의 단계가 끝나고 다음 단계가 시작되면 쓰러진다
        private void OnStepStarted(int index)
        {
            if (_lastStepKey == _keepAliveUntilKey && isActiveAndEnabled && !_health.IsDead)
            {
                _health.MinimumHealth = 0f;
                _killing = true;
                _health.ApplyDamage(_health.CurrentHealth);
            }

            _lastStepKey = _flow.CurrentStep != null ? _flow.CurrentStep.ReportKey : null;
            _finishHitCount = 0;
            _finishAnnounced = false;
        }

        private void OnEnable()
        {
            _hits = 0;
            _killing = false;
            _reported = false;
            // 살려 두는 연습 상대는 체력이 줄지 않는다(맞은 횟수만 센다). 체력바도 숨긴다.
            // 연습 단계가 끝나면 OnStepStarted에서 쓰러져 죽는 모션이 나온다
            if (KeepsAlive)
            {
                _health.MinimumHealth = _health.MaxHealth;
                SetHealthBarVisible(false);
            }
            _health.OnHealthChanged += OnHealthChanged;
            _health.OnDied += OnDied;
        }

        private void SetHealthBarVisible(bool visible)
        {
            EnemyHealthBar bar = GetComponentInChildren<EnemyHealthBar>(true);
            if (bar == null) return;

            Canvas canvas = bar.GetComponentInParent<Canvas>(true);
            GameObject root = canvas != null && canvas.transform.IsChildOf(transform) ? canvas.gameObject : bar.gameObject;
            root.SetActive(visible);
        }

        private void OnDisable()
        {
            _health.OnHealthChanged -= OnHealthChanged;
            _health.OnDied -= OnDied;
        }

        private void OnHealthChanged(float ratio)
        {
            if (_killing || _health.IsDead)
            {
                return;
            }

            _hits++;

            if (IsFinishHit())
            {
                _finishHitCount++;
                if (_finishHitCount >= _finishHits) Finish();
                return;
            }

            if (KeepsAlive)
            {
                if (!_reported && _hits >= _hitsToReport) Report();
                return;
            }

            if (_hits < _hitsToKill)
            {
                return;
            }

            _killing = true;
            _health.ApplyDamage(_health.CurrentHealth);
        }

        private void OnDied(EnemyHealth health)
        {
            if (!_reported) Report();

            if (_hideDelay > 0f)
            {
                Invoke(nameof(Hide), _hideDelay);
            }
        }

        private void Report()
        {
            _reported = true;
            TutorialFlow flow = _flow != null ? _flow : FindFirstObjectByType<TutorialFlow>();
            if (flow != null && !string.IsNullOrEmpty(_reportKey)) flow.Report(_reportKey);
        }

        private void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}
