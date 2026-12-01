using ElementObstacle;
using UI;
using UnityEngine;
using UnityEngine.SceneManagement;

// 속성 기믹 오브젝트(덩굴·셔터·차단기·역 문)를 휠 클릭 고정과 공격 자동 조준 대상으로 만든다.
// 충전이 끝나면 대상에서 빠진다. 기믹 코드는 고치지 않고, 씬이 열릴 때 ElementChargeSource마다 이 컴포넌트를 자동으로 붙인다.
[DisallowMultipleComponent]
public class ElementSourceTargetable : MonoBehaviour, ITargetable
{
    private ElementChargeSource _source;
    private Collider _collider;

    public ElementChargeSource Source => _source;

    // 이 기믹을 충전하는 속성. 불 덩굴만 불(부장), 나머지는 번개(대리)
    public bool NeedsFire => _source != null && _source.RequiredElement == DamageElement.Fire;

    public Vector3 AimPosition => _collider != null ? _collider.bounds.center : transform.position + Vector3.up;

    // 충전 전이고, 이 기믹이 여는 웨이브를 아직 깨지 않았고 진행 중도 아닐 때만 대상.
    // (이어하기로 들어오면 깬 웨이브의 기믹은 충전 안 된 상태로 남아 있어서, 웨이브 기록으로 한 번 더 거른다)
    public bool IsTargetable => isActiveAndEnabled && _source != null && _source.isActiveAndEnabled && !_source.IsCharged
        && (_wave == null || (!_wave.IsRunning && !GameFlow.IsRecorded(_wave.StageId)));

    private Spawn.Wave.WavePoint _wave;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        AttachAll();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AttachAll();
    }

    private static void AttachAll()
    {
        bool any = false;

        foreach (ElementChargeSource source in FindObjectsByType<ElementChargeSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            any = true;

            if (source.GetComponent<ElementSourceTargetable>() == null)
            {
                source.gameObject.AddComponent<ElementSourceTargetable>();
            }
        }

        if (any && FindFirstObjectByType<ElementLockHintView>() == null)
        {
            new GameObject("ElementLockHint").AddComponent<ElementLockHintView>();
        }
    }

    private void Awake()
    {
        _source = GetComponent<ElementChargeSource>();
        _collider = GetComponentInChildren<Collider>();
        _wave = FindOwnerWave(_source);

        // 미니맵은 타겟 목록을 적 아이콘으로 그리는데, 표식이 있으면 건너뛴다. 보이지 않는 표식을 달아 적 아이콘이 생기지 않게 한다.
        if (GetComponentInParent<MinimapMarker>() == null)
        {
            MinimapMarker marker = gameObject.AddComponent<MinimapMarker>();
            marker.SetVisible(false);
        }
    }

    // 이 기믹을 시작 조건으로 쓰는 웨이브 (WavePoint의 _elementSource를 읽기만 한다). 없으면 null
    private static Spawn.Wave.WavePoint FindOwnerWave(ElementChargeSource source)
    {
        var field = typeof(Spawn.Wave.WavePoint).GetField("_elementSource", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        if (source == null || field == null)
            return null;

        foreach (Spawn.Wave.WavePoint wave in FindObjectsByType<Spawn.Wave.WavePoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (ReferenceEquals(field.GetValue(wave), source))
                return wave;
        }

        return null;
    }

    private void OnEnable()
    {
        TargetRegistry.Register(this);
    }

    private void OnDisable()
    {
        TargetRegistry.Unregister(this);
    }
}
