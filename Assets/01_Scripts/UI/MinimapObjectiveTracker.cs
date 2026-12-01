using System.Collections.Generic;
using Spawn.Wave;
using UnityEngine;

namespace UI
{
    // 미니맵에 "다음 목표" 아이콘을 하나 띄운다.
    //   전투 시작 전: 아직 깨지 않은 일반·엘리트·보스 웨이브 중 플레이어에게 가장 가까운 곳
    //   전투 중: 해당 지점에 도착한 것으로 보고 아이콘을 숨긴다.
    //   남은 곳이 없으면 아이콘을 숨긴다.
    // 이벤트로 깬 지점을 기억한다. 저장된 클리어 기록(GameFlow)도 깬 것으로 본다.
    public class MinimapObjectiveTracker : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("비워 두면 씬에서 찾는다")]
        private WaveController _waves;

        [SerializeField, Min(0.05f)]
        [Tooltip("목표를 다시 고르는 주기 (초)")]
        private float _refreshInterval = 0.25f;

        [SerializeField, Min(1f)]
        [Tooltip("목표가 이보다 멀면 아이콘을 플레이어에서 목표 방향으로 이 거리에 둔다 (m). 미니맵 표시 반경(MinimapView Range)보다 조금 작게")]
        private float _edgeDistance = 38f;

        private readonly HashSet<WavePoint> _cleared = new();
        private WavePoint _running;
        private MinimapMarker _marker;
        private PartyManager _party;
        private float _nextRefresh;

        // 화면 목표 표식(ObjectiveWaypointView)용: 미니맵 가장자리로 옮기기 전의 실제 목표 위치
        public bool HasTarget => (_waves == null || _waves.ActiveWave == null) && _target != null && _target.Center != null;
        public Vector3 TargetPosition => HasTarget ? _target.Center.position : Vector3.zero;
        public MinimapMarker Marker => _marker;

        private void Awake()
        {
            if (_waves == null) _waves = FindFirstObjectByType<WaveController>();

            var markerObject = new GameObject("ObjectiveMarker");
            markerObject.transform.SetParent(transform, false);
            markerObject.SetActive(false);
            _marker = markerObject.AddComponent<MinimapMarker>();
            _marker.SetKind(MinimapMarkerKind.Objective);

            // 미니맵 목표를 실제 화면에도 따라다니게 표시한다
            if (GetComponent<ObjectiveWaypointView>() == null)
            {
                gameObject.AddComponent<ObjectiveWaypointView>();
            }
        }

        private void OnEnable()
        {
            if (_waves == null) return;
            _waves.OnWaveStarted += HandleStarted;
            _waves.OnWaveAborted += HandleAborted;
            _waves.OnWaveCleared += HandleCleared;
        }

        private void OnDisable()
        {
            if (_waves == null) return;
            _waves.OnWaveStarted -= HandleStarted;
            _waves.OnWaveAborted -= HandleAborted;
            _waves.OnWaveCleared -= HandleCleared;
        }

        private void HandleStarted(WavePoint wave)
        {
            _running = wave;
            _target = null;
            _marker.gameObject.SetActive(false);
        }

        private void HandleAborted(WavePoint wave)
        {
            if (_running == wave)
            {
                _running = null;
                _nextRefresh = 0f;
            }
        }

        private void HandleCleared(int stageId)
        {
            if (_running != null) _cleared.Add(_running);
            _running = null;
            _nextRefresh = 0f;
        }

        private WavePoint _target;

        // HUD 왼쪽 위 "다음 목적지" 아래 문구. 프리팹에 고정 글자("엘리트 마물 처치")로만 있어서 진행에 맞게 여기서 바꾼다
        private TMPro.TMP_Text _objectiveText;
        private GameObject _objectiveRoot;
        private string _shownObjective;

        // 튜토리얼처럼 다른 흐름이 목표 문구를 정할 때 쓴다. null이면 다음 웨이브 기준으로 돌아간다
        public static string ObjectiveOverride { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ObjectiveOverride = null;

        // 웨이브 종류에 맞는 목표 문구. 마지막(7번)은 보스, 스킬 층을 주는 웨이브는 엘리트, 나머지는 일반
        public static string Describe(WavePoint wave)
        {
            if (wave == null) return null;
            if (wave.StageId == BossStageId) return "보스 처치";
            return wave.UnlockSkillFloor > 0 ? "엘리트 마물 처치" : "마물 무리 처치";
        }

        // 웨이브 표시용 한글 이름 (스테이지 설정의 개발용 이름 대신)
        public static string DisplayName(WavePoint wave)
        {
            if (wave == null) return string.Empty;
            if (wave.StageId == BossStageId) return "보스 전투";
            return wave.UnlockSkillFloor > 0 ? "엘리트 전투" : $"{wave.StageId}번째 전투";
        }

        private const int BossStageId = 7;

        private void Update()
        {
            UpdateObjectiveText();

            // 웨이브가 시작되면 실제 위치까지의 거리가 남아 있어도 도착한 것으로 처리한다.
            if (_waves != null && _waves.ActiveWave != null)
            {
                _target = null;
                _marker.gameObject.SetActive(false);
                return;
            }

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + _refreshInterval;
                _target = FindNearestRemaining();
            }

            if (!HasTarget)
            {
                _marker.gameObject.SetActive(false);
                return;
            }

            // 미니맵 밖이면 가장자리 안쪽에 방향만 보여준다 (미니맵은 범위 밖 아이콘을 숨기므로)
            Vector3 player = PlayerPosition();
            Vector3 targetPosition = TargetPosition;
            Vector3 toTarget = targetPosition - player;
            toTarget.y = 0f;
            _marker.transform.position = toTarget.magnitude > _edgeDistance
                ? player + toTarget.normalized * _edgeDistance
                : targetPosition;
            _marker.gameObject.SetActive(true);
        }

        private void UpdateObjectiveText()
        {
            if (_objectiveText == null)
            {
                CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);
                Transform root = hud != null ? hud.transform.Find("Objective") : null;
                Transform text = root != null ? root.Find("ObjectiveDescription_TextAnchor") : null;
                if (text == null) return;
                _objectiveRoot = root.gameObject;
                _objectiveText = text.GetComponent<TMPro.TMP_Text>();
            }

            // 전투 중에는 지금 싸우는 웨이브, 아니면 가장 가까운 남은 웨이브를 목표로 쓴다
            WavePoint wave = _waves != null && _waves.ActiveWave != null ? _waves.ActiveWave : _target;
            string objective = ObjectiveOverride ?? Describe(wave);
            if (objective == _shownObjective) return;

            _shownObjective = objective;
            _objectiveRoot.SetActive(!string.IsNullOrEmpty(objective));
            if (!string.IsNullOrEmpty(objective)) _objectiveText.text = objective;
        }

        private WavePoint FindNearestRemaining()
        {
            Vector3 from = PlayerPosition();
            WavePoint best = null;
            float bestDistance = float.MaxValue;

            foreach (WavePoint wave in FindObjectsByType<WavePoint>(FindObjectsSortMode.None))
            {
                if (!wave.enabled || wave.IsElementWave || wave.Center == null || _cleared.Contains(wave) || GameFlow.IsRecorded(wave.StageId)) continue;

                Vector3 offset = wave.Center.position - from;
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = wave;
                }
            }

            return best;
        }

        private Vector3 PlayerPosition()
        {
            if (_party == null) _party = FindFirstObjectByType<PartyManager>();
            if (_party != null && _party.Current is Component current) return current.transform.position;

            Camera main = Camera.main;
            return main != null ? main.transform.position : transform.position;
        }
    }
}
