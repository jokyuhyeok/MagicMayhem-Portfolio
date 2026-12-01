using System.Collections.Generic;
using System.Reflection;
using Spawn.Wave;
using UI.Skill;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UI
{
    public class TutorialActionReporter : MonoBehaviour
    {
        [SerializeField] private TutorialFlow _flow;
        [SerializeField] private PartyManager _party;
        [SerializeField] private WaveController _waves;

        [Header("키 이름 (TutorialStep.ReportKey와 같아야 함)")]
        [SerializeField] private string _dodgeKey = "Dodged";
        [SerializeField] private string _attackAndDodgeKey = "BAttackAndDodge";
        [SerializeField] private string _perfectDodgeKey = "PerfectDodged";
        [SerializeField] private string _empoweredAttackKey = "EmpoweredAttack";
        [SerializeField] private string _skillKey = "SkillUsed";
        [SerializeField] private string _waveClearedKey = "Wave1Cleared";
        [SerializeField] private string _windowOpenedKey = "SkillWindowOpened";
        [SerializeField] private string _windowClosedKey = "SkillWindowClosed";
        [SerializeField] private string _augmentTakenKey = "AugmentTaken";

        [Tooltip("실제로 발동해야 하는 스킬의 입력 키")]
        [SerializeField] private Key _skillInput = Key.Q;
        [SerializeField] private SkillWindowToggle _skillWindow;
        [SerializeField, Min(1)] private int _waveStageId = 1;
        [SerializeField] private bool _gateWaveStart;

        [Tooltip("이 키를 기다리는 단계(공격 배우기)가 시작되기 전까지 대리의 공격 입력을 막는다")]
        [SerializeField] private string _unlockAttackKey = "EnemyKilled";

        private WavePoint _wave;
        private PlayerInputHandler[] _inputsA;
        private PlayerBInputHandler[] _inputsB;
        private PlayerASkill[] _skillsA;
        private PlayerBSkill[] _skillsB;
        private PlayerADodge[] _dodgesA;
        private PlayerBDodge[] _dodgesB;
        private Transform _dodgeOwner;
        private PlayerADodge _dodgeA;
        private PlayerBDodge _dodgeB;
        private bool _wasDodging;
        private int _lastDodgePressFrame = -1;
        private bool _windowOpenedByPlayer;
        private bool _windowClosedByPlayer;
        private static readonly FieldInfo s_attackActionField =
            typeof(PlayerInputHandler).GetField("_attack", BindingFlags.NonPublic | BindingFlags.Instance);
        private readonly List<InputAction> _lockedAttacks = new();

        private void Awake()
        {
            if (_flow == null) _flow = GetComponent<TutorialFlow>() ?? FindFirstObjectByType<TutorialFlow>();
            if (_party == null) _party = FindFirstObjectByType<PartyManager>();
            if (_waves == null) _waves = FindFirstObjectByType<WaveController>();
            if (_skillWindow == null) _skillWindow = FindFirstObjectByType<SkillWindowToggle>(FindObjectsInactive.Include);
        }

        private void OnEnable()
        {
            _inputsA = FindObjectsByType<PlayerInputHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _inputsB = FindObjectsByType<PlayerBInputHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _skillsA = FindObjectsByType<PlayerASkill>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _skillsB = FindObjectsByType<PlayerBSkill>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _dodgesA = FindObjectsByType<PlayerADodge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _dodgesB = FindObjectsByType<PlayerBDodge>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (PlayerInputHandler input in _inputsA) input.DodgePressed += OnDodgePressed;
            foreach (PlayerBInputHandler input in _inputsB) input.DodgePressed += OnDodgePressed;
            foreach (PlayerASkill skill in _skillsA) skill.SlotSkillStarted += OnASkillStarted;
            foreach (PlayerBSkill skill in _skillsB) skill.SkillStarted += OnBSkillStarted;
            foreach (PlayerADodge dodge in _dodgesA)
            {
                dodge.EvadeJudged += OnAEvadeJudged;
                dodge.EmpowerEnded += OnAEmpowerEnded;
            }
            foreach (PlayerBDodge dodge in _dodgesB) dodge.PerfectDodgeEvaded += OnPerfectDodge;
            if (_skillWindow != null) _skillWindow.ToggledByPlayer += OnSkillWindowToggled;
            if (_flow != null) _flow.AddAlreadyDoneCheck(IsAlreadyDone);
            if (_wave != null && _gateWaveStart) _wave.ActivationAllowed = CanStartWave;
        }

        private void Start()
        {
            if (_waves != null && _waves.TryGetWave(_waveStageId, out _wave) && _gateWaveStart)
            {
                _wave.ActivationAllowed = CanStartWave;
            }
        }

        private void OnDisable()
        {
            foreach (PlayerInputHandler input in _inputsA)
                if (input != null) input.DodgePressed -= OnDodgePressed;
            foreach (PlayerBInputHandler input in _inputsB)
                if (input != null) input.DodgePressed -= OnDodgePressed;
            foreach (PlayerASkill skill in _skillsA)
                if (skill != null) skill.SlotSkillStarted -= OnASkillStarted;
            foreach (PlayerBSkill skill in _skillsB)
                if (skill != null) skill.SkillStarted -= OnBSkillStarted;
            foreach (PlayerADodge dodge in _dodgesA)
            {
                if (dodge == null) continue;
                dodge.EvadeJudged -= OnAEvadeJudged;
                dodge.EmpowerEnded -= OnAEmpowerEnded;
            }
            foreach (PlayerBDodge dodge in _dodgesB)
                if (dodge != null) dodge.PerfectDodgeEvaded -= OnPerfectDodge;
            if (_skillWindow != null) _skillWindow.ToggledByPlayer -= OnSkillWindowToggled;
            SetAttackLocked(false);
            if (_flow != null) _flow.RemoveAlreadyDoneCheck(IsAlreadyDone);
            if (_wave != null && _wave.ActivationAllowed == CanStartWave) _wave.ActivationAllowed = null;
        }

        // 이미 증강을 받은 저장이면 처리반 보상 단계는 건너뛴다
        private bool IsAlreadyDone(TutorialStep step) =>
            step.ReportKey == _augmentTakenKey && GameFlow.IsAugmentRecorded(_waveStageId);

        private bool CanStartWave() => _flow == null || !_flow.IsRunning || _flow.IsWaitingFor(_waveClearedKey);

        private void OnDodgePressed()
        {
            if (_flow != null && (_flow.IsWaitingFor(_dodgeKey) || _flow.IsWaitingFor(_attackAndDodgeKey)))
            {
                _lastDodgePressFrame = Time.frameCount;
            }
        }

        // 극한 회피: 붉은 십자선(회피 예고)이 뜬 순간 피해서 공격을 흘린 경우
        private void OnAEvadeJudged(float elapsed, bool perfect)
        {
            if (perfect) OnPerfectDodge();
        }

        private void OnPerfectDodge()
        {
            if (_flow != null && _flow.IsWaitingFor(_perfectDodgeKey)) _flow.Report(_perfectDodgeKey);
        }

        // 강화 공격: 극한 회피 뒤 보라색으로 빛나는 동안 좌클릭해 강화 상태를 써 버린 경우
        private void OnAEmpowerEnded(bool used)
        {
            if (used && _flow != null && _flow.IsWaitingFor(_empoweredAttackKey)) _flow.Report(_empoweredAttackKey);
        }

        private void OnASkillStarted(int slot)
        {
            int expectedSlot = _skillInput switch { Key.Q => 1, Key.E => 2, Key.R => 3, _ => -1 };
            if (slot == expectedSlot && _flow != null && _flow.IsWaitingFor(_skillKey) && _party != null && _party.CurrentIndex == 0)
            {
                _flow.Report(_skillKey);
            }
        }

        private void OnBSkillStarted(PlayerBSkill skill)
        {
            Key key = skill.Slot switch
            {
                PlayerBSkill.SkillSlot.First => Key.E,
                PlayerBSkill.SkillSlot.Second => Key.Q,
                PlayerBSkill.SkillSlot.Third => Key.R,
                _ => Key.None,
            };
            if (key != Key.None && key == _skillInput && _flow != null && _flow.IsWaitingFor(_skillKey)
                && _party != null && _party.CurrentIndex == 1)
            {
                _flow.Report(_skillKey);
            }
        }

        private void OnSkillWindowToggled(bool open)
        {
            if (_flow == null) return;

            if (open && (_flow.IsWaitingFor(_windowOpenedKey) || _flow.IsWaitingFor(_windowClosedKey)))
            {
                _windowOpenedByPlayer = true;
                _windowClosedByPlayer = false;
                if (_flow.IsWaitingFor(_windowOpenedKey)) _flow.Report(_windowOpenedKey);
            }
            else if (!open && _windowOpenedByPlayer)
            {
                _windowClosedByPlayer = true;
            }
        }

        // 튜토리얼이 공격을 가르치기 전에는 왼쪽 클릭 공격이 나가지 않게 한다.
        // 대리 공격 코드는 건드리지 않고, 대리 입력의 공격 동작(캐릭터별 복제본)만 꺼 둔다.
        // 조작을 껐다 켜면 입력이 다시 켜질 수 있어서 잠긴 동안 매 프레임 다시 끈다
        private void UpdateAttackLock()
        {
            int unlockIndex = _flow != null ? _flow.IndexOfReportKey(_unlockAttackKey) : -1;
            bool locked = _flow != null && _flow.IsRunning && unlockIndex >= 0 && _flow.CurrentIndex < unlockIndex;
            SetAttackLocked(locked);
        }

        private void SetAttackLocked(bool locked)
        {
            if (!locked)
            {
                foreach (InputAction action in _lockedAttacks)
                    if (action != null && !action.enabled) action.Enable();
                _lockedAttacks.Clear();
                return;
            }

            if (s_attackActionField == null || _inputsA == null) return;

            foreach (PlayerInputHandler input in _inputsA)
            {
                if (input == null || s_attackActionField.GetValue(input) is not InputAction action || !action.enabled) continue;

                action.Disable();
                if (!_lockedAttacks.Contains(action)) _lockedAttacks.Add(action);
            }
        }

        private void Update()
        {
            UpdateAttackLock();

            if (_flow == null || !_flow.IsRunning) return;

            bool dodgeStep = _flow.CurrentStep?.ReportKey == _dodgeKey || _flow.CurrentStep?.ReportKey == _attackAndDodgeKey;
            bool dodging = dodgeStep && IsCurrentDodging();
            bool dodgeStarted = dodging && !_wasDodging;
            _wasDodging = dodging;

            if (_flow.IsWaitingFor(_waveClearedKey) && _wave != null && _wave.IsSkillRewardComplete)
            {
                _flow.Report(_waveClearedKey);
            }
            else if (_flow.IsWaitingFor(_augmentTakenKey) && !PlayerTime.RewardPaused && GameFlow.IsAugmentRecorded(_waveStageId))
            {
                _flow.Report(_augmentTakenKey);
            }
            else if (_flow.IsWaitingFor(_windowClosedKey) && _windowClosedByPlayer)
            {
                _flow.Report(_windowClosedKey);
            }

            if (!dodgeStarted || _lastDodgePressFrame < _flow.ConditionStartedFrame) return;

            // 교체 후 부장 단계(_attackAndDodgeKey)는 회피로 끝나지 않는다. 부장 일반 공격으로 정해진 횟수를 맞히면 TutorialEnemy가 끝낸다
            if (_flow.IsWaitingFor(_dodgeKey))
            {
                _flow.Report(_dodgeKey);
            }

            _lastDodgePressFrame = -1;
        }

        private bool IsCurrentDodging()
        {
            Transform current = _party?.Current?.Transform;
            if (current == null) return false;

            if (current != _dodgeOwner)
            {
                _wasDodging = false;
                _dodgeOwner = current;
                _dodgeA = current.GetComponentInChildren<PlayerADodge>(true);
                _dodgeB = current.GetComponentInChildren<PlayerBDodge>(true);
            }

            // A의 강화 공격(퍼펙트 회피 뒤 좌클릭)도 같은 동작 장치를 써서 IsDodging이 켜진다. 회피로 세지 않는다
            return (_dodgeA != null && _dodgeA.IsDodging && !_dodgeA.IsInPerfectFollowUp) || (_dodgeB != null && _dodgeB.IsDodging);
        }
    }
}
