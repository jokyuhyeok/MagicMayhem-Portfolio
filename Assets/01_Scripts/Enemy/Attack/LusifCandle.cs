using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif의 페이즈 전환 공격에 쓰는 양초 하나. 불 속성 피해를 한 번 받으면 켜지고 주변에 보호막이 생긴다.
    /// 불 속성이 아닌 피해(보스 근접 판정 등)는 무시한다. 플레이어 공격이 맞힐 수 있도록 트리거가 아닌 콜라이더를 함께 둔다.
    /// 생성과 제거, 필드 전체 공격 판정은 LusifPhaseTransition이 한다.
    /// 켜지기 전에는 플레이어 일반 공격의 자동 조준 대상이다 (TargetRegistry.AutoAimOnly. 락온·미니맵에는 나타나지 않는다).
    /// </summary>
    public class LusifCandle : MonoBehaviour, IDamageable, ITargetable
    {
        [SerializeField, Min(0.1f)] private float _shieldRadius = 3f;

        private Collider _collider;

        [ShowInInspector, ReadOnly] public bool IsLit { get; private set; }
        public float ShieldRadius => _shieldRadius;

        // 자동 조준이 바라볼 위치 (콜라이더 중심. 없으면 루트)
        public Vector3 AimPosition => _collider != null ? _collider.bounds.center : transform.position;
        // 켜진 양초는 더 칠 이유가 없으므로 자동 조준에서 빠진다
        public bool IsTargetable => isActiveAndEnabled && !IsLit;

        // 켜지는 순간 한 번 알린다. 양초 프리팹의 불꽃·보호막 이펙트가 받는다
        public event Action OnLit;

        private void Awake()
        {
            _collider = GetComponent<Collider>();
        }

        private void OnEnable()
        {
            TargetRegistry.RegisterAutoAimOnly(this);
        }

        private void OnDisable()
        {
            TargetRegistry.UnregisterAutoAimOnly(this);
        }

        public void TakeDamage(DamageInfo info)
        {
            if (IsLit || info.Element != DamageElement.Fire)
                return;

            IsLit = true;
            OnLit?.Invoke();
        }

        // 지점이 켜진 보호막 안인가. 높이는 무시하고 수평 거리로 잰다
        public bool IsShielding(Vector3 point)
        {
            if (!IsLit)
                return false;

            Vector3 offset = point - transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= _shieldRadius * _shieldRadius;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsLit ? new Color(1f, 0.8f, 0.3f) : new Color(0.6f, 0.6f, 0.6f);
            Vector3 center = transform.position;
            const int Segments = 48;

            for (int i = 0; i < Segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / Segments;
                float a1 = (i + 1) * Mathf.PI * 2f / Segments;
                Gizmos.DrawLine(center + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * _shieldRadius,
                    center + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * _shieldRadius);
            }
        }

#if UNITY_EDITOR
        [Button("불 붙이기"), HideInEditorMode]
        private void TestLight()
        {
            TakeDamage(new DamageInfo { Element = DamageElement.Fire });
        }
#endif
    }
}
