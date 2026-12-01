using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.VFX;

namespace Enemy
{
    /// <summary>
    /// 디졸브 셰이더의 _DissolveAmount를 0에서 1까지 올려 캐릭터를 녹여 없애고, 같은 순간 VFX Graph 입자를 재생한다.
    /// Gabriel Aguiar의 Disintegrate 튜토리얼 구조를 그대로 따른 테스트용 컨트롤러로, 스페이스바로 실행한다.
    /// </summary>
    public class DissolvingController : MonoBehaviour
    {
        private static readonly int s_dissolveAmountId = Shader.PropertyToID("_DissolveAmount");

        [Header("References")]
        [SerializeField] private SkinnedMeshRenderer _skinnedMesh;
        [SerializeField] private VisualEffect _vfxGraph;
        // 비워 두면 애니메이션 없이 디졸브만 재생한다
        [SerializeField] private Animator _animator;
        [SerializeField] private string _dieStateName = "Die";

        [Header("Dissolve")]
        // 한 번 갱신할 때 _DissolveAmount에 더하는 양
        [SerializeField] private float _dissolveRate = 0.0125f;
        // 갱신 간격(초)
        [SerializeField] private float _refreshRate = 0.025f;

        private Material[] _skinnedMaterials;

        private void Start()
        {
            if (_skinnedMesh != null)
            {
                _skinnedMaterials = _skinnedMesh.materials;
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            {
                StartCoroutine(DissolveCo());
            }
        }

        private IEnumerator DissolveCo()
        {
            if (_animator != null && !string.IsNullOrEmpty(_dieStateName))
            {
                _animator.CrossFadeInFixedTime(_dieStateName, 0.1f);
            }

            if (_vfxGraph != null)
            {
                _vfxGraph.Play();
            }

            if (_skinnedMaterials == null || _skinnedMaterials.Length == 0)
            {
                yield break;
            }

            float counter = 0f;
            while (_skinnedMaterials[0].GetFloat(s_dissolveAmountId) < 1f)
            {
                counter += _dissolveRate;
                foreach (Material material in _skinnedMaterials)
                {
                    material.SetFloat(s_dissolveAmountId, counter);
                }

                yield return new WaitForSeconds(_refreshRate);
            }
        }
    }
}
