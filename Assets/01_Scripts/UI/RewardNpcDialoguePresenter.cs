using UI;
using UnityEngine;
using UnityEngine.InputSystem;

// 기존 RewardNpc의 상호작용·보상 지급을 유지하고 말풍선과 대화 표시를 연결한다.
public class RewardNpcDialoguePresenter : MonoBehaviour
{
    [SerializeField] private NpcDialogueView _view;
    [SerializeField] private PartyManager _party;
    [SerializeField, Min(1f)] private float _visibleDistance = 24f;

    private RewardNpc[] _npcs;
    private RewardNpc _talkingNpc;
    private float _nextScan;
    private float _previousScale;
    private int _startedFrame;
    private bool _ownsPause;
    private bool _showingOverhead;

    private void Start()
    {
        if (_view == null) _view = GetComponent<NpcDialogueView>();
        if (_party == null) _party = FindFirstObjectByType<PartyManager>();
        RefreshNpcs();
    }

    private void Update()
    {
        if (_view == null) return;
        if (Time.unscaledTime >= _nextScan) RefreshNpcs();
        if (_ownsPause)
        {
            if (_talkingNpc == null || !_talkingNpc.CanClaimReward)
            {
                EndDialogue(false);
            }
            else if (Time.frameCount > _startedFrame && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            {
                _view.Advance();
            }
            return;
        }

        // 튜토리얼처럼 같은 창을 쓰는 대화는 덮어쓰지 않는다.
        if (_view.State == NpcTalkState.Talking) return;
        Transform player = _party != null ? _party.Current?.Transform : null;
        RewardNpc nearest = null;
        float distance = _visibleDistance * _visibleDistance;
        if (player != null && !Interactable.Busy && !PlayerTime.RewardPaused && !GamePause.IsPaused &&
            (CursorManager.Instance == null || !CursorManager.Instance.IsUiOpen))
        {
            foreach (RewardNpc npc in _npcs)
            {
                if (npc == null || !npc.CanClaimReward) continue;
                float sqr = (npc.transform.position - player.position).sqrMagnitude;
                if (sqr >= distance) continue;
                nearest = npc;
                distance = sqr;
            }
        }

        if (nearest != null)
        {
            _view.SetTarget(nearest.transform);
            _view.SetBubble("보상을 받아가세요!", "대화");
            _view.SetState(nearest.HasInteractionFocus ? NpcTalkState.Near : NpcTalkState.Far);
            _showingOverhead = true;
        }
        else if (_showingOverhead)
        {
            _view.SetTarget(null);
            _view.SetState(NpcTalkState.Hidden);
            _showingOverhead = false;
        }
    }

    private void RefreshNpcs()
    {
        UnsubscribeNpcs();
        _npcs = FindObjectsByType<RewardNpc>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (RewardNpc npc in _npcs) npc.DialogueRequested += BeginDialogue;
        if (_party == null) _party = FindFirstObjectByType<PartyManager>();
        _nextScan = Time.unscaledTime + 1f;
    }

    private void UnsubscribeNpcs()
    {
        if (_npcs == null) return;
        foreach (RewardNpc npc in _npcs)
            if (npc != null) npc.DialogueRequested -= BeginDialogue;
    }

    private void BeginDialogue(RewardNpc npc)
    {
        if (_view == null || _ownsPause || _view.State == NpcTalkState.Talking ||
            Interactable.Busy || PlayerTime.RewardPaused || GamePause.IsPaused || !npc.CanClaimReward) return;
        _talkingNpc = npc;
        _startedFrame = Time.frameCount;
        _previousScale = Time.timeScale;
        _ownsPause = true;
        Interactable.Busy = true;
        PlayerTime.RewardPaused = true;
        Time.timeScale = 0f;
        _party?.SetControlEnabled(false);
        CursorManager.Instance?.SetUiOpen(true);
        _view.DialogueFinished += HandleFinished;
        _view.StartDialogue("처리반", new[] { "수고하셨습니다. 지원 물자를 골라주세요." });
    }

    private void HandleFinished() => EndDialogue(true);

    private void EndDialogue(bool claim)
    {
        if (!_ownsPause) return;
        RewardNpc npc = _talkingNpc;
        _talkingNpc = null;
        _ownsPause = false;
        _showingOverhead = false;
        if (_view != null)
        {
            _view.DialogueFinished -= HandleFinished;
            _view.SetTarget(null);
            _view.SetState(NpcTalkState.Hidden);
        }
        Interactable.Busy = false;
        PlayerTime.RewardPaused = false;
        Time.timeScale = _previousScale;
        CursorManager.Instance?.SetUiOpen(false);
        if (_party != null && !_party.IsDefeated) _party.SetControlEnabled(true);
        if (claim && npc != null) npc.ClaimReward();
    }

    private void OnDisable()
    {
        UnsubscribeNpcs();
        EndDialogue(false);
        if (_showingOverhead && _view != null)
        {
            _view.SetTarget(null);
            _view.SetState(NpcTalkState.Hidden);
            _showingOverhead = false;
        }
    }

    private void OnEnable() => _nextScan = 0f;
}
