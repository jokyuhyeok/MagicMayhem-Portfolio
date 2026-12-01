using Enemy;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 적 머리 위 HP 바. 켜질 때와 HP가 복구될 때 현재 HP로 맞추고, 죽으면 숨기며, 늘 카메라를 마주 본다
    public class EnemyHealthBar : MonoBehaviour
    {
        [SerializeField] private EnemyHealth _health;

        [SerializeField] private Image _fill;

        // 카메라를 마주 보게 돌릴 대상. 비워 두면 이 바가 들어 있는 월드 캔버스를 돌린다
        [SerializeField] private Transform _billboard;

        // 죽었을 때 숨길 바의 그림들 (배경·채움)
        private Graphic[] _graphics;

        private void Awake()
        {
            if (_health == null)
                _health = GetComponentInParent<EnemyHealth>();

            if (_billboard == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                _billboard = canvas != null ? canvas.transform : transform;
            }

            // 머리 위 바는 월드 캔버스라 흔들지 않고 잔상·번쩍임만 준다
            Common.HpBarJuice.AddTo(_fill);
            _graphics = GetComponentsInChildren<Graphic>(true);
        }

        private void OnEnable()
        {
            if (_health == null)
                return;

            _health.OnHealthChanged += Refresh;
            _health.OnHealthRestored += Refresh;
            _health.OnDied += OnDied;
            Refresh(_health.HealthRatio);
        }

        private void OnDisable()
        {
            if (_health == null)
                return;

            _health.OnHealthChanged -= Refresh;
            _health.OnHealthRestored -= Refresh;
            _health.OnDied -= OnDied;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;

            if (cam != null)
                _billboard.rotation = cam.transform.rotation;
        }

        // 복구로 다시 살아나면 다시 보인다 (풀 재사용·체크포인트 복귀)
        private void Refresh(float ratio)
        {
            if (_fill != null)
                _fill.fillAmount = ratio;

            SetVisible(!_health.IsDead);
        }

        private void OnDied(EnemyHealth health)
        {
            SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            foreach (Graphic graphic in _graphics)
            {
                if (graphic != null)
                    graphic.enabled = visible;
            }
        }
    }
}
