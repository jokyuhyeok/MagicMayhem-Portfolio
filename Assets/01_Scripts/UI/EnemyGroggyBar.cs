using Enemy;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// 엘리트·보스 머리 위 그로기 바 (임시). 그로기 축적 비율을 Fill 이미지에 반영한다.
    /// </summary>
    public class EnemyGroggyBar : MonoBehaviour
    {
        [SerializeField] private EnemyGroggyGauge _groggy;
        [SerializeField] private Image _fill;
        [SerializeField] private Color _drainingColor = Color.gray;

        private Color _normalColor = Color.white;
        // 카메라를 마주 보게 돌릴 월드 캔버스 (머리 위 체력 바가 없는 엘리트도 바가 카메라를 보도록 직접 돌린다)
        private Transform _billboard;

        private void Awake()
        {
            if (_fill != null)
                _normalColor = _fill.color;

            Canvas canvas = GetComponentInParent<Canvas>();
            _billboard = canvas != null && canvas.renderMode == RenderMode.WorldSpace ? canvas.transform : null;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;

            if (_billboard != null && cam != null)
                _billboard.rotation = cam.transform.rotation;
        }

        private void OnEnable()
        {
            if (_groggy == null)
                _groggy = GetComponentInParent<EnemyGroggyGauge>();

            if (_groggy == null || _fill == null)
            {
                Debug.LogError("EnemyGroggyBar에 EnemyGroggyGauge와 Fill 이미지를 연결해주세요.", this);
                return;
            }

            _groggy.OnGroggyChanged += Refresh;
            _groggy.OnDrainingChanged += SetDraining;
            Refresh(_groggy.Ratio);
            SetDraining(_groggy.IsDraining);
        }

        private void OnDisable()
        {
            if (_groggy == null)
                return;

            _groggy.OnGroggyChanged -= Refresh;
            _groggy.OnDrainingChanged -= SetDraining;
        }

        // 그로기 중에는 회색, 끝나면 원래 색
        private void SetDraining(bool isDraining)
        {
            _fill.color = isDraining ? _drainingColor : _normalColor;
        }

        private void Refresh(float ratio)
        {
            _fill.fillAmount = ratio;
        }
    }
}
