using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// 화면 전체를 검게 덮었다가 다시 걷는다. 처음 쓸 때 맨 위에 그려지는 화면 덮개(캔버스 + 검은 이미지)를 만든다.
// 다른 연출과 박자를 맞추도록 게임 시간으로 움직인다 (timeScale이 0이면 멈춘다)
public class ScreenBlackout : MonoBehaviour
{
    private const int SortingOrder = 32000;

    private static ScreenBlackout s_instance;

    private CanvasGroup _group;
    private Coroutine _routine;

    public static ScreenBlackout Instance
    {
        get
        {
            if (s_instance == null)
                s_instance = Create();

            return s_instance;
        }
    }

    public bool IsBlack => _group != null && _group.alpha >= 0.999f;

    private static ScreenBlackout Create()
    {
        var root = new GameObject("ScreenBlackout");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        var group = root.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        var image = new GameObject("Black").AddComponent<Image>();
        image.transform.SetParent(root.transform, false);
        image.color = Color.black;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var blackout = root.AddComponent<ScreenBlackout>();
        blackout._group = group;
        return blackout;
    }

    private void OnDestroy()
    {
        if (s_instance == this)
            s_instance = null;
    }

    // fadeIn초 동안 검게 → hold초 유지 → fadeOut초 동안 걷는다. 완전히 검어진 순간 onBlack, 다 걷힌 뒤 onDone을 부른다
    public void Play(float fadeIn, float hold, float fadeOut, Action onBlack = null, Action onDone = null)
    {
        if (_routine != null)
            StopCoroutine(_routine);

        _routine = StartCoroutine(PlayRoutine(fadeIn, hold, fadeOut, onBlack, onDone));
    }

    private IEnumerator PlayRoutine(float fadeIn, float hold, float fadeOut, Action onBlack, Action onDone)
    {
        yield return Fade(_group.alpha, 1f, fadeIn);
        onBlack?.Invoke();

        if (hold > 0f)
            yield return new WaitForSeconds(hold);

        yield return Fade(1f, 0f, fadeOut);
        _routine = null;
        onDone?.Invoke();
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            _group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }

        _group.alpha = to;
    }
}
