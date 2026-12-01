using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Common
{
    // 작은 UI 연출 모음. 일시정지 중에도 움직이도록 unscaled 시간을 쓴다.
    //  PopIn  : 0에서 커지며 살짝 넘쳤다가 제자리 (새 아이콘 등장)
    //  Punch  : 순간 커졌다가 탄력 있게 복귀 (확정·강조)
    //  Ghost  : 같은 그림의 복제가 커지며 사라짐 (터지는 빛)
    public class UIFx : MonoBehaviour
    {
        private Vector3 _baseScale;
        private Coroutine _scaleRoutine;

        private static UIFx On(Component target)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return null;
            if (!target.TryGetComponent(out UIFx fx))
            {
                fx = target.gameObject.AddComponent<UIFx>();
                fx._baseScale = target.transform.localScale;
            }
            return fx;
        }

        public static void PopIn(RectTransform target, float delay = 0f, float overshoot = 1.25f, float duration = 0.4f)
        {
            var fx = On(target);
            if (fx == null) return;
            fx.RunScale(fx.PopRoutine(delay, overshoot, duration));
        }

        public static void Punch(RectTransform target, float amount = 0.22f, float duration = 0.45f)
        {
            var fx = On(target);
            if (fx == null) return;
            fx.RunScale(fx.PunchRoutine(amount, duration));
        }

        public static void Ghost(Graphic source, Color color, float toScale = 1.9f, float duration = 0.5f)
        {
            if (source == null || !source.gameObject.activeInHierarchy) return;
            var src = (RectTransform)source.transform;
            // 레이아웃 그룹 안이면 방금 생긴 원본의 자리를 먼저 확정한다
            if (src.parent != null && src.parent.TryGetComponent(out LayoutGroup _))
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)src.parent);
            var go = new GameObject("FxGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)go.transform;
            rect.SetParent(src.parent, false);
            rect.SetSiblingIndex(src.GetSiblingIndex() + 1);
            rect.anchorMin = src.anchorMin;
            rect.anchorMax = src.anchorMax;
            rect.pivot = src.pivot;
            rect.anchoredPosition = src.anchoredPosition;
            rect.sizeDelta = src.sizeDelta;
            rect.localRotation = src.localRotation;
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            if (source is Image srcImage)
            {
                image.sprite = srcImage.sprite;
                image.type = srcImage.type == Image.Type.Filled ? Image.Type.Simple : srcImage.type;
                image.preserveAspect = srcImage.preserveAspect;
            }
            image.color = color;
            var runner = go.AddComponent<UIFx>();
            runner._baseScale = src.localScale;
            runner.StartCoroutine(runner.GhostRoutine(image, color, toScale, duration));
        }

        private void RunScale(IEnumerator routine)
        {
            if (_scaleRoutine != null) StopCoroutine(_scaleRoutine);
            _scaleRoutine = StartCoroutine(routine);
        }

        private void OnDisable()
        {
            _scaleRoutine = null;
            if (_baseScale != Vector3.zero) transform.localScale = _baseScale;
        }

        private IEnumerator PopRoutine(float delay, float overshoot, float duration)
        {
            transform.localScale = Vector3.zero;
            for (float t = 0f; t < delay; t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float p = t / duration;
                // 0 → overshoot (앞 45%) → 1
                float s = p < 0.45f ? Mathf.Lerp(0f, overshoot, Ease(p / 0.45f)) : Mathf.Lerp(overshoot, 1f, Ease((p - 0.45f) / 0.55f));
                transform.localScale = _baseScale * s;
                yield return null;
            }
            transform.localScale = _baseScale;
            _scaleRoutine = null;
        }

        private IEnumerator PunchRoutine(float amount, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float p = t / duration;
                // 감쇠 진동
                float s = 1f + amount * Mathf.Exp(-6f * p) * Mathf.Cos(p * Mathf.PI * 3f);
                transform.localScale = _baseScale * s;
                yield return null;
            }
            transform.localScale = _baseScale;
            _scaleRoutine = null;
        }

        private IEnumerator GhostRoutine(Image image, Color color, float toScale, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float p = t / duration;
                transform.localScale = _baseScale * Mathf.Lerp(1f, toScale, 1f - (1f - p) * (1f - p));
                Color c = color;
                c.a = color.a * (1f - p);
                image.color = c;
                yield return null;
            }
            Destroy(gameObject);
        }

        private static float Ease(float t) => 1f - (1f - t) * (1f - t);
    }
}
