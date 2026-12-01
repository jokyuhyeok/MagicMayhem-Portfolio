using UnityEngine;

namespace ElementObstacle
{
    public class StationDoor : ElementChargeSource, IDamageable
    {
        private const float RequiredCharge = 100f;

        [SerializeField] private Transform _left;
        [SerializeField] private Transform _right;
        [SerializeField, Min(0f)] private float _openDistance = 1.22f;
        [SerializeField, Min(0.01f)] private float _openDuration = 0.8f;
        [SerializeField, Min(0.01f)] private float _chargePerHit = 20f;

        private Vector3 _closedLeft;
        private Vector3 _closedRight;
        [SerializeField] private float _charge;
        private float _progress;
        private bool _opening;
        public override bool IsCharged => _charge >= RequiredCharge;
        public override float ChargeRatio => _charge / RequiredCharge;

        public override void ResetCharge()
        {
            _charge = 0f;
            _progress = 0f;
            _opening = false;
            _left.localPosition = _closedLeft;
            _right.localPosition = _closedRight;
        }

        private void Awake()
        {
            _closedLeft = _left.localPosition;
            _closedRight = _right.localPosition;
        }

        public void Open()
        {
            if (_opening || _progress >= 1f)
                return;

            _opening = true;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (_opening || _progress >= 1f || info.Element != DamageElement.Lightning)
                return;

            float amount = ChargeAmount(info, _chargePerHit);
            _charge = AddCharge(_charge, amount, RequiredCharge);

            if (_charge >= RequiredCharge)
                Open();
        }

        private void Update()
        {
            if (!_opening)
                return;

            _progress = Mathf.Min(1f, _progress + Time.deltaTime / _openDuration);
            _left.localPosition = Vector3.Lerp(_closedLeft, _closedLeft + Vector3.left * _openDistance, _progress);
            _right.localPosition = Vector3.Lerp(_closedRight, _closedRight + Vector3.right * _openDistance, _progress);
            _opening = _progress < 1f;
        }
    }
}
