using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 로딩 화면. SceneLoader가 Resources/LoadingScreen 프리팹을 띄우고 진행도를 넣어 준다
public class LoadingScreenView : MonoBehaviour
{
    [SerializeField] private Image _progressFill;   // Image Type = Filled
    [SerializeField] private TMP_Text _progressText;
    [SerializeField] private TMP_Text _tipText;
    [SerializeField, TextArea]
    private string[] _tips =
    {
        "ESC를 누르면 게임을 일시정지할 수 있습니다.",
        "웨이브를 클리어하면 증강을 하나 고를 수 있습니다.",
        "K를 눌러 스킬창을 열 수 있습니다.",
        "쓰러지면 마지막 체크포인트에서 다시 시작합니다.",
    };

    private void Awake()
    {
        if (_tipText && _tips != null && _tips.Length > 0)
            _tipText.text = _tips[Random.Range(0, _tips.Length)];
    }

    public void SetProgress(float value)
    {
        value = Mathf.Clamp01(value);
        if (_progressFill) _progressFill.fillAmount = value;
        if (_progressText) _progressText.text = $"{Mathf.RoundToInt(value * 100f)}%";
    }
}
