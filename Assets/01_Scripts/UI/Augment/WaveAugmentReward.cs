using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Spawn.Wave;
using UnityEngine;

[RequireComponent(typeof(AugmentStatApplier))]
public class WaveAugmentReward : MonoBehaviour
{
    [SerializeField] private WaveController _waves;
    [SerializeField] private AugmentDatabase _database;
    [SerializeField] private AugmentPanelView _panel;
    [SerializeField] private MonoBehaviour _partySource; // IRevivableParty. 선택하는 동안 캐릭터 조작을 막는다 (카드 클릭이 공격으로 들어가지 않게)

    private readonly HashSet<int> _pending = new(); // 클리어했지만 아직 증강을 고르지 않은 스테이지
    private bool _selecting;

    // 신규 획득은 저장 성공 뒤에만 발행한다. 저장 복원은 별도 이벤트로 일회성 회복을 제외한다.
    // 구독은 Awake/OnEnable에서 해야 시작 시 복원 발행을 놓치지 않는다.
    public event System.Action<AugmentOffer> AugmentAcquired;
    public event System.Action<AugmentOffer> AugmentRestored;
    // 저장과 패널 퇴장이 정상 완료되고 일시정지가 해제된 뒤 한 번만 발행한다.
    public event System.Action RewardClosed;

    private void Awake()
    {
        if (_waves == null) _waves = FindFirstObjectByType<WaveController>();
        if (_waves != null) _waves.OnWaveCleared += OnCleared;
    }

    // 이어하기로 들어왔을 때 저장된 증강 효과를 다시 적용하게 함. 찾을 수 없는 증강은 CheckpointManager가 에러로 막음
    private void Start()
    {
        SaveData data = GameFlow.Current;
        if (data == null) return;

        foreach (SavedAugment saved in data.Augments)
        {
            AugmentData augment = _database.Augments.Find(item => item != null && item.Id == saved.AugmentId);
            if (augment != null) AugmentRestored?.Invoke(new AugmentOffer(augment, saved.Grade));
        }
        foreach (int stageId in data.ClearedStages)
            if (_waves.TryGetWave(stageId, out WavePoint wave) && wave.GrantsAugmentReward && !GameFlow.IsAugmentRecorded(stageId))
                _pending.Add(stageId);
    }

    private void OnDestroy()
    {
        if (_waves != null) _waves.OnWaveCleared -= OnCleared;
    }

    private void OnCleared(int stageId)
    {
        if (!_waves.TryGetWave(stageId, out WavePoint wave)) return;
        if (!wave.GrantsAugmentReward)
        {
            if (wave.UnlockSkillFloor < 0 && !GameFlow.IsRecorded(stageId) &&
                !GameFlow.TryRecordClear(stageId, out string error))
                Debug.LogError($"[Wave] 클리어 저장 실패: {error}", this);
            return;
        }
        if (GameFlow.IsAugmentRecorded(stageId)) return;
        _pending.Add(stageId);
    }

    public bool HasReward(int stageId) => _pending.Contains(stageId);

    public void TryOpenReward(int stageId)
    {
        if (!_selecting && !PlayerTime.RewardPaused && HasReward(stageId) &&
            _waves.TryGetWave(stageId, out WavePoint wave) && wave.CanClaimAugment)
            SelectRewardAsync(stageId).Forget();
    }

    private async UniTask SelectRewardAsync(int stage)
    {
        _selecting = true;
        IRevivableParty party = _partySource as IRevivableParty;
        party?.SetControlEnabled(false);
        CursorManager.Instance?.SetUiOpen(true);
        float previousScale = Time.timeScale;
        PlayerTime.RewardPaused = true;
        Time.timeScale = 0f;
        var token = destroyCancellationToken;
        bool completed = false;
        try
        {
            // 저장 재시도에서도 최초 확정한 종류와 등급을 유지한다.
            AugmentOffer? resolvedOffer = null;
            bool applied = false;
            await _panel.SelectAsync(_database.Roll(3), _database, token, offer =>
            {
                if (applied) return null;
                resolvedOffer ??= _database.Resolve(offer);
                offer = resolvedOffer.Value;
                if (!GameFlow.TryRecordClear(stage, offer.Data.Id, offer.Grade, out string error))
                    return error;
                applied = true;
                Debug.Log($"[Augment] 저장 완료 | 웨이브 {stage} | {offer.Data.DisplayName} ({offer.Data.Id}) | {offer.Grade} | {offer.Data.Stat} {offer.Value} ({offer.Data.Kind})", this);
                AugmentAcquired?.Invoke(offer);
                if (_waves.TryGetWave(stage, out WavePoint wave)) wave.RefreshRewardNpc();
                return null;
            });
            _pending.Remove(stage);
            completed = applied;
        }
        finally
        {
            PlayerTime.RewardPaused = false;
            Time.timeScale = previousScale;
            CursorManager.Instance?.SetUiOpen(false);
            party?.SetControlEnabled(true);
            _selecting = false;
        }
        if (completed && !token.IsCancellationRequested) RewardClosed?.Invoke();
    }

}
