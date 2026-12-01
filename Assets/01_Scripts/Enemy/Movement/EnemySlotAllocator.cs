using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 대상 주위에 고정 링 슬롯을 두고 근접 적에게 하나씩 배정한다. 씬에 하나만 둔다.
    /// 안쪽 링은 공격 위치, 바깥 링은 대기 위치다. 슬롯 번호는 안쪽 링 0~(안쪽 개수-1), 바깥 링은 그 뒤로 이어진다.
    /// 슬롯 각도는 월드 기준으로 고정이라 대상이 돌아도 적들이 자리를 바꾸지 않는다.
    /// 적의 상태나 승격 시점은 모른다. 점유자는 자기 일이 끝나면 스스로 반납한다.
    /// </summary>
    public class EnemySlotAllocator : MonoBehaviour
    {
        [Header("Slot")]
        [SerializeField, Min(1)] private int _slotCount = 8;
        [SerializeField, Min(0.1f)] private float _radius = 2f;

        [Header("Wait Ring")]
        [SerializeField, Min(1)] private int _waitSlotCount = 12;
        [SerializeField, Min(0.1f)] private float _waitRingOffset = 1.5f;

        // 대상별 슬롯 점유자. 인덱스가 슬롯 번호
        private readonly Dictionary<Transform, Component[]> _occupants = new Dictionary<Transform, Component[]>();
        private readonly List<Transform> _staleTargets = new List<Transform>();

        public int SlotCount => _slotCount;
        public float Radius => _radius;
        public float WaitRadius => _radius + _waitRingOffset;

        public bool IsInner(int slotIndex) => slotIndex >= 0 && slotIndex < _slotCount;

        /// <summary>
        /// 요청자 위치에서 가장 가까운 빈 슬롯을 점유시키고 번호를 돌려준다. 안쪽 링을 먼저 보고, 없으면 바깥 링을 본다.
        /// innerOnly이면 안쪽 링만 본다. 빈 슬롯이 없으면 -1이다. 이미 파괴된 점유자는 빈 것으로 본다.
        /// </summary>
        public int Acquire(Transform target, Component requester, bool innerOnly = false)
        {
            PruneDestroyedTargets();

            if (!_occupants.TryGetValue(target, out Component[] occupants))
            {
                occupants = new Component[_slotCount + _waitSlotCount];
                _occupants.Add(target, occupants);
            }

            int best = FindNearestFree(target, occupants, 0, _slotCount, requester.transform.position);

            if (best < 0 && !innerOnly)
                best = FindNearestFree(target, occupants, _slotCount, _slotCount + _waitSlotCount, requester.transform.position);

            if (best >= 0)
                occupants[best] = requester;

            return best;
        }

        /// <summary>요청자가 점유한 슬롯을 비운다. 다른 점유자의 슬롯은 건드리지 않는다.</summary>
        public void Release(Transform target, int slotIndex, Component requester)
        {
            if (slotIndex < 0 || !_occupants.TryGetValue(target, out Component[] occupants))
                return;

            if (slotIndex < occupants.Length && occupants[slotIndex] == requester)
                occupants[slotIndex] = null;
        }

        /// <summary>대상의 현재 위치를 기준으로 한 슬롯의 월드 위치. 각도는 월드 +Z부터 시계 방향으로 고정이다.</summary>
        public Vector3 GetSlotPosition(Transform target, int slotIndex)
        {
            float degrees;
            float radius;

            if (IsInner(slotIndex))
            {
                degrees = slotIndex * (360f / _slotCount);
                radius = _radius;
            }
            else
            {
                // 바깥 링은 한 칸의 절반만큼 어긋나게 둔다
                float step = 360f / _waitSlotCount;
                degrees = (slotIndex - _slotCount + 0.5f) * step;
                radius = WaitRadius;
            }

            float angle = degrees * Mathf.Deg2Rad;
            return target.position + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
        }

        // 파괴된 대상의 점유 목록이 쌓이지 않게 정리한다 (파괴된 Transform도 키로는 남아 있다)
        private void PruneDestroyedTargets()
        {
            _staleTargets.Clear();

            foreach (Transform key in _occupants.Keys)
            {
                if (key == null)
                    _staleTargets.Add(key);
            }

            for (int i = 0; i < _staleTargets.Count; i++)
                _occupants.Remove(_staleTargets[i]);
        }

        private int FindNearestFree(Transform target, Component[] occupants, int from, int to, Vector3 position)
        {
            int best = -1;
            float bestSqr = float.MaxValue;

            for (int i = from; i < to; i++)
            {
                if (occupants[i] != null)
                    continue;

                Vector3 delta = GetSlotPosition(target, i) - position;
                delta.y = 0f;

                if (delta.sqrMagnitude < bestSqr)
                {
                    bestSqr = delta.sqrMagnitude;
                    best = i;
                }
            }

            return best;
        }

        private void OnDisable()
        {
            _occupants.Clear();
        }
    }
}
