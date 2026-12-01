using KanagawaOpenWorldCity;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Spawn.Wave
{
    // 웨이브를 클리어할수록 하루가 흘러가게 한다. 클리어 0개면 시작 시각(아침)이고, 구간을 모두 지나면 보스 등장 연출의 저녁 시각이 된다.
    // 시작 시각 ~ 보스 시각을 인스펙터의 구간 수로 똑같이 나누고, 웨이브를 하나 클리어할 때마다 한 칸씩 넘어간다.
    // 클리어 수는 저장 기록(GameFlow)에서 세므로 이어하기·체크포인트 부활에서도 맞는다.
    // 시간대가 진행을 따르므로 낮밤 순환의 자동 진행은 시작할 때 끈다. 시각은 앞으로만 간다
    public class WaveTimeOfDay : MonoBehaviour
    {
        [SerializeField] private KOWCDayNightCycle _dayNight;
        [SerializeField] private WaveController _waves;
        [Tooltip("마지막 시각을 가져올 보스 등장 연출. 구간을 모두 지나면 이 연출의 저녁 시각(Evening Hour)이 된다")]
        [SerializeField, Required] private BossAppearanceSequence _bossAppearance;
        [Tooltip("시작 시각부터 보스 시각까지를 나눌 구간 수. 웨이브 하나를 클리어할 때마다 한 구간씩 넘어간다")]
        [SerializeField, Min(1)] private int _stepCount = 6;
        [SerializeField, Range(0f, 24f)] private float _startHour = 8f;
        [Tooltip("다음 시각으로 넘어가는 시간(초, 게임 시간). 보상 창 등으로 게임 시간이 멈추면 전환도 멈췄다가 창을 닫은 뒤 이어진다")]
        [SerializeField, Min(0f)] private float _transitionSeconds = 4f;

        [Title("미리보기")]
        [Tooltip("지난 구간 수. 0이면 시작 시각, 구간 수와 같으면 보스 시각")]
        [SerializeField, Min(0)] private int _previewSteps;

        private float _fromHour;
        private float _toHour;
        private float _elapsed;
        private bool _transitioning;

        private float EndHour => _bossAppearance != null ? _bossAppearance.EveningHour : _startHour;

        private void Awake()
        {
            if (_dayNight == null)
                _dayNight = FindFirstObjectByType<KOWCDayNightCycle>();

            if (_waves == null)
                _waves = FindFirstObjectByType<WaveController>();
        }

        private void OnEnable()
        {
            if (_waves != null)
                _waves.OnWaveCleared += OnWaveCleared;
        }

        private void OnDisable()
        {
            if (_waves != null)
                _waves.OnWaveCleared -= OnWaveCleared;
        }

        // 이어하기는 클리어 알림 없이 기록만 남아 있으므로 시작할 때 진행만큼의 시각을 바로 맞춘다
        private void Start()
        {
            if (_dayNight == null)
                return;

            _dayNight.autoAdvance = false;
            SetHour(HourAt(ClearedSteps()));
        }

        private void Update()
        {
            if (!_transitioning)
                return;

            _elapsed += Time.deltaTime;
            float k = _transitionSeconds > 0f ? Mathf.Clamp01(_elapsed / _transitionSeconds) : 1f;
            SetHour(Mathf.Lerp(_fromHour, _toHour, Mathf.SmoothStep(0f, 1f, k)));

            if (k >= 1f)
                _transitioning = false;
        }

        // 기록이 먼저 저장된 뒤에 오므로 지금 기록으로 센다. 보스를 먼저 깨는 등 시각이 뒤로 가는 경우는 무시한다
        private void OnWaveCleared(int stageId)
        {
            if (_dayNight == null)
                return;

            float target = HourAt(ClearedSteps());

            if (target <= _dayNight.timeOfDay + 0.001f)
                return;

            _fromHour = _dayNight.timeOfDay;
            _toHour = target;
            _elapsed = 0f;
            _transitioning = true;
        }

        private int ClearedSteps()
        {
            return Mathf.Min(GameFlow.Current?.ClearedStages.Count ?? 0, _stepCount);
        }

        private float HourAt(int clearedSteps)
        {
            return Mathf.Lerp(_startHour, EndHour, clearedSteps / (float)_stepCount);
        }

        private void SetHour(float hour)
        {
            _dayNight.timeOfDay = hour;
            _dayNight.Apply();
        }

        // 확인용: 구간을 _previewSteps개 지났을 때의 시각을 바로 적용한다. 플레이 중이 아니어도 된다 (에디터에서는 Ctrl+Z로 되돌릴 수 있다)
        [Button("시간대변경")]
        private void Preview()
        {
            if (_dayNight == null)
                _dayNight = FindFirstObjectByType<KOWCDayNightCycle>();

            if (_dayNight == null)
                return;

#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(_dayNight, "Wave Time Of Day Preview");
#endif
            _transitioning = false;
            SetHour(HourAt(Mathf.Clamp(_previewSteps, 0, _stepCount)));
        }
    }
}
