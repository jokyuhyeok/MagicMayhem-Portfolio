using System;
using System.Collections;
using UI;
using UnityEngine;
using UnityEngine.Events;

namespace ElementObstacle
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MinimapMarker))]
    public class ElementStone : ElementChargeSource, IDamageable
    {
        [Tooltip("배치 개체별 고유 ID. 씬 배치/복제 시 자동 생성하며, 저장 후에는 변경하지 마세요.")]
        [SerializeField] private string _stoneId;
        [SerializeField] private DamageElement _element = DamageElement.Lightning;
        [SerializeField, Min(0.01f)] private float _requiredCharge = 50f;
        [SerializeField, Min(0.01f)] private float _chargePerHit = 10f;
        [SerializeField] private Collider _hitCollider;
        [Tooltip("흡수할 때 지급하는 마력석(스킬 강화 재화) 수")]
        [SerializeField, Min(0)] private int _currencyReward = 1;
        [Header("흡수 연출")]
        [SerializeField, Min(0.1f)] private float _absorptionDuration = 0.9f;
        [SerializeField, Min(0.1f)] private float _disappearDuration = 1.1f;
        [SerializeField] private Color _absorptionColor = new Color(0.371f, 0.392f, 1f, 1f);
        [SerializeField] private ParticleSystem _absorptionParticles;
        [SerializeField] private ElementStoneShatter _shatter;
        [SerializeField] private UnityEvent _onCollected = new();

        private enum State { Charging, Absorbing, Collected }
        private State _state;
        private float _charge;
        private float _retryAt;
        private PartyManager _party;
        private MinimapMarker _marker;
        private bool _ready;
        private bool _initialized;
        private Vector3 _absorptionOrigin;
        private Bounds _absorbBounds;

        // 저장 성공 시 한 번 발행. 불/전기 보상은 추후 이 이벤트에 연결한다.
        public event Action<ElementStone> Collected;
        // 플레이어 공격이 닿을 때마다 발행. bool은 속성이 맞아 충전되었는지 여부
        public event Action<ElementStone, DamageInfo, bool> Hit;
        public DamageElement Element => _element;
        public string StoneId => _stoneId;
        public override DamageElement RequiredElement => _element;
        public override bool IsCharged => _state != State.Charging || _charge >= _requiredCharge;
        public override float ChargeRatio => Mathf.Clamp01(_charge / _requiredCharge);

        private void Awake()
        {
            if (_shatter == null)
            {
                _shatter = GetComponent<ElementStoneShatter>();
            }
            _marker = GetComponent<MinimapMarker>();
            _marker.SetKind(_element == DamageElement.Fire ? MinimapMarkerKind.FireStone : MinimapMarkerKind.LightningStone);
            _marker.SetVisible(false);
        }

        private void Start()
        {
            _party = FindFirstObjectByType<PartyManager>();
            if (_party == null || _hitCollider == null || string.IsNullOrWhiteSpace(_stoneId) ||
                (_element != DamageElement.Fire && _element != DamageElement.Lightning) || GameFlow.Current == null)
            {
                Debug.LogError("[ElementStone] 파티, Collider, 고유 ID, 속성 또는 저장 데이터를 확인하세요.", this);
                if (_hitCollider != null) _hitCollider.enabled = false;
                enabled = false;
                return;
            }
            foreach (var other in FindObjectsByType<ElementStone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (other != this && other._stoneId == _stoneId)
                {
                    Debug.LogError($"[ElementStone] 중복 StoneId: {_stoneId}", this);
                    _hitCollider.enabled = false;
                    enabled = false;
                    return;
                }
            _initialized = true;
            if (GameFlow.IsElementStoneCollected(_stoneId))
            {
                HideCollected();
                return;
            }
            _ready = true;
            _marker.SetVisible(true);
        }

        private void OnEnable()
        {
            // 흡수 중 비활성화/재활성화되어도 저장된 개체는 다시 나오지 않는다.
            if (_initialized && GameFlow.IsElementStoneCollected(_stoneId)) HideCollected();
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!_ready || _state != State.Charging || !IsPlayerAttack(info.Source)) return;
            bool matches = info.Element == _element;
            if (matches) _charge = AddCharge(_charge, ChargeAmount(info, _chargePerHit), _requiredCharge);
            // 타격음·불꽃 연출용. 속성이 맞지 않아 충전되지 않는 타격도 알린다
            Hit?.Invoke(this, info, matches);
            if (matches) TryAbsorb();
        }

        private bool IsPlayerAttack(GameObject source)
        {
            if (source == null || _party == null) return false;
            for (int i = 0; i < _party.MemberCount; i++)
            {
                var member = _party.GetMember(i);
                if (member != null && source.transform.IsChildOf(member.Transform)) return true;
            }
            return false;
        }

        private void Update()
        {
            if (_ready && _state == State.Charging && IsCharged && Time.unscaledTime >= _retryAt)
                TryAbsorb();
        }

        private void TryAbsorb()
        {
            if (!IsCharged || _state != State.Charging || _party.IsDefeated || _party.Current == null) return;
            _retryAt = Time.unscaledTime + 2f;
            if (!GameFlow.TryCollectElementStone(_stoneId, _currencyReward, out string error))
            {
                Debug.LogError($"[ElementStone] 수집 저장 실패 (재시도 예정): {error}", this);
                return;
            }
            _state = State.Absorbing;
            _absorbBounds = _hitCollider.bounds;
            _absorptionOrigin = _absorbBounds.center;
            _hitCollider.enabled = false;
            _marker.SetVisible(false);
            StartCoroutine(AbsorbRoutine());
            Collected?.Invoke(this);
            _onCollected.Invoke();
        }

        private ParticleSystem MakeParticles(Vector3 position)
        {
            if (_absorptionParticles == null) return null;
            var ps = Instantiate(_absorptionParticles, position, Quaternion.identity);
            var main = ps.main;
            main.startColor = _absorptionColor;
            var homing = ps.gameObject.AddComponent<ElementStoneAbsorptionParticles>();
            homing.Begin(_party, ps, _absorptionDuration);
            Destroy(ps.gameObject, _absorptionDuration + 2f);
            return ps;
        }

        private IEnumerator AbsorbRoutine()
        {
            // 조각나며 깨지는 연출이 있으면 그걸 쓴다
            var breaker = GetComponent<ElementStoneBreak>();
            if (breaker != null && breaker.CanPlay)
            {
                yield return breaker.Play(_absorbBounds, _element);
                MakeParticles(breaker.AbsorptionOrigin);
                HideCollected();
                yield break;
            }

            if (_shatter != null && _shatter.Prepare())
            {
                yield return _shatter.Play();
                MakeParticles(_shatter.AbsorptionOrigin);
                HideCollected();
                yield break;
            }

            // 외형은 원래 자리에 남아 소멸한다. 흡수되는 것은 이후 생성한 입자뿐이다.
            Vector3 origin = _absorptionOrigin;
            var systems = GetComponentsInChildren<ParticleSystem>(true);
            var initialColors = new Color[systems.Length];
            for (int i = 0; i < systems.Length; i++) initialColors[i] = systems[i].main.startColor.color;
            for (float elapsed = 0; elapsed < _disappearDuration; elapsed += Time.deltaTime)
            {
                ApplyDisappear(systems, initialColors, Mathf.Clamp01(elapsed / _disappearDuration));
                yield return null;
            }
            foreach (var ps in systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            MakeParticles(origin);
            // 흡수 입자는 독립 오브젝트라, 돌의 비활성화나 캐릭터 교체에도 연출을 마친다.
            HideCollected();
        }

        private void ApplyDisappear(ParticleSystem[] systems, Color[] colors, float progress)
        {
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                bool cube = renderer != null && renderer.renderMode == ParticleSystemRenderMode.Mesh &&
                    renderer.mesh != null && renderer.mesh.name.StartsWith("Cube_", StringComparison.Ordinal);
                if (_element == DamageElement.Fire && cube)
                {
                    // 보스 실드와 같은 UberFX 노이즈 침식. 밝기는 보존하고 Y(침식)만 변경한다.
                    var data = ps.customData;
                    data.enabled = true;
                    data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
                    data.SetVector(ParticleSystemCustomData.Custom1, 1,
                        new ParticleSystem.MinMaxCurve(Mathf.Lerp(1.3f, 2.15f, progress)));
                }
                var main = ps.main;
                Color tint = colors[i];
                // 전기: 부드럽게 흐려짐. 불: 큐브 침식이 끝날 때 남은 빛과 바닥 문양도 소멸.
                float fade = _element == DamageElement.Lightning ? Mathf.SmoothStep(0f, 1f, progress)
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, progress));
                tint.a *= 1f - fade;
                main.startColor = tint;
                // 기존 버스트 입자의 startColor도 갱신해야 현재 떠 있는 큐브에 즉시 반영된다.
                int count = ps.particleCount;
                if (_fadeParticles.Length < count) _fadeParticles = new ParticleSystem.Particle[count];
                count = ps.GetParticles(_fadeParticles);
                for (int j = 0; j < count; j++) _fadeParticles[j].startColor = tint;
                ps.SetParticles(_fadeParticles, count);
            }
        }

        private ParticleSystem.Particle[] _fadeParticles = new ParticleSystem.Particle[16];

        private void HideCollected()
        {
            _state = State.Collected;
            _ready = false;
            if (_marker != null) _marker.SetVisible(false);
            if (_hitCollider != null) _hitCollider.enabled = false;
            gameObject.SetActive(false);
        }

        public override void ResetCharge()
        {
            // WavePoint의 초기화가 연결돼도 이미 수집한 돌을 되살리지 않는다.
            if (_state != State.Charging) return;
            _charge = 0f;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += EnsureSceneId;
        }

        private void EnsureSceneId()
        {
            if (this == null || Application.isPlaying || UnityEditor.EditorUtility.IsPersistent(this) ||
                !gameObject.scene.path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) return;
            bool duplicate = false;
            foreach (var other in FindObjectsByType<ElementStone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (other != this && other._stoneId == _stoneId) duplicate = true;
            if (!string.IsNullOrWhiteSpace(_stoneId) && !duplicate) return;
            _stoneId = Guid.NewGuid().ToString("N");
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
    }
}
