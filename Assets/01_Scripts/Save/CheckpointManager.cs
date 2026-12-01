using System.Collections;
using Sirenix.OdinInspector;
using Spawn.Wave;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(WaveController))]
public class CheckpointManager : MonoBehaviour
{
    [SerializeField] private MonoBehaviour _partySource;
    [SerializeField] private Transform _startPoint;
    [SerializeField] private AugmentDatabase _augments;

    [Header("사망 연출")]
    [SerializeField, Min(0f)] private float _deathDelay = 0.8f;       // 쓰러지는 모습을 보여 준 뒤 암전을 시작
    [SerializeField, Min(0.05f)] private float _fadeSeconds = 0.5f;   // 암전·밝아짐에 걸리는 시간
    [SerializeField, Min(0f)] private float _deathHoldSeconds = 1.5f; // 검은 화면에 "사망"을 띄워 두는 시간

    private const float CheckpointCoverStart = 0.8f;
    private const float CheckpointCoverReleaseSeconds = 0.24f;

    private DeathScreenView _deathScreen;
    private WaveController _waves;
    private IRevivableParty _party;
    private Transform _destination;
    private float _fade;
    private string _error;

    private void Awake()
    {
        _waves = GetComponent<WaveController>();
        _waves.BlockActivation = true;
        _party = _partySource as IRevivableParty;
        _party?.SetControlEnabled(false);
    }

    private void Start()
    {
        var data = GameFlow.Current;
        if (_party == null || !_startPoint || !_augments || data == null)
        {
            Fail(data == null ? $"저장 파일을 불러올 수 없습니다 ({GameFlow.LoadStatus})." : "체크포인트 씬 연결을 확인하세요.");
            return;
        }

        // 모든 참조를 검증한 뒤에만 씬 상태를 바꾼다.
        foreach (var id in data.ClearedStages)
        {
            if (!_waves.TryGetWave(id, out var wave) || !wave.RevivePoint)
            {
                Fail($"웨이브 {id} 또는 부활 위치를 찾을 수 없습니다.");
                return;
            }
        }
        foreach (var reward in data.Augments)
        {
            if (!_augments.Augments.Exists(item => item != null && item.Id == reward.AugmentId))
            {
                Fail($"저장된 증강 {reward.AugmentId}을 찾을 수 없습니다.");
                return;
            }
        }
        foreach (var id in data.ClearedStages)
        {
            _waves.TryGetWave(id, out var wave);
            wave.MarkCleared();
        }
        if (!FindDestination()) return;
        MoveParty();
        _party.AllDied += OnAllDied;
        _party.SetControlEnabled(true);
        _waves.BlockActivation = false;
    }

    private bool FindDestination()
    {
        int id = GameFlow.Current.CheckpointStageId;
        if (id == 0) _destination = _startPoint;
        else if (_waves.TryGetWave(id, out var wave)) _destination = wave.RevivePoint;
        else _destination = null;
        if (_destination) return true;
        Fail($"체크포인트 {id}의 부활 위치가 없습니다.");
        return false;
    }

    private void MoveParty() => _party.ReviveAt(GroundedPosition(_destination.position), _destination.eulerAngles.y);

    // 부활·시작 지점이 땅보다 살짝(또는 몇 m) 아래에 놓여 있으면 땅 속에서 시작해 떨어진다.
    // 지점 위쪽부터 아래로 땅을 찾아 그 위에 세운다. 땅을 못 찾으면 지점 그대로 쓴다.
    private const float GroundSearchUp = 6f;
    private const float GroundSearchDown = 20f;
    private const float GroundLift = 0.1f;

    private static Vector3 GroundedPosition(Vector3 point)
    {
        Vector3 origin = point + Vector3.up * GroundSearchUp;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, GroundSearchUp + GroundSearchDown, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        Vector3 ground = point;

        foreach (RaycastHit hit in hits)
        {
            // 플레이어·몬스터처럼 움직이는 대상은 땅으로 치지 않는다
            if (hit.collider.attachedRigidbody != null || hit.collider is CharacterController)
                continue;

            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                ground = hit.point;
            }
        }

        return nearest < float.MaxValue ? ground + Vector3.up * GroundLift : point;
    }

    private void OnAllDied()
    {
        if (_waves.BlockActivation || PlayerTime.RewardPaused) return;
        _waves.BlockActivation = true;
        _party.SetControlEnabled(false);
        StartCoroutine(Restore());
    }

    // AllDied는 사망 이벤트 도중에 오므로, 웨이브 취소(몬스터 반환)와 이동은 다음 프레임 이후 화면이 가려진 뒤에 함
    // 쓰러짐 → 암전 중 전멸 안내 → 완전 암전에서 위치 이동 → 밝아짐 → 조작 재개
    private IEnumerator Restore()
    {
        yield return null;
        _deathScreen = DeathScreenView.Get();

        for (float t = 0f; t < _deathDelay; t += Time.unscaledDeltaTime)
            yield return null;

        while (_fade < 1f)
        {
            yield return null;
            float fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime / _fadeSeconds);
            SetFade(fade, Mathf.InverseLerp(CheckpointCoverStart, 1f, fade));
        }
        _waves.AbortAll();
        foreach (var encounter in FindObjectsByType<Spawn.Ambient.AmbientEncounter>(FindObjectsSortMode.None))
            encounter.ResetEncounter();
        if (!FindDestination()) yield break;
        MoveParty();

        float coverRelease = Mathf.Min(_deathHoldSeconds, CheckpointCoverReleaseSeconds);
        for (float t = 0f; t < _deathHoldSeconds; t += Time.unscaledDeltaTime)
        {
            SetFade(1f, 1f - Mathf.InverseLerp(0f, coverRelease, t));
            yield return null;
        }

        while (_fade > 0f)
        {
            yield return null;
            SetFade(Mathf.MoveTowards(_fade, 0f, Time.unscaledDeltaTime / _fadeSeconds));
        }
        _waves.BlockActivation = false;
        _party.SetControlEnabled(true);
    }

    private void SetFade(float value, float checkpointCover = 0f)
    {
        _fade = value;
        if (_deathScreen) _deathScreen.SetAmount(value, checkpointCover);
    }

    private void Fail(string message)
    {
        _error = message;
        _waves.BlockActivation = true;
        Debug.LogError(message, this);
    }

    private void OnGUI()
    {
        if (_error != null) GUI.Box(new Rect(10, 10, Screen.width - 20, 48), _error);
        // 사망 화면(DeathScreenView)이 있으면 그쪽이 검은 화면을 그린다. 없을 때만 직접 그린다
        if (_fade <= 0f || _deathScreen) return;
        var previous = GUI.color;
        GUI.color = new Color(0, 0, 0, _fade);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void OnDestroy()
    {
        if (_party != null) _party.AllDied -= OnAllDied;
    }

    // 테스트용: 클리어 기록, 체크포인트, 증강 기록이 든 세이브 파일을 지운다. 플레이 중이면 씬을 다시 열어 처음 상태로 시작한다
    [Button("세이브 초기화", ButtonSizes.Large)]
    private void ResetSave()
    {
        GameFlow.NewGame();
        Debug.Log($"[Save] 세이브 초기화: {SaveSystem.FilePath}", this);

        if (Application.isPlaying)
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
