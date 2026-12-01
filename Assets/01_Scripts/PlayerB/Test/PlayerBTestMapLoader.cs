using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

// 팀 맵 위에서 B를 시험하는 도우미 (게임 코드가 아니라 B 테스트 씬에만 둔다, 에디터 플레이 전용)
//
// 1. 플레이를 시작하면 맵 씬을 덧붙여 불러온다. 맵 씬 파일은 건드리지 않는다 → 맵 담당이 고치면 바로 반영된다
// 2. 맵 씬에서 시험에 방해되는 것(맵 쪽 카메라·UI·웨이브·A·B·데모 조작)을 끄고, 그 때문에 꺼진 이 씬의 B 입력을 다시 켠다
// 3. 이 씬에서 맵과 겹치는 것(평평한 시험 바닥·조명)을 끄고, 캐릭터를 맵 시작 자리로 옮기고, 몬스터 묶음을 켠다
//    몬스터는 맵의 내비메시가 생긴 뒤에 켜야 길을 찾으므로 씬에서는 꺼 두고 여기서 켠다
// 이 컴포넌트를 끄면 맵 없이 원래 테스트 씬 그대로 시작한다
public class PlayerBTestMapLoader : MonoBehaviour
{
    [Tooltip("덧붙일 맵 씬 경로")]
    [SerializeField] private string _mapScenePath = "Assets/00_Scenes/BuildScene/IntegrationTest.unity";

    [Tooltip("맵 씬에서 끌 오브젝트. 맨 위 오브젝트 이름 또는 '부모/자식' 경로")]
    [SerializeField]
    private string[] _disableInMap =
    {
        "Main Camera", "WaveController", "Canvas", "EventSystem", "SkillWindowTest",
        "GameManager", "EliteRewardUI", "PlayerA_Package", "Lighting & FX/Main Camera",
        // 맵 씬에도 캐릭터·HUD·카메라가 들어 있어 이 씬 것과 두 벌로 겹친다
        "PlayerB_Package", "CombatHUD", "CombatHudBinder", "PlayerBActingCamera", "PlayerAActingCamera",
        // 통합 씬(IntegrationTest)에만 있는 게임 진행 (튜토리얼·일시정지 UI·목표 표시·커서)
        "GameUI", "MinimapObjective", "Tutorial", "CursorManager"
    };

    [Tooltip("맵을 불러오면 이 씬에서 끌 것 (평평한 시험 바닥, 조명 등)")]
    [SerializeField] private GameObject[] _disableHere;

    [Tooltip("맵을 불러온 뒤 켤 것 (몬스터 묶음)")]
    [SerializeField] private GameObject[] _enableAfterLoad;

    [Tooltip("맵 시작 자리로 옮길 캐릭터 (아래 Move To와 같은 순서)")]
    [SerializeField] private Transform[] _movers;

    [Tooltip("캐릭터를 옮길 자리 (위치와 방향)")]
    [SerializeField] private Transform[] _moveTo;

    // --------------------- Unity 함수 -------------------------------------------------

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void Start()
    {
#if UNITY_EDITOR
        // 빌드 목록에 없는 씬도 에디터에서는 경로로 불러올 수 있다
        EditorSceneManager.LoadSceneInPlayMode(_mapScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#endif
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != _mapScenePath) return;

        DisableInMap(scene);
        RestartInputHere();
        SetActiveAll(_disableHere, false);
        MoveCharacters();
        SetActiveAll(_enableAfterLoad, true);
    }

    // 맵 씬의 B와 이 씬의 B는 같은 입력 에셋을 쓴다. 맵 쪽 B를 끄면 그 OnDisable이 입력을 꺼 버리므로
    // 이 씬의 켜져 있는 B 입력을 껐다 켜서 다시 살린다
    private void RestartInputHere()
    {
        PlayerBInputHandler[] handlers = FindObjectsByType<PlayerBInputHandler>(FindObjectsSortMode.None);

        for (int i = 0; i < handlers.Length; i++)
        {
            if (handlers[i].gameObject.scene != gameObject.scene || !handlers[i].isActiveAndEnabled) continue;

            handlers[i].enabled = false;
            handlers[i].enabled = true;
        }
    }

    // 맵 씬에서 이름(또는 '부모/자식' 경로)으로 찾아 끈다
    private void DisableInMap(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();

        for (int i = 0; i < _disableInMap.Length; i++)
        {
            Transform target = FindInRoots(roots, _disableInMap[i]);

            if (target != null) target.gameObject.SetActive(false);
            else Debug.LogWarning($"PlayerBTestMapLoader: 맵에서 '{_disableInMap[i]}'를 찾지 못했습니다.", this);
        }
    }

    private static Transform FindInRoots(GameObject[] roots, string path)
    {
        int slash = path.IndexOf('/');
        string rootName = slash < 0 ? path : path.Substring(0, slash);

        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name != rootName) continue;

            if (slash < 0) return roots[i].transform;

            return roots[i].transform.Find(path.Substring(slash + 1));
        }

        return null;
    }

    // 캐릭터를 시작 자리로 옮긴다. CharacterController는 켜진 채로 옮기면 되돌아가므로 잠깐 끈다
    private void MoveCharacters()
    {
        int count = Mathf.Min(_movers.Length, _moveTo.Length);

        for (int i = 0; i < count; i++)
        {
            if (_movers[i] == null || _moveTo[i] == null) continue;

            CharacterController controller = _movers[i].GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;

            if (wasEnabled) controller.enabled = false;
            _movers[i].SetPositionAndRotation(_moveTo[i].position, _moveTo[i].rotation);
            if (wasEnabled) controller.enabled = true;
        }
    }

    private static void SetActiveAll(GameObject[] objects, bool active)
    {
        for (int i = 0; i < objects.Length; i++)
        {
            if (objects[i] != null) objects[i].SetActive(active);
        }
    }
}
