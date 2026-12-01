using UnityEngine;
using UnityEngine.InputSystem;

namespace UI
{
    // 마력석 임시 오브젝트. 진짜 마력석(안광희 담당)이 생기기 전까지 튜토리얼 흐름을 확인하는 용도.
    // 가까이에서 F를 누르면 주운 것으로 보고 TutorialFlow.Report(ReportKey)를 부른 뒤 사라진다.
    // 진짜 마력석으로 바꿀 때는 그쪽 상호작용 코드에서 같은 Report만 부르면 튜토리얼은 그대로 이어진다.
    // 미니맵에는 색(빨강 = 불, 파랑 = 번개)으로 표시한다.
    public class TutorialManaStone : MonoBehaviour
    {
        public enum StoneColor
        {
            Red,
            Blue,
        }

        [SerializeField] private StoneColor _color = StoneColor.Red;
        [Tooltip("끄면 줍지 못하고 위치(미니맵 색 표시)만 알려 준다. 속성 기믹 근처에 둔 마력석용")]
        [SerializeField] private bool _pickable = true;
        [SerializeField] private string _reportKey = "ManaStoneTaken";
        [SerializeField] private Key _interactKey = Key.F;
        [SerializeField, Min(0.5f)] private float _range = 3f;
        [SerializeField] private float _spinSpeed = 60f; // 초당 회전 각도
        [SerializeField] private float _bobHeight = 0.15f;

        private static readonly Color s_red = new(1f, 0.35f, 0.35f, 1f);
        private static readonly Color s_blue = new(0.4f, 0.7f, 1f, 1f);

        private PartyManager _party;
        private TutorialFlow _flow;
        private Vector3 _basePosition;

        public StoneColor Kind => _color;

        private void Awake()
        {
            _party = FindFirstObjectByType<PartyManager>();
            _flow = FindFirstObjectByType<TutorialFlow>();
            _basePosition = transform.position;

            Color tint = _color == StoneColor.Red ? s_red : s_blue;
            if (TryGetComponent(out Renderer stoneRenderer)) stoneRenderer.material.color = tint;

            if (!TryGetComponent(out MinimapMarker marker)) marker = gameObject.AddComponent<MinimapMarker>();
            // 진짜 마력석(ElementStone)과 같은 미니맵 아이콘을 쓴다
            marker.SetKind(_color == StoneColor.Red ? MinimapMarkerKind.FireStone : MinimapMarkerKind.LightningStone);
        }

        private void Update()
        {
            transform.position = _basePosition + Vector3.up * (Mathf.Sin(Time.unscaledTime * 2f) * _bobHeight);
            transform.Rotate(Vector3.up, _spinSpeed * Time.unscaledDeltaTime, Space.World);

            if (!_pickable || _flow == null || !_flow.IsWaitingFor(_reportKey)
                || _flow.LastDialogueInputFrame == Time.frameCount || PlayerTime.RewardPaused || GamePause.IsPaused
                || CursorManager.Instance?.IsUiOpen == true
                || Keyboard.current == null || !Keyboard.current[_interactKey].wasPressedThisFrame || !IsPlayerNear()) return;

            _flow.Report(_reportKey);
            gameObject.SetActive(false);
        }

        private bool IsPlayerNear()
        {
            if (_party == null || _party.Current == null) return false;
            Vector3 delta = _party.Current.Transform.position - _basePosition;
            delta.y = 0f;
            return delta.sqrMagnitude <= _range * _range;
        }
    }
}
