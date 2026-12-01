using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 공격이 닿기 전에 회피할 수 있는 순간을 알리는 십자선 예고.
    /// 공격 쪽은 예고를 시작할 때 타격(원거리는 발사·발동)까지 남은 시간을 <see cref="Schedule"/>로 넘긴다.
    /// 이 컴포넌트가 타격 _leadTime초 전에 적을 지나는 화면 십자선(<see cref="DodgeCueCrosshair"/>)을 띄우고 타격 순간에 꺼지게 하며,
    /// 남은 시간이 그보다 짧으면 바로 띄운다.
    /// 콤보는 1타 전에만 부르고, 패링 신호를 보내는 공격에는 부르지 않는다(패링 예고 원과 겹치지 않게).
    /// 공격이 끊기면(피격·그로기·사망) 공격 쪽이 <see cref="Cancel"/>을 부른다.
    /// </summary>
    public class EnemyDodgeCue : MonoBehaviour
    {
        [Tooltip("십자선 교차점을 둘 자리(무기나 머리 뼈). 비워 두면 루트를 쓴다")]
        [SerializeField] private Transform _anchor;
        [Tooltip("자리 기준 오프셋(월드, 미터)")]
        [SerializeField] private Vector3 _offset = new Vector3(0f, 2f, 0f);
        [Tooltip("타격 몇 초 전에 띄울지. 극한 회피 판정 시간(대시 시작 후 0.15초 안에 공격이 닿아야 성공)에 맞춰, 보고 반응해 누르면 판정 안에 들어가게 한다")]
        [SerializeField, Min(0f)] private float _leadTime = 0.3f;
        [SerializeField, Required, AssetsOnly] private DodgeCueCrosshair _crosshairPrefab;

        private DodgeCueCrosshair _instance;
        // 띄울 시각과 타격 시각(게임 시간). 예약이 없으면 -1
        private float _showAt = -1f;
        private float _hitAt = -1f;

        public float LeadTime => _leadTime;

        // 십자선을 띄운 순간 타격까지 남은 시간(초)을 알린다
        public event Action<float> OnCueShown;

        // 타격까지 timeUntilHit초 남았다. 새 예약은 이전 예약을 덮어쓴다
        public void Schedule(float timeUntilHit)
        {
            if (!isActiveAndEnabled || _crosshairPrefab == null)
                return;

            _hitAt = Time.time + Mathf.Max(0f, timeUntilHit);
            _showAt = _hitAt - _leadTime;
            StopCue();

            if (Time.time >= _showAt)
                Show();
        }

        // 예약과 떠 있는 십자선을 모두 지운다
        public void Cancel()
        {
            _showAt = -1f;
            _hitAt = -1f;
            StopCue();
        }

        private void OnDisable()
        {
            Cancel();
        }

        private void OnDestroy()
        {
            if (_instance != null)
                Destroy(_instance.gameObject);
        }

        private void Update()
        {
            if (_showAt >= 0f && Time.time >= _showAt)
                Show();
        }

        private void Show()
        {
            float remaining = _hitAt - Time.time;
            _showAt = -1f;

            if (remaining <= 0.02f)
                return;

            if (_instance == null)
                _instance = Instantiate(_crosshairPrefab);

            _instance.Show(_anchor != null ? _anchor : transform, _offset, remaining);
            OnCueShown?.Invoke(remaining);
        }

        private void StopCue()
        {
            if (_instance != null)
                _instance.Hide();
        }
    }
}
