using UnityEngine;

namespace Enemy
{
    // 속성 폭발의 범위와 피해 수치. ElementExplosionResolver가 읽는다. 값은 테스트로 조정하는 임시값이다
    [CreateAssetMenu(fileName = "ElementExplosionData", menuName = "Enemy/Element Explosion Data")]
    public class ElementExplosionData : ScriptableObject
    {
        // 폭발 중심에서 주변 적을 찾는 반경 (m)
        [SerializeField, Min(0f)] private float _radius = 3f;
        // 폭발을 일으킨 명중을 맞은 적(직접 대상)이 받는 피해. 원래 명중 피해를 대신한다
        [SerializeField, Min(0f)] private float _directDamage = 40f;
        // 반경 안의 다른 적(주변 대상)이 받는 피해
        [SerializeField, Min(0f)] private float _neighborDamage = 25f;
        [SerializeField] private LayerMask _hitMask = ~0;
        // 화면 정지, 카메라 흔들림, 폭발음을 담은 게임필 프로필. 비어 있으면 연출 없이 피해만 준다
        [SerializeField] private GameFeelProfile _feelProfile;

        [Header("Vfx")]
        // 폭발 중심 아래 바닥에 한 번 띄우는 과부하 폭발 이펙트. 충전돼 있던(폭발로 소비된) 속성에 따라 고른다. 비어 있으면 띄우지 않는다
        [SerializeField] private GameObject _lightningVfxPrefab;
        [SerializeField] private GameObject _fireVfxPrefab;
        // 이펙트 크기 배율 (프리팹은 반경 3m 기준으로 맞춰 두었다)
        [SerializeField, Min(0f)] private float _vfxScale = 1f;
        // 띄운 뒤 지우기까지의 시간(초). 가장 오래 남는 입자보다 길게 둔다
        [SerializeField, Min(0.1f)] private float _vfxLifetime = 2.5f;

        public float Radius => _radius;
        // 충전돼 있던 속성의 폭발 이펙트
        public GameObject GetVfxPrefab(DamageElement chargedElement)
        {
            return chargedElement switch
            {
                DamageElement.Lightning => _lightningVfxPrefab,
                DamageElement.Fire => _fireVfxPrefab,
                _ => null,
            };
        }
        public float VfxScale => _vfxScale;
        public float VfxLifetime => _vfxLifetime;
        public float DirectDamage => _directDamage;
        public float NeighborDamage => _neighborDamage;
        public LayerMask HitMask => _hitMask;
        public GameFeelProfile FeelProfile => _feelProfile;
    }
}
