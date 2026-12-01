using Enemy;
using UnityEngine;
using System.Collections.Generic;
using System;
using UnityEngine.InputSystem;
using System.Threading;
using Cysharp.Threading.Tasks;
using ElementObstacle;

namespace Spawn.Wave
{
    public class WavePoint : MonoBehaviour
    {
        private const string BattleWallLayer = "BattleWall";

        private enum State
        {
            Idle,
            Running,
            Cleared
        }

        [Serializable]
        private class SpawnGroup
        {
            public MonsterType Type;
            public SpawnArea Area;
        }

        [SerializeField] private WaveController _controller;
        [Tooltip("연결하면 구조물의 속성 충전이 완료되어야 시작하며, 전투 중 사망하면 구조물도 초기화합니다.")]
        [SerializeField] private ElementChargeSource _elementSource;
        [SerializeField][Min(1)] private int _stageId = 1;
        [SerializeField] private SpawnGroup[] _spawnGroups;

        [Header("전투 구역")]
        [SerializeField] private BoxCollider[] _battleWalls = Array.Empty<BoxCollider>(); // 웨이브 동안 플레이어가 전투 지역을 벗어나지 못하게 막는 투명벽

        [SerializeField] private Key _activateKey = Key.None; // 테스트용 시작 키. 거리와 상관없이 눌리므로 F(상호작용 키)는 쓰지 않음
        [SerializeField] private Transform _revivePoint;
        [SerializeField][Min(-1)] private int _unlockSkillFloor = -1; // 엘리트 웨이브만 클리어 시 해금할 스킬 층(0 = 1층)을 넣음. -1이면 일반 웨이브
        public Transform RevivePoint => _revivePoint;
        [Header("스킬 강화 재화")]
        [InspectorName("클리어 재화 보상량")]
        [Tooltip("클리어 시 A/B 공용으로 지급할 강화 재화. 테스트 수치는 직접 설정합니다.")]
        [SerializeField, Min(0)] private int _skillCurrencyReward;
        [Header("증강 보상")]
        [Tooltip("켜면 클리어 후 NPC를 통해 증강을 지급합니다. 스킬 보상도 있으면 스킬 보상 완료 후 NPC가 나타납니다.")]
        [InspectorName("증강 보상 지급")]
        [SerializeField] private bool _grantAugmentReward;
        [SerializeField] private GameObject _rewardNpc;
        [Header("스킬 확인 후 마력석 보상")]
        [Tooltip("스킬 획득 UI에서 확인하면 활성화할 씬의 마력석입니다.")]
        [SerializeField] private ElementStone _rewardElementStone;
        private bool _skillRewardCompleted;
        public bool GrantsAugmentReward => _grantAugmentReward;
        public bool IsSkillRewardComplete => _state == State.Cleared && (_unlockSkillFloor < 0 || _skillRewardCompleted);
        public bool CanClaimAugment => IsSkillRewardComplete && _grantAugmentReward;
        internal Func<bool> ActivationAllowed { get; set; }
        public int UnlockSkillFloor => _unlockSkillFloor;
        public bool HasRewardNpc => _rewardNpc != null;
        public bool IsElementWave => _elementSource != null;
        public int StageId => _stageId;
        public Transform Center => _location != null ? _location.transform : null; // 이탈 감시 기준점. 자식에 WaveLocation이 없으면 null

        // 웨이브 UI용 읽기 전용 정보
        public bool IsRunning => _state == State.Running;
        public int AliveCount => _alive.Count;
        public IReadOnlyList<WaveMonster> AliveMonsters => _alive; // 지금 살아 있는 이번 웨이브 몬스터 (연출 등에서 읽기만 한다)

        // 이번 웨이브 몬스터 중 아직 투명하게 기다리거나 디졸브로 드러나는 중인 몬스터가 있는지 ("전투 시작" 배너를 그 뒤로 미룬다)
        public bool IsRevealing
        {
            get
            {
                foreach (WaveMonster monster in _alive)
                {
                    if (monster != null && monster.TryGetComponent(out EnemySpawnReveal reveal) && reveal.IsHidden)
                        return true;
                }

                return false;
            }
        }

        public bool IsTimed => _stage != null && _stage.Mode == WaveMode.Timed;
        public float Duration => _stage != null ? _stage.Duration : 0f;
        public float ElapsedTime => IsRunning ? Time.time - _runStartTime : 0f;
        public string Label => _stage != null && !string.IsNullOrEmpty(_stage.Label) ? _stage.Label : $"웨이브 {_stageId}";
        private float _runStartTime;

        private readonly Dictionary<MonsterType, SpawnArea> _spawnAreas = new();
        private readonly List<WaveMonster> _alive = new();
        // 웨이브 전에 미리 꺼내 투명 상태로 세워 둔 첫 웨이브 몬스터(엘리트 포함). 웨이브가 시작되면 넘겨받아 한꺼번에 드러낸다
        private readonly List<WaveMonster> _preview = new();
        private WaveStageRow _stage;
        private State _state;
        private int _batch;
        private int _lastTemplate;
        private CancellationTokenSource _runCts;
        private WaveLocation _location;
        private WaveMonster _priorityTarget;
        private EnemyHealth _priorityHealth;
        private WaveMonster _sceneBoss;
        private readonly WaveHealthPhaseState _healthPhases = new();

        private void Awake()
        {
            // 데이터 확인에 실패해도 플레이어가 갇히지 않게 벽부터 끔
            SetWalls(false);
            if (_rewardElementStone != null) _rewardElementStone.gameObject.SetActive(false);
            _location = GetComponentInChildren<WaveLocation>();
            if (_rewardNpc != null)
            {
                _rewardNpc.SetActive(false);
            }

            if (!CheckData() || !_controller.Register(this))
            {
                enabled = false;
            }
        }

        private void Start()
        {
            SpawnPreview();
        }

        // 속성 기믹이 아닌 웨이브는 시작 전부터 첫 웨이브 몬스터(엘리트 포함)를 투명 상태로 세워 둔다 (보스 스테이지 제외)
        private void SpawnPreview()
        {
            if (!enabled || _state != State.Idle || IsElementWave || _preview.Count > 0 || _stage == null || HasBoss(_stage.InitialTemplate))
                return;

            List<WaveMonster> spawned = _controller.Spawn(_stage.InitialTemplate, 0, _spawnAreas, false, false);
            if (spawned != null)
                _preview.AddRange(spawned);
        }

        private bool HasBoss(int templateId)
        {
            WaveTemplate template = _controller.Database.GetTemplate(templateId);
            return template != null && template.Monsters.Exists(entry => entry.Type == MonsterType.Boss);
        }

        private void ReturnPreview()
        {
            foreach (WaveMonster monster in _preview)
            {
                if (monster != null)
                    monster.ForceReturn();
            }

            _preview.Clear();
        }

        // 미리 세워 둔 몬스터(첫 템플릿 전부)를 이번 웨이브로 넘겨받아 한꺼번에 드러낸다
        private bool AdoptPreview(int templateId, bool trackPriorityTarget)
        {
            _batch++;
            _lastTemplate = templateId;
            Debug.Log($"[Wave] stage {_stageId} #{_batch} → template {templateId} (미리 배치한 몬스터 {_preview.Count}마리 등장)");

            List<WaveMonster> adopted = new();
            foreach (WaveMonster monster in _preview)
            {
                if (monster == null || !monster.isActiveAndEnabled)
                    continue;

                monster.SetBatch(_batch);
                adopted.Add(monster);
                if (monster.TryGetComponent(out EnemySpawnReveal reveal))
                    reveal.Reveal();
            }

            _preview.Clear();
            Track(adopted, trackPriorityTarget);
            return true;
        }

        // 진행 중에 예외로 멈추지 않도록 필요한 데이터를 시작 전에 모두 확인
        private bool CheckData()
        {
            if (_grantAugmentReward && _rewardNpc == null)
                return Fail("증강 보상은 켜져 있지만 보상 NPC가 연결되지 않음");

            if (_controller == null)
            {
                return Fail("WaveController가 연결되지 않음");
            }

            if (_revivePoint == null)
            {
                return Fail("리바이브 포인트가 연결되지 않음");
            }

            // 인스펙터 그룹 목록을 종류별 스폰 영역 표로 정리함
            foreach (SpawnGroup group in _spawnGroups)
            {
                if (group.Area == null)
                {
                    return Fail($"{group.Type} 스폰 그룹에 영역이 연결되지 않음");
                }

                if (!_spawnAreas.TryAdd(group.Type, group.Area))
                {
                    return Fail($"{group.Type} 스폰 그룹이 두 번 있음");
                }
            }

            int wallLayer = LayerMask.NameToLayer(BattleWallLayer);
            foreach (BoxCollider wall in _battleWalls)
            {
                if (wall == null)
                {
                    return Fail("투명벽 목록에 비어 있는 칸이 있음");
                }

                if (wall.gameObject.layer != wallLayer)
                {
                    return Fail($"투명벽 {wall.name}의 레이어가 {BattleWallLayer}가 아님");
                }

                if (wall.isTrigger)
                {
                    return Fail($"투명벽 {wall.name}의 Is Trigger가 켜져 있어 통과됨");
                }
            }

            _stage = _controller.Database.GetStage(_stageId);
            if (_stage == null)
            {
                return Fail("시트에 스테이지가 없음");
            }

            WaveTemplate initial = _controller.Database.GetTemplate(_stage.InitialTemplate);
            if (initial == null)
                return Fail($"최초 템플릿 {_stage.InitialTemplate}이 없음");

            int priorityCount = 0;
            foreach (TemplateMonster entry in initial.Monsters)
                if (entry.Type == MonsterType.Elite || entry.Type == MonsterType.Boss)
                    priorityCount += entry.Count;

            bool hasHealthPhases = _stage.PhaseTemplateTwoThirds > 0 || _stage.PhaseTemplateOneThird > 0;
            if (priorityCount > 1 || (hasHealthPhases && (priorityCount != 1 || _stage.Mode != WaveMode.Count)))
                return Fail("체력 단계가 있는 횟수제 웨이브의 최초 템플릿에는 엘리트 또는 보스가 정확히 1마리 필요함");

            List<int> templateIds = new(_stage.Pool) { _stage.InitialTemplate };
            if (_stage.PhaseTemplateTwoThirds > 0) templateIds.Add(_stage.PhaseTemplateTwoThirds);
            if (_stage.PhaseTemplateOneThird > 0) templateIds.Add(_stage.PhaseTemplateOneThird);
            foreach (int templateId in templateIds)
            {
                WaveTemplate template = _controller.Database.GetTemplate(templateId);
                if (template == null)
                {
                    return Fail($"템플릿 {templateId}이 없음");
                }

                Dictionary<MonsterType, int> counts = new();
                foreach (TemplateMonster entry in template.Monsters)
                {
                    if (templateId != _stage.InitialTemplate && hasHealthPhases &&
                        (templateId == _stage.PhaseTemplateTwoThirds || templateId == _stage.PhaseTemplateOneThird) &&
                        (entry.Type == MonsterType.Elite || entry.Type == MonsterType.Boss))
                        return Fail($"추가 템플릿 {templateId}에는 엘리트·보스를 넣을 수 없음");

                    if (!_controller.MonsterPool.Has(entry.Type, entry.MonsterId))
                    {
                        return Fail($"카탈로그에 없는 몬스터: {entry.Type} {entry.MonsterId}");
                    }

                    if (!_spawnAreas.ContainsKey(entry.Type))
                    {
                        return Fail($"{entry.Type} 스폰 영역이 없음");
                    }

                    counts[entry.Type] = counts.GetValueOrDefault(entry.Type) + entry.Count;
                }

                // 고정 위치 영역(엘리트, 보스)은 1마리만 놓을 수 있음
                foreach (KeyValuePair<MonsterType, int> pair in counts)
                {
                    if (pair.Value > _spawnAreas[pair.Key].MaxCount)
                    {
                        return Fail($"템플릿 {templateId}의 {pair.Key} {pair.Value}마리가 영역 최대 {_spawnAreas[pair.Key].MaxCount}마리를 넘음");
                    }
                }
            }

            return true;
        }

        // 벽 오브젝트를 통째로 켜고 꺼서, 씬에서 꺼 둔 벽도 웨이브가 시작되면 켜지게 함
        private void SetWalls(bool active)
        {
            foreach (BoxCollider wall in _battleWalls)
            {
                if (wall != null)
                {
                    wall.gameObject.SetActive(active);
                }
            }
        }

        private bool Fail(string reason)
        {
            Debug.LogError($"[Wave] {name} (stage {_stageId}): {reason}", this);
            return false;
        }

        private bool SpawnWave(int templateId, bool trackPriorityTarget = false)
        {
            if (_batch == 0 && _preview.Count > 0)
                return AdoptPreview(templateId, trackPriorityTarget);

            _batch++;
            _lastTemplate = templateId;
            Debug.Log($"[Wave] stage {_stageId} #{_batch} → template {templateId}");

            List<WaveMonster> spawned = _controller.Spawn(templateId, _batch, _spawnAreas, IsElementWave);

            if (spawned == null)
            {
                return false;
            }

            Track(spawned, trackPriorityTarget);
            return true;
        }

        private void Track(List<WaveMonster> spawned, bool trackPriorityTarget)
        {
            foreach (WaveMonster monster in spawned)
            {
                monster.OnDied += OnMonsterDied;
                _alive.Add(monster);
                if (trackPriorityTarget && (monster.Type == MonsterType.Elite || monster.Type == MonsterType.Boss))
                {
                    _priorityTarget = monster;
                    if (!monster.TryGetComponent(out _priorityHealth))
                        Debug.LogError($"[Wave] {monster.name}: EnemyHealth가 없어 체력 단계가 작동하지 않음", monster);
                    else
                        _priorityHealth.OnHealthChanged += OnPriorityHealthChanged;
                }
            }
        }

        private void OnMonsterDied(WaveMonster monster)
        {
            monster.OnDied -= OnMonsterDied;
            _alive.Remove(monster);
            if (monster == _priorityTarget)
                CompleteRun();
        }

        private void OnPriorityHealthChanged(float ratio)
        {
            if (_state != State.Running || ratio <= 0f) return;

            int reached = _healthPhases.Advance(ratio);
            if ((reached & 1) != 0 && _stage.PhaseTemplateTwoThirds > 0 && !SpawnWave(_stage.PhaseTemplateTwoThirds))
                Debug.LogError($"[Wave] stage {_stageId}: 체력 2/3 추가 템플릿 스폰 실패", this);
            if ((reached & 2) != 0 && _stage.PhaseTemplateOneThird > 0 && !SpawnWave(_stage.PhaseTemplateOneThird))
                Debug.LogError($"[Wave] stage {_stageId}: 체력 1/3 추가 템플릿 스폰 실패", this);
        }

        private static List<float> SpawnTimes(float duration, float interval)
        {
            List<float> times = new();
            for (float time = 0f; time < duration; time += interval) times.Add(time);

            return times;
        }

        private static UniTask WaitAsync(float seconds, CancellationToken token)
        {
            return seconds > 0f
                ? UniTask.Delay(TimeSpan.FromSeconds(seconds), cancellationToken: token)
                : UniTask.CompletedTask;
        }

        private void ReturnAll()
        {
            foreach (WaveMonster monster in _alive)
            {
                if (monster == null) continue;
                monster.OnDied -= OnMonsterDied;
                monster.ForceReturn();
            }

            _alive.Clear();
        }

        private async UniTask<bool> RunTimeAsync(CancellationToken token)
        {
            List<float> times = SpawnTimes(_stage.Duration, _stage.SpawnInterval);
            float now = 0f;
            for (int i = 0; i < times.Count; i++)
            {
                await WaitAsync(times[i] - now, token);
                now = times[i];

                int templateId = i == 0
                    ? _stage.InitialTemplate
                    : _controller.Database.PickTemplates(_stage, _lastTemplate);

                if (!SpawnWave(templateId, i == 0))
                {
                    return false;
                }
            }

            await WaitAsync(_stage.Duration - now, token);

            return true;
        }

        private int AliveIn(int batch)
        {
            int count = 0;
            foreach (WaveMonster monster in _alive)
                if (monster.Batch == batch)
                {
                    count++;
                }

            return count;
        }

        private async UniTask<bool> RunCountAsync(CancellationToken token)
        {
            if (!SpawnWave(_stage.InitialTemplate, true))
            {
                return false;
            }

            for (int left = _stage.RepeatCount; left > 0; left--)
            {
                int batch = _batch;
                float waited = 0f;
                while (waited < _stage.WaveInterval && AliveIn(batch) > 0)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                    waited += Time.deltaTime;
                }

                if (!SpawnWave(_controller.Database.PickTemplates(_stage, _lastTemplate)))
                {
                    return false;
                }
            }

            await UniTask.WaitUntil(() => _alive.Count == 0, cancellationToken: token);
            return true;
        }

        private void Update()
        {
            if (_elementSource != null && _elementSource.IsCharged && Time.timeScale > 0f)
                ActivateWave();
            if (_controller.ActiveWave == this && !GamePause.IsPaused && Keyboard.current != null && Keyboard.current.zKey.wasPressedThisFrame)
                CompleteRun();
            if (_activateKey != Key.None && Time.timeScale > 0f && Keyboard.current != null && Keyboard.current[_activateKey].wasPressedThisFrame)
                ActivateWave();
        }

        // 등장 연출이 이미 켠 보스를 등록한다. 최초 템플릿을 다시 소환하지 않는다.
        public bool TryStartWithBoss(WaveMonster boss)
        {
            if (!enabled || _state != State.Idle || _controller == null || _stage == null ||
                _controller.BlockActivation || _controller.ActiveWave != null || PlayerTime.RewardPaused)
                return false;

            if (boss == null || !boss.gameObject.activeInHierarchy ||
                !boss.TryGetComponent(out EnemyHealth health) || health.IsDead || !HasBoss(_stage.InitialTemplate))
                return false;

            ReturnPreview();
            boss.Setup(null, 1, MonsterType.Boss);
            boss.enabled = true;
            _sceneBoss = boss;
            _state = State.Running;
            _healthPhases.Reset();
            _batch = 1;
            _lastTemplate = _stage.InitialTemplate;
            _controller.ActiveWave = this;
            _runStartTime = Time.time;
            _runCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            Track(new List<WaveMonster> { boss }, true);
            SetWalls(true);
            _controller.ReportStarted(this);
            return true;
        }

        public void ActivateWave()
        {
            if (_elementSource != null && !_elementSource.IsCharged)
                return;

            if (!enabled || _state != State.Idle || _controller.BlockActivation || _controller.ActiveWave != null || PlayerTime.RewardPaused
                || ActivationAllowed?.Invoke() == false)
            {
                return;
            }

            _state = State.Running;
            _healthPhases.Reset();
            _controller.ActiveWave = this;
            _runStartTime = Time.time;
            SetWalls(true);
            _runCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunAsync(_runCts.Token).Forget();
            _controller.ReportStarted(this);
        }

        public void AbortRun()
        {
            if (_state != State.Running) return;
            StopRun(State.Idle);
            if (_elementSource != null) _elementSource.ResetCharge();
            _controller.ReportAborted(this);
            SpawnPreview();
        }

        public void MarkCleared()
        {
            if (_state != State.Idle) return;
            _state = State.Cleared;
            ReturnPreview();
            _skillRewardCompleted = true;
            ActivateRewardElementStone();
            RefreshRewardNpc();
        }

        public void ActivateRewardElementStone()
        {
            if (_state != State.Cleared || _rewardElementStone == null ||
                GameFlow.IsElementStoneCollected(_rewardElementStone.StoneId)) return;
            _rewardElementStone.gameObject.SetActive(true);
        }

        public void CompleteSkillReward()
        {
            _skillRewardCompleted = true;
            RefreshRewardNpc();
        }

        public void RefreshRewardNpc()
        {
            if (_rewardNpc != null)
                _rewardNpc.SetActive(CanClaimAugment && !GameFlow.IsAugmentRecorded(_stageId));
        }

        private void StopRun(State next)
        {
            WaveMonster sceneBoss = _sceneBoss;
            _sceneBoss = null;
            if (_priorityHealth != null)
                _priorityHealth.OnHealthChanged -= OnPriorityHealthChanged;
            _priorityHealth = null;
            _priorityTarget = null;
            _state = next;
            _controller.ActiveWave = null;
            _runCts.Cancel();
            _runCts.Dispose();
            _runCts = null;
            ReturnAll();
            // 씬에 배치한 보스는 풀에 돌아가지 않으므로 중단·강제 클리어 때 직접 숨긴다.
            if (sceneBoss != null && (next == State.Idle || sceneBoss.TryGetComponent(out EnemyHealth health) && !health.IsDead))
                sceneBoss.gameObject.SetActive(false);
            EnemyProjectile.DespawnAll(); // 전투가 끝난 뒤에도 날아가던 적 투사체가 남지 않게 함
            SetWalls(false);
            _batch = 0;
            _lastTemplate = 0;
        }

        private void OnDestroy()
        {
            if (_priorityHealth != null)
                _priorityHealth.OnHealthChanged -= OnPriorityHealthChanged;
            if (_controller != null) _controller.Unregister(this);
            ReturnPreview();
            if (_runCts != null)
            {
                _runCts.Cancel();
                _runCts.Dispose();
                ReturnAll();
            }
        }

        private async UniTask RunAsync(CancellationToken token)
        {
            try
            {
                bool cleared = _stage.Mode == WaveMode.Timed
                    ? await RunTimeAsync(token)
                    : await RunCountAsync(token);
                if (token.IsCancellationRequested) return;

                if (cleared) CompleteRun();
                else AbortRun();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        private void CompleteRun()
        {
            if (_state != State.Running || _controller.BlockActivation) return;
            int before = GameFlow.Current?.SkillCurrency ?? 0;
            if (!GameFlow.TryCompleteWave(_stageId, _skillCurrencyReward, _unlockSkillFloor, out string error))
            {
                Debug.LogError($"[Wave] 클리어 보상 저장 실패: {error}. Z키로 재시도할 수 있습니다.", this);
                return;
            }
            Debug.Log($"[SkillCurrency] Stage {_stageId}: {before} → {GameFlow.Current.SkillCurrency} (+{_skillCurrencyReward})", this);
            StopRun(State.Cleared);
            RefreshRewardNpc();

            _controller.ReportCleared(_stageId);
        }
    }
}
