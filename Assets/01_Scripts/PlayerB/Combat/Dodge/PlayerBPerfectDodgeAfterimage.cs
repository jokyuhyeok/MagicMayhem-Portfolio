using System.Collections.Generic;
using UnityEngine;

// 극한 회피 전용 잔상 (A의 대시 잔상과 따로)
// 극한 회피 중(PlayerBPerfectDodge.ShowAfterimage) Interval마다 몸 모양(스킨드 메시를 그 순간 자세로 굳힌 것)을 남기고 Lifetime 동안 옅어지게 한다
// 간격은 실제 시간 (B가 빠르게 움직여도 촘촘하게), 사라지는 시간은 월드 시간 (슬로우 동안 오래 남는다)
// 잔상 오브젝트·메시는 MaxGhosts개까지 만들어 다시 쓴다 (다 쓰면 가장 오래된 것부터)
public class PlayerBPerfectDodgeAfterimage : MonoBehaviour
{
    [SerializeField] private PlayerBPerfectDodge _perfect; // 비어 있으면 같은 오브젝트에서 찾는다

    [Header("Look")]
    [Tooltip("잔상 머티리얼 (MagicMayhem/VFX/Afterimage 셰이더)")]
    [SerializeField] private Material _material;

    [Tooltip("잔상 안쪽 색")]
    [SerializeField] private Color _coreColor = new Color(0.85f, 0.2f, 0.03f, 1f);

    [Tooltip("잔상 윤곽 색 (밝게)")]
    [SerializeField] private Color _rimColor = new Color(1f, 0.75f, 0.3f, 1f);

    [Tooltip("잔상이 생길 때의 진하기 (0~1). 사라지면서 0이 된다")]
    [SerializeField, Range(0f, 1f)] private float _startAlpha = 0.55f;

    [Header("Timing")]
    [Tooltip("잔상을 남기는 간격(초, 실제 시간)")]
    [SerializeField, Min(0.01f)] private float _interval = 0.05f;

    [Tooltip("지난 잔상 뒤로 이만큼(m) 이상 움직였을 때만 새로 남긴다 (서 있을 때 같은 자리에 겹쳐 쌓이지 않게)")]
    [SerializeField, Min(0f)] private float _minMoveDistance = 0.1f;

    [Tooltip("잔상 하나가 사라지는 데 걸리는 시간(초, 월드 시간: 슬로우 동안은 그만큼 오래 남는다)")]
    [SerializeField, Min(0.01f)] private float _lifetime = 0.35f;

    [Tooltip("동시에 있을 수 있는 잔상 수 (스킨드 메시 하나 = 1개). 다 쓰면 가장 오래된 것을 다시 쓴다")]
    [SerializeField, Min(1)] private int _maxGhosts = 40;

    private readonly List<SkinnedMeshRenderer> _sources = new List<SkinnedMeshRenderer>();
    private PlayerBGhostPool _pool;
    private float _timer;
    private Vector3 _lastSpawnPosition; // 마지막으로 잔상을 남긴 B 위치
    private bool _hasSpawned;     // 이번 극한 회피에서 잔상을 남긴 적이 있나

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_perfect == null) _perfect = GetComponent<PlayerBPerfectDodge>();

        if (_perfect == null || _material == null)
        {
            Debug.LogError("PlayerBPerfectDodgeAfterimage에 PlayerBPerfectDodge와 잔상 머티리얼을 연결해주세요.", this);
            enabled = false;
            return;
        }

        _pool = new PlayerBGhostPool(_material, _maxGhosts, "PlayerB_PerfectAfterimages");
        GetComponentsInChildren(false, _sources);
    }

    private void OnDisable()
    {
        // B가 꺼지면(교체로 퇴장 등) 남은 잔상도 지운다
        _pool?.HideAll();
    }

    private void OnDestroy()
    {
        _pool?.Destroy();
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;

        _pool.Fade(deltaTime, _coreColor, _rimColor);

        if (!_perfect.ShowAfterimage)
        {
            _timer = _interval; // 다음 극한 회피는 막은 순간 바로 하나 남긴다
            _hasSpawned = false;
            return;
        }

        _timer += Time.unscaledDeltaTime; // 간격은 실제 시간

        if (_timer < _interval) return;

        // 서 있으면 남기지 않는다 (처음 하나는 남긴다)
        if (_hasSpawned && (transform.position - _lastSpawnPosition).sqrMagnitude < _minMoveDistance * _minMoveDistance) return;

        _timer = 0f;
        _hasSpawned = true;
        _lastSpawnPosition = transform.position;
        _pool.SpawnAll(_sources, _startAlpha, _lifetime, _coreColor, _rimColor);
    }
}
