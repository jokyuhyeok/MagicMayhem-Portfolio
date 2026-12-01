using Cysharp.Threading.Tasks;
using Spawn.Wave;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace UI.Skill
{
    // 클리어 직후 스킬 보상을 진행하고, 완료하면 WavePoint가 증강 보상 NPC를 활성화한다.
    // 획득 연출을 확인하면 바로 복귀한다. 강화 구매는 이후 K키로 연 창에서 진행한다.
    public class EliteSkillReward : MonoBehaviour
    {
        private const int StartFloor = 0; // 1층은 처음부터 열려 있고(1층을 주는 웨이브가 있으면 그 클리어 때 열림), 엘리트를 깰 때마다 2층, 3층이 열림

        // 층별로 동시에 보여 줄 두 캐릭터의 스킬 데이터
        [Serializable]
        public class FloorReward
        {
            public SkillUIData A;
            public SkillUIData B;
        }

        [SerializeField] private WaveController _waves;
        [SerializeField] private SkillWindowView _skillWindow;
        [SerializeField] private SkillWindowToggle _windowToggle;
        [SerializeField] private SkillUnlockPanelView _panel;
        [SerializeField] private MonoBehaviour _partySource; // IRevivableParty. 안내창이 떠 있는 동안 캐릭터 조작을 막음
        [SerializeField] private FloorReward[] _floorRewards = new FloorReward[SkillTreeState.FloorCount]; // 0 = 1층

        [Header("클리어 연출 (슬로우 → 전투 완료 배너 → 보상)")]
        [SerializeField] private WaveHudView _hud; // 비워 두면 씬에서 찾음. 없으면 배너 없이 진행
        [SerializeField, Range(0.01f, 1f)] private float _slowScale = 0.2f;
        [SerializeField, Min(0f)] private float _slowDuration = 1.5f; // 실제 시간(초)
        [SerializeField, Min(0f)] private float _slowBlendOut = 0.3f;
        [SerializeField] private int _slowPriority = 100; // 히트스톱보다 높게

        private readonly HashSet<int> _pending = new(); // 클리어했지만 아직 보상을 받지 않은 엘리트 스테이지
        private bool _showing;

        private void Awake()
        {
            // 이 씬에서는 Q·E·R 스킬이 해금되기 전까지 잠긴다 (전투 입력과 HUD가 SkillUnlocks를 읽는다)
            SkillUnlocks.Enforce();

            if (_waves == null)
            {
                _waves = FindFirstObjectByType<WaveController>();
            }

            if (_waves != null)
            {
                _waves.OnWaveCleared += OnCleared;
            }

            if (_hud == null)
            {
                _hud = FindFirstObjectByType<WaveHudView>();
            }
        }

        // 1층을 열고, 이어하기로 들어왔을 때 이미 깬 엘리트 웨이브의 층을 다시 엶. WavePoint는 Awake에서 등록되므로 Start에서 조회함
        private void Start()
        {
            // 1층을 보상으로 주는 웨이브(튜토리얼)가 있으면 처음부터 열지 않고 그 웨이브 클리어 때 연다
            if (_waves == null || !_waves.HasSkillFloorReward(StartFloor))
            {
                _skillWindow.UnlockFloor(StartFloor);
            }

            SaveData data = GameFlow.Current;
            if (data == null || _waves == null)
            {
                return;
            }

            foreach (int stageId in data.ClearedStages)
            {
                if (_waves.TryGetSkillFloor(stageId, out int floor) && IsValidFloor(floor, stageId))
                {
                    _skillWindow.UnlockFloor(floor);
                }
            }
        }

        private void OnDestroy()
        {
            SkillUnlocks.Release();

            if (_waves != null)
            {
                _waves.OnWaveCleared -= OnCleared;
            }
        }

        private void OnCleared(int stageId)
        {
            if (!_waves.TryGetSkillFloor(stageId, out int floor) || !IsValidFloor(floor, stageId))
            {
                return;
            }

            _pending.Add(stageId);
            PlayClearThenRewardAsync(stageId).Forget();
        }

        // 슬로우 → 전투 완료 배너(빛 연출, 보상이 끝날 때까지 유지) → 스킬 보상
        private async UniTask PlayClearThenRewardAsync(int stageId)
        {
            _showing = true; // 연출 중 보상 NPC 쪽에서 TryOpenReward로 먼저 여는 것을 막음
            IRevivableParty party = _partySource as IRevivableParty;
            party?.SetControlEnabled(false);
            CancellationToken token = destroyCancellationToken;
            try
            {
                GameFeelRunner.Instance?.PlayTime(_slowScale, _slowDuration, _slowBlendOut, _slowPriority);
                await UniTask.Delay(TimeSpan.FromSeconds(_slowDuration), true, cancellationToken: token);
                if (_hud) await _hud.ShowClearBannerHeldAsync(stageId, token);
                // 보상 창이 지금 배율을 기억했다가 되돌리므로 슬로우가 다 풀린 뒤 연다. 일시정지 위에 겹치지도 않게 함
                await UniTask.WaitUntil(() => !GamePause.IsPaused && Time.timeScale >= 0.999f, cancellationToken: token);
            }
            finally
            {
                party?.SetControlEnabled(true);
                _showing = false;
            }

            TryOpenReward(stageId);
        }

        public bool HasReward(int stageId) => _pending.Contains(stageId);

        public void TryOpenReward(int stageId)
        {
            if (_showing || !_pending.Remove(stageId) || !_waves.TryGetSkillFloor(stageId, out int floor))
            {
                return;
            }

            _skillWindow.UnlockFloor(floor);
            ShowRewardAsync(floor, stageId).Forget();
        }

        private async UniTask ShowRewardAsync(int floor, int stageId)
        {
            _showing = true;
            if (_windowToggle.IsOpen) _windowToggle.Close();
            IRevivableParty party = _partySource as IRevivableParty;
            party?.SetControlEnabled(false);
            CursorManager.Instance?.SetUiOpen(true);
            float previousScale = Time.timeScale;
            PlayerTime.RewardPaused = true;
            Time.timeScale = 0f;
            CancellationToken token = destroyCancellationToken;
            try
            {
                FloorReward reward = floor < _floorRewards.Length ? _floorRewards[floor] : null;
                if (_panel && reward?.A && reward.B)
                    await _panel.ShowAsync(reward.A, reward.B, token, () =>
                    {
                        if (_waves.TryGetWave(stageId, out WavePoint rewardWave))
                            rewardWave.ActivateRewardElementStone();
                    });
                else
                    Debug.LogError($"[Skill] {floor + 1}층 해금 패널 또는 A/B 데이터 연결 누락", this);
            }
            finally
            {
                PlayerTime.RewardPaused = false;
                Time.timeScale = previousScale;
                CursorManager.Instance?.SetUiOpen(false);
                party?.SetControlEnabled(true);
                _showing = false;
                if (_hud) _hud.ReleaseBanner();
            }
            if (_waves.TryGetWave(stageId, out WavePoint wave)) wave.CompleteSkillReward();
        }

        private bool IsValidFloor(int floor, int stageId)
        {
            if (floor < SkillTreeState.FloorCount)
            {
                return true;
            }

            Debug.LogError($"[Skill] 웨이브 {stageId}의 해금 층({floor})이 스킬 층 수({SkillTreeState.FloorCount})를 넘음", this);
            return false;
        }
    }
}
