using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 속성 폭발 요청을 받아 직접 대상과 반경 안의 주변 적에게 폭발 결과를 한 번씩 보내고,
    /// 화면 정지·카메라 흔들림·폭발음을 폭발당 한 번 낸다.
    /// 게임 시작 때 자동으로 하나 만들어지므로(수치는 Resources의 <see cref="ElementExplosionData"/>) 씬에 따로 두지 않는다.
    /// 게이지와 HP는 모르고 <see cref="IElementBurstReceiver"/> 계약만 안다.
    /// </summary>
    public class ElementExplosionResolver : MonoBehaviour
    {
        private const int OverlapBufferSize = 64;
        private const string DataResourcePath = "Enemy/ElementExplosionData";

        [SerializeField, Required, AssetsOnly] private ElementExplosionData _data;

        // 이펙트를 붙일 바닥을 찾는 광선: 폭발 중심 조금 위에서 아래로
        private const float GroundProbeUp = 0.5f;
        private const float GroundProbeDown = 6f;

        private readonly Collider[] _overlapBuffer = new Collider[OverlapBufferSize];
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private readonly HashSet<IElementBurstReceiver> _neighbors = new HashSet<IElementBurstReceiver>();
        private int _nextBurstId;

        public static ElementExplosionResolver Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            if (Instance != null)
                return;

            ElementExplosionData data = Resources.Load<ElementExplosionData>(DataResourcePath);

            if (data == null)
            {
                Debug.LogError($"Resources/{DataResourcePath}에 ElementExplosionData가 없어 ElementExplosionResolver를 만들지 못했습니다.");
                return;
            }

            var go = new GameObject("[ElementExplosionResolver]");
            DontDestroyOnLoad(go);
            go.AddComponent<ElementExplosionResolver>()._data = data;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // 폭발 요청. info는 폭발을 일으킨 원래 명중, direct는 그 명중을 맞은 적(직접 대상)이다
        public void Request(DamageInfo info, IElementBurstReceiver direct)
        {
            int burstId = ++_nextBurstId;
            Vector3 center = info.Point;

            FindNeighbors(center, direct);

            direct.ReceiveBurst(CreateInfo(info, center, burstId, true, _data.DirectDamage));

            foreach (IElementBurstReceiver neighbor in _neighbors)
                neighbor.ReceiveBurst(CreateInfo(info, center, burstId, false, _data.NeighborDamage));

            // 적이 몇 마리 맞든 화면 정지·흔들림·소리·이펙트는 폭발 한 번에 한 번
            GameFeel.Play(_data.FeelProfile);
            SpawnVfx(center, ChargedElement(info.Element));
        }

        // 폭발은 충전된 속성의 반대 속성 명중으로 일어나므로, 충전돼 있던 속성은 명중 속성의 반대다
        private static DamageElement ChargedElement(DamageElement hitElement)
        {
            return hitElement switch
            {
                DamageElement.Lightning => DamageElement.Fire,
                DamageElement.Fire => DamageElement.Lightning,
                _ => DamageElement.None,
            };
        }

        // 폭발 중심 바로 아래 바닥에 과부하 폭발 이펙트를 띄우고 수명이 지나면 지운다.
        // 폭발 중심은 명중 지점(몸 높이)이라 그대로 두면 공중에 뜨므로, 이펙트(지면 파동 포함)는 바닥에 붙인다
        private void SpawnVfx(Vector3 center, DamageElement chargedElement)
        {
            GameObject prefab = _data.GetVfxPrefab(chargedElement);

            if (prefab == null)
                return;

            GameObject vfx = Instantiate(prefab, GroundBelow(center), Quaternion.identity);
            vfx.transform.localScale *= _data.VfxScale;
            Destroy(vfx, _data.VfxLifetime);
        }

        // 아래로 쏜 광선이 처음 닿는 바닥(적 몸·트리거는 건너뛴다). 찾지 못하면 원래 지점을 쓴다
        private Vector3 GroundBelow(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * GroundProbeUp, Vector3.down, _groundHits, GroundProbeUp + GroundProbeDown, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 ground = point;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _groundHits[i];

                if (hit.distance >= best || hit.collider.GetComponentInParent<IElementBurstReceiver>() != null)
                    continue;

                best = hit.distance;
                ground = hit.point;
            }

            return ground;
        }

        private void FindNeighbors(Vector3 center, IElementBurstReceiver direct)
        {
            _neighbors.Clear();

            int count = Physics.OverlapSphereNonAlloc(center, _data.Radius, _overlapBuffer, _data.HitMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                IElementBurstReceiver receiver = _overlapBuffer[i].GetComponentInParent<IElementBurstReceiver>();

                if (receiver != null && receiver != direct)
                    _neighbors.Add(receiver);
            }
        }

        private static ElementBurstInfo CreateInfo(DamageInfo source, Vector3 center, int burstId, bool isDirect, float amount)
        {
            return new ElementBurstInfo
            {
                Element = source.Element,
                Amount = amount,
                Point = center,
                IsDirect = isDirect,
                BurstId = burstId,
                Source = source.Source
            };
        }
    }
}
