using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 가까운 속성 기믹 오브젝트 위에 "휠 클릭으로 고정할 수 있다"는 표시를 띄운다.
    // 모양은 실제 고정 아이콘(대리 고정 이펙트의 조준 원 + 화살표 그림)을 그대로 쓰고, 흐리게 숨 쉬듯 깜빡인다.
    // 화면 위(UI)에 그려서 벽·깃발 같은 물체에 가리지 않는다.
    // 이미 고정 중이거나, 화면 밖이거나, 멀면 숨긴다. 시간이 멈춘 동안(대화·보상·일시정지)에도 숨긴다.
    public class ElementLockHintView : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float _showRange = 15f;           // 이 거리 안에서만 표시 (m). 휠 클릭 고정 거리와 맞춤
        [SerializeField, Min(8f)] private float _iconSize = 96f;            // px (1920x1080 기준)
        [SerializeField, Range(0.05f, 1f)] private float _alpha = 0.9f;     // 깜빡일 때 가장 밝은 정도
        [SerializeField, Min(0f)] private float _pulseSpeed = 2.5f;

        // 기믹을 충전하는 속성에 맞춘 색: 불(부장) 주황, 번개(대리) 하늘색
        private static readonly Color s_fireRing = new Color(1f, 0.52f, 0.22f, 1f);
        private static readonly Color s_fireArrow = new Color(1f, 0.82f, 0.55f, 1f);
        private static readonly Color s_lightningRing = new Color(0.45f, 0.78f, 1f, 1f);
        private static readonly Color s_lightningArrow = new Color(0.8f, 0.93f, 1f, 1f);

        private RectTransform _canvasRect;
        private RectTransform _root;
        private RawImage _ring;
        private RawImage _arrows;
        private PartyManager _party;
        private PlayerATarget _targetA;
        private PlayerBLockOn _targetB;

        private void Awake()
        {
            var canvasObject = new GameObject("ElementLockHintCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var group = canvasObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            _canvasRect = (RectTransform)canvasObject.transform;

            _root = NewRect("Hint", _canvasRect, new Vector2(_iconSize, _iconSize));
            _root.anchorMin = _root.anchorMax = Vector2.zero;

            LockIconTextures.Find(out Texture ring, out Texture arrows);
            _arrows = NewImage("Arrows", _root, arrows, _iconSize * 1.25f);
            _ring = NewImage("Ring", _root, ring, _iconSize);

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

        private static RawImage NewImage(string name, Transform parent, Texture texture, float size)
        {
            RectTransform rect = NewRect(name, parent, new Vector2(size, size));
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            image.enabled = texture != null;
            return image;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            ElementSourceTargetable target = cam != null && !ShouldHide() ? FindNearest(cam) : null;

            if (target == null)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            Vector3 viewport = cam.WorldToViewportPoint(target.AimPosition);
            Vector2 size = _canvasRect.rect.size;
            _root.anchoredPosition = new Vector2(viewport.x * size.x, viewport.y * size.y);

            // 숨 쉬듯 밝기와 크기가 살짝 변한다. 화살표는 천천히 돈다
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * _pulseSpeed);
            float alpha = _alpha * Mathf.Lerp(0.55f, 1f, pulse);
            Color ring = target.NeedsFire ? s_fireRing : s_lightningRing;
            Color arrow = target.NeedsFire ? s_fireArrow : s_lightningArrow;
            _ring.color = new Color(ring.r, ring.g, ring.b, alpha);
            _arrows.color = new Color(arrow.r, arrow.g, arrow.b, alpha * 0.8f);
            _root.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.05f, pulse);
            _arrows.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -Time.unscaledTime * 40f);

            _root.gameObject.SetActive(true);
        }

        // 사거리 안, 화면 안, 아직 고정하지 않은 기믹 중 가장 가까운 것
        private ElementSourceTargetable FindNearest(Camera cam)
        {
            Vector3 player = PlayerPosition(cam);
            ITargetable locked = CurrentLock();
            ElementSourceTargetable best = null;
            float bestSqr = _showRange * _showRange;

            foreach (ITargetable candidate in TargetRegistry.All)
            {
                if (!(candidate is ElementSourceTargetable source) || !source.IsTargetable || ReferenceEquals(candidate, locked))
                {
                    continue;
                }

                float sqr = (source.AimPosition - player).sqrMagnitude;

                if (sqr > bestSqr)
                {
                    continue;
                }

                Vector3 viewport = cam.WorldToViewportPoint(source.AimPosition);

                if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
                {
                    continue;
                }

                bestSqr = sqr;
                best = source;
            }

            return best;
        }

        // 조작 중인 캐릭터가 고정한 대상
        private ITargetable CurrentLock()
        {
            if (_targetA == null)
            {
                _targetA = FindFirstObjectByType<PlayerATarget>(FindObjectsInactive.Include);
            }

            if (_targetB == null)
            {
                _targetB = FindFirstObjectByType<PlayerBLockOn>(FindObjectsInactive.Include);
            }

            if (_targetA != null && _targetA.isActiveAndEnabled && _targetA.HasTarget)
            {
                return _targetA.Current;
            }

            if (_targetB != null && _targetB.isActiveAndEnabled && _targetB.HasTarget)
            {
                return _targetB.Current;
            }

            return null;
        }

        private static bool ShouldHide()
        {
            if (Time.timeScale <= 0f || GamePause.IsPaused || GamePause.IsPartyDefeated)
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
