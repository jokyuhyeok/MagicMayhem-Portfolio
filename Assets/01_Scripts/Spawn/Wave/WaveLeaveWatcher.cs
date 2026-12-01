using UnityEngine;

namespace Spawn.Wave
{
    // 전투 중 플레이어가 웨이브 중심(WaveLocation)에서 너무 멀어지면 경고하고, 카운트가 끝나면 전투를 종료(AbortRun)한다.
    // 투명벽을 스킬로 넘어가 돌아오지 못하는 경우를 막는 안전망이다. WaveController와 같은 오브젝트에 붙인다.
    public class WaveLeaveWatcher : MonoBehaviour
    {
        [SerializeField] private WaveController _waves;
        [SerializeField] private PartyManager _party;
        [SerializeField] private WaveLeaveWarningView _warning;

        [Header("이탈 기준")]
        [Tooltip("WaveLocation에서 이 거리(m, 높이 제외)를 넘으면 경고가 시작됩니다. 임시값이므로 웨이브 전투 범위에 맞게 조정하세요.")]
        [SerializeField, Min(1f)] private float _leaveRadius = 40f;
        [Tooltip("복귀로 인정하는 여유 거리. 경계에서 경고가 깜빡이지 않게 반경보다 이만큼 안쪽으로 들어와야 취소됩니다.")]
        [SerializeField, Min(0f)] private float _returnMargin = 1f;
        [SerializeField, Min(1)] private int _countdownSeconds = 10;

        [Header("종료 안내")]
        [SerializeField] private string _abortReason = "전투 구역을 이탈해 전투가 종료되었습니다";

        private float _remaining;
        private bool _warningOn;

        public float LeaveRadius => _leaveRadius;

        private void Awake()
        {
            if (_waves == null) _waves = GetComponent<WaveController>();
            if (_party == null) _party = FindFirstObjectByType<PartyManager>();
            if (_waves == null || _party == null || _warning == null)
            {
                Debug.LogError("[WaveLeave] WaveController / PartyManager / 경고 UI 연결이 필요함", this);
                enabled = false;
            }
        }

        private void Update()
        {
            WavePoint wave = _waves.ActiveWave;
            Transform center = wave != null ? wave.Center : null;
            IPartyMember member = _party.Current;

            // 전투 중이 아니거나, 기준점이 없거나, 사망 연출 중이면 감시하지 않음
            if (center == null || member == null || _waves.BlockActivation)
            {
                Clear();
                return;
            }

            Vector3 offset = member.Transform.position - center.position;
            offset.y = 0f;
            float distance = offset.magnitude;

            if (!_warningOn)
            {
                if (distance <= _leaveRadius) return;
                _warningOn = true;
                _remaining = _countdownSeconds;
            }
            else if (distance <= _leaveRadius - _returnMargin)
            {
                Clear();
                return;
            }

            _remaining -= Time.deltaTime; // timeScale 0(보상 창, 일시정지)이면 카운트도 멈춤
            if (_remaining <= 0f)
            {
                Clear();
                _waves.AbortReason = _abortReason;
                wave.AbortRun();
                return;
            }

            _warning.Show(Mathf.CeilToInt(_remaining));
        }

        private void Clear()
        {
            if (!_warningOn) return;
            _warningOn = false;
            _warning.Hide();
        }

        private void OnDisable()
        {
            Clear();
        }
    }
}
