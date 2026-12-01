using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// 교체·사망 테스트 도우미 (게임 코드가 아니라 테스트 씬에만 둔다)
//
// 1. 화면 왼쪽 위에 A·B 체력, 누가 조작 중인지, 죽었는지, 전멸인지 보여준다 (A는 맞아도 로그를 남기지 않아서)
// 2. 죽는 순간과 전멸 순간을 콘솔에 남긴다
// 3. F5 (ReviveKey)
//    - 한 명만 죽었으면: 죽은 캐릭터를 되살린다. 다음 교체(C) 때 다시 들어온다
//    - 전멸이면: 씬을 처음부터 다시 연다
//      (파티 매니저는 전멸을 되돌리는 기능이 없다. A 코드를 고치지 않으려고 씬을 다시 연다)
public class PlayerBPartyTestHelper : MonoBehaviour
{
    [SerializeField] private Key _reviveKey = Key.F5;
    [SerializeField] private bool _showPanel = true; // 화면에 체력 표시

    // 비우면 씬에서 찾는다
    [SerializeField] private PartyManager _party;
    [SerializeField] private PlayerBHealth _healthB;
    [SerializeField] private PlayerBDeath _deathB;
    [SerializeField] private PlayerAHealth _healthA;
    [SerializeField] private PlayerADeath _deathA;

    private GUIStyle _style;

    // --------------------- Unity 함수 -------------------------------------------------

    // 꺼진 캐릭터도 찾아야 해서 꺼진 오브젝트까지 찾는다
    private void Awake()
    {
        if (_party == null) _party = FindFirstObjectByType<PartyManager>(FindObjectsInactive.Include);
        if (_healthB == null) _healthB = FindFirstObjectByType<PlayerBHealth>(FindObjectsInactive.Include);
        if (_deathB == null) _deathB = FindFirstObjectByType<PlayerBDeath>(FindObjectsInactive.Include);
        if (_healthA == null) _healthA = FindFirstObjectByType<PlayerAHealth>(FindObjectsInactive.Include);
        if (_deathA == null) _deathA = FindFirstObjectByType<PlayerADeath>(FindObjectsInactive.Include);
    }

    private void OnEnable()
    {
        if (_healthA != null) _healthA.Died += HandleDiedA;
        if (_healthB != null) _healthB.Died += HandleDiedB;
        if (_party != null) _party.AllDied += HandleAllDied;
    }

    private void OnDisable()
    {
        if (_healthA != null) _healthA.Died -= HandleDiedA;
        if (_healthB != null) _healthB.Died -= HandleDiedB;
        if (_party != null) _party.AllDied -= HandleAllDied;
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current[_reviveKey].wasPressedThisFrame) return;

        // 전멸: 매니저가 교체를 영원히 멈추므로 씬을 다시 연다
        if (_party != null && _party.IsDefeated)
        {
            Debug.Log("[테스트] 전멸 상태라 씬을 다시 엽니다 (F5)", this);
            ReloadScene();
            return;
        }

        // 한 명만 죽었으면 되살린다 (죽은 캐릭터는 꺼져 있다가 다음 교체 때 들어온다)
        if (_deathA != null && _deathA.IsDead)
        {
            _deathA.Revive();
            Debug.Log("[테스트] A 되살림 (F5). C로 교체하면 들어옵니다", this);
        }

        if (_deathB != null && _deathB.IsDead)
        {
            _deathB.Revive();
            Debug.Log("[테스트] B 되살림 (F5). C로 교체하면 들어옵니다", this);
        }
    }

    // 화면 왼쪽 위 표시
    private void OnGUI()
    {
        if (!_showPanel) return;

        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 18 };
            _style.normal.textColor = Color.white;
        }

        string text = $"A  {Describe(_healthA != null, _healthA != null ? _healthA.Current : 0f, _healthA != null ? _healthA.Max : 0f, IsCurrent(_healthA))}\n"
            + $"B  {Describe(_healthB != null, _healthB != null ? _healthB.Current : 0f, _healthB != null ? _healthB.Max : 0f, IsCurrent(_healthB))}\n";

        if (_party != null && _party.IsDefeated) text += "전멸! F5 = 씬 다시 시작";
        else text += "F5 = 죽은 캐릭터 되살리기";

        GUI.Box(new Rect(10f, 10f, 330f, 90f), text, _style);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private static string Describe(bool exists, float current, float max, bool controlled)
    {
        if (!exists) return "없음";

        string state = current <= 0f ? "사망" : (controlled ? "조작 중" : "대기");
        return $"체력 {current:0}/{max:0}  ({state})";
    }

    // 이 체력의 주인이 지금 조작 중인 캐릭터인가
    private bool IsCurrent(Component health)
    {
        if (_party == null || health == null || _party.Current == null) return false;

        return health.transform.root == _party.Current.Transform.root; // 같은 패키지(PlayerA_Package / PlayerB_Package) 안이면 같은 캐릭터
    }

    // 지금 씬을 처음부터 다시 연다
    // 에디터에서는 빌드 목록에 없는 테스트 씬도 열 수 있게 경로로 연다
    private static void ReloadScene()
    {
        Scene scene = SceneManager.GetActiveScene();

#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    private void HandleDiedA()
    {
        Debug.Log("[테스트] A 사망 (체력 0)", this);
    }

    private void HandleDiedB()
    {
        Debug.Log("[테스트] B 사망 (체력 0)", this);
    }

    private void HandleAllDied()
    {
        Debug.LogWarning("[테스트] 전멸 (A·B 모두 사망). F5로 씬을 다시 엽니다", this);
    }
}
