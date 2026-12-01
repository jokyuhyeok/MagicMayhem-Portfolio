using System;
using Spawn.Wave;
using UnityEngine;

// 보스 결계 돔의 상호작용 지점. 지정한 엘리트 웨이브를 모두 클리어한 뒤에만 상호작용할 수 있고,
// 상호작용하면 돔(BossBarrierDome)을 연다. 클리어 여부는 저장 기록(GameFlow)으로 판단해 이어하기에서도 유지된다
public class BossBarrierGate : Interactable
{
    [SerializeField] private BossBarrierDome _dome;
    // 모두 클리어해야 돔을 열 수 있는 웨이브 번호 (엘리트 웨이브 1·2 = 4·6번)
    [SerializeField] private int[] _requiredStageIds = { 4, 6 };
    // 웨이브 클리어 알림을 받을 곳. 비워 두면 씬에서 찾는다
    [SerializeField] private WaveController _waves;

    // 테스트용으로 강제로 풀었는지
    private bool _forceUnlocked;

    public bool IsUnlocked { get; private set; }

    // 조건을 처음 만족한 순간
    public event Action Unlocked;

    protected override bool CanInteract => IsUnlocked && _dome != null && !_dome.IsOpen && !_dome.IsOpening;

    protected override string PromptText => "결계 열기";

    private void Awake()
    {
        if (_dome == null)
            _dome = GetComponentInParent<BossBarrierDome>();

        if (_waves == null)
            _waves = FindFirstObjectByType<WaveController>();
    }

    private void Start()
    {
        if (_waves != null)
            _waves.OnWaveCleared += OnWaveCleared;

        // 이어하기는 웨이브를 클리어 상태로만 되돌리고 클리어 알림을 보내지 않으므로 시작할 때 한 번 확인한다
        RefreshUnlock();
    }

    private void OnDestroy()
    {
        if (_waves != null)
            _waves.OnWaveCleared -= OnWaveCleared;
    }

    protected override void Interact()
    {
        if (CanInteract)
            _dome.Open();
    }

    private void OnWaveCleared(int stageId)
    {
        RefreshUnlock();
    }

    private void RefreshUnlock()
    {
        if (IsUnlocked)
            return;

        if (!_forceUnlocked)
        {
            foreach (int stageId in _requiredStageIds)
            {
                if (!GameFlow.IsRecorded(stageId))
                    return;
            }
        }

        IsUnlocked = true;
        Unlocked?.Invoke();
    }

    // 엘리트를 잡지 않고 돔 연출을 확인할 때 쓴다
    [ContextMenu("Debug/Force Unlock")]
    public void ForceUnlock()
    {
        _forceUnlocked = true;
        RefreshUnlock();
    }
}
