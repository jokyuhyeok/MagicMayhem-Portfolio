using System;
using UnityEngine;

namespace Enemy
{
    public class EnemyPlayerDetector : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField, Min(0f)] private float _detectionDistance = 12f;

        private PartyManager _partyManager;
        private bool _hasDetected;
        private bool _suppressed;

        public bool HasDetected => _hasDetected;

        public Transform CurrentTarget
        {
            get
            {
                if (_partyManager == null || _partyManager.IsDefeated)
                    return null;

                IPartyMember member = _partyManager.Current;

                if (member == null || member.IsDead || !member.Transform.gameObject.activeInHierarchy)
                    return null;

                return member.Transform;
            }
        }

        public event Action OnDetected;

        // 원거리 공격이 노릴 대상의 몸 중심. 플레이어 루트의 콜라이더(CharacterController) 중심을 쓰고, 없으면 대상 위치를 쓴다
        public static Vector3 GetAimPoint(Transform target)
        {
            return target.TryGetComponent(out Collider body) ? body.bounds.center : target.position;
        }

        // 발견 여부를 되돌린다. 감지를 켜고 끄는 일은 상태 머신이 한다
        public void ResetDetection()
        {
            _hasDetected = false;
            _suppressed = false;
        }

        // 연출 중에는 거리 안에 들어와도 발견하지 않게 막는다. 풀에서 다시 꺼낼 때(ResetDetection)도 풀린다
        public void SetSuppressed(bool suppressed)
        {
            _suppressed = suppressed;
        }

        // 거리와 상관없이 바로 발견시킨다 (연출이 끝난 순간 등). 이미 발견했거나 노릴 대상이 없으면 무시한다
        public void ForceDetect()
        {
            _suppressed = false;

            if (_hasDetected || CurrentTarget == null)
                return;

            _hasDetected = true;
            enabled = false;
            OnDetected?.Invoke();
        }

        private void Awake()
        {
            _partyManager = FindFirstObjectByType<PartyManager>();

            if (_partyManager == null)
                Debug.LogError("씬에 PartyManager가 없어 추적 대상을 얻을 수 없습니다.", this);
        }

        private void Update()
        {
            if (_hasDetected || _suppressed)
                return;

            Transform target = CurrentTarget;

            if (target == null)
                return;

            if ((target.position - transform.position).sqrMagnitude > _detectionDistance * _detectionDistance)
                return;

            _hasDetected = true;
            enabled = false;
            OnDetected?.Invoke();
        }
    }
}
