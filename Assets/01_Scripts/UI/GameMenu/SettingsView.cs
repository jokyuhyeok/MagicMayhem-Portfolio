using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 설정 창. 타이틀과 일시정지 메뉴 양쪽에서 연다. 값은 바꾸는 즉시 GameSettings에 저장·적용된다
public class SettingsView : MonoBehaviour
{
    [SerializeField] private GameObject _root;

    [Header("Sound")]
    [SerializeField] private Slider _masterVolume;
    [SerializeField] private Slider _bgmVolume;
    [SerializeField] private Slider _sfxVolume;

    [Header("Control")]
    [SerializeField] private Slider _mouseSensitivity;
    [SerializeField] private TMP_Text _sensitivityValue;

    [Header("Graphics")]
    [SerializeField] private TMP_Dropdown _quality;
    [SerializeField] private TMP_Dropdown _resolution;
    [SerializeField] private Toggle _fullscreen;
    [SerializeField] private Toggle _vsync;

    [Header("Buttons")]
    [SerializeField] private Button _resetButton;
    [SerializeField] private Button _closeButton;

    private readonly List<Vector2Int> _resolutions = new();
    private bool _refreshing;

    public bool IsOpen => UI.Common.UIPanelTransition.IsShown(_root);
    public event Action Closed;

    private void Awake()
    {
        if (_root == null) _root = gameObject;

        if (_masterVolume) _masterVolume.onValueChanged.AddListener(v => { if (!_refreshing) GameSettings.SetMasterVolume(v); });
        if (_bgmVolume) _bgmVolume.onValueChanged.AddListener(v => { if (!_refreshing) GameSettings.SetBgmVolume(v); });
        if (_sfxVolume) _sfxVolume.onValueChanged.AddListener(v => { if (!_refreshing) GameSettings.SetSfxVolume(v); });
        if (_mouseSensitivity)
        {
            _mouseSensitivity.minValue = GameSettings.MinSensitivity;
            _mouseSensitivity.maxValue = GameSettings.MaxSensitivity;
            _mouseSensitivity.onValueChanged.AddListener(v =>
            {
                if (!_refreshing) GameSettings.SetMouseSensitivity(v);
                UpdateSensitivityLabel();
            });
        }
        if (_quality) _quality.onValueChanged.AddListener(i => { if (!_refreshing) GameSettings.SetQuality(i); });
        if (_resolution) _resolution.onValueChanged.AddListener(i =>
        {
            if (_refreshing || i < 0 || i >= _resolutions.Count) return;
            GameSettings.SetResolution(_resolutions[i].x, _resolutions[i].y);
        });
        if (_fullscreen) _fullscreen.onValueChanged.AddListener(on => { if (!_refreshing) GameSettings.SetFullscreen(on); });
        if (_vsync) _vsync.onValueChanged.AddListener(on => { if (!_refreshing) GameSettings.SetVSync(on); });
        if (_resetButton) _resetButton.onClick.AddListener(() => { GameSettings.ResetToDefaults(); Refresh(); });
        if (_closeButton) _closeButton.onClick.AddListener(Close);

        _root.SetActive(false);
    }

    public void Open()
    {
        Refresh();
        UI.Common.UIPanelTransition.Show(_root);
        _root.transform.SetAsLastSibling();
        if (_closeButton) _closeButton.Select();
    }

    public void Close()
    {
        if (!IsOpen) return;
        GameSettings.Save();
        UI.Common.UIPanelTransition.Hide(_root);
        Closed?.Invoke();
    }

    // 창을 열 때 현재 값으로 UI를 맞춘다 (값을 넣는 동안에는 저장하지 않음)
    private void Refresh()
    {
        _refreshing = true;
        if (_masterVolume) _masterVolume.value = GameSettings.MasterVolume;
        if (_bgmVolume) _bgmVolume.value = GameSettings.BgmVolume;
        if (_sfxVolume) _sfxVolume.value = GameSettings.SfxVolume;
        if (_mouseSensitivity) _mouseSensitivity.value = GameSettings.MouseSensitivity;
        UpdateSensitivityLabel();

        if (_quality)
        {
            _quality.ClearOptions();
            _quality.AddOptions(new List<string>(QualitySettings.names));
            _quality.SetValueWithoutNotify(QualitySettings.GetQualityLevel());
        }

        if (_resolution)
        {
            _resolutions.Clear();
            var labels = new List<string>();
            int current = 0;
            foreach (Resolution r in Screen.resolutions)
            {
                var size = new Vector2Int(r.width, r.height);
                if (_resolutions.Contains(size)) continue; // 주사율만 다른 같은 해상도는 하나로
                if (size.x == Screen.width && size.y == Screen.height) current = _resolutions.Count;
                _resolutions.Add(size);
                labels.Add($"{size.x} x {size.y}");
            }
            _resolution.ClearOptions();
            _resolution.AddOptions(labels);
            _resolution.SetValueWithoutNotify(current);
        }

        if (_fullscreen) _fullscreen.SetIsOnWithoutNotify(Screen.fullScreenMode != FullScreenMode.Windowed);
        if (_vsync) _vsync.SetIsOnWithoutNotify(GameSettings.VSync);
        _refreshing = false;
    }

    private void UpdateSensitivityLabel()
    {
        if (_sensitivityValue && _mouseSensitivity) _sensitivityValue.text = _mouseSensitivity.value.ToString("0.00");
    }
}
