using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif의 눈에서 나가는 레이저 한 줄. 이 오브젝트(눈 위치)에서 주어진 방향으로 쏘아, 바닥 등 막는 것에 닿는 지점까지의
    /// 길이와 레이저에 걸린 피해 대상을 알려 준다. 켜고 끄기와 방향, 피해 간격은 LusifPhase2Patterns가 정한다.
    /// </summary>
    public class LusifEyeLaser : MonoBehaviour
    {
        private const int HitBufferSize = 16;

        private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize];
        private static readonly RaycastHit[] s_blockBuffer = new RaycastHit[HitBufferSize];

        [SerializeField, Min(0.1f)] private float _maxLength = 30f;
        [SerializeField, Min(0.01f)] private float _radius = 0.35f;
        // 레이저를 막는 것(바닥, 벽)
        [SerializeField] private LayerMask _obstacleLayers = ~0;
        // 레이저에 맞을 수 있는 것
        [SerializeField] private LayerMask _targetLayers = ~0;

        private readonly List<IDamageable> _targets = new List<IDamageable>();

        public bool IsFiring { get; private set; }
        public Vector3 Origin => transform.position;
        public Vector3 Direction { get; private set; } = Vector3.forward;
        public float Length { get; private set; }
        public Vector3 EndPoint => Origin + Direction * Length;
        // 마지막 조준에서 레이저에 걸린 피해 대상
        public IReadOnlyList<IDamageable> Targets => _targets;

        // 방향을 정하고 쏜다. 매 프레임 불러 각도를 바꾼다
        public void Aim(Vector3 direction)
        {
            IsFiring = true;
            Direction = direction.normalized;
            Length = FindBlockDistance();
            CollectTargets();
        }

        // 보스 자신, 다른 적, 피해 대상은 레이저를 막지 않고 통과시킨다. 그 밖의 가장 가까운 것에서 멈춘다
        private float FindBlockDistance()
        {
            int count = Physics.RaycastNonAlloc(Origin, Direction, s_blockBuffer, _maxLength, _obstacleLayers, QueryTriggerInteraction.Ignore);
            float nearest = _maxLength;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_blockBuffer[i];

                if (hit.distance >= nearest)
                    continue;

                if (hit.collider.GetComponentInParent<EnemyHealth>() != null || hit.collider.GetComponentInParent<IDamageable>() != null)
                    continue;

                nearest = hit.distance;
            }

            return nearest;
        }

        public void Stop()
        {
            IsFiring = false;
            _targets.Clear();
        }

        private void CollectTargets()
        {
            _targets.Clear();
            int count = Physics.SphereCastNonAlloc(Origin, _radius, Direction, s_hitBuffer, Length, _targetLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = s_hitBuffer[i].collider;

                // 보스 자신과 다른 적은 맞지 않는다
                if (hitCollider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();

                if (damageable != null && !_targets.Contains(damageable))
                    _targets.Add(damageable);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsFiring)
                return;

            Gizmos.color = new Color(0.7f, 0.4f, 1f);
            Gizmos.DrawLine(Origin, EndPoint);
        }
    }
}
