using Enemy;
using UnityEngine;

namespace UI
{
    // 적이 플레이어를 발견한 경계 상태 동안 머리 위 느낌표를 띄운다.
    // 켜질 때 Squash & Stretch로 등장한다: 세로로 길게 늘어난 채 튀어나와 납작하게 눌렸다가, 살짝 다시 늘어난 뒤 제 모양으로 자리 잡는다
    public class EnemyAlertPresenter : MonoBehaviour
    {
        // 시간(0~1)별 가로·세로 배율. 처음엔 가늘고 길게, 다음엔 넓고 낮게, 그다음 조금 길게, 마지막에 원래 모양
        private static readonly (float T, float X, float Y)[] s_keys =
        {
            (0.00f, 0.20f, 0.20f),
            (0.25f, 0.70f, 1.45f),
            (0.50f, 1.30f, 0.75f),
            (0.75f, 0.92f, 1.10f),
            (1.00f, 1.00f, 1.00f),
        };

        [Header("References")]
        [SerializeField] private EnemyStateMachine _stateMachine;
        [SerializeField] private GameObject _marker;

        [Header("Pop")]
        [Tooltip("등장해서 제 모양으로 자리 잡기까지 걸리는 시간(초). 경계 상태(0.5초)보다 짧게 둔다")]
        [SerializeField, Min(0.01f)] private float _popDuration = 0.4f;
        [Tooltip("늘어나고 눌리는 정도 (0이면 크기만 커지고 모양은 그대로, 1이 기본)")]
        [SerializeField, Range(0f, 2f)] private float _strength = 1f;

        private Vector3 _baseScale;
        private float _popTime = -1f;

        private void Awake()
        {
            _baseScale = _marker.transform.localScale;
            _marker.SetActive(false);
        }

        private void OnEnable()
        {
            _stateMachine.OnStateChanged += OnStateChanged;
        }

        private void OnDisable()
        {
            _stateMachine.OnStateChanged -= OnStateChanged;
            _marker.SetActive(false);
            _popTime = -1f;
            _marker.transform.localScale = _baseScale;
        }

        private void OnStateChanged(EnemyState state)
        {
            bool show = state == EnemyState.Alert;

            if (show && !_marker.activeSelf)
            {
                _popTime = 0f;
                ApplyScale(0f);
            }

            _marker.SetActive(show);
        }

        private void Update()
        {
            if (_popTime < 0f)
                return;

            _popTime += Time.deltaTime;
            float t = Mathf.Clamp01(_popTime / _popDuration);
            ApplyScale(t);

            if (t >= 1f)
                _popTime = -1f;
        }

        private void ApplyScale(float t)
        {
            Vector2 squash = Evaluate(t);
            // 크기(평균)는 그대로 두고 가로세로 차이만 세기만큼 줄이거나 키운다
            float size = (squash.x + squash.y) * 0.5f;
            float x = size + (squash.x - size) * _strength;
            float y = size + (squash.y - size) * _strength;
            _marker.transform.localScale = new Vector3(_baseScale.x * x, _baseScale.y * y, _baseScale.z);
        }

        // 키 사이를 부드럽게(SmoothStep) 잇는다
        private static Vector2 Evaluate(float t)
        {
            for (int i = 1; i < s_keys.Length; i++)
            {
                if (t > s_keys[i].T)
                    continue;

                var a = s_keys[i - 1];
                var b = s_keys[i];
                float k = Mathf.SmoothStep(0f, 1f, (t - a.T) / (b.T - a.T));
                return new Vector2(Mathf.Lerp(a.X, b.X, k), Mathf.Lerp(a.Y, b.Y, k));
            }

            return Vector2.one;
        }
    }
}
