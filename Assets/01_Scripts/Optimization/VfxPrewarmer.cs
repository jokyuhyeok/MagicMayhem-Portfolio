using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

// 스킬 이펙트를 처음 쓸 때 생기는 끊김(재질·메쉬·파티클 데이터를 디스크에서 읽고 GPU로 올리는 비용)을 씬 시작 때 미리 치른다.
//   1. 파티 멤버(플레이어 캐릭터) 아래 모든 컴포넌트의 직렬화 필드를 훑어, 파티클·트레일·라인이 들어 있는 프리팹 에셋을 모은다
//      (스킬 데이터 ScriptableObject 안쪽까지 따라감). 목록을 손으로 관리하지 않으므로 담당자가 VFX를 바꿔도 다음 실행부터 자동 반영된다
//   2. 화면에서 멀리 떨어진 곳에 꺼진 채로 복제한 뒤 스크립트·오디오를 떼어내고 켠다 → 데미지·사운드·게임 로직은 실행되지 않음
//   3. 전용 작은 카메라로 몇 프레임 그린 뒤 모두 지운다
// 기존 코드의 Instantiate/Destroy는 그대로 둔다 (풀링 아님)
public class VfxPrewarmer : MonoBehaviour
{
    // 스킬 데이터 → 단계 → 게임필 큐 → GameFeelProfile → 이펙트 프리팹처럼 깊이 이어지는 참조까지 따라가야 해서 넉넉히 둔다 (방문한 것은 다시 보지 않아 순환하지 않는다)
    private const int MaxScanDepth = 8;
    private const string StatResourcePath = "Stat";

    [Tooltip("자동 수집이 놓치는 프리팹 (코드에서 Resources.Load로 불러오는 이펙트 등)")]
    [SerializeField] private GameObject[] _extraPrefabs = Array.Empty<GameObject>();

    [Tooltip("미리 준비하는 위치. 플레이어 카메라에 보이지 않는 먼 곳")]
    [SerializeField] private Vector3 _warmPosition = new Vector3(0f, -5000f, 0f);

    [Tooltip("미리 그리는 프레임 수")]
    [SerializeField][Min(1)] private int _renderFrames = 3;

    [SerializeField] private bool _log = true;

    private readonly HashSet<GameObject> _prefabs = new HashSet<GameObject>();
    private readonly HashSet<object> _visited = new HashSet<object>();

    private IEnumerator Start()
    {
        Stopwatch watch = Stopwatch.StartNew();
        Collect();

        // 꺼진 부모 아래에 복제해야 Awake가 불리지 않는다
        GameObject root = new GameObject("VfxPrewarmer_Warm");
        root.SetActive(false);
        root.transform.position = _warmPosition;

        int index = 0;
        foreach (GameObject prefab in _prefabs)
        {
            GameObject instance = Instantiate(prefab, root.transform);
            instance.transform.localPosition = new Vector3((index % 8 - 4) * 3f, (index / 8 % 8 - 4) * 3f, 20f + index / 64 * 10f);
            StripBehaviours(instance);
            index++;
        }

        Camera cam = CreateCamera(root.transform);
        root.SetActive(true);

        foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            ps.Play(false);

        for (int i = 0; i < _renderFrames; i++)
        {
            cam.Render();
            yield return null;
        }

        RenderTexture target = cam.targetTexture;
        cam.targetTexture = null;
        target.Release();
        Destroy(target);
        Destroy(root);

        if (_log) UnityEngine.Debug.Log($"[VfxPrewarmer] 이펙트 프리팹 {_prefabs.Count}개 미리 준비 ({watch.ElapsedMilliseconds}ms)", this);
    }

    // --------------------- 프리팹 모으기 ------------------------------------------

    private void Collect()
    {
        foreach (GameObject prefab in _extraPrefabs) ScanPrefab(prefab, 0);

        // PlayerAStat 같은 정적 접근자가 Resources에서 읽는 스탯 데이터는 컴포넌트 필드로 연결돼 있지 않아 따로 훑는다 (극한 회피 플래시, 패링·피격 게임필 등)
        foreach (ScriptableObject data in Resources.LoadAll<ScriptableObject>(StatResourcePath)) ScanObject(data, 0);

        foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (behaviour is not IPartyMember member) continue;

            foreach (MonoBehaviour component in member.Transform.root.GetComponentsInChildren<MonoBehaviour>(true))
                ScanObject(component, 0);
        }
    }

    private void ScanObject(object target, int depth)
    {
        if (target == null || depth > MaxScanDepth || !_visited.Add(target)) return;

        for (Type type = target.GetType(); type != null && type != typeof(MonoBehaviour) && type != typeof(ScriptableObject) && type != typeof(object); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                bool polymorphic = field.GetCustomAttribute<SerializeReference>() != null;
                if (!field.IsPublic && !polymorphic && field.GetCustomAttribute<SerializeField>() == null) continue;
                ScanValue(field.GetValue(target), depth, polymorphic);
            }
        }
    }

    // polymorphic: [SerializeReference] 필드 (스킬 효과 목록 등). [Serializable]이 없어도 안쪽을 본다
    private void ScanValue(object value, int depth, bool polymorphic = false)
    {
        // 연결이 비어 있는 Unity 필드는 C# null이 아닌 "가짜 null"이라 먼저 거른다
        if (value is Object unityObject && unityObject == null) return;

        switch (value)
        {
            case null:
                return;
            case GameObject go:
                ScanPrefab(go, depth);
                return;
            case Component component:
                ScanPrefab(component.gameObject, depth);
                return;
            case ScriptableObject data:
                ScanObject(data, depth + 1);
                return;
            case Object:
                return;
            case string:
                return;
            case IEnumerable list:
                foreach (object item in list) ScanValue(item, depth, polymorphic);
                return;
        }

        // [Serializable] 클래스·구조체 안쪽 (스킬 설정 묶음 등)
        Type type = value.GetType();
        if (!type.IsPrimitive && !type.IsEnum && (type.IsSerializable || polymorphic)) ScanObject(value, depth + 1);
    }

    // 프리팹 에셋이면 대상인지 보고, 그 프리팹 안의 스크립트가 다시 생성하는 이펙트(충돌 이펙트 등)도 따라간다
    private void ScanPrefab(GameObject go, int depth)
    {
        if (go == null || go.scene.IsValid() || !_visited.Add(go)) return;

        AddIfVfx(go);
        foreach (MonoBehaviour component in go.GetComponentsInChildren<MonoBehaviour>(true))
            ScanObject(component, depth + 1);
    }

    // 프리팹 에셋(씬에 없는 것)이고 화면에 그려지는 것(파티클·트레일·라인·메쉬)이 들어 있으면 대상
    // 메쉬로 그리는 스킬 이펙트(번개 등)도 재질·메쉬 첫 로딩이 있으므로 함께 데운다
    private void AddIfVfx(GameObject go)
    {
        if (go == null || go.scene.IsValid() || _prefabs.Contains(go)) return;

        if (go.GetComponentInChildren<Renderer>(true) != null)
            _prefabs.Add(go);
    }

    // --------------------- 안전하게 켜기 -------------------------------------------

    // 게임 로직·사운드가 돌지 않게 스크립트와 오디오를 떼어낸다 (RequireComponent로 묶인 것은 여러 번 돌며 지움)
    private static void StripBehaviours(GameObject instance)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            bool left = false;
            foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
            {
                DestroyImmediate(behaviour);
                if (behaviour != null) left = true;
            }

            if (!left) break;
        }

        foreach (AudioSource audio in instance.GetComponentsInChildren<AudioSource>(true))
            audio.enabled = false;
    }

    private static Camera CreateCamera(Transform parent)
    {
        GameObject go = new GameObject("VfxPrewarmer_Camera");
        go.transform.SetParent(parent, false);
        Camera cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.farClipPlane = 200f;
        cam.useOcclusionCulling = false;
        cam.targetTexture = new RenderTexture(64, 64, 16);
        return cam;
    }
}
