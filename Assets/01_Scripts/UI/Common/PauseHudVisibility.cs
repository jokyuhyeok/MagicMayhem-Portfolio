using UnityEngine;

namespace UI.Common
{
    // 일시정지 메뉴 뒤에 전투 HUD가 겹치지 않도록 렌더링만 숨긴다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public class PauseHudVisibility : MonoBehaviour
    {
        [SerializeField] private Canvas _canvas;

        private bool _hiddenByPause;
        private bool _enabledBeforePause;

        private void OnEnable()
        {
            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
            }

            GamePause.Changed += SetPaused;
            SetPaused(GamePause.IsPaused);
        }

        private void OnDisable()
        {
            GamePause.Changed -= SetPaused;
            Restore();
        }

        private void SetPaused(bool paused)
        {
            if (!paused)
            {
                Restore();
                return;
            }

            if (_hiddenByPause || _canvas == null)
            {
                return;
            }

            _enabledBeforePause = _canvas.enabled;
            _canvas.enabled = false;
            _hiddenByPause = true;
        }

        private void Restore()
        {
            if (!_hiddenByPause)
            {
                return;
            }

            if (_canvas != null)
            {
                _canvas.enabled = _enabledBeforePause;
            }

            _hiddenByPause = false;
        }
    }
}
