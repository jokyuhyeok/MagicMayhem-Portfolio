using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// PlayerAVfxSettings가 "VFX 끄기"일 때 화면의 VFX를 그리지 않게 하고 총알을 Cube로 바꿔 보이게 한다. 켜면 원래대로 돌린다.
// 어떤 코드가 VFX를 만들든(게임필, 총알, 점프/대시, 프리팹에 박힌 것) 렌더러를 직접 끄므로 VFX마다 손댈 필요가 없다.
//   - ParticleSystemRenderer, TrailRenderer, LineRenderer: Renderer.forceRenderingOff (enabled 값은 건드리지 않아 다른 스크립트와 겹치지 않는다)
//   - 파티클 조명(Lights 모듈)과 VFX에 딸린 Light: 끈다
//   - 대시 잔상(AfterimageGhostPool 아래 렌더러): 그리지 않는다
//   - PlayerAProjectile: 자식으로 Cube를 붙인다 (꺼 둔 동안만 보인다)
//   - 후처리: 카메라의 후처리를 끄고 씬의 Volume도 끈다 (보정 없는 날것 화면). 게임필의 셰이더 값/머티리얼 펄스/안개 변화도 FeelVisualPlayer가 쓰지 않는다
// 꺼져 있는 동안만 매 프레임 훑는다 (켜져 있으면 값 하나만 읽는다). 소리, 카메라 연출, 시간 연출은 그대로다.
// 에임 표식 같은 조작용 표시(s_keptRoots)는 끄지 않는다.
public class PlayerAVfxFilter : MonoBehaviour
{
    private const float CubeSize = 0.3f;

    // 이 이름으로 시작하는 오브젝트 아래의 VFX는 끄지 않는다 (조준 표시처럼 조작에 필요한 것)
    private static readonly string[] s_keptRoots = { "VFX_PlayerAAIm", "VFX_PlayerATargetingInterface" };

    private readonly HashSet<Renderer> _hidden = new HashSet<Renderer>();
    private readonly HashSet<ParticleSystem> _lightsOffSystems = new HashSet<ParticleSystem>();
    private readonly HashSet<Light> _lightsOff = new HashSet<Light>();
    private readonly HashSet<UniversalAdditionalCameraData> _postOffCameras = new HashSet<UniversalAdditionalCameraData>();
    private readonly HashSet<Volume> _volumesOff = new HashSet<Volume>();
    private bool _active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<PlayerAVfxFilter>() != null)
            return;

        GameObject go = new GameObject("[PlayerAVfxFilter]");
        DontDestroyOnLoad(go);
        go.AddComponent<PlayerAVfxFilter>();
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginContextRendering += OnBeginRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        Restore();
    }

    // 렌더링 직전에도 한 번 더 훑어서 LateUpdate 뒤에 만들어진 VFX까지 잡는다 (URP)
    private void OnBeginRendering(ScriptableRenderContext context, List<Camera> cameras)
    {
        Apply();
    }

    // 화면이 그려지지 않는 프레임(에디터 창이 포커스를 잃었을 때 등)에도 상태가 맞도록 매 프레임 한다
    private void LateUpdate()
    {
        Apply();
    }

    private void Apply()
    {
        if (!PlayerAVfxSettings.IsVfxOff)
        {
            if (_active)
                Restore();

            return;
        }

        _active = true;

        foreach (ParticleSystemRenderer r in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
            Hide(r);

        foreach (TrailRenderer r in FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None))
            Hide(r);

        foreach (LineRenderer r in FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
            Hide(r);

        foreach (ParticleSystem ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
        {
            ParticleSystem.LightsModule lights = ps.lights;

            if (lights.enabled && !IsKept(ps.transform))
            {
                lights.enabled = false;
                _lightsOffSystems.Add(ps);
            }
        }

        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.enabled && light.GetComponentInParent<ParticleSystem>() != null && !IsKept(light.transform))
            {
                light.enabled = false;
                _lightsOff.Add(light);
            }
        }

        DisablePostProcessing();

        AfterimageGhostPool ghostPool = FindFirstObjectByType<AfterimageGhostPool>();

        if (ghostPool != null)
        {
            foreach (Renderer r in ghostPool.GetComponentsInChildren<Renderer>())
                Hide(r);
        }

        foreach (PlayerAProjectile projectile in FindObjectsByType<PlayerAProjectile>(FindObjectsSortMode.None))
            ShowCube(projectile);
    }

    // 카메라 후처리와 씬 Volume을 꺼서 보정 없는 날것 화면으로 만든다
    private void DisablePostProcessing()
    {
        foreach (Camera cam in Camera.allCameras)
        {
            if (cam.TryGetComponent(out UniversalAdditionalCameraData data) && data.renderPostProcessing)
            {
                data.renderPostProcessing = false;
                _postOffCameras.Add(data);
            }
        }

        foreach (Volume volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (volume.enabled)
            {
                volume.enabled = false;
                _volumesOff.Add(volume);
            }
        }
    }

    private void Hide(Renderer renderer)
    {
        if (renderer.forceRenderingOff || IsKept(renderer.transform))
            return;

        renderer.forceRenderingOff = true;
        _hidden.Add(renderer);
    }

    private static bool IsKept(Transform transform)
    {
        for (Transform t = transform; t != null; t = t.parent)
        {
            for (int i = 0; i < s_keptRoots.Length; i++)
            {
                if (t.name.StartsWith(s_keptRoots[i]))
                    return true;
            }
        }

        return false;
    }

    private static void ShowCube(PlayerAProjectile projectile)
    {
        PlayerAVfxCube existing = projectile.GetComponentInChildren<PlayerAVfxCube>(true);

        if (existing != null)
        {
            if (!existing.gameObject.activeSelf)
                existing.gameObject.SetActive(true);

            return;
        }

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "[PrototypeCube]";
        Destroy(cube.GetComponent<Collider>());
        cube.transform.SetParent(projectile.transform, false);
        cube.transform.localScale = Vector3.one * CubeSize;
        cube.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        cube.AddComponent<PlayerAVfxCube>();
    }

    // VFX를 다시 켠다: 우리가 끈 것만 되돌리고, 총알 Cube는 숨긴다
    private void Restore()
    {
        _active = false;

        foreach (Renderer r in _hidden)
        {
            if (r != null)
                r.forceRenderingOff = false;
        }

        _hidden.Clear();

        foreach (ParticleSystem ps in _lightsOffSystems)
        {
            if (ps != null)
            {
                ParticleSystem.LightsModule lights = ps.lights;
                lights.enabled = true;
            }
        }

        _lightsOffSystems.Clear();

        foreach (Light light in _lightsOff)
        {
            if (light != null)
                light.enabled = true;
        }

        _lightsOff.Clear();

        foreach (UniversalAdditionalCameraData data in _postOffCameras)
        {
            if (data != null)
                data.renderPostProcessing = true;
        }

        _postOffCameras.Clear();

        foreach (Volume volume in _volumesOff)
        {
            if (volume != null)
                volume.enabled = true;
        }

        _volumesOff.Clear();

        foreach (PlayerAVfxCube cube in FindObjectsByType<PlayerAVfxCube>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            cube.gameObject.SetActive(false);
    }
}
