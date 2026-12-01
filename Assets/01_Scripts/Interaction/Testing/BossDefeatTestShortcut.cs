#if UNITY_EDITOR
using System.IO;
using Enemy;
using Spawn.Wave;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;

// 보스 쓰러진 뒤 연출 테스트용(에디터 전용). Play 모드에서 키를 누르면 연출을 단독으로 실행한다. 씬에 둘 필요 없이 Play가 시작될 때 자동으로 만들어진다.
//   - 웨이브 클리어를 알리지 않고 연출만 직접 시작하므로 클리어 기록(저장 파일)이 바뀌지 않는다
//   - 만일을 위해 시작할 때 저장 파일을 백업하고, 끝날 때 내용이 바뀌었으면 되돌린다
//   - 튜토리얼과 대화창을 꺼 시간이 멈추지 않게 하고, 결계 돔·진입 오브젝트는 숨긴다
// F9(연출만): 플레이어를 광장 가장자리로 옮기고 → 어두운 기운이 퍼진다 → 잠시 전투 장면을 보여 준다 → 보스가 쓰러진 뒤 연출을 재생한다
// F10(처음부터): 보스를 등장시키고 → 체력을 깎아 1→2→3페이즈 전환을 실제로 일으킨 뒤(1차 전환 폭발에서 어두운 기운이 퍼진다) → 3페이즈에서 보스를 처치해
//   웨이브 클리어로 쓰러진 뒤 연출이 이어지게 한다. 클리어 기록이 저장되므로 끝나면 저장 파일을 되돌린다. 테스트 동안 플레이어는 무적이다
public class BossDefeatTestShortcut : MonoBehaviour
{
    [SerializeField] private Key _key = Key.F9;
    [SerializeField] private Key _fullKey = Key.F10;
    // 전환·등장을 기다리는 최대 시간(초). 넘기면 중단하고 경고를 남긴다
    [SerializeField, Min(5f)] private float _stepTimeout = 90f;
    // 기운이 퍼진 뒤 쓰러진 연출을 시작하기까지 전투 장면을 보여 주는 시간(초)
    [SerializeField, Min(0f)] private float _battleTime = 4f;
    // 광장 중앙에서 본 플레이어 자리(월드 기준 각도, 0 = +Z 북쪽, 시계 방향)와 거리(m)
    [SerializeField] private float _startBearing = 225f;
    [SerializeField, Min(1f)] private float _startDistance = 14f;

    private BossDefeatSequence _sequence;
    private PartyManager _party;
    private string _saveBackup;
    private bool _saveBackedUp;
    private bool _running;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<BossDefeatSequence>(FindObjectsInactive.Include) == null)
            return;

        // 이전 Play에서 남은 것이 있으면 치운다 (상태가 남아 새 실행을 막지 않게). 장면에 속해 Play가 끝나면 함께 사라진다
        foreach (BossDefeatTestShortcut old in FindObjectsByType<BossDefeatTestShortcut>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Destroy(old.gameObject);

        var host = new GameObject("BossDefeatTestShortcut") { hideFlags = HideFlags.HideInHierarchy };
        host.AddComponent<BossDefeatTestShortcut>();
    }

    // 만들어진 시점에 씬 오브젝트가 아직 없을 수 있어, 쓸 때마다 비어 있으면 다시 찾는다
    private bool EnsureReferences()
    {
        if (_sequence == null)
            _sequence = FindFirstObjectByType<BossDefeatSequence>(FindObjectsInactive.Include);

        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();

        return _sequence != null && _party != null;
    }

    private void Awake()
    {
        EnsureReferences();

        try
        {
            string file = SaveSystem.FilePath;

            if (File.Exists(file))
            {
                _saveBackup = File.ReadAllText(file);
                _saveBackedUp = true;
            }
        }
        catch (IOException exception)
        {
            Debug.LogWarning($"[BossDefeatTest] 저장 파일을 백업하지 못했습니다: {exception.Message}");
        }
    }

    private void OnDestroy()
    {
        RestoreSave();
    }

    private void RestoreSave()
    {
        if (!_saveBackedUp)
            return;

        try
        {
            string file = SaveSystem.FilePath;

            if (!File.Exists(file) || File.ReadAllText(file) != _saveBackup)
            {
                File.WriteAllText(file, _saveBackup);
                Debug.Log("[BossDefeatTest] 저장 파일이 바뀌어 있어 시작 전 내용으로 되돌렸습니다.");
            }
        }
        catch (IOException exception)
        {
            Debug.LogWarning($"[BossDefeatTest] 저장 파일을 되돌리지 못했습니다: {exception.Message}");
        }
    }

    private void Update()
    {
        if (_running || Keyboard.current == null || !EnsureReferences())
            return;

        if (Keyboard.current[_key].wasPressedThisFrame)
            StartCoroutine(Run());
        else if (Keyboard.current[_fullKey].wasPressedThisFrame)
            StartCoroutine(RunFull());
    }

    // 외부(녹화 스크립트)에서 키 대신 처음부터 시작할 때 쓴다. 시작했으면 true
    public bool BeginFull()
    {
        if (_running || !EnsureReferences())
            return false;

        StartCoroutine(RunFull());
        return true;
    }

    // 보스 등장 → 2페이즈 전환 → 3페이즈 전환 → 처치(웨이브 클리어) → 쓰러진 뒤 연출
    private System.Collections.IEnumerator RunFull()
    {
        _running = true;
        PrepareScene(false);

        var appearance = FindFirstObjectByType<BossAppearanceSequence>(FindObjectsInactive.Include);
        var registration = FindFirstObjectByType<BossWaveRegistration>(FindObjectsInactive.Include);
        WaveMonster boss = registration != null ? registration.Boss : null;

        if (appearance == null || boss == null)
        {
            Debug.LogWarning("[BossDefeatTest] 보스 등장 연출이나 보스를 찾지 못했습니다.");
            _running = false;
            yield break;
        }

        // 플레이어는 테스트 동안 무적. 광장 가장자리에서 보스가 나올 자리를 바라본다
        Vector3 center = _sequence.PlazaCenter;
        Vector3 away = Quaternion.Euler(0f, _startBearing, 0f) * Vector3.forward;
        Vector3 position = center + away * _startDistance;

        if (Physics.Raycast(position + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;

        float yaw = Quaternion.LookRotation(-away, Vector3.up).eulerAngles.y;
        _party.SetControlEnabled(true);
        _party.Current.PlaceAt(position, yaw);
        _party.Current.SetView(yaw, 8f);
        _party.Current.SetInvincible(true);
        yield return new WaitForSeconds(0.5f);

        Debug.Log("[BossDefeatTest] 1) 보스 등장 연출을 시작합니다.");
        // 1) 보스 등장 연출 → 전투 시작
        bool battle = false;
        void OnBattle() => battle = true;
        appearance.BattleStarted += OnBattle;

        // 실제 플레이처럼 결계를 깨서 등장 연출을 시작한다 (연출만 부르면 결계가 전투와 엔딩까지 남는다)
        var shield = FindFirstObjectByType<BossBarrierShield>(FindObjectsInactive.Include);

        if (shield != null && shield.isActiveAndEnabled)
            shield.Break();
        else
            appearance.Play();

        yield return WaitUntil(() => battle, "보스 등장");
        appearance.BattleStarted -= OnBattle;

        if (!battle)
        {
            Debug.LogWarning("[BossDefeatTest] 보스 등장 연출이 끝나지 않았습니다. 웨이브 등록 실패 여부는 [BossWave] 로그를 확인하세요.");
            Finish();
            yield break;
        }

        Debug.Log("[BossDefeatTest] 전투 시작. 체력을 깎아 페이즈 전환을 일으킵니다.");
        yield return new WaitForSeconds(1f);
        EnemyHealth health = boss.GetComponent<EnemyHealth>();
        LusifAttack attack = boss.GetComponent<LusifAttack>();

        if (health == null || attack == null)
        {
            Debug.LogWarning("[BossDefeatTest] 보스에 EnemyHealth나 LusifAttack이 없습니다.");
            Finish();
            yield break;
        }

        // 2) 체력을 깎아 2페이즈 전환을 일으킨다 (1차 전환 폭발에서 어두운 기운이 퍼진다)
        yield return DealUntilPhase(health, attack, 0.65f, 2, "2페이즈 전환");

        // 3) 3페이즈 전환
        yield return DealUntilPhase(health, attack, 0.35f, 3, "3페이즈 전환");

        // 4) 3페이즈에서 보스를 처치한다. 웨이브 클리어가 쓰러진 뒤 연출을 시작한다
        yield return new WaitForSeconds(2f);
        yield return WaitUntil(() => !health.IsInvulnerable, "무적 해제");
        Debug.Log("[BossDefeatTest] 3페이즈에서 보스를 처치합니다.");
        health.ApplyDamage(health.MaxHealth * 2f);
        yield return WaitUntil(() => BossDefeatSequence.IsPlaying, "쓰러진 뒤 연출 시작");
        yield return WaitUntil(() => !BossDefeatSequence.IsPlaying, "쓰러진 뒤 연출");
        Finish();
    }

    // 체력을 targetRatio까지 깎고, 보스가 phase에 도달할 때까지 기다린다 (전환 중에는 무적이라 풀릴 때까지 기다렸다가 깎는다)
    private System.Collections.IEnumerator DealUntilPhase(EnemyHealth health, LusifAttack attack, float targetRatio, int phase, string label)
    {
        yield return WaitUntil(() => !health.IsInvulnerable, label + " 전 무적 해제");

        if (health.HealthRatio > targetRatio)
            health.ApplyDamage(health.MaxHealth * (health.HealthRatio - targetRatio));

        Debug.Log($"[BossDefeatTest] {label}: 체력 {health.HealthRatio:P0}, 페이즈 {attack.BossPhase}");
        yield return WaitUntil(() => attack.BossPhase >= phase, label);
        Debug.Log($"[BossDefeatTest] {label} 완료: 페이즈 {attack.BossPhase}");
        // 전환 연출이 끝나 무적이 풀릴 때까지 잠깐 더 본다
        yield return new WaitForSeconds(1.5f);
    }

    private System.Collections.IEnumerator WaitUntil(System.Func<bool> condition, string label)
    {
        float limit = Time.unscaledTime + _stepTimeout;

        while (!condition() && Time.unscaledTime < limit)
            yield return null;

        if (!condition())
            Debug.LogWarning($"[BossDefeatTest] 시간 안에 끝나지 않았습니다: {label}");
    }

    private void Finish()
    {
        _party.Current.SetInvincible(false);
        SetCombatHudVisible(true);
        _party.SetControlEnabled(true);
        _running = false;
        RestoreSave();
    }

    // 외부(녹화 스크립트)에서 키 대신 시작할 때 쓴다. 시작했으면 true
    public bool Begin()
    {
        if (_running || !EnsureReferences())
            return false;

        StartCoroutine(Run());
        return true;
    }

    public bool IsRunning => _running;

    private System.Collections.IEnumerator Run()
    {
        _running = true;
        PrepareScene();

        // 플레이어를 광장 가장자리에서 중앙을 바라보게 둔다
        Vector3 center = _sequence.PlazaCenter;
        Vector3 away = Quaternion.Euler(0f, _startBearing, 0f) * Vector3.forward;
        Vector3 position = center + away * _startDistance;

        if (Physics.Raycast(position + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;

        float yaw = Quaternion.LookRotation(-away, Vector3.up).eulerAngles.y;
        _party.SetControlEnabled(true);
        _party.Current.PlaceAt(position, yaw);
        _party.Current.SetView(yaw, 8f);
        yield return new WaitForSeconds(0.5f);

        // 1차 페이즈 전환 폭발: 어두운 기운이 퍼진다. 잠시 전투 장면을 보여 준다
        _sequence.BeginAura();
        yield return new WaitForSeconds(_battleTime);

        // 보스가 쓰러진 뒤 연출
        if (!_sequence.Play())
        {
            Debug.LogWarning("[BossDefeatTest] 연출을 시작하지 못했습니다 (연출 카메라나 플레이어 카메라를 확인하세요).");
            _running = false;
            yield break;
        }

        while (BossDefeatSequence.IsPlaying)
            yield return null;

        // 엔딩이 이어받는 씬이라 조작과 HUD를 돌려주지 않으므로, 테스트에서는 돌려준다
        SetCombatHudVisible(true);
        _party.SetControlEnabled(true);
        _running = false;
        RestoreSave();
    }

    // 시간이 멈추거나 화면을 가리는 것을 정리한다 (이 테스트 동안만)
    // hideEntranceVisuals: 결계 실드와 광원까지 숨긴다. 보스 등장 연출을 돌릴 때는 이것들이 연출의 일부라 숨기면 안 된다
    private static void PrepareScene(bool hideEntranceVisuals = true)
    {
        foreach (TutorialFlow flow in FindObjectsByType<TutorialFlow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            flow.gameObject.SetActive(false);

        foreach (NpcDialogueView dialogue in FindObjectsByType<NpcDialogueView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            dialogue.SetState(NpcTalkState.Hidden);

        foreach (BossBarrierDome dome in FindObjectsByType<BossBarrierDome>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            dome.gameObject.SetActive(false);

        foreach (BossBarrierGate gate in FindObjectsByType<BossBarrierGate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            gate.gameObject.SetActive(false);

        if (hideEntranceVisuals)
        {
            foreach (BossBarrierShield shield in FindObjectsByType<BossBarrierShield>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                shield.gameObject.SetActive(false);

            foreach (BossBarrierCore core in FindObjectsByType<BossBarrierCore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                core.gameObject.SetActive(false);
        }

        // 튜토리얼이 걸어 둔 시간 정지(보상 정지)를 푼다. 튜토리얼을 끈 뒤에도 정지 상태가 남아 있으면 연출 코루틴이 멈춘다
        PlayerTime.RewardPaused = false;

        if (!GamePause.IsPaused)
            Time.timeScale = 1f;
    }

    private static void SetCombatHudVisible(bool visible)
    {
        CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);

        if (hud == null)
            return;

        GameObject root = hud.transform.root.gameObject;

        if (!root.TryGetComponent(out CanvasGroup group))
            group = root.AddComponent<CanvasGroup>();

        group.alpha = visible ? 1f : 0f;
    }
}
#endif
