using Unity.AI.Navigation;
using UnityEngine;

namespace ElementObstacle
{
    // 번개 속성 공격으로 충전되고, 100이 되면 입구를 막고 있던 셔터가 말려 올라가며 통로가 열린다
    // 셔터 메쉬의 아래쪽 꼭짓점만 올리고 옆면 슬랫 무늬(UV)를 같이 밀어 올려, 셔터가 위로 감겨 들어가는 것처럼 보이게 한다
    // 통로를 막는 콜라이더는 이 오브젝트의 형제에 둔다 (ElectricCrossingBarrier와 같은 구조)
    // 닫힌 셔터 자리는 NavMesh가 끊겨 있으므로, 다 열리면 _passageLink를 켜서 가게 안 몬스터가 밖으로 나올 길을 잇는다
    public class ElectricShopShutter : ElementChargeSource, IDamageable
    {
        private const float RequiredCharge = 100f;

        [SerializeField] private MeshFilter _curtain;
        [SerializeField] private Collider _hitCollider;
        [SerializeField] private Collider _passageBlocker;
        [SerializeField] private NavMeshLink _passageLink; // 열린 입구를 지나는 길 (선택)
        [SerializeField] private float _openBottom; // 다 올라갔을 때 셔터 아래 끝 높이 (셔터 로컬 Y)
        [SerializeField, Min(0.01f)] private float _uvPerUnit = 1.25f; // 슬랫 무늬가 로컬 1만큼 올라갈 때 바뀌는 V
        [SerializeField, Min(0.01f)] private float _chargePerHit = 20f;
        [SerializeField, Min(0.01f)] private float _openDuration = 2f;
        [SerializeField] private float _charge;

        private Mesh _mesh;
        private Vector3[] _closedVertices;
        private Vector2[] _closedUvs;
        private Vector3[] _vertices;
        private Vector2[] _uvs;
        private bool[] _isBottom;
        private bool[] _isSide;
        private float _closedBottom;
        private float _progress;
        public override bool IsCharged => _charge >= RequiredCharge;
        public override float ChargeRatio => _charge / RequiredCharge;

        public override void ResetCharge()
        {
            _charge = 0f;
            _progress = 0f;
            ApplyProgress(0f);
            _hitCollider.enabled = true;
            _passageBlocker.enabled = true;
            SetPassageLink(false);
        }

        private void Awake()
        {
            SetPassageLink(false);

            // 인스턴스 메쉬: 여러 개를 배치해도 따로 움직인다
            _mesh = Instantiate(_curtain.sharedMesh);
            _curtain.sharedMesh = _mesh;
            _closedVertices = _mesh.vertices;
            _closedUvs = _mesh.uv;
            Vector3[] normals = _mesh.normals;
            _vertices = (Vector3[])_closedVertices.Clone();
            _uvs = (Vector2[])_closedUvs.Clone();

            _closedBottom = float.MaxValue;
            for (int i = 0; i < _closedVertices.Length; i++)
                _closedBottom = Mathf.Min(_closedBottom, _closedVertices[i].y);

            _isBottom = new bool[_closedVertices.Length];
            _isSide = new bool[_closedVertices.Length];
            for (int i = 0; i < _closedVertices.Length; i++)
            {
                _isBottom[i] = _closedVertices[i].y < _closedBottom + 0.001f;
                _isSide[i] = Mathf.Abs(normals[i].y) < 0.5f;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
        }

        public void TakeDamage(DamageInfo info)
        {
            if (_charge >= RequiredCharge || info.Element != DamageElement.Lightning)
                return;

            float amount = ChargeAmount(info, _chargePerHit);
            _charge = AddCharge(_charge, amount, RequiredCharge);
        }

        private void Update()
        {
            if (_charge < RequiredCharge || _progress >= 1f)
                return;

            _progress = Mathf.Min(1f, _progress + Time.deltaTime / _openDuration);
            ApplyProgress(Mathf.SmoothStep(0f, 1f, _progress));

            if (_progress >= 1f)
            {
                _hitCollider.enabled = false;
                _passageBlocker.enabled = false;
                SetPassageLink(true);
            }
        }

        private void SetPassageLink(bool open)
        {
            if (_passageLink != null)
                _passageLink.enabled = open;
        }

        // t = 0: 다 내려옴, 1: 다 올라감
        private void ApplyProgress(float t)
        {
            float rise = (_openBottom - _closedBottom) * t;

            for (int i = 0; i < _vertices.Length; i++)
            {
                Vector3 vertex = _closedVertices[i];
                Vector2 uv = _closedUvs[i];

                // 아래 끝은 올라가고, 위쪽은 제자리에서 무늬만 위로 밀린다 (아래 끝의 무늬는 그대로 따라 올라간다)
                if (_isBottom[i])
                    vertex.y += rise;
                else if (_isSide[i])
                    uv.y -= rise * _uvPerUnit;

                _vertices[i] = vertex;
                _uvs[i] = uv;
            }

            _mesh.vertices = _vertices;
            _mesh.uv = _uvs;
            _mesh.RecalculateBounds();
        }
    }
}
