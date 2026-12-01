using System.Collections;
using UnityEngine;

// 죽은 몸이 서서히 사라지게 한다. 쓰러진 채 잠시 둔 뒤, 몸(셰이더의 _Dissolve)과 총(크기)을 천천히 지워 간다.
// 파티 매니저는 죽은 캐릭터를 일정 시간 뒤에 끄므로, 그 시간(Death Hide Delay)이 유지 시간 + 사라지는 시간보다 길어야 끝까지 보인다.
// 되살아나거나 꺼지면 원래대로 돌려 놓는다.
public class PlayerADeathFade : MonoBehaviour
{
    private static readonly int s_dissolveId = Shader.PropertyToID("_Dissolve");

    [SerializeField] private PlayerADeath _death;
    [Tooltip("_Dissolve 속성이 있는 셰이더(툰 캐릭터)를 쓰는 렌더러. 비워 두면 캐릭터 루트 아래의 SkinnedMeshRenderer를 쓴다")]
    [SerializeField] private Renderer[] _dissolveRenderers;
    [Tooltip("사라질 때 크기가 0으로 줄어드는 물체 (총처럼 _Dissolve가 없는 머티리얼). 몸과 같은 비율로 줄어든다")]
    [SerializeField] private Transform[] _shrinkTargets;

    [Header("Dissolve VFX")]
    [Tooltip("사라지기 시작할 때 플레이어 위치에 만드는 VFX. 비워 두면 없음 (슬롯만 만들어 둔 상태)")]
    [SerializeField] private GameObject _dissolveVfx;
    [Tooltip("몸 위치(발밑 기준)에서의 어긋남")]
    [SerializeField] private Vector3 _vfxOffset = Vector3.zero;
    [SerializeField, Min(0.1f)] private float _vfxScale = 1f;
    [Tooltip("이 시간 뒤에 VFX를 지운다(초)")]
    [SerializeField, Min(0.1f)] private float _vfxLifetime = 3f;

    [Header("Timing (실제 시간)")]
    [Tooltip("죽은 뒤 쓰러진 채로 보이는 시간(초). 사망 모션이 끝난 뒤부터 사라지게 하려면 모션 길이보다 길게")]
    [SerializeField, Min(0f)] private float _holdTime = 2f;
    [Tooltip("사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float _fadeTime = 1.5f;

    private MaterialPropertyBlock _block;
    private Transform _body;
    private Vector3[] _baseScales;
    private Coroutine _routine;

    private void Awake()
    {
        if (_death == null)
            _death = GetComponent<PlayerADeath>();

        if (_dissolveRenderers == null || _dissolveRenderers.Length == 0)
            _dissolveRenderers = transform.root.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        PlayerAMotor motor = transform.root.GetComponentInChildren<PlayerAMotor>(true);
        _body = motor != null ? motor.transform : null;

        _block = new MaterialPropertyBlock();
        _baseScales = new Vector3[_shrinkTargets != null ? _shrinkTargets.Length : 0];

        for (int i = 0; i < _baseScales.Length; i++)
            _baseScales[i] = _shrinkTargets[i] != null ? _shrinkTargets[i].localScale : Vector3.one;
    }

    private void OnEnable()
    {
        if (_death == null)
            return;

        _death.Died += OnDied;
        _death.Revived += Restore;
    }

    private void OnDisable()
    {
        if (_death != null)
        {
            _death.Died -= OnDied;
            _death.Revived -= Restore;
        }

        Restore();
    }

    private void OnDied()
    {
        if (_routine != null)
            StopCoroutine(_routine);

        _routine = StartCoroutine(Fade());
    }

    private IEnumerator Fade()
    {
        float wait = _holdTime;

        while (wait > 0f)
        {
            wait -= Time.unscaledDeltaTime;
            yield return null;
        }

        SpawnDissolveVfx();

        float elapsed = 0f;

        while (elapsed < _fadeTime)
        {
            elapsed += Time.unscaledDeltaTime;
            Apply(Mathf.Clamp01(elapsed / _fadeTime));
            yield return null;
        }

        Apply(1f);
        _routine = null;
    }

    // 사라지기 시작하는 순간 몸이 있는 자리에 VFX를 만든다
    private void SpawnDissolveVfx()
    {
        if (_dissolveVfx == null)
            return;

        Vector3 position = (_body != null ? _body.position : transform.root.position) + _vfxOffset;
        GameObject vfx = Instantiate(_dissolveVfx, position, Quaternion.identity);
        vfx.transform.localScale *= _vfxScale;
        Destroy(vfx, _vfxLifetime);
    }

    // amount: 0 = 그대로, 1 = 완전히 사라짐
    private void Apply(float amount)
    {
        _block.Clear();
        _block.SetFloat(s_dissolveId, amount);

        foreach (Renderer target in _dissolveRenderers)
        {
            if (target != null)
                target.SetPropertyBlock(_block);
        }

        for (int i = 0; i < _shrinkTargets.Length; i++)
        {
            if (_shrinkTargets[i] != null)
                _shrinkTargets[i].localScale = _baseScales[i] * (1f - amount);
        }
    }

    private void Restore()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
            _routine = null;
        }

        if (_block == null)
            return;

        foreach (Renderer target in _dissolveRenderers)
        {
            if (target != null)
                target.SetPropertyBlock(null);
        }

        for (int i = 0; i < _shrinkTargets.Length; i++)
        {
            if (_shrinkTargets[i] != null)
                _shrinkTargets[i].localScale = _baseScales[i];
        }
    }
}
