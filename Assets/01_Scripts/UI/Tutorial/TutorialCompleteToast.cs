using System.Collections;
using UnityEngine;

namespace UI
{
    // 튜토리얼 목표 완료 시 안내 말풍선 자리에 알림을 띄운다.
    public class TutorialCompleteToast : MonoBehaviour
    {
        private const string PrefabPath = "TutorialCompleteToast";
        private static TutorialCompleteToast s_instance;

        [SerializeField] private RectTransform _rect;
        [SerializeField] private CanvasGroup _group;

        private Vector2 _position;
        private Coroutine _routine;

        private void Awake()
        {
            _position = _rect.anchoredPosition;
        }

        public static void Play()
        {
            AudioManager.Play(SoundKey.UiTutorialComplete);
            if (s_instance == null)
            {
                GameObject prefab = Resources.Load<GameObject>(PrefabPath);
                if (prefab == null)
                {
                    Debug.LogError($"Missing tutorial completion UI: {PrefabPath}");
                    return;
                }

                GameObject instance = Instantiate(prefab);
                DontDestroyOnLoad(instance);
                s_instance = instance.GetComponent<TutorialCompleteToast>();
            }

            s_instance.Restart();
        }

        private void Restart()
        {
            gameObject.SetActive(true);
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            const float PopDuration = 0.25f;
            const float HoldDuration = 0.55f;
            const float FadeDuration = 0.35f;
            for (float t = 0f; t < PopDuration + HoldDuration + FadeDuration; t += Time.unscaledDeltaTime)
            {
                float scale = t < PopDuration ? BackOut(t / PopDuration) : 1f;
                float alpha = t < PopDuration ? Mathf.Clamp01(t / (PopDuration * 0.5f)) : t < PopDuration + HoldDuration ? 1f : 1f - (t - PopDuration - HoldDuration) / FadeDuration;
                float rise = t < PopDuration + HoldDuration ? 0f : (t - PopDuration - HoldDuration) / FadeDuration * 30f;
                _rect.localScale = Vector3.one * scale;
                _rect.anchoredPosition = _position + new Vector2(0f, rise);
                _group.alpha = alpha;
                yield return null;
            }
            _routine = null;
            gameObject.SetActive(false);
        }

        private static float BackOut(float t)
        {
            const float Overshoot = 2.2f;
            t -= 1f;
            return t * t * ((Overshoot + 1f) * t + Overshoot) + 1f;
        }
    }
}
