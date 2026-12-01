using Unity.AI.Navigation;
using UnityEngine;

namespace ElementObstacle
{
    // 불 속성 칼 공격을 받아 충전되고, 50이 되면 덩굴이 아래부터 붉은 경계로 녹아(디졸브) 위로 타 올라가며 사라지고 통로가 열린다
    // 불씨(_burnVfx)는 타는 경계를 따라 아래에서 위로 올라가고, 다 타면 새 불씨를 멈춘 뒤 남은 것이 사라지면 꺼진다
    // 칼로 직접 벤 공격(플레이어B 기본공격, 스킬 중 베기)만 센다. 검기·폭발은 Source가 플레이어 본체라 세지 않는다
    // 통로를 막는 콜라이더는 이 오브젝트의 형제에 둔다 (자식이면 B의 대시가 적으로 보고 통과한다)
    // 덩굴 자리는 NavMesh가 끊겨 있으므로, 다 타면 _passageLink를 켜서 신사 안 몬스터가 밖으로 나올 길을 잇는다
    public class FireVineCurtain : ElementChargeSource, IDamageable
    {
        private const float RequiredCharge = 50f;
        private static readonly int s_burnId = Shader.PropertyToID("_Burn");
        private static readonly int s_burnBottomId = Shader.PropertyToID("_BurnBottom");
        private static readonly int s_burnHeightId = Shader.PropertyToID("_BurnHeight");

        [SerializeField] private Renderer _renderer;
        [SerializeField] private Collider _hitCollider;
        [SerializeField] private Collider _passageBlocker;
        [SerializeField] private NavMeshLink _passageLink; // 열린 입구를 지나는 길 (선택)
        [SerializeField] private GameObject _burnVfx; // 타는 동안 켤 불꽃 (선택). 타는 경계 높이로 따라 올라간다
        [SerializeField, Min(0f)] private float _vfxLinger = 1.5f; // 다 탄 뒤 남은 불씨가 사라질 때까지 기다리는 시간 (초)
        [SerializeField, Min(0.01f)] private float _chargePerHit = 20f;
        [SerializeField, Min(0.01f)] private float _burnDuration = 2f;
        [SerializeField] private float _charge;

        private Material _material;
        private float _progress;
        private float _burnBottom;
        private float _burnHeight;
        private ParticleSystem[] _burnParticles;
        private float _vfxOffTime = -1f;
        public override bool IsCharged => _charge >= RequiredCharge;
        public bool IsOpen => _progress >= 1f;
        public override DamageElement RequiredElement => DamageElement.Fire;
        public override float ChargeRatio => _charge / RequiredCharge;

        public override void ResetCharge()
        {
            _charge = 0f;
            _progress = 0f;
            _vfxOffTime = -1f;
            _material.SetFloat(s_burnId, 0f);
            SetBlocking(true);
            SetBurnVfx(false);
        }

        private void Awake()
        {
            // 인스턴스 머티리얼: 여러 개를 배치해도 따로 탄다. 타기 시작 높이는 놓인 자리에 맞춘다
            _material = _renderer.material;
            Bounds bounds = _renderer.bounds;
            _burnBottom = bounds.min.y;
            _burnHeight = bounds.size.y;
            _material.SetFloat(s_burnBottomId, _burnBottom);
            _material.SetFloat(s_burnHeightId, _burnHeight);
            _material.SetFloat(s_burnId, 0f);

            if (_burnVfx != null)
                _burnParticles = _burnVfx.GetComponentsInChildren<ParticleSystem>(true);

            SetBurnVfx(false);
            SetBlocking(true);
        }

        private void OnDestroy()
        {
            if (_material != null)
                Destroy(_material);
        }

        public void TakeDamage(DamageInfo info)
        {
            if (_charge >= RequiredCharge || info.Element != DamageElement.Fire)
                return;

            // 칼 판정은 Source에 자기 오브젝트를 넣는다
            if (info.Source == null || !info.Source.TryGetComponent(out PlayerBSwordHitbox _))
                return;

            float amount = ChargeAmount(info, _chargePerHit);
            _charge = AddCharge(_charge, amount, RequiredCharge);

            if (_charge >= RequiredCharge)
            {
                MoveBurnVfx();
                SetBurnVfx(true);
            }
        }

        private void Update()
        {
            if (_vfxOffTime >= 0f && Time.time >= _vfxOffTime)
            {
                _vfxOffTime = -1f;
                SetBurnVfx(false);
            }

            if (_charge < RequiredCharge || _progress >= 1f)
                return;

            _progress = Mathf.Min(1f, _progress + Time.deltaTime / _burnDuration);
            _material.SetFloat(s_burnId, _progress);
            MoveBurnVfx();

            if (_progress >= 1f)
            {
                SetBlocking(false);
                StopBurnVfx();
            }
        }

        // 불꽃을 타는 경계 높이로 옮긴다. VineBurn.hlsl의 경계 식에서 노이즈를 평균(0.5)으로 둔 높이다
        private void MoveBurnVfx()
        {
            if (_burnVfx == null)
                return;

            float front = Mathf.Clamp01((_progress * 1.2f - 0.375f) / 0.45f);
            Vector3 position = _burnVfx.transform.position;
            position.y = _burnBottom + front * _burnHeight;
            _burnVfx.transform.position = position;
        }

        // 새 불꽃만 멈추고, 이미 나온 불꽃과 불씨는 마저 사라진 뒤에 끈다
        private void StopBurnVfx()
        {
            if (_burnParticles == null)
                return;

            foreach (ParticleSystem particle in _burnParticles)
                particle.Stop(false, ParticleSystemStopBehavior.StopEmitting);

            _vfxOffTime = Time.time + _vfxLinger;
        }

        private void SetBlocking(bool blocking)
        {
            _renderer.enabled = blocking;
            _hitCollider.enabled = blocking;
            _passageBlocker.enabled = blocking;

            if (_passageLink != null)
                _passageLink.enabled = !blocking;
        }

        private void SetBurnVfx(bool active)
        {
            if (_burnVfx != null)
                _burnVfx.SetActive(active);
        }
    }
}
