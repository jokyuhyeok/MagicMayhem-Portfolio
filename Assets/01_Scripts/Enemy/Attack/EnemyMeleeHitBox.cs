using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 적 근접 공격의 박스 판정. 공격 방향 앞쪽 박스 안의 피해 대상에게 한 번씩 피해를 준다. 바닥 지점을 중심으로 한 구 판정(ApplySphere)도 제공한다.
    /// 공격한 적 자신과 다른 적은 제외한다. 상태를 갖지 않으며 근접 공격 구현체들이 같이 쓴다.
    /// </summary>
    public static class EnemyMeleeHitBox
    {
        private const int OverlapBufferSize = 16;

        private static readonly Collider[] s_overlapBuffer = new Collider[OverlapBufferSize];
        private static readonly List<IDamageable> s_hitTargets = new List<IDamageable>();

        public static void Apply(Transform owner,
            Vector3 direction,
            float reach,
            float width,
            float height,
            LayerMask targetLayers,
            float damage,
            DamageElement element = DamageElement.None)
        {
            Vector3 center = GetCenter(owner.position, direction, reach, height);
            var halfExtents = new Vector3(width * 0.5f, height * 0.5f, reach * 0.5f);
            var rotation = Quaternion.LookRotation(direction, Vector3.up);

            int count = Physics.OverlapBoxNonAlloc(center,
                halfExtents,
                s_overlapBuffer,
                rotation,
                targetLayers,
                QueryTriggerInteraction.Ignore);

            s_hitTargets.Clear();

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = s_overlapBuffer[i];

                if (CombatHit.IsOwn(hitCollider, owner) || hitCollider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();

                if (damageable == null || s_hitTargets.Contains(damageable))
                    continue;

                s_hitTargets.Add(damageable);
            }

            foreach (IDamageable target in s_hitTargets)
            {
                target.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(damage),
                    Element = element,
                    Point = center,
                    Direction = direction,
                    Source = owner.gameObject
                });
            }

            s_hitTargets.Clear();
        }

        // 바닥 위 한 점을 중심으로 한 구 안의 피해 대상에게 한 번씩 피해를 준다. 바닥 충격처럼 지점을 내리치는 공격이 쓴다
        public static void ApplySphere(Transform owner,
            Vector3 center,
            float radius,
            LayerMask targetLayers,
            float damage,
            Vector3 direction,
            DamageElement element = DamageElement.None)
        {
            int count = Physics.OverlapSphereNonAlloc(center, radius, s_overlapBuffer, targetLayers, QueryTriggerInteraction.Ignore);

            s_hitTargets.Clear();

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = s_overlapBuffer[i];

                if (CombatHit.IsOwn(hitCollider, owner) || hitCollider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();

                if (damageable == null || s_hitTargets.Contains(damageable))
                    continue;

                s_hitTargets.Add(damageable);
            }

            foreach (IDamageable target in s_hitTargets)
            {
                target.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(damage),
                    Element = element,
                    Point = center,
                    Direction = direction,
                    Source = owner.gameObject
                });
            }

            s_hitTargets.Clear();
        }

        public static void DrawGizmo(Vector3 origin, Vector3 direction, float reach, float width, float height)
        {
            Vector3 center = GetCenter(origin, direction, reach, height);

            Gizmos.color = Color.red;
            Gizmos.matrix = Matrix4x4.TRS(center, Quaternion.LookRotation(direction, Vector3.up), Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, height, reach));
        }

        private static Vector3 GetCenter(Vector3 origin, Vector3 direction, float reach, float height)
        {
            return origin + Vector3.up * (height * 0.5f) + direction * (reach * 0.5f);
        }
    }
}
