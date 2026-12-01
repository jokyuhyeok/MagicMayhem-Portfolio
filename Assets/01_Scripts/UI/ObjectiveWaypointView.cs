using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 미니맵의 "다음 목표"를 실제 화면에도 띄운다.
    //   목표가 화면 안에 있으면: 목표 위에 목표 아이콘 + 남은 거리(m)
    //   화면 밖이거나 카메라 뒤에 있으면: 화면 가장자리에 붙고 화살표로 방향을 알려 준다
    // 목표 순서: 튜토리얼 이동 지점처럼 따로 켜진 목표 표식 → 보상을 기다리는 처리반 NPC → MinimapObjectiveTracker의 다음 웨이브 지점.
    // 보상창·대화·일시정지처럼 시간이 멈춘 동안과 목표 근처에서는 숨긴다.
    public class ObjectiveWaypointView : MonoBehaviour
    {
        [SerializeField] private MinimapObjectiveTracker _tracker;

        [Header("표시")]
        [SerializeField] private Color _color = new Color(0.78f, 0.62f, 0.98f, 1f);
        [SerializeField, Min(8f)] private float _iconSize = 44f;
        [SerializeField, Min(0f)] private float _heightOffset = 2.5f;   // 목표 지점 위로 띄울 높이 (m)
        [SerializeField, Min(0f)] private float _edgeMargin = 80f;      // 화면 가장자리에서 띄울 거리 (px, 1920x1080 기준)
        [SerializeField, Min(0f)] private float _bottomMargin = 300f;   // 아래쪽은 캐릭터 카드·스킬 슬롯 위까지만 내려온다 (px)
        [SerializeField, Min(0f)] private float _hideWithin = 4f;       // 이보다 가까우면 숨긴다 (m)
        [SerializeField] private int _sortingOrder = 5;

        private Canvas _canvas;
        private RectTransform _canvasRect;
        private RectTransform _root;
        private RectTransform _arrow;
        private TMP_Text _distance;
        private CanvasGroup _group;
        private PartyManager _party;
        private RewardNpc[] _npcs;
        private float _nextNpcScan;

        private void Awake()
        {
            if (_tracker == null)
            {
                _tracker = GetComponent<MinimapObjectiveTracker>();
            }

            Build();
        }

        private void Build()
        {
            var canvasObject = new GameObject("ObjectiveWaypointCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = _sortingOrder;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _canvasRect = (RectTransform)canvasObject.transform;
            _group = canvasObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;

            _root = NewRect("Waypoint", _canvasRect, new Vector2(_iconSize * 3f, _iconSize * 2.2f));
            _root.anchorMin = _root.anchorMax = Vector2.zero;

            // 화면 밖일 때 방향을 가리키는 화살표 (아이콘 바깥쪽)
            _arrow = NewRect("Arrow", _root, new Vector2(_iconSize * 0.7f, _iconSize * 0.7f));
            var arrowIcon = _arrow.gameObject.AddComponent<WaypointArrowGraphic>();
            arrowIcon.color = new Color(_color.r, _color.g, _color.b, 0.85f);
            arrowIcon.raycastTarget = false;

            var icon = NewRect("Icon", _root, new Vector2(_iconSize, _iconSize));
            var iconGraphic = icon.gameObject.AddComponent<MinimapIconGraphic>();
            iconGraphic.SetKind(MinimapMarkerKind.Objective);
            iconGraphic.color = _color;
            iconGraphic.raycastTarget = false;

            var label = NewRect("Distance", _root, new Vector2(_iconSize * 3f, _iconSize * 0.7f));
            label.anchoredPosition = new Vector2(0f, _iconSize * 0.85f);
            _distance = label.gameObject.AddComponent<TextMeshProUGUI>();
            _distance.alignment = TextAlignmentOptions.Center;
            _distance.fontSize = 26f;
            _distance.color = Color.white;
            _distance.raycastTarget = false;
            _distance.outlineWidth = 0.2f;
            _distance.outlineColor = new Color32(30, 18, 48, 220);
            TMP_FontAsset font = FindHudFont();

            if (font != null)
            {
                _distance.font = font;
            }

            _root.gameObject.SetActive(false);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            return rect;
        }

        // HUD와 같은 글꼴을 쓴다 (없으면 TMP 기본 글꼴)
        private static TMP_FontAsset FindHudFont()
        {
            foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (text.font != null && text.font.name.Contains("A2Z"))
                {
                    return text.font;
                }
            }

            return TMP_Settings.defaultFontAsset;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;

            if (cam == null || !TryGetTarget(out Vector3 target) || ShouldHide())
            {
                _root.gameObject.SetActive(false);
                return;
            }

            Vector3 player = PlayerPosition(cam);
            Vector3 flat = target - player;
            flat.y = 0f;
            float meters = flat.magnitude;

            if (meters < _hideWithin)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            _root.gameObject.SetActive(true);
            _distance.text = $"{Mathf.RoundToInt(meters)} m";

            Vector3 viewport = cam.WorldToViewportPoint(target + Vector3.up * _heightOffset);
            bool behind = viewport.z < 0f;

            if (behind)
            {
                // 카메라 뒤에 있으면 화면 좌표가 뒤집혀 나오므로 되돌린다
                viewport.x = 1f - viewport.x;
                viewport.y = 1f - viewport.y;
            }

            Vector2 size = _canvasRect.rect.size;
            Vector2 screen = new Vector2(viewport.x * size.x, viewport.y * size.y);
            Rect safe = new Rect(_edgeMargin, _bottomMargin, size.x - _edgeMargin * 2f, size.y - _edgeMargin - _bottomMargin);
            bool onScreen = !behind && safe.Contains(screen);

            if (onScreen)
            {
                _root.anchoredPosition = screen;
                _arrow.gameObject.SetActive(false);
                return;
            }

            // 화면 중앙에서 목표 방향으로 가장자리까지 밀어낸다
            Vector2 center = safe.center;
            Vector2 dir = screen - center;

            if (behind || dir.sqrMagnitude < 1f)
            {
                // 뒤에 있으면 아래쪽 가장자리로
                dir = new Vector2(dir.x, -Mathf.Abs(dir.y) - 1f);
            }

            float scale = Mathf.Min(
                Mathf.Abs(dir.x) > 0.001f ? (safe.width * 0.5f) / Mathf.Abs(dir.x) : float.MaxValue,
                Mathf.Abs(dir.y) > 0.001f ? (safe.height * 0.5f) / Mathf.Abs(dir.y) : float.MaxValue);
            _root.anchoredPosition = center + dir * scale;

            Vector2 normal = dir.normalized;
            _arrow.gameObject.SetActive(true);
            _arrow.anchoredPosition = normal * _iconSize * 0.95f;
            _arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg - 90f);
        }

        // 따로 켜진 목표 표식(튜토리얼 이동 지점 등)이 있으면 우선, 없으면 다음 웨이브 지점
        private bool TryGetTarget(out Vector3 target)
        {
            MinimapMarker trackerMarker = _tracker != null ? _tracker.Marker : null;

            foreach (MinimapMarker marker in MinimapMarker.All)
            {
                if (marker != null && marker != trackerMarker && marker.Kind == MinimapMarkerKind.Objective && marker.IsVisible)
                {
                    target = marker.Position;
                    return true;
                }
            }

            // 보상을 받지 않은 처리반 NPC가 있으면 다음 웨이브보다 먼저 가리킨다
            RewardNpc npc = FindClaimableNpc();

            if (npc != null)
            {
                target = npc.transform.position;
                return true;
            }

            if (_tracker != null && _tracker.HasTarget)
            {
                target = _tracker.TargetPosition;
                return true;
            }

            target = default;
            return false;
        }

        private RewardNpc FindClaimableNpc()
        {
            if (Time.unscaledTime >= _nextNpcScan)
            {
                _nextNpcScan = Time.unscaledTime + 0.5f;
                _npcs = FindObjectsByType<RewardNpc>(FindObjectsSortMode.None);
            }

            if (_npcs == null)
            {
                return null;
            }

            foreach (RewardNpc npc in _npcs)
            {
                if (npc != null && npc.isActiveAndEnabled && npc.CanClaimReward)
                {
                    return npc;
                }
            }

            return null;
        }

        private static bool ShouldHide()
        {
            if (Time.timeScale <= 0f || GamePause.IsPaused || GamePause.IsPartyDefeated)
            {
                return true;
            }

            // 보스를 쓰러뜨린 뒤 연출과 엔딩 장면에는 깨지 않은 웨이브가 남아 있어도 표시하지 않는다
            if (BossDefeatSequence.IsPlaying || EndingView.IsShowing)
            {
                return true;
            }

            return CursorManager.Instance != null && CursorManager.Instance.IsUiOpen;
        }

        private Vector3 PlayerPosition(Camera cam)
        {
            if (_party == null)
            {
                _party = FindFirstObjectByType<PartyManager>();
            }

            if (_party != null && _party.Current != null && _party.Current.Transform != null)
            {
                return _party.Current.Transform.position;
            }

            return cam.transform.position;
        }
    }
}

namespace UI
{
    // 화면 가장자리 목표 표식의 방향 화살표 (위쪽을 가리키는 삼각형)
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class WaypointArrowGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            mesh.AddVert(new Vector3(r.center.x, r.yMax), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
        }
    }
}
