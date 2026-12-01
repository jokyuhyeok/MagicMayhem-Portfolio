using System;
using System.Collections.Generic;
using System.Reflection;
using ElementObstacle;
using Enemy;
using Spawn.Wave;
using UnityEngine;

namespace UI
{
    public class TutorialCombatReporter : MonoBehaviour
    {
        [SerializeField] private TutorialFlow _flow;
        [SerializeField] private PartyManager _party;
        [SerializeField] private GameObject _elite;
        [SerializeField] private FireVineCurtain _tutorialGimmick;
        [SerializeField, Min(1)] private int _eliteWaveStageId = 4;

        [Tooltip("튜토리얼 기믹(덩굴)을 열면 시작되는 신사 웨이브. 기믹 단계에서 덩굴이 열리면 시작되고, 이 웨이브를 깨야 기믹 단계가 끝난다")]
        [SerializeField, Min(1)] private int _gimmickWaveStageId = 2;
        [Tooltip("튜토리얼이 아닐 때(건너뛴 저장 등) 이 거리 안에 있어야 신사 웨이브가 시작된다. 다른 곳에서 저절로 시작되는 것을 막는다")]
        [SerializeField, Min(1f)] private float _gimmickWaveStartDistance = 25f;
        [Tooltip("신사 웨이브는 불 마물이라 전기(대리) 공격만 통한다")]
        [SerializeField] private string _gimmickWaveLine = "불 마물이 나왔어! C로 대리로 바꿔서 전기 공격으로 처치해!";
        [SerializeField] private string _gimmickWaveObjective = "신사 마물 처치하기";

        [SerializeField] private string _gimmickKey = "GimmickOpened";
        [SerializeField] private string _parryKey = "Parried";
        [SerializeField] private string _swapParryKey = "SwapParried";
        [SerializeField] private string _eliteWaveKey = "EliteWaveStarted";
        [SerializeField] private string _stoneKey = "ManaStoneTaken";
        [SerializeField] private string _eliteFledKey = "TutorialEliteFled";
        [SerializeField] private string _overloadKey = "ElementOverload";
        [SerializeField] private WaveController _waves;

        [Header("패링 연습")]
        [Tooltip("패링 단계를 넘기려면 이만큼 패링에 성공해야 한다")]
        [SerializeField, Min(1)] private int _parriesToPass = 2;
        [Tooltip("패링에 성공했지만 아직 횟수가 남았을 때 말풍선 문구")]
        [SerializeField] private string _parryAgainLine = "좋아! 한 번 더 패링!";

        private WavePoint _eliteWave;
        private WavePoint _gimmickWave;
        private ElementStone _tutorialStone;
        private EnemyParryReaction _reaction;
        private EnemyHealth _eliteHealth;
        private EliteAttack _eliteAttack;
        private FieldInfo _comboChanceField;
        private int _parryCount;
        private bool _gimmickWaveAnnounced;
        private bool _gimmickMarkerShown;

        private void Awake()
        {
            if (_flow == null) _flow = FindFirstObjectByType<TutorialFlow>();
            if (_party == null) _party = FindFirstObjectByType<PartyManager>();
            if (_waves == null) _waves = FindFirstObjectByType<WaveController>();
            if (_elite != null)
            {
                _reaction = _elite.GetComponent<EnemyParryReaction>();
                _eliteHealth = _elite.GetComponent<EnemyHealth>();
                _eliteAttack = _elite.GetComponent<EliteAttack>();
                _comboChanceField = typeof(EliteAttack).GetField("_comboChance", BindingFlags.NonPublic | BindingFlags.Instance);
                if (_eliteAttack != null && _comboChanceField == null)
                    Debug.LogWarning("[Tutorial] EliteAttack._comboChance를 찾지 못해 엘리트가 패링 공격만 쓰게 할 수 없습니다", this);
                HideEliteBars();
            }
            // 튜토리얼 묶음 아래의 마력석(Tutorial_ManaStone_Lightning)
            if (_flow != null && _flow.transform.parent != null) _tutorialStone = _flow.transform.parent.GetComponentInChildren<ElementStone>(true);
        }

        private void OnEnable()
        {
            if (_party != null) _party.ParrySwitched += OnParrySwitched;
            if (_waves != null) _waves.OnWaveStarted += OnWaveStarted;
            if (_reaction != null) _reaction.TakeOver(OnEliteParried);
            if (_eliteHealth != null) _eliteHealth.OnBurstRequested += OnEliteBurst;
            // 마력석(안광희 ElementStone)을 속성 공격으로 충전해 흡수하면 마력석 단계를 끝낸다. 단계 전에는 꺼져 있어서 꺼진 것까지 찾는다
            foreach (ElementStone stone in FindObjectsByType<ElementStone>(FindObjectsInactive.Include, FindObjectsSortMode.None)) stone.Collected += OnStoneCollected;
            if (_flow != null)
            {
                _flow.StepStarted += OnStepStarted;
                _flow.AddAlreadyDoneCheck(IsAlreadyDone);
            }
            if (_eliteWave != null) _eliteWave.ActivationAllowed = CanStartEliteWave;
        }

        private void Start()
        {
            if (_waves != null && _waves.TryGetWave(_eliteWaveStageId, out _eliteWave))
            {
                _eliteWave.ActivationAllowed = CanStartEliteWave;
            }

            // 덩굴(튜토리얼 기믹)은 이 웨이브의 시작 장치이기도 하다. 튜토리얼 중에 열어도 웨이브는 본게임에서 시작한다.
            // 튜토리얼이 끝난 뒤에도 덩굴은 이미 열린 상태라, 멀리 있을 때 저절로 시작되지 않게 가까이 와야 시작한다.
            // 튜토리얼 오브젝트가 꺼져도 이 조건은 남겨 둔다
            if (_waves != null && _waves.TryGetWave(_gimmickWaveStageId, out _gimmickWave) && _gimmickWave.ActivationAllowed == null)
            {
                _gimmickWave.ActivationAllowed = CanStartGimmickWave;
            }
        }

        private void OnDisable()
        {
            if (_party != null) _party.ParrySwitched -= OnParrySwitched;
            if (_waves != null) _waves.OnWaveStarted -= OnWaveStarted;
            if (_reaction != null) _reaction.Release(OnEliteParried);
            if (_eliteHealth != null) _eliteHealth.OnBurstRequested -= OnEliteBurst;
            if (_eliteWave != null && _eliteWave.ActivationAllowed == CanStartEliteWave) _eliteWave.ActivationAllowed = null;
            SetEliteParryOnly(false);
            if (_flow != null)
            {
                _flow.StepStarted -= OnStepStarted;
                _flow.RemoveAlreadyDoneCheck(IsAlreadyDone);
            }
            foreach (ElementStone stone in FindObjectsByType<ElementStone>(FindObjectsInactive.Include, FindObjectsSortMode.None)) stone.Collected -= OnStoneCollected;
        }

        private bool IsAlreadyDone(TutorialStep step)
        {
            if (step.ReportKey == _stoneKey) return _tutorialStone != null && GameFlow.IsElementStoneCollected(_tutorialStone.StoneId);
            if (step.ReportKey == _gimmickKey) return GameFlow.IsRecorded(_gimmickWaveStageId);
            return false;
        }

        private void OnStepStarted(int index)
        {
            string key = _flow.CurrentStep?.ReportKey;
            _parryCount = 0;
            _gimmickWaveAnnounced = false;
            _gimmickMarkerShown = false;

            // 패링 · 교체 패링 단계 동안 엘리트는 패링 신호가 나오는 공격만 쓴다
            SetEliteParryOnly(key == _parryKey || key == _swapParryKey || key == _overloadKey);

            // 교체 패링까지 마치면 다람쥐는 싸우지 않고 바로 도망간다 (대사 동안은 시간이 멈춰 있다가 대사가 끝나면 달린다)
            if (key == _eliteFledKey && _elite != null && _elite.TryGetComponent(out TutorialEliteFlee flee))
            {
                flee.StartFlee();
            }

            // 마력석 단계: 마력석은 신사 안쪽 새전함 앞에 놓여 있다. 옮기지 않고 미니맵·바닥 목표로 위치를 알려 준다
            if (key == _stoneKey && _tutorialStone != null)
            {
                _flow.SetGuideMarker(_tutorialStone.transform.position);
            }
        }

        // 엘리트 공격은 근거리에서 콤보 확률(_comboChance)만큼 콤보를 쓰고, 패링 신호는 콤보 마지막 타에서만 나온다.
        // 연습 단계 동안 확률을 1로 올려 가까이 있으면 매번 패링할 수 있게 하고, 끝나면 원래 값으로 되돌린다.
        // 엘리트 쪽 코드를 바꾸지 않으려고 직렬화 필드를 이름으로 바꾼다
        // 패링 연습용 다람쥐는 쓰러뜨리는 상대가 아니라서 체력바를 보이지 않는다
        // (화면 위 엘리트 체력·그로기 바, 머리 위 체력·그로기 바)
        private void HideEliteBars()
        {
            if (_elite.TryGetComponent(out EliteHudBinder hud)) hud.enabled = false;
            foreach (EnemyHealthBar bar in _elite.GetComponentsInChildren<EnemyHealthBar>(true)) bar.gameObject.SetActive(false);
            foreach (EnemyGroggyBar bar in _elite.GetComponentsInChildren<EnemyGroggyBar>(true)) bar.gameObject.SetActive(false);
        }

        // 연습 단계 동안 엘리트는 "패링 신호가 나오는 근거리 한 방"만 쓴다.
        // 근거리 공격을 한 타짜리 다타 근거리로 바꾸고 그 타에서 패링 신호를 보내게 하며, 콤보·구체·원거리(사거리를 크게 잡음)는 쓰지 않게 한다.
        // 끝나면 원래 값으로 되돌린다. 엘리트 쪽 코드를 바꾸지 않으려고 직렬화 필드를 이름으로 바꾼다
        private readonly Dictionary<string, object> _eliteOriginals = new();

        private void SetEliteParryOnly(bool on)
        {
            if (_eliteAttack == null || _comboChanceField == null) return;

            if (!on)
            {
                foreach (KeyValuePair<string, object> pair in _eliteOriginals)
                    EliteField(pair.Key)?.SetValue(_eliteAttack, pair.Value);
                _eliteOriginals.Clear();
                return;
            }

            if (_eliteOriginals.Count > 0) return;

            Array parryHits = BuildSingleParryHit();
            if (parryHits == null)
            {
                Debug.LogWarning("[Tutorial] 엘리트 공격 설정을 찾지 못해 패링 공격만 쓰게 할 수 없습니다", this);
                return;
            }

            SetEliteField("_comboChance", 0f);
            SetEliteField("_volleyChance", 0f);
            SetEliteField("_meleeRange", 100f);
            SetEliteField("_meleeParryOnLastHit", true);
            SetEliteField("_meleeHits", parryHits);
        }

        private static FieldInfo EliteField(string name) =>
            typeof(EliteAttack).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);

        private void SetEliteField(string name, object value)
        {
            FieldInfo field = EliteField(name);
            if (field == null) return;

            _eliteOriginals[name] = field.GetValue(_eliteAttack);
            field.SetValue(_eliteAttack, value);
        }

        // 기존 단발 근거리 공격의 시간·피해·판정으로 한 타짜리 근거리 타 목록을 만든다
        private Array BuildSingleParryHit()
        {
            FieldInfo hitsField = EliteField("_meleeHits");
            Type hitType = hitsField?.FieldType.GetElementType();
            if (hitType == null) return null;

            object hit = Activator.CreateInstance(hitType, true);
            CopyEliteValue(hit, "Windup", "_meleeWindupDuration");
            CopyEliteValue(hit, "Strike", "_meleeStrikeDuration");
            CopyEliteValue(hit, "Recovery", "_meleeRecoveryDuration");
            CopyEliteValue(hit, "Damage", "_meleeDamage");
            CopyEliteValue(hit, "Reach", "_hitReach");
            CopyEliteValue(hit, "Width", "_hitWidth");
            CopyEliteValue(hit, "Height", "_hitHeight");

            Array hits = Array.CreateInstance(hitType, 1);
            hits.SetValue(hit, 0);
            return hits;
        }

        private void CopyEliteValue(object hit, string hitField, string eliteField)
        {
            FieldInfo from = EliteField(eliteField);
            FieldInfo to = hit.GetType().GetField(hitField);
            if (from != null && to != null) to.SetValue(hit, from.GetValue(_eliteAttack));
        }

        private void Update()
        {
            // 기믹 단계에서 덩굴이 열리기 전에는 덩굴 위치를 미니맵·바닥 목표로 보여 준다 (신사로 가는 길 안내)
            if (_flow != null && _flow.IsWaitingFor(_gimmickKey) && _tutorialGimmick != null && !_tutorialGimmick.IsOpen && !_gimmickMarkerShown)
            {
                _gimmickMarkerShown = true;
                _flow.SetGuideMarker(_tutorialGimmick.transform.position);
            }

            // 기믹 단계: 덩굴이 열리면 신사 웨이브가 시작된다. 웨이브를 다 깨야 단계가 끝나고 신사 밖 튜토리얼로 이어진다
            if (_flow != null && _flow.IsWaitingFor(_gimmickKey) && _tutorialGimmick != null && _tutorialGimmick.IsOpen)
            {
                if (_gimmickMarkerShown)
                {
                    _gimmickMarkerShown = false;
                    _flow.SetGuideMarker(null);
                }

                if (_gimmickWave == null || GameFlow.IsRecorded(_gimmickWaveStageId) || _gimmickWave.IsSkillRewardComplete)
                {
                    _flow.Report(_gimmickKey);
                }
                else if (!_gimmickWaveAnnounced)
                {
                    _gimmickWaveAnnounced = true;
                    _flow.SetGuideLine(_gimmickWaveLine, _gimmickWaveObjective, inputPrompt: _gimmickWaveLine);
                }
            }
        }

        private bool CanStartEliteWave() => _flow == null || !_flow.IsRunning || _flow.IsWaitingFor(_eliteWaveKey);

        private bool CanStartGimmickWave()
        {
            // 튜토리얼 중에는 기믹 단계에서만 시작한다 (다른 단계에서 시작되면 이탈 경고가 뜬다)
            if (_flow != null && _flow.IsRunning) return _flow.IsWaitingFor(_gimmickKey);

            Transform player = _party != null && _party.Current != null ? _party.Current.Transform : null;
            Transform center = _gimmickWave != null ? (_gimmickWave.Center != null ? _gimmickWave.Center : _gimmickWave.transform) : null;
            if (player == null || center == null) return true;

            Vector3 offset = player.position - center.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= _gimmickWaveStartDistance * _gimmickWaveStartDistance;
        }

        private void OnEliteParried(GameObject parrier)
        {
            _reaction.Release(OnEliteParried);
            _reaction.OnParried(parrier);
            _reaction.TakeOver(OnEliteParried);

            // 교체 지원 패링은 파티의 현재 캐릭터가 바뀌기 전에 들어오는 캐릭터가 등록한다.
            Transform current = _party?.Current?.Transform;
            if (_flow != null && _flow.IsWaitingFor(_parryKey) && current != null && parrier != null
                && parrier.transform.IsChildOf(current))
            {
                _parryCount++;
                if (_parryCount >= _parriesToPass) _flow.Report(_parryKey);
                else _flow.SetGuideLine(_parryAgainLine);
            }
        }

        private void OnStoneCollected(ElementStone stone)
        {
            if (_flow != null && _flow.IsWaitingFor(_stoneKey)) _flow.Report(_stoneKey);
        }

        // 속성 과부하: 다람쥐에게 한 속성을 가득 쌓은 뒤 반대 속성으로 맞혀 폭발이 일어나면 단계를 끝낸다
        private void OnEliteBurst(DamageInfo info)
        {
            if (_flow != null && _flow.IsWaitingFor(_overloadKey)) _flow.Report(_overloadKey);
        }

        private void OnWaveStarted(WavePoint wave)
        {
            if (_flow != null && _flow.IsWaitingFor(_eliteWaveKey) && wave.StageId == _eliteWaveStageId)
            {
                _flow.Report(_eliteWaveKey);
            }
        }

        private void OnParrySwitched(IPartyMember previous, IPartyMember next, ParrySignal signal)
        {
            if (_flow != null && _flow.IsWaitingFor(_swapParryKey) && _elite != null && signal.Source != null
                && signal.Source.transform.IsChildOf(_elite.transform))
            {
                _flow.Report(_swapParryKey);
            }
        }
    }
}
