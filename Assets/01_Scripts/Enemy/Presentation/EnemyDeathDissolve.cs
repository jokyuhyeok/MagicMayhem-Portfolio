using System;
using System.Collections;
using UnityEngine;
using UnityEngine.VFX;

namespace Enemy
{
    /// <summary>
    /// 적이 죽으면(<see cref="EnemyHealth.OnDied"/>) 사망 모션이 끝나고 잠시 뒤 몸을 툰 디졸브 머티리얼로 바꿔 녹여 없애고, 같은 순간 몸 표면에서 입자를 뿌린다.
    /// 판정 코드는 건드리지 않고 사망 알림과 Animator의 사망 모션 상태만 읽는다. 풀 재사용과 체크포인트 복구를 위해 켜질 때와 HP가 복구될 때 원래 모습으로 돌린다.
    /// 디졸브 진행은 경과 시간 기준이라 프레임레이트와 관계없이 같은 길이로 끝난다.
    /// </summary>
    public class EnemyDeathDissolve : MonoBehaviour
    {
        private static readonly int s_dissolveAmountId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int s_vfxDurationId = Shader.PropertyToID("Duration");

        [Serializable]
        private class DissolveTarget
        {
            public Renderer Renderer;
            // 원래 머티리얼과 같은 텍스처·색을 쓰는 SG_ToonDissolve 머티리얼. 렌더러의 머티리얼 칸 수만큼 같은 것을 채운다
            public Material DissolveMaterial;
        }

        [Header("References")]
        [SerializeField] private EnemyHealth _health;
        [SerializeField] private DissolveTarget[] _targets;
        // 몸 표면 입자(VFX_Disintegrate). 비워 두면 디졸브만 한다
        [SerializeField] private VisualEffect _vfx;

        [Header("Death Motion")]
        // 사망 모션 Animator. 비워 두면 자식에서 찾는다
        [SerializeField] private Animator _animator;
        // 사망 모션 상태 이름 (Base Layer)
        [SerializeField] private string _dieStateName = "Die";
        // 사망 모션 상태에 들어가지 못해도 이 시간(초)이 지나면 모션이 끝난 것으로 본다
        [SerializeField, Min(0f)] private float _dieMotionTimeout = 5f;

        [Header("Timing")]
        // 사망 모션이 끝난 뒤 녹기 시작하기까지의 시간(초)
        [SerializeField, Min(0f)] private float _delayAfterDeathMotion = 3f;
        // 디졸브가 0에서 1까지 진행되는 시간(초). 입자 방출 시간도 같다. 풀 반환(WaveMonster)은 입자 수명까지 끝난 뒤여야 한다
        [SerializeField, Min(0.01f)] private float _duration = 0.9f;

        private int _dieStateHash;
        private Material[][] _originalMaterials;
        private Material[] _dissolveInstances;
        private Coroutine _routine;
        private bool _isDissolved;

        // 사망 디졸브에 쓰는 렌더러와 디졸브 머티리얼 원본 (등장 디졸브가 같은 텍스처·색으로 쓴다)
        public int DissolveTargetCount => _targets != null ? _targets.Length : 0;

        public bool TryGetDissolveTarget(int index, out Renderer renderer, out Material material)
        {
            DissolveTarget target = _targets != null && index >= 0 && index < _targets.Length ? _targets[index] : null;
            renderer = target?.Renderer;
            material = target?.DissolveMaterial;
            return renderer != null && material != null;
        }

        private void Awake()
        {
            if (_health == null)
            {
                TryGetComponent(out _health);
            }

            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>();
            }

            _dieStateHash = Animator.StringToHash(_dieStateName);
            CacheMaterials();
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDied += OnDied;
                _health.OnHealthRestored += OnHealthRestored;
            }

            RestoreAppearance();
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDied -= OnDied;
                _health.OnHealthRestored -= OnHealthRestored;
            }

            RestoreAppearance();
        }

        private void OnDestroy()
        {
            if (_dissolveInstances == null)
            {
                return;
            }

            foreach (Material instance in _dissolveInstances)
            {
                if (instance != null)
                {
                    Destroy(instance);
                }
            }
        }

        // 원래 머티리얼과, 렌더러마다 하나씩 쓸 디졸브 머티리얼 인스턴스를 만들어 둔다 (풀 재사용 중에는 다시 만들지 않는다)
        private void CacheMaterials()
        {
            int count = _targets != null ? _targets.Length : 0;
            _originalMaterials = new Material[count][];
            _dissolveInstances = new Material[count];

            for (int i = 0; i < count; i++)
            {
                DissolveTarget target = _targets[i];
                if (target == null || target.Renderer == null || target.DissolveMaterial == null)
                {
                    continue;
                }

                _originalMaterials[i] = target.Renderer.sharedMaterials;
                _dissolveInstances[i] = new Material(target.DissolveMaterial) { name = target.DissolveMaterial.name + " (Instance)" };
            }
        }

        private void OnDied(EnemyHealth health)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            if (_routine != null)
            {
                StopCoroutine(_routine);
            }

            _routine = StartCoroutine(DissolveRoutine());
        }

        // 체크포인트 복귀처럼 살아 있는 상태로 복구되면 원래 모습으로 돌린다. 죽은 채 복구되면 곧 꺼지므로 그대로 둔다
        private void OnHealthRestored(float ratio)
        {
            if (_health != null && !_health.IsDead)
            {
                RestoreAppearance();
            }
        }

        private IEnumerator DissolveRoutine()
        {
            yield return WaitForDeathMotionEnd();

            if (_delayAfterDeathMotion > 0f)
            {
                yield return new WaitForSeconds(_delayAfterDeathMotion);
            }

            ApplyDissolveMaterials(0f);

            if (_vfx != null)
            {
                _vfx.SetFloat(s_vfxDurationId, _duration);
                _vfx.Play();
            }

            float elapsed = 0f;
            while (elapsed < _duration)
            {
                elapsed += Time.deltaTime;
                SetAmount(Mathf.Clamp01(elapsed / _duration));
                yield return null;
            }

            SetAmount(1f);
            _routine = null;
        }

        // 사망 모션 상태에 들어가 한 번 끝까지 재생될 때까지 기다린다 (전이 중에는 끝난 것으로 보지 않는다)
        private IEnumerator WaitForDeathMotionEnd()
        {
            if (_animator == null)
            {
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < _dieMotionTimeout)
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                if (state.shortNameHash == _dieStateHash && !_animator.IsInTransition(0) && state.normalizedTime >= 1f)
                {
                    yield break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private void ApplyDissolveMaterials(float amount)
        {
            for (int i = 0; i < _dissolveInstances.Length; i++)
            {
                Material instance = _dissolveInstances[i];
                if (instance == null)
                {
                    continue;
                }

                instance.SetFloat(s_dissolveAmountId, amount);
                Material[] slots = new Material[_originalMaterials[i].Length];
                for (int s = 0; s < slots.Length; s++)
                {
                    slots[s] = instance;
                }

                _targets[i].Renderer.sharedMaterials = slots;
            }

            _isDissolved = true;
        }

        private void SetAmount(float amount)
        {
            foreach (Material instance in _dissolveInstances)
            {
                if (instance != null)
                {
                    instance.SetFloat(s_dissolveAmountId, amount);
                }
            }
        }

        private void RestoreAppearance()
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            if (_vfx != null)
            {
                _vfx.Reinit();
            }

            if (!_isDissolved || _originalMaterials == null)
            {
                return;
            }

            for (int i = 0; i < _originalMaterials.Length; i++)
            {
                if (_originalMaterials[i] != null && _targets[i].Renderer != null)
                {
                    _targets[i].Renderer.sharedMaterials = _originalMaterials[i];
                }
            }

            _isDissolved = false;
        }
    }
}
