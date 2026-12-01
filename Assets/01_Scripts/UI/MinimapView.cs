using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace UI
{
    // 미리 구워 둔 지형 이미지(MinimapData)에서 플레이어 주변만 잘라 미니맵 칸에 보여준다.
    // 실행 중에는 카메라를 쓰지 않고 이미지의 표시 범위만 옮긴다.
    public class MinimapView : MonoBehaviour
    {
        [Header("연결")]
        [Tooltip("구워 둔 미니맵. 비어 있으면 임시 이미지를 그대로 둔다.")]
        [SerializeField] private MinimapData _data;

        [Tooltip("따라갈 대상. 비워 두면 PartyManager의 현재 캐릭터, 없으면 메인 카메라를 따라간다.")]
        [SerializeField] private Transform _target;

        [Tooltip("실제 미니맵이 켜지면 숨길 임시 이미지.")]
        [SerializeField] private GameObject _placeholder;

        [Tooltip("미니맵 중앙의 플레이어 방향 표시.")]
        [SerializeField] private RectTransform _playerMarker;

        [Header("나침반")]
        [Tooltip("지도와 별개로 카메라 방향을 따라 회전하는 가장 바깥 테두리.")]
        [SerializeField] private RectTransform _compassRing;

        [Tooltip("링이 돌아도 글자는 똑바로 보이도록 보정할 동서남북 표기.")]
        [SerializeField] private RectTransform[] _compassLabels;

        [Tooltip("비우면 메인 카메라 방향을 사용한다. 카메라가 없으면 플레이어 방향을 사용한다.")]
        [SerializeField] private Transform _compassReference;
        [Header("표시")]
        [Tooltip("미니맵 세로 방향으로 보이는 반경(m). 클수록 넓게 보인다.")]
        [SerializeField] private float _range = 45f;

        [SerializeField] private Color _tint = new Color(0.82f, 0.86f, 0.9f, 1f);

        [Header("표식")]
        [SerializeField] private Color _markerColor = Color.white;
        [SerializeField] private Color _enemyColor = new Color(1f, 0.48f, 0.58f, 1f);
        [SerializeField] private Color _npcColor = Color.white;
        [SerializeField] private Color _objectiveColor = new Color(0.72f, 0.55f, 0.92f, 1f);
        [SerializeField] private Color _fireStoneColor = new Color(1f, 0.55f, 0.2f, 1f);
        [SerializeField] private Color _lightningStoneColor = new Color(0.55f, 0.72f, 1f, 1f);
        [SerializeField, Min(2f)] private float _enemyMarkerSize = 13f;
        [SerializeField, Min(2f)] private float _npcMarkerSize = 12f;
        [SerializeField, Min(2f)] private float _objectiveMarkerSize = 14f;

        private RawImage _view;
        private PartyManager _party;
        private float _nextPartySearchTime;
        private RectTransform _markerLayer;
        private readonly Dictionary<ITargetable, MinimapIconGraphic> _enemies = new();
        private readonly Dictionary<MinimapMarker, MinimapIconGraphic> _markers = new();
        private readonly HashSet<ITargetable> _registeredEnemies = new();
        private readonly HashSet<MinimapMarker> _registeredMarkers = new();
        private readonly List<ITargetable> _removedEnemies = new();
        private readonly List<MinimapMarker> _removedMarkers = new();
        private float _nextEnemyScan;

        private void OnEnable()
        {
            if (_data == null || _data.Texture == null)
            {
                return;
            }

            GameObject viewObject = new GameObject("MinimapView_Baked", typeof(RectTransform));
            viewObject.layer = gameObject.layer;
            RectTransform viewRect = (RectTransform)viewObject.transform;
            viewRect.SetParent(transform, false);
            viewRect.anchorMin = Vector2.zero;
            viewRect.anchorMax = Vector2.one;
            viewRect.offsetMin = Vector2.zero;
            viewRect.offsetMax = Vector2.zero;
            viewRect.SetSiblingIndex(_placeholder != null ? _placeholder.transform.GetSiblingIndex() + 1 : 0);

            _view = viewObject.AddComponent<RawImage>();
            _view.texture = _data.Texture;
            _view.color = _tint;
            _view.raycastTarget = false;

            var markerObject = new GameObject("MinimapMarkers", typeof(RectTransform), typeof(RectMask2D));
            markerObject.layer = gameObject.layer;
            _markerLayer = (RectTransform)markerObject.transform;
            _markerLayer.SetParent(transform, false);
            _markerLayer.anchorMin = Vector2.zero;
            _markerLayer.anchorMax = Vector2.one;
            _markerLayer.offsetMin = Vector2.zero;
            _markerLayer.offsetMax = Vector2.zero;
            _markerLayer.SetSiblingIndex(_playerMarker != null && _playerMarker.parent == transform
                ? _playerMarker.GetSiblingIndex() : _view.transform.GetSiblingIndex() + 1);
            _nextEnemyScan = 0f;

            if (_placeholder != null)
            {
                _placeholder.SetActive(false);
            }

            if (_playerMarker != null)
            {
                _playerMarker.gameObject.SetActive(true);
            }
        }

        private void OnDisable()
        {
            if (_view == null)
            {
                return;
            }

            _view.gameObject.SetActive(false);
            Destroy(_view.gameObject);
            _view = null;

            if (_markerLayer != null)
            {
                _markerLayer.gameObject.SetActive(false);
                Destroy(_markerLayer.gameObject);
                _markerLayer = null;
            }

            _enemies.Clear();
            _markers.Clear();
            _registeredEnemies.Clear();
            _registeredMarkers.Clear();

            if (_placeholder != null)
            {
                _placeholder.SetActive(true);
            }

            if (_playerMarker != null)
            {
                _playerMarker.gameObject.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            UpdateCompass();

            if (_view == null)
            {
                return;
            }

            Transform target = ResolveTarget();
            Vector2 worldSize = _data.WorldSize;

            if (target == null || worldSize.x <= 0f || worldSize.y <= 0f)
            {
                _markerLayer.gameObject.SetActive(false);

                if (_playerMarker != null)
                {
                    _playerMarker.gameObject.SetActive(false);
                }

                return;
            }

            _markerLayer.gameObject.SetActive(true);

            Rect rect = ((RectTransform)transform).rect;
            float aspect = rect.height > 0f ? rect.width / rect.height : 1f;
            float range = Mathf.Max(1f, _range);
            Vector3 position = target.position;

            // 플레이어 위치를 이미지 안의 0~1 좌표로 바꾸고, 그 주변 범위만 보이게 한다.
            float centerU = (position.x - _data.WorldMin.x) / worldSize.x;
            float centerV = (position.z - _data.WorldMin.y) / worldSize.y;
            float sizeU = range * 2f * aspect / worldSize.x;
            float sizeV = range * 2f / worldSize.y;
            _view.uvRect = new Rect(centerU - sizeU * 0.5f, centerV - sizeV * 0.5f, sizeU, sizeV);

            if (_playerMarker != null)
            {
                _playerMarker.gameObject.SetActive(true);
                _playerMarker.anchoredPosition = Vector2.zero;
                _playerMarker.localEulerAngles = new Vector3(0f, 0f, -target.eulerAngles.y);
            }

            RefreshEnemies();
            UpdateEnemies(position, rect.size);
            UpdateMarkers(position, rect.size);
        }

        private void UpdateCompass()
        {
            if (_compassRing == null)
            {
                return;
            }

            Transform reference = _compassReference;
            if (reference == null)
            {
                Camera mainCamera = Camera.main;
                reference = mainCamera != null ? mainCamera.transform : ResolveTarget();
            }

            if (reference == null)
            {
                return;
            }

            float heading = reference.eulerAngles.y;
            _compassRing.localRotation = Quaternion.Euler(0f, 0f, heading);
            if (_compassLabels == null)
            {
                return;
            }

            foreach (RectTransform label in _compassLabels)
            {
                if (label != null)
                {
                    label.localRotation = Quaternion.Euler(0f, 0f, -heading);
                }
            }
        }
        private MinimapIconGraphic CreateIcon(string iconName, MinimapMarkerKind kind)
        {
            var iconObject = new GameObject(iconName, typeof(RectTransform), typeof(CanvasRenderer));
            iconObject.layer = gameObject.layer;
            iconObject.transform.SetParent(_markerLayer, false);
            MinimapIconGraphic icon = iconObject.AddComponent<MinimapIconGraphic>();
            icon.raycastTarget = false;
            icon.color = GetMarkerColor(kind);
            icon.SetKind(kind);
            return icon;
        }

        private void RefreshEnemies()
        {
            if (Time.unscaledTime < _nextEnemyScan)
            {
                return;
            }

            _nextEnemyScan = Time.unscaledTime + 0.25f;
            _registeredEnemies.Clear();

            foreach (ITargetable target in TargetRegistry.All)
            {
                if (!(target is Component component) || component == null)
                {
                    continue;
                }

                // 명시적인 NPC/목표 표식이 있으면 자동 적 표식과 중복시키지 않는다.
                if (!target.IsTargetable || component.GetComponentInParent<MinimapMarker>() != null)
                {
                    continue;
                }

                _registeredEnemies.Add(target);

                if (!_enemies.ContainsKey(target))
                {
                    _enemies.Add(target, CreateIcon("EnemyMarker", MinimapMarkerKind.Enemy));
                }
            }
        }

        private void UpdateEnemies(Vector3 center, Vector2 viewSize)
        {
            _removedEnemies.Clear();

            foreach (KeyValuePair<ITargetable, MinimapIconGraphic> pair in _enemies)
            {
                ITargetable enemy = pair.Key;

                if (!(enemy is Component component) || component == null || !component.gameObject.activeInHierarchy || !enemy.IsTargetable || !_registeredEnemies.Contains(enemy))
                {
                    RemoveIcon(pair.Value);
                    _removedEnemies.Add(enemy);
                    continue;
                }

                pair.Value.color = GetMarkerColor(MinimapMarkerKind.Enemy);
                UpdateIcon(pair.Value, component.transform.position, center, viewSize, _enemyMarkerSize);
            }

            foreach (ITargetable enemy in _removedEnemies)
            {
                _enemies.Remove(enemy);
            }
        }

        private void UpdateMarkers(Vector3 center, Vector2 viewSize)
        {
            _registeredMarkers.Clear();

            foreach (MinimapMarker marker in MinimapMarker.All)
            {
                if (marker == null)
                {
                    continue;
                }

                _registeredMarkers.Add(marker);

                if (!_markers.TryGetValue(marker, out MinimapIconGraphic icon))
                {
                    icon = CreateIcon("WorldMarker", marker.Kind);
                    _markers.Add(marker, icon);
                }

                icon.SetKind(marker.Kind);
                icon.color = marker.HasColor ? marker.Color : GetMarkerColor(marker.Kind);

                if (!marker.IsVisible)
                {
                    icon.gameObject.SetActive(false);
                    continue;
                }

                float size = marker.Kind == MinimapMarkerKind.Enemy ? _enemyMarkerSize
                    : marker.Kind == MinimapMarkerKind.Npc ? _npcMarkerSize : _objectiveMarkerSize;
                UpdateIcon(icon, marker.Position, center, viewSize, size);
            }

            _removedMarkers.Clear();

            foreach (KeyValuePair<MinimapMarker, MinimapIconGraphic> pair in _markers)
            {
                if (pair.Key == null || !_registeredMarkers.Contains(pair.Key))
                {
                    RemoveIcon(pair.Value);
                    _removedMarkers.Add(pair.Key);
                }
            }

            foreach (MinimapMarker marker in _removedMarkers)
            {
                _markers.Remove(marker);
            }
        }

        private void UpdateIcon(MinimapIconGraphic icon, Vector3 position, Vector3 center, Vector2 viewSize, float size)
        {
            Vector2 local = MinimapProjection.WorldToLocal(position, center, viewSize, _range);
            bool visible = MinimapProjection.IsInside(local, viewSize, size);
            icon.gameObject.SetActive(visible);

            if (visible)
            {
                icon.rectTransform.anchoredPosition = local;
                icon.rectTransform.sizeDelta = new Vector2(size, size);

            }
        }

        private Color GetMarkerColor(MinimapMarkerKind kind)
        {
            if (kind == MinimapMarkerKind.FireStone) return _fireStoneColor * _markerColor;
            if (kind == MinimapMarkerKind.LightningStone) return _lightningStoneColor * _markerColor;
            Color tint = kind == MinimapMarkerKind.Enemy ? _enemyColor
                : kind == MinimapMarkerKind.Objective ? _objectiveColor : _npcColor;
            return tint * _markerColor;
        }

        private static void RemoveIcon(MinimapIconGraphic icon)
        {
            if (icon != null)
            {
                icon.gameObject.SetActive(false);
                Destroy(icon.gameObject);
            }
        }

        private Transform ResolveTarget()
        {
            if (_target != null)
            {
                return _target;
            }

            if (_party == null && Time.unscaledTime >= _nextPartySearchTime)
            {
                _party = FindFirstObjectByType<PartyManager>();
                _nextPartySearchTime = Time.unscaledTime + 1f;
            }

            if (_party != null && _party.Current != null)
            {
                return _party.Current.Transform;
            }

            Camera mainCamera = Camera.main;

            return mainCamera != null ? mainCamera.transform : null;
        }
    }
}
