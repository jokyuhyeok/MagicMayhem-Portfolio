using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 슬라이더 옆 숫자 표시. 값이 바뀔 때마다 텍스트를 갱신한다 (볼륨은 0~100%, 그 외는 소수 둘째 자리)
public class SliderValueText : MonoBehaviour
{
    [SerializeField] private Slider _slider;
    [SerializeField] private TMP_Text _text;
    [SerializeField] private bool _percent;

    private void Awake()
    {
        if (_slider) _slider.onValueChanged.AddListener(UpdateText);
    }

    private void OnEnable()
    {
        if (_slider) UpdateText(_slider.value);
    }

    private void UpdateText(float value)
    {
        if (_text) _text.text = _percent ? $"{Mathf.RoundToInt(value * 100f)}%" : value.ToString("0.00");
    }
}
