using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Common
{
    // 빛이 왼쪽부터 대상을 채워 덮은 뒤 걷히면서 내용을 공개하는 공용 UI 연출
    public class UIRevealEffect : MonoBehaviour
    {
        private const int EdgeSoftness = 80; // 빛이 채워지는 앞쪽 경계를 부드럽게 함

        [Header("References")]
        [SerializeField] private RectMask2D _fill; // 오른쪽 여백을 줄여 빛이 왼쪽부터 채워지게 함
        [SerializeField] private RawImage _light;
        [SerializeField] private RectTransform _shine;
        [SerializeField] private Image _frameGlow;

        private Texture2D _lightTexture;
        private Color[] _pixels; // 재생마다 새로 만들지 않고 다시 씀

        // 연출 구간별 시간. 사용하는 쪽이 Inspector에서 정해 넘겨줌
        [Serializable]
        public class Timing
        {
            [Min(0)] public float Fill = 0.25f;
            [Min(0)] public float Hold = 0.05f;
            [Min(0)] public float Reveal = 0.4f;
        }

        // 빛이 대상을 다 덮은 순간 onCovered를 불러, 내용이 바뀌거나 나타나는 모습이 보이지 않게 함
        public async UniTask PlayAsync(Gradient gradient, Timing timing, Action onCovered, CancellationToken token, bool prism = false)
        {
            float width = _fill.rectTransform.rect.width;
            Color glow = gradient.Evaluate(0.5f);

            // 마스크 양끝을 softness만큼 대상 밖으로 빼서, 다 채웠을 때 가장자리까지 빈틈없이 덮게 함
            ApplyGradient(gradient, prism);
            _fill.softness = new Vector2Int(EdgeSoftness, 0);
            _fill.padding = new Vector4(-EdgeSoftness, 0, width + EdgeSoftness, 0);
            _light.color = Color.white;
            _shine.anchoredPosition = new Vector2(-width, 0);
            SetAlpha(_frameGlow, glow, 0);
            gameObject.SetActive(true);
            _frameGlow.gameObject.SetActive(true);

            await TweenAsync(timing.Fill, k =>
            {
                float eased = 1 - (1 - k) * (1 - k);
                _fill.padding = new Vector4(-EdgeSoftness, 0, Mathf.Lerp(width + EdgeSoftness, -EdgeSoftness, eased), 0);
                SetAlpha(_frameGlow, glow, eased);
            }, token);

            onCovered?.Invoke();
            await UniTask.Delay(TimeSpan.FromSeconds(timing.Hold), true, cancellationToken: token);

            await TweenAsync(timing.Reveal, k =>
            {
                _light.color = new Color(1, 1, 1, 1 - k);
                _shine.anchoredPosition = new Vector2(Mathf.Lerp(-width, width, k), 0);
                SetAlpha(_frameGlow, glow, 1 - k);
            }, token);

            Stop();
        }

        // 연출이 도중에 취소돼도 빛이 내용을 가린 채 남지 않게 끔
        public void Stop()
        {
            gameObject.SetActive(false);
            _frameGlow.gameObject.SetActive(false);
        }

        // 일시정지 중에도 재생되도록 unscaled 시간으로 0 → 1 진행도를 넘겨줌
        public static async UniTask TweenAsync(float duration, Action<float> step, CancellationToken token)
        {
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                step(t / duration);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            step(1);
        }

        private static void SetAlpha(Image image, Color color, float alpha)
        {
            color.a = alpha;
            image.color = color;
        }

        // 인스펙터에서 고친 그라데이션이 바로 반영되도록 재생마다 같은 텍스처에 다시 그림
        private void ApplyGradient(Gradient gradient, bool prism)
        {
            const int Size = 128;
            if (_lightTexture == null)
            {
                _lightTexture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                _light.texture = _lightTexture;
                _pixels = new Color[Size * Size];
            }

            for (int y = 0; y < Size; y++)
            {
                float height = y / (Size - 1f);
                Color left = Color.Lerp(gradient.Evaluate(1f), gradient.Evaluate(0.2f), height);
                Color right = Color.Lerp(gradient.Evaluate(0.5f), gradient.Evaluate(0f), height);
                for (int x = 0; x < Size; x++)
                {
                    float width = x / (Size - 1f);
                    Color color = prism ? Color.Lerp(left, right, width) : gradient.Evaluate(width);
                    _pixels[y * Size + x] = color;
                }
            }

            // 픽셀을 한 번에 넣어 SetPixel 16,384번 호출을 1번으로 줄임
            _lightTexture.SetPixels(_pixels);
            _lightTexture.Apply();
        }

        private void OnDestroy()
        {
            if (_lightTexture != null)
            {
                Destroy(_lightTexture);
            }
        }
    }
}
