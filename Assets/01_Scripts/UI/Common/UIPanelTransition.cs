using System.Collections;
using UnityEngine;

namespace UI.Common
{
    // 창(_root)을 켜고 끌 때 가운데 창(Panel)이 살짝 커지며 나타나고, 줄어들며 사라지게 한다.
    // 켜기는 SetActive(true)만으로도 동작하고(OnEnable), 끄기는 Hide()를 불러야 연출 뒤에 꺼진다.
    // 일시정지 중에도 움직이도록 unscaled 시간을 쓴다.
    [DisallowMultipleComponent]
    public class UIPanelTransition : MonoBehaviour
    {
        [Tooltip("커지고 줄어들 창. 비우면 'Panel'이라는 자식을 찾는다")]
        [SerializeField] private RectTransform _panel;
        [SerializeField, Min(0.01f)] private float _openDuration = 0.28f;
        [SerializeField, Min(0.01f)] private float _closeDuration = 0.12f;
        [SerializeField] private float _startScale = 0.9f;
        [Tooltip("버튼(UIButtonJuice)이 차례로 튀어나오는 간격")]
        [SerializeField, Min(0f)] private float _buttonStagger = 0.045f;

        private CanvasGroup _group;
        private Coroutine _routine;
        private Vector3 _baseScale = Vector3.one;
        private bool _closing;

        public bool IsClosing => _closing;

        public static void Show(GameObject root)
        {
            if (root == null) return;
            var transition = Get(root);
            if (root.activeSelf && transition._closing) transition.PlayOpen();
            root.SetActive(true);
        }

        public static void Hide(GameObject root)
        {
            if (root == null) return;
            var transition = Get(root);
            if (!root.activeInHierarchy || !transition.isActiveAndEnabled) { root.SetActive(false); return; }
            transition.PlayClose();
        }

        // 닫히는 연출 중인 창은 이미 닫힌 것으로 본다
        public static bool IsShown(GameObject root) =>
            root != null && root.activeSelf && !(root.TryGetComponent(out UIPanelTransition t) && t._closing);

        private static UIPanelTransition Get(GameObject root) =>
            root.TryGetComponent(out UIPanelTransition t) ? t : root.AddComponent<UIPanelTransition>();

        private void Awake()
        {
            if (_panel == null) _panel = transform.Find("Panel") as RectTransform;
            if (_panel == null) return;
            _baseScale = _panel.localScale;
            if (!_panel.TryGetComponent(out _group)) _group = _panel.gameObject.AddComponent<CanvasGroup>();
        }

        private void OnEnable() => PlayOpen();

        private void OnDisable()
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = null;
            _closing = false;
            Apply(1f, 1f);
        }

        private void PlayOpen()
        {
            _closing = false;
            if (_panel == null || !isActiveAndEnabled) return;
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(OpenRoutine());
            if (_buttonStagger <= 0f) return;
            var buttons = _panel.GetComponentsInChildren<UIButtonJuice>();
            for (int i = 0; i < buttons.Length; i++) buttons[i].PopIn(0.05f + i * _buttonStagger);
        }

        private void PlayClose()
        {
            if (_closing) return;
            if (_panel == null) { gameObject.SetActive(false); return; }
            _closing = true;
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(CloseRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            for (float t = 0f; t < _openDuration; t += Time.unscaledDeltaTime)
            {
                float p = t / _openDuration;
                Apply(Mathf.Lerp(_startScale, 1f, BackOut(p)), Mathf.Clamp01(p * 2.2f));
                yield return null;
            }
            Apply(1f, 1f);
            _routine = null;
        }

        private IEnumerator CloseRoutine()
        {
            for (float t = 0f; t < _closeDuration; t += Time.unscaledDeltaTime)
            {
                float p = t / _closeDuration;
                Apply(Mathf.Lerp(1f, 0.95f, p), 1f - p * p);
                yield return null;
            }
            _routine = null;
            gameObject.SetActive(false);
        }

        private void Apply(float scale, float alpha)
        {
            if (_panel != null) _panel.localScale = _baseScale * scale;
            if (_group != null) _group.alpha = alpha;
        }

        // 끝에서 살짝 넘쳤다가 돌아오는 곡선
        private static float BackOut(float t)
        {
            const float s = 1.7f;
            t -= 1f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }
    }
}
