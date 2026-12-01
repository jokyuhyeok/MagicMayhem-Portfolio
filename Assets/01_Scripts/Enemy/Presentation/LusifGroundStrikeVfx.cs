using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 지연 낙하 장판(LusifGroundStrike)의 연출. 예고 알림에 장판 예고를, 낙하 알림에 낙뢰·불기둥 같은 터짐 이펙트를 재생한다.
    /// 지연 없는 장판(근거리 1의 내리친 지점 번개)은 예고 없이 터짐만 보인다.
    /// </summary>
    [RequireComponent(typeof(LusifGroundStrike))]
    public class LusifGroundStrikeVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem[] _telegraph;
        [SerializeField] private ParticleSystem[] _strike;
        // 터질 때 크기 연출을 재생하는 메시 불기둥 (없으면 비워 둔다)
        [SerializeField] private LusifFireColumn[] _columns;

        [Header("후속 폭발")]
        // 첫 터짐 뒤에 연출로만 이어지는 폭발. 피해는 첫 터짐에서 한 번만 준다
        [SerializeField] private ParticleSystem[] _followUps;
        // 첫 터짐 기준 각 후속 폭발의 시각(초). _followUps와 순서가 같다
        [SerializeField] private float[] _followUpTimes = { 0.4f, 0.52f, 0.64f };
        // 장판 반경에 대한 후속 폭발 위치 범위(최소, 최대 비율)
        [SerializeField] private Vector2 _followUpSpread = new Vector2(0.35f, 0.75f);

        private LusifGroundStrike _groundStrike;

        private void Awake()
        {
            _groundStrike = GetComponent<LusifGroundStrike>();
            _groundStrike.OnTelegraph += OnTelegraph;
            _groundStrike.OnStrike += OnStrike;
        }

        private void OnDestroy()
        {
            _groundStrike.OnTelegraph -= OnTelegraph;
            _groundStrike.OnStrike -= OnStrike;
        }

        private void OnTelegraph()
        {
            if (_groundStrike.Delay <= 0f)
                return;

            foreach (ParticleSystem system in _telegraph)
            {
                if (system == null)
                    continue;

                // 예고는 터질 때까지 유지되도록 수명을 지연에 맞춘다
                ParticleSystem.MainModule main = system.main;
                main.startLifetime = _groundStrike.Delay;
                system.Play(true);
            }
        }

        private void OnStrike()
        {
            foreach (ParticleSystem system in _telegraph)
            {
                if (system != null)
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            foreach (ParticleSystem system in _strike)
            {
                if (system != null)
                    system.Play(true);
            }

            if (_followUps != null && _followUps.Length > 0)
                StartCoroutine(PlayFollowUps());

            if (_columns == null)
                return;

            foreach (LusifFireColumn column in _columns)
            {
                if (column != null)
                    column.Play();
            }
        }

        private System.Collections.IEnumerator PlayFollowUps()
        {
            // 서로 다른 방향에 놓이도록 각도를 고르게 나누고 시작 각만 무작위로 정한다
            float startAngle = Random.Range(0f, 360f);
            float step = 360f / _followUps.Length;
            float elapsed = 0f;

            for (int i = 0; i < _followUps.Length; i++)
            {
                float time = i < _followUpTimes.Length ? _followUpTimes[i] : elapsed;

                while (elapsed < time)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                ParticleSystem system = _followUps[i];

                if (system == null)
                    continue;

                float angle = (startAngle + step * i + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                float distance = _groundStrike.Radius * Random.Range(_followUpSpread.x, _followUpSpread.y);
                system.transform.position = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                system.Play(true);
            }
        }
    }
}
