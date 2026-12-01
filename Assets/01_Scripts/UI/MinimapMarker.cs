using System.Collections.Generic;
using UnityEngine;

namespace UI
{
    public enum MinimapMarkerKind
    {
        Enemy,
        Npc,
        Objective,
        FireStone,
        LightningStone,
    }

    // NPC/목표에 붙인다. 등장/제거는 활성 상태, 진행 변경은 SetVisible로 연결한다.
    [DisallowMultipleComponent]
    public sealed class MinimapMarker : MonoBehaviour
    {
        [SerializeField] private MinimapMarkerKind _kind = MinimapMarkerKind.Npc;
        [SerializeField] private bool _visible = true;
        [SerializeField] private Vector3 _offset;
        [Tooltip("켜면 종류 기본색 대신 아래 색으로 그린다 (마력석 빨강·파랑 등)")]
        [SerializeField] private bool _useColor;
        [SerializeField] private Color _color = Color.white;

        private static readonly List<MinimapMarker> s_markers = new();
        private ITargetable _target;

        public static IReadOnlyList<MinimapMarker> All => s_markers;
        public MinimapMarkerKind Kind => _kind;
        public Vector3 Position => transform.position + _offset;
        public bool HasColor => _useColor;
        public Color Color => _color;
        public bool IsVisible => _visible && isActiveAndEnabled && (_kind != MinimapMarkerKind.Enemy || _target == null || _target.IsTargetable);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_markers.Clear();
        }

        private void Awake()
        {
            _target = GetComponentInParent<ITargetable>();
        }

        private void OnEnable()
        {
            if (!s_markers.Contains(this))
            {
                s_markers.Add(this);
            }
        }

        private void OnDisable()
        {
            s_markers.Remove(this);
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
        }

        public void SetKind(MinimapMarkerKind kind)
        {
            _kind = kind;
        }

        public void SetColor(Color color)
        {
            _useColor = true;
            _color = color;
        }
    }
}
