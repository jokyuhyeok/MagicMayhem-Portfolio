using System.Collections;
using System.Collections.Generic;
using ElementObstacle;
using UI;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 일반 스테이지 몬스터의 등장 연출. 웨이브가 시작되기 전에는 일렁이는 투명 효과(Mesh Effect)를 두른 채 제자리에서 기다리고(무적·조준 불가·발견 안 함),
    /// 웨이브가 시작되면(<see cref="Reveal"/>) 아래에서 위로 올라오는 디졸브로 모습을 드러낸 뒤 바로 플레이어를 발견한다.
    /// 디졸브는 사망 디졸브 머티리얼(<see cref="EnemyDeathDissolve"/>)의 사본을 높이 기준 셰이더로 바꿔 쓰고, 경계 색은 속성에 맞춘다.
    /// 웨이브 쪽(MonsterSpawnEffect)이 실행 중에 붙여 <see cref="Begin"/>을 부르고, 웨이브가 시작되면 WavePoint가 <see cref="Reveal"/>을 부른다. 풀로 돌아가거나 꺼지면 원래 상태로 돌린다
    /// </summary>
    public class EnemySpawnReveal : MonoBehaviour
    {
        private static readonly int s_dissolveAmountId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int s_dissolveColorId = Shader.PropertyToID("_DissolveColor");
        private static readonly int s_dissolveWidthId = Shader.PropertyToID("_DissolveWidth");
        private static readonly int s_riseBottomId = Shader.PropertyToID("_RiseBottom");
        private static readonly int s_riseHeightId = Shader.PropertyToID("_RiseHeight");
        private static readonly int s_riseNoiseId = Shader.PropertyToID("_RiseNoise");

        private const float StartAmount = 0.92f;

        private enum Phase { None, Hidden, Revealing }

        private readonly List<(Renderer Renderer, Material[] Original, Material Instance)> _swapped = new();
        private EnemyHealth _health;
        private EnemyPlayerDetector _detector;
        private TargetableEnemy _targetable;
        private EnemyDeathDissolve _deathDissolve;
        private EliteHudBinder _eliteHud;

        private ElementMeshEffect _shimmer;
        private Shader _riseShader;
        private Color _edgeColor;
        private float _duration;
        private Phase _phase;
        private Coroutine _routine;

        public bool IsHidden => _phase != Phase.None;

        private void Awake()
        {
            TryGetComponent(out _health);
            TryGetComponent(out _detector);
            TryGetComponent(out _targetable);
            TryGetComponent(out _deathDissolve);
            TryGetComponent(out _eliteHud);
        }

        // shimmerPrefab: 기다리는 동안 두를 Mesh Effect, riseShader: 높이 기준 디졸브 셰이더(SG_ToonDissolveRise), edgeColor: 디졸브 경계 색(HDR)
        public void Begin(GameObject shimmerPrefab, Shader riseShader, Color edgeColor, float duration)
        {
            End();

            _riseShader = riseShader;
            _edgeColor = edgeColor;
            _duration = Mathf.Max(0.05f, duration);

            if (shimmerPrefab != null)
            {
                _shimmer = new ElementMeshEffect(GetComponentsInChildren<Renderer>(), shimmerPrefab);
                _shimmer.SetOpacity(1f);
            }

            SetDormant(true);
            SetEliteHudHidden(true);
            _phase = Phase.Hidden;
        }

        // 어느 몬스터든 디졸브로 드러나기 시작한 순간. 소리처럼 몬스터마다 구독할 수 없는 곳이 쓴다
        public static event System.Action<EnemySpawnReveal> Revealed;

        // 숨어 있으면 디졸브로 드러내기 시작한다. 이미 드러나는 중이거나 숨어 있지 않으면 무시한다
        public void Reveal()
        {
            if (_phase != Phase.Hidden || !isActiveAndEnabled)
                return;

            _routine = StartCoroutine(RevealRoutine());
            Revealed?.Invoke(this);
        }

        private IEnumerator RevealRoutine()
        {
            _phase = Phase.Revealing;
            ClearShimmer();
            ApplyRiseMaterials();

            // 높이 마스크(RiseMask)의 최댓값이 약 0.9라 그 근처에서 시작해 빈 화면 없이 바로 아래부터 드러나게 하고, 0보다 조금 작게 끝내 위쪽 끝까지 다 드러낸다
            for (float t = 0f; t < _duration; t += Time.deltaTime)
            {
                SetAmount(Mathf.Lerp(StartAmount, -0.05f, t / _duration));
                yield return null;
            }

            RestoreMaterials();
            SetDormant(false);
            _phase = Phase.None;
            _routine = null;

            Finish();
        }

        // 다 드러난 몬스터가 바로 플레이어를 발견하고, 엘리트면 상단 체력바를 띄운다
        private void Finish()
        {
            SetEliteHudHidden(false);

            if (_detector != null)
                _detector.ForceDetect();
        }

        private void SetEliteHudHidden(bool hidden)
        {
            if (_eliteHud != null)
                _eliteHud.SetHudHidden(hidden);
        }

        private void ApplyRiseMaterials()
        {
            if (_deathDissolve == null || _riseShader == null)
                return;

            for (int i = 0; i < _deathDissolve.DissolveTargetCount; i++)
            {
                if (!_deathDissolve.TryGetDissolveTarget(i, out Renderer renderer, out Material source))
                    continue;

                Bounds bounds = renderer.bounds;
                var instance = new Material(source) { name = source.name + " (Rise)", shader = _riseShader };
                instance.SetColor(s_dissolveColorId, _edgeColor);
                instance.SetFloat(s_dissolveWidthId, 0.06f);
                instance.SetFloat(s_riseBottomId, bounds.min.y);
                instance.SetFloat(s_riseHeightId, Mathf.Max(0.1f, bounds.size.y));
                instance.SetFloat(s_riseNoiseId, 0.25f);
                instance.SetFloat(s_dissolveAmountId, StartAmount);

                Material[] original = renderer.sharedMaterials;
                var slots = new Material[original.Length];
                for (int s = 0; s < slots.Length; s++)
                    slots[s] = instance;

                renderer.sharedMaterials = slots;
                _swapped.Add((renderer, original, instance));
            }
        }

        private void SetAmount(float amount)
        {
            foreach (var entry in _swapped)
            {
                if (entry.Instance != null)
                    entry.Instance.SetFloat(s_dissolveAmountId, amount);
            }
        }

        private void RestoreMaterials()
        {
            foreach (var entry in _swapped)
            {
                if (entry.Renderer != null)
                    entry.Renderer.sharedMaterials = entry.Original;

                if (entry.Instance != null)
                    Destroy(entry.Instance);
            }

            _swapped.Clear();
        }

        private void ClearShimmer()
        {
            _shimmer?.Dispose();
            _shimmer = null;
        }

        // 기다리는 동안: 피해·조준·발견을 막는다
        private void SetDormant(bool dormant)
        {
            if (_health != null)
                _health.SetInvulnerable(dormant);

            if (_targetable != null)
                _targetable.SetHidden(dormant);

            if (_detector != null)
                _detector.SetSuppressed(dormant);
        }

        // 연출을 끊고 원래 상태로 되돌린다 (풀 반환, 다시 Begin할 때)
        private void End()
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            ClearShimmer();
            RestoreMaterials();

            if (_phase != Phase.None)
            {
                SetDormant(false);
                SetEliteHudHidden(false);
            }

            _phase = Phase.None;
        }

        private void OnDisable()
        {
            End();
        }
    }
}
