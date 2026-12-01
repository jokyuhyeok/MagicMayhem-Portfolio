using UnityEngine;

namespace ElementObstacle
{
    public class ElectricCrossingBarrier : ElementChargeSource, IDamageable
    {
        [SerializeField] private Transform _armPivot;
        [SerializeField] private Collider _passageBlocker;
        [SerializeField, Min(0.01f)] private float _chargePerHit = 20f;
        [SerializeField, Min(0.01f)] private float _openDuration = 1.5f;
        [SerializeField] private float _charge;

        private Quaternion _closedRotation;
        private float _progress;
        public override bool IsCharged => _charge >= 100f;
        public override float ChargeRatio => _charge / 100f;

        public override void ResetCharge()
        {
            _charge = 0f;
            _progress = 0f;
            _armPivot.localRotation = _closedRotation;
            _passageBlocker.enabled = true;
        }

        private void Awake()
        {
            _closedRotation = _armPivot.localRotation;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (_charge >= 100f || info.Element != DamageElement.Lightning)
                return;

            float amount = ChargeAmount(info, _chargePerHit);
            _charge = AddCharge(_charge, amount, 100f);
        }

        private void Update()
        {
            if (_charge < 100f || _progress >= 1f)
                return;

            _progress = Mathf.Min(1f, _progress + Time.deltaTime / _openDuration);
            float angle = 90f * Mathf.SmoothStep(0f, 1f, _progress);
            _armPivot.localRotation = _closedRotation * Quaternion.AngleAxis(angle, Vector3.forward);
            if (_progress >= 1f)
                _passageBlocker.enabled = false;
        }
    }
}
