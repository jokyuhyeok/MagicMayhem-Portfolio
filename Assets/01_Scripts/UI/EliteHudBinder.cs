using Enemy;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// 엘리트·보스 하나의 체력·그로기를 상단 중앙 HUD에 표시한다. 엘리트·보스 프리팹에 붙인다.
    /// 켜질 때 씬의 <see cref="CombatHudView"/>를 찾아 자신을 표시하고, 꺼지거나 죽으면 영역을 숨긴다.
    /// 엘리트·보스가 동시에 둘 이상이면 나중에 켜진(또는 살아서 복원된) 쪽만 표시된다 (HUD 영역이 하나뿐이다).
    /// 표시 대상이 아닌 쪽의 체력·그로기 변화는 HUD에 반영하지 않는다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth), typeof(EnemyGroggyGauge))]
    public class EliteHudBinder : MonoBehaviour
    {
        // 지금 HUD 영역을 쓰고 있는 바인더. Enter Play Mode에서 도메인을 다시 불러오지 않아도 남지 않게 시작 때 비운다
        private static EliteHudBinder s_owner;

        [SerializeField] private string _displayName = "엘리트";

        private EnemyHealth _health;
        private EnemyGroggyGauge _groggy;
        private CombatHudView _hud;
        private bool _bound;
        // 투명하게 기다리다 드러나는 동안 상단 체력바를 띄우지 않는다 (EnemySpawnReveal이 켜고 끈다)
        private bool _hudHidden;
        // 엘리트 웨이브 등장 연출이 끝날 때까지 상단 체력바를 띄우지 않는다 (WaveIntroCamera가 켜고 끈다)
        private bool _introHidden;

        public string DisplayName => _displayName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_owner = null;
        }

        private bool IsOwner => s_owner == this;

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _groggy = GetComponent<EnemyGroggyGauge>();
        }

        private void OnEnable()
        {
            if (!TryBind())
                StartCoroutine(BindWhenHudAppears());
        }

        // HUD가 아직 없거나 꺼져 있으면 생길 때까지 기다렸다가 연결한다
        private System.Collections.IEnumerator BindWhenHudAppears()
        {
            var wait = new WaitForSeconds(0.5f);

            while (!TryBind())
                yield return wait;
        }

        private bool TryBind()
        {
            if (_hud == null)
                _hud = FindFirstObjectByType<CombatHudView>();

            if (_hud == null)
                return false;

            _bound = true;
            _health.OnHealthChanged += OnHealthChanged;
            _health.OnHealthRestored += OnHealthRestored;
            _health.OnDied += OnDied;
            _groggy.OnGroggyChanged += OnGroggyChanged;
            _groggy.OnDrainingChanged += OnDrainingChanged;

            Claim();
            return true;
        }

        private void OnDisable()
        {
            // 컴포넌트만 꺼진 경우에도 HUD를 기다리는 코루틴이 남아 꺼진 채로 연결되지 않게 한다
            StopAllCoroutines();
            _introHidden = false;

            if (!_bound)
                return;

            _bound = false;

            _health.OnHealthChanged -= OnHealthChanged;
            _health.OnHealthRestored -= OnHealthRestored;
            _health.OnDied -= OnDied;
            _groggy.OnGroggyChanged -= OnGroggyChanged;
            _groggy.OnDrainingChanged -= OnDrainingChanged;

            Release();
        }

        // HUD 영역을 이 적이 쓰게 하고 지금 값을 전부 채운다
        private void Claim()
        {
            if (_hud == null || _hudHidden || _introHidden)
                return;

            s_owner = this;
            _hud.SetEliteName(_displayName);
            _hud.SetEliteHealth(_health.HealthRatio, 1f);
            _hud.SetEliteGroggy(_groggy.Ratio);
            _hud.SetEliteGroggyDraining(_groggy.IsDraining);
            _hud.SetEliteVisible(!_health.IsDead);
        }

        // 이 적이 쓰고 있던 HUD 영역을 비운다. 다른 적이 쓰고 있으면 건드리지 않는다.
        // HUD가 씬 전환 등으로 먼저 파괴됐으면 숨길 것도 없다
        private void Release()
        {
            if (!IsOwner)
                return;

            s_owner = null;

            if (_hud != null)
                _hud.SetEliteVisible(false);
        }

        private void OnHealthChanged(float ratio)
        {
            if (IsOwner && _hud != null)
                _hud.SetEliteHealth(ratio, 1f);
        }

        private void OnGroggyChanged(float ratio)
        {
            if (IsOwner && _hud != null)
                _hud.SetEliteGroggy(ratio);
        }

        private void OnDrainingChanged(bool isDraining)
        {
            if (IsOwner && _hud != null)
                _hud.SetEliteGroggyDraining(isDraining);
        }

        // 재등장·체크포인트 복귀로 HP가 설정됐을 때. 살아 있으면 영역을 다시 쓰고, 죽은 상태로 복원되면 비운다
        private void OnHealthRestored(float ratio)
        {
            if (_health.IsDead)
                Release();
            else
                Claim();
        }

        // 드러나는 동안 상단 체력바를 숨기고, 다 드러나면 다시 띄운다
        public void SetHudHidden(bool hidden)
        {
            if (_hudHidden == hidden)
                return;

            _hudHidden = hidden;
            RefreshHidden();
        }

        // 엘리트 웨이브 등장 연출 동안 상단 체력바를 숨기고, 연출이 끝나면 다시 띄운다
        public void SetIntroHidden(bool hidden)
        {
            if (_introHidden == hidden)
                return;

            _introHidden = hidden;
            RefreshHidden();
        }

        private void RefreshHidden()
        {
            if (_hudHidden || _introHidden)
                Release();
            else if (_bound && isActiveAndEnabled && !_health.IsDead)
                Claim();
        }

        private void OnDied(EnemyHealth health)
        {
            Release();
        }
    }
}
