using Spawn.Wave;
using UnityEngine;

// 스킬 보상까지 마친 뒤 나타나는 증강 보상 NPC.
public class RewardNpc : Interactable
{
    [SerializeField] private WavePoint _wavePoint; // 비워 두면 부모에서 찾음
    [SerializeField] private WaveAugmentReward _augmentReward; // 비워 두면 씬에서 찾음
    protected override bool CanInteract => _wavePoint != null && _wavePoint.CanClaimAugment &&
        _augmentReward != null && _augmentReward.HasReward(_wavePoint.StageId);

    public bool CanClaimReward => isActiveAndEnabled && CanInteract;
    public event System.Action<RewardNpc> DialogueRequested;

    private void Awake()
    {
        if (_wavePoint == null)
        {
            _wavePoint = GetComponentInParent<WavePoint>(true);
        }

        if (_augmentReward == null)
        {
            _augmentReward = FindFirstObjectByType<WaveAugmentReward>(FindObjectsInactive.Include);
        }

        if (_wavePoint == null)
        {
            Debug.LogError("[RewardNpc] 소속 WavePoint를 찾지 못함", this);
            enabled = false;
        }
    }

    // 연결된 대화 UI가 있으면 대화 종료 후 보상을 연다.
    protected override void Interact()
    {
        if (!CanClaimReward) return;
        if (DialogueRequested != null) DialogueRequested.Invoke(this);
        else ClaimReward();
    }
    public void ClaimReward()
    {
        if (CanClaimReward) _augmentReward.TryOpenReward(_wavePoint.StageId);
    }
}
