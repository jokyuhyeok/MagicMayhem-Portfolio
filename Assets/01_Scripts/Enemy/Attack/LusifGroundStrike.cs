using System;
using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif의 지연 낙하 장판 하나. 생성되면 예고를 시작하고, 지연이 지나면 반경 안 대상에게
    /// 프리팹이 정한 속성으로 피해를 한 번 준 뒤 스스로 사라진다. 번개 장판(2페이즈 원거리 1, 근거리 1의 내리친 지점)과
    /// 불기둥 장판(3페이즈 강화 패턴)이 같이 쓰고, 프리팹(연출·반경·속성)만 다르다.
    /// 피해 배율은 생성하는 쪽이 정해 넘기며, 생성된 뒤에는 보스 공격이 끊겨도 끝까지 진행한다(이미 발사된 창 투사체와 같은 규칙).
    /// </summary>
    public class LusifGroundStrike : MonoBehaviour
    {
        private const int OverlapBufferSize = 16;

        private static readonly Collider[] s_overlapBuffer = new Collider[OverlapBufferSize];
        private static readonly List<IDamageable> s_hitTargets = new List<IDamageable>();

        [SerializeField, Min(0f)] private float _radius = 2f;
        [SerializeField, Min(0f)] private float _damage = 30f;
        [SerializeField] private DamageElement _element = DamageElement.Lightning;
        [SerializeField] private LayerMask _targetLayers = ~0;
        // 터진 뒤 연출이 끝날 때까지 남아 있는 시간
        [SerializeField, Min(0f)] private float _lingerTime = 2f;

        private float _delay;
        private float _damageMultiplier = 1f;
        private float _elapsed;
        private bool _struck;
        private GameObject _source;

        public float Radius => _radius;
        public float Delay => _delay;

        // 생성(예고 시작)과 낙하(터짐)를 알린다. 프리팹 안의 연출이 받는다
        public event Action OnTelegraph;
        public event Action OnStrike;
        // 어느 장판이든 터진 순간. 소리처럼 장판마다 구독할 수 없는 곳이 쓴다
        public static event Action<LusifGroundStrike> Struck;

        public DamageElement Element => _element;

        // 생성 직후 한 번 부른다. 지연 0이면 바로 터진다
        public void Begin(float delay, GameObject source, float damageMultiplier = 1f)
        {
            _delay = delay;
            _source = source;
            _damageMultiplier = damageMultiplier;
            _elapsed = 0f;
            OnTelegraph?.Invoke();

            if (_delay <= 0f)
                Strike();
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;

            if (!_struck && _elapsed >= _delay)
                Strike();
            else if (_struck && _elapsed >= _delay + _lingerTime)
                Destroy(gameObject);
        }

        private void Strike()
        {
            _struck = true;
            Vector3 center = transform.position;
            int count = Physics.OverlapSphereNonAlloc(center, _radius, s_overlapBuffer, _targetLayers, QueryTriggerInteraction.Ignore);
            s_hitTargets.Clear();

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = s_overlapBuffer[i];

                // 보스 자신과 다른 적은 맞지 않는다
                if (hitCollider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();

                if (damageable != null && !s_hitTargets.Contains(damageable))
                    s_hitTargets.Add(damageable);
            }

            foreach (IDamageable target in s_hitTargets)
            {
                target.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(_damage * _damageMultiplier),
                    Element = _element,
                    Point = center,
                    Direction = Vector3.down,
                    Source = _source != null ? _source : gameObject
                });
            }

            s_hitTargets.Clear();
            OnStrike?.Invoke();
            Struck?.Invoke(this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = _element == DamageElement.Fire ? new Color(1f, 0.45f, 0.1f) : new Color(0.7f, 0.4f, 1f);
            Gizmos.DrawWireSphere(transform.position, _radius);
        }
    }
}
