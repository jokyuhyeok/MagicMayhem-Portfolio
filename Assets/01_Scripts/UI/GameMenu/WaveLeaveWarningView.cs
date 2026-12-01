using TMPro;
using UnityEngine;

// 전투 구역 이탈 경고 UI. 화면 중앙에 안내 문구와 남은 초를 보여 준다. 평소에는 투명하다.
// WaveLeaveWatcher가 Show / Hide만 부른다.
public class WaveLeaveWarningView : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private TMP_Text _message;
    [SerializeField] private TMP_Text _count;
    [SerializeField, TextArea] private string _messageText = "전투에 복귀하세요\n그렇지 않으면 전투가 종료됩니다";
    [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.2f;

    [SerializeField] private Color _urgentCountColor = new(1f, 0.68f, 0.77f);

    private Color _normalCountColor;
    private float _target;

    private void Awake()
    {
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;
        if (_message) _message.text = _messageText;
        if (_count) _normalCountColor = _count.color;
    }

    public void Show(int seconds)
    {
        _target = 1f;
        if (_count)
        {
            _count.SetText("{0:0}<size=58%>초</size>", seconds);
            _count.color = seconds <= 3 ? _urgentCountColor : _normalCountColor;
        }
    }

    public void Hide()
    {
        _target = 0f;
    }

    private void Update()
    {
        // 보상 창(timeScale 0)에서도 페이드가 끝나도록 실제 시간을 씀
        _group.alpha = Mathf.MoveTowards(_group.alpha, _target, Time.unscaledDeltaTime / _fadeSeconds);
    }
}
