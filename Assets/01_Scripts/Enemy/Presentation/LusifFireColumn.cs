using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 장판에서 솟아오르는 메시 불기둥의 연출. 크기는 처음에 한 번만 정하고 바꾸지 않는다.
    /// Play를 받으면 도토리 불 셰이더의 보이는 높이(_VisibleHeight, 오브젝트 공간)를 감속 이징으로 올려 솟아오르게 하고,
    /// 잠깐 유지한 뒤 가속 이징으로 내려 꼭대기부터 타들어 가듯 꺼지게 한다. 경계는 셰이더가 노이즈로 흔든다.
    /// 머티리얼은 그대로 두고 렌더러별 속성 블록만 바꾼다. 다 꺼지면 렌더러를 끈다.
    /// 메시는 바닥(오브젝트 공간 y = 0)에서 위로 자라는 모양을 전제로 한다.
    /// </summary>
    public class LusifFireColumn : MonoBehaviour
    {
        private static readonly int s_visibleHeightId = Shader.PropertyToID("_VisibleHeight");
        private static readonly int s_cutSoftnessId = Shader.PropertyToID("_CutSoftness");
        private static readonly int s_intensityId = Shader.PropertyToID("_Intensity");

        [SerializeField] private Renderer[] _renderers;
        // 렌더러별 밝기 배율(머티리얼의 _Intensity에 곱한다). 비우거나 짧으면 1이다
        [SerializeField] private float[] _intensityScale;
        // 불기둥의 크기(월드 단위). 시작할 때 한 번만 적용한다
        [SerializeField, Min(0f)] private float _radius = 1.5f;
        [SerializeField, Min(0f)] private float _height = 3f;
        // 메시 꼭대기의 오브젝트 공간 높이. 이 높이까지 보이면 기둥 전체가 보인다
        [SerializeField, Min(0.01f)] private float _meshTop = 2f;
        // 보이는 경계의 부드러운 폭(오브젝트 공간)
        [SerializeField, Min(0.001f)] private float _cutSoftness = 0.35f;
        [SerializeField, Min(0.01f)] private float _riseDuration = 0.18f;
        [SerializeField, Min(0.01f)] private float _lifetime = 1.2f;
        // 수명 중 다 솟은 채로 유지하는 비율. 그 뒤 꼭대기부터 꺼진다
        [SerializeField, Range(0f, 0.9f)] private float _holdRatio = 0.35f;

        private float _startTime = -1f;
        private MaterialPropertyBlock _block;
        private float[] _intensity;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _intensity = new float[_renderers.Length];

            for (int i = 0; i < _renderers.Length; i++)
            {
                Material material = _renderers[i] != null ? _renderers[i].sharedMaterial : null;
                float baseIntensity = material != null && material.HasProperty(s_intensityId) ? material.GetFloat(s_intensityId) : 1f;
                float scale = _intensityScale != null && i < _intensityScale.Length ? _intensityScale[i] : 1f;
                _intensity[i] = baseIntensity * scale;
            }

            transform.localScale = new Vector3(_radius, _height, _radius);
            SetVisible(false);
        }

        public void Play()
        {
            _startTime = Time.time;
            Apply(0f);
            SetVisible(true);
        }

        private void Update()
        {
            if (_startTime < 0f)
                return;

            float elapsed = Time.time - _startTime;
            Apply(elapsed);

            if (elapsed >= _lifetime)
            {
                _startTime = -1f;
                SetVisible(false);
            }
        }

        // 경계 폭만큼 아래(완전히 숨김)에서 꼭대기 위(완전히 보임)까지 보이는 높이를 움직인다
        private void Apply(float elapsed)
        {
            float hidden = -_cutSoftness * 2f;
            float shown = _meshTop + _cutSoftness * 2f;
            float rise = EnemyEasing.OutCubic(Mathf.Clamp01(elapsed / _riseDuration));
            float life = Mathf.Clamp01(elapsed / _lifetime);
            float fall = life <= _holdRatio ? 0f : EnemyEasing.InCubic((life - _holdRatio) / (1f - _holdRatio));
            float visible = Mathf.Lerp(hidden, shown, rise * (1f - fall));

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer target = _renderers[i];

                if (target == null)
                    continue;

                target.GetPropertyBlock(_block);
                _block.SetFloat(s_visibleHeightId, visible);
                _block.SetFloat(s_cutSoftnessId, _cutSoftness);
                _block.SetFloat(s_intensityId, _intensity[i]);
                target.SetPropertyBlock(_block);
            }
        }

        private void SetVisible(bool visible)
        {
            foreach (Renderer target in _renderers)
            {
                if (target != null)
                    target.enabled = visible;
            }
        }
    }
}
