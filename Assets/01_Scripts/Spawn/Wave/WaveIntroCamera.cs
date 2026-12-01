using System;
using System.Collections;
using System.Collections.Generic;
using Enemy;
using TMPro;
using UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace Spawn.Wave
{
    // 웨이브가 시작될 때 카메라를 몬스터 쪽으로 당겨 보여 준 뒤 플레이 시점으로 돌아온다. 연출 동안 플레이어 조작을 막는다.
    //   - 속성 기믹 웨이브: 몬스터 무리를 비추고(그동안 발견을 막는다), 잠시 뒤 한꺼번에 플레이어를 발견해 느낌표가 뜨면 돌아온다
    //   - 엘리트가 있는 웨이브: 몬스터가 디졸브로 드러나 플레이어를 발견하고 제자리에서 플레이어 쪽으로 다 돌아서면, 화면 전체를 멈추고(Time.timeScale 0)
    //     엘리트를 비추며 화면 위쪽에 "엘리트 몬스터 / 이름"을 띄웠다가 지운 뒤 돌아온다. 그다음 상단 체력바와 "전투 시작" 배너가 뜬다
    // 카메라는 지금 화면(플레이어 카메라)에서 출발해 그 순간의 플레이어 카메라 자리로 돌아오므로 화면이 튀지 않는다 (BossBarrierDomeCamera와 같은 방식)
    public class WaveIntroCamera : MonoBehaviour
    {
        private const string EliteTitle = "엘리트 몬스터";

        [SerializeField] private WaveController _controller;
        // 몬스터를 비추는 카메라 (Position/Rotation Control 없음, 이 스크립트가 직접 옮긴다)
        [SerializeField] private CinemachineCamera _camera;
        [SerializeField] private int _priority = 90;
        // 조작을 잠그고 돌아올 자리를 읽을 파티. 비워 두면 씬에서 찾는다
        [SerializeField] private PartyManager _party;
        // 엘리트 연출 중 "전투 시작" 배너를 미뤘다가 끝나고 띄운다. 비워 두면 씬에서 찾는다
        [SerializeField] private WaveHudView _waveHud;

        [Header("Shot")]
        [Tooltip("몬스터 무리 중심에서 플레이어 쪽으로 물러날 거리(m)")]
        [SerializeField, Min(1f)] private float _distance = 8f;
        [Tooltip("카메라 높이(m, 몬스터 무리 중심 기준)")]
        [SerializeField] private float _height = 2.2f;
        [Tooltip("바라보는 높이(m, 몬스터 무리 중심 기준)")]
        [SerializeField] private float _lookHeight = 1f;
        [SerializeField, Range(10f, 90f)] private float _fov = 40f;

        [Header("Timing")]
        [SerializeField, Min(0.05f)] private float _zoomIn = 0.8f;
        [Tooltip("몬스터를 비춘 채 기다리는 시간(초). 입구가 열리는 모습이 이 안에 보인다")]
        [SerializeField, Min(0f)] private float _hold = 1.6f;
        [Tooltip("느낌표가 뜬 뒤 돌아가기 시작할 때까지(초)")]
        [SerializeField, Min(0f)] private float _alertHold = 0.35f;
        [SerializeField, Min(0.05f)] private float _zoomOut = 0.8f;

        [Header("Elite")]
        [Tooltip("엘리트 크기(m)의 몇 배만큼 떨어져서 비출지")]
        [SerializeField, Min(0.5f)] private float _eliteDistanceScale = 1.8f;
        [SerializeField, Min(1f)] private float _eliteMinDistance = 4f;
        [SerializeField, Range(10f, 90f)] private float _eliteFov = 35f;
        [Tooltip("몬스터가 플레이어 쪽으로 이 각도(도) 안까지 돌아서면 다 돈 것으로 본다")]
        [SerializeField, Range(1f, 90f)] private float _facingAngle = 2f;
        [Tooltip("추적을 시작한 뒤 몬스터가 다 돌아서지 못해도 이만큼(초) 지나면 화면을 멈춘다")]
        [SerializeField, Min(0f)] private float _facingTimeout = 2.5f;
        [Tooltip("엘리트가 추적을 시작하지 않을 때 이만큼(초) 기다린 뒤에는 그대로 연출한다")]
        [SerializeField, Min(0f)] private float _eliteWaitLimit = 6f;
        [Tooltip("카메라가 플레이어 시점으로 돌아온 뒤 몬스터가 이동과 공격을 시작할 때까지(초)")]
        [SerializeField, Min(0f)] private float _eliteEngageDelay = 1f;
        [SerializeField, Min(0f)] private float _titleFadeIn = 0.3f;
        [SerializeField, Min(0f)] private float _titleHold = 1.4f;
        [SerializeField, Min(0f)] private float _titleFadeOut = 0.35f;
        [Tooltip("이름 표시 글꼴. 비워 두면 웨이브 배너 글꼴을 쓴다")]
        [SerializeField] private TMP_FontAsset _titleFont;
        [Tooltip("\"엘리트 몬스터\" 글자색. HDR(1 초과)로 두면 화면 후처리(블룸)를 받아 스스로 빛난다")]
        [SerializeField, ColorUsage(true, true)] private Color _titleColor = new(1.2f, 0.85f, 1.7f, 1f);
        [Tooltip("이름 글자색. 캔버스가 후처리(톤매핑)를 받아 흰색이 어두워 보이므로 HDR(1 초과)로 보정한다")]
        [SerializeField, ColorUsage(true, true)] private Color _nameColor = new(1.6f, 1.6f, 1.6f, 1f);

        [Header("Elite Title Layout")]
        [Tooltip("\"엘리트 몬스터\" 양 옆에 놓을 장식")]
        [SerializeField] private Sprite _titleStarSprite;
        [Tooltip("\"엘리트 몬스터\"와 이름 사이에 놓을 구분선")]
        [SerializeField] private Sprite _titleDividerSprite;
        [Tooltip("화면 위쪽에서 이름 묶음까지의 간격(px, 1080 기준)")]
        [SerializeField, Min(0f)] private float _titleTopMargin = 110f;
        [SerializeField, Min(0f)] private float _titleLabelSize = 44f;
        [SerializeField, Min(0f)] private float _titleNameSize = 80f;
        [Tooltip("장식 높이(px). 가로는 그림 비율로 정해진다")]
        [SerializeField, Min(1f)] private float _titleStarHeight = 26f;
        [SerializeField, Min(1f)] private float _titleDividerHeight = 48f;
        [SerializeField, Min(0f)] private float _titleSpacing = 8f;

        private readonly List<EnemyPlayerDetector> _detectors = new();
        // 엘리트 웨이브 연출 동안 제자리에 붙잡아 둔 몬스터 (돌아서기만 한다). 연출이 끝나면 잠깐 더 세워 뒀다가 풀어 준다
        private readonly List<EnemyStateMachine> _heldInPlace = new();
        private PrioritySettings _restPriority;
        private CinemachineCamera _playerCamera;
        private CinemachineVirtualCameraBase.StandbyUpdateMode _playerStandby;
        private WavePoint _wave;
        private CinemachineBrain _brain;
        private EliteHudBinder _eliteHud;
        private bool _cameraTaken;
        private bool _frozen;
        private float _restTimeScale;
        private bool _restIgnoreTimeScale;
        private Coroutine _routine;
        private CanvasGroup _titleGroup;
        private TMP_Text _nameText;
        private Canvas _titleCanvas;

        public bool IsPlaying => _routine != null;

        private void Awake()
        {
            if (_controller == null)
                _controller = FindFirstObjectByType<WaveController>();

            if (_party == null)
                _party = FindFirstObjectByType<PartyManager>();

            if (_waveHud == null)
                _waveHud = FindFirstObjectByType<WaveHudView>();

            _brain = FindFirstObjectByType<CinemachineBrain>();
        }

        private void OnEnable()
        {
            if (_controller == null)
                return;

            _controller.OnWaveStarted += OnWaveStarted;
            _controller.OnWaveAborted += OnWaveAborted;
        }

        private void OnDisable()
        {
            if (_controller != null)
            {
                _controller.OnWaveStarted -= OnWaveStarted;
                _controller.OnWaveAborted -= OnWaveAborted;
            }

            if (_routine != null)
            {
                StopCoroutine(_routine);
                Release(false);
            }
        }

        private void OnWaveStarted(WavePoint wave)
        {
            if (_camera == null || _party == null || _routine != null || wave.AliveCount == 0)
                return;

            if (wave.IsElementWave)
            {
                _playerCamera = FindPlayerCamera();

                if (_playerCamera == null)
                    return;

                _wave = wave;
                _routine = StartCoroutine(ElementRoutine());
                return;
            }

            WaveMonster elite = FindElite(wave);

            if (elite == null)
                return;

            // 연출이 끝날 때까지 "전투 시작" 배너와 상단 체력바를 미룬다
            if (_waveHud != null)
                _waveHud.DeferStartBanner(wave);

            if (elite.TryGetComponent(out _eliteHud))
                _eliteHud.SetIntroHidden(true);

            _wave = wave;
            HoldInPlace();
            _routine = StartCoroutine(EliteRoutine(elite));
        }

        // 연출 중에 웨이브가 끝나면(이탈, 사망 등) 바로 플레이어에게 돌려준다
        private void OnWaveAborted(WavePoint wave)
        {
            if (_routine == null || wave != _wave)
                return;

            StopCoroutine(_routine);
            Release(false);
        }

        private static WaveMonster FindElite(WavePoint wave)
        {
            foreach (WaveMonster monster in wave.AliveMonsters)
            {
                if (monster.Type == MonsterType.Elite)
                    return monster;
            }

            return null;
        }

        // 속성 기믹 웨이브: 몬스터 무리를 비추고, 잠시 뒤 한꺼번에 발견하게 한 뒤 돌아온다
        private IEnumerator ElementRoutine()
        {
            HoldMonsters();
            Vector3 start = TakeCamera();
            GroupShot(start, out Vector3 shotPosition, out Quaternion shotRotation);
            CameraState from = _playerCamera.State;

            // 1) 플레이어 화면에서 몬스터 무리 쪽으로 당긴다
            yield return Move(from.GetFinalPosition(), from.GetFinalOrientation(), from.Lens.FieldOfView,
                () => (shotPosition, shotRotation, _fov), _zoomIn);

            // 2) 입구가 열리고 몬스터가 서 있는 모습을 보여 준다
            if (_hold > 0f)
                yield return new WaitForSeconds(_hold);

            // 3) 몬스터가 한꺼번에 플레이어를 발견한다 (느낌표)
            ReleaseMonsters();

            if (_alertHold > 0f)
                yield return new WaitForSeconds(_alertHold);

            // 4) 그 순간의 플레이어 카메라 자리로 돌아온다
            yield return ReturnToPlayer(shotPosition, shotRotation, _fov);

            Release(true);
        }

        // 엘리트 웨이브: 몬스터가 드러나 플레이어를 발견하고 돌아선 직후 화면을 멈추고, 엘리트를 비추며 이름을 띄웠다가 지운 뒤 돌아와
        // 화면을 다시 움직이고 상단 체력바와 "전투 시작" 배너를 띄운다
        private IEnumerator EliteRoutine(WaveMonster elite)
        {
            WavePoint wave = _wave;
            elite.TryGetComponent(out EnemyStateMachine brain);

            // 1) 디졸브로 드러나 플레이어를 발견하고(경계) 추적을 시작할 때까지 기다린 뒤, 몬스터가 모두 제자리에서 플레이어 쪽으로 다 돌아설 때까지 기다린다 (이동·공격은 하지 않는다).
            //    그동안 플레이어는 움직일 수 있다
            float limit = Time.time + _eliteWaitLimit;
            while (brain != null && (brain.State is EnemyState.Idle or EnemyState.Alert) && Time.time < limit)
                yield return null;

            float facingLimit = Time.time + _facingTimeout;
            while (Time.time < facingLimit && !AllFacingPlayer(wave))
                yield return null;

            // 그사이 엘리트가 쓰러졌거나 플레이어 카메라를 못 찾으면 연출 없이 전투를 이어 간다
            _playerCamera = FindPlayerCamera();

            if (elite == null || !elite.isActiveAndEnabled || (brain != null && brain.State == EnemyState.Dead) || _playerCamera == null)
            {
                Release(true);
                ShowStartBanner(wave);
                yield break;
            }

            // 2) 공격하기 직전에 화면 전체를 멈추고 엘리트 쪽으로 당긴다
            Freeze();
            TakeCamera();
            CameraState from = _playerCamera.State;
            EliteShot(elite, out Vector3 shotPosition, out Quaternion shotRotation);

            yield return Move(from.GetFinalPosition(), from.GetFinalOrientation(), from.Lens.FieldOfView,
                () => (shotPosition, shotRotation, _eliteFov), _zoomIn);

            // 3) 화면 위쪽에 "엘리트 몬스터 / 이름"을 띄웠다가 지운다
            ShowTitle(elite);
            yield return Fade(0f, 1f, _titleFadeIn);
            yield return Wait(_titleHold);
            yield return Fade(1f, 0f, _titleFadeOut);

            // 4) 플레이어 시점으로 돌아온 뒤 화면을 다시 움직이고 전투를 시작한다
            yield return ReturnToPlayer(shotPosition, shotRotation, _eliteFov);

            ReleaseInPlace(_eliteEngageDelay);
            Release(true);
            ShowStartBanner(wave);
        }

        // 연출 동안 이번 웨이브 몬스터를 제자리에 붙잡는다. 발견은 하지만 이동·공격하지 않고 플레이어 쪽으로 돌아서기만 한다
        private void HoldInPlace()
        {
            _heldInPlace.Clear();

            foreach (WaveMonster monster in _wave.AliveMonsters)
            {
                if (monster.TryGetComponent(out EnemyStateMachine state))
                {
                    state.Hold();
                    _heldInPlace.Add(state);
                }
            }
        }

        // 붙잡아 둔 몬스터를 delay초 동안 더 세워 뒀다가 이동·공격을 시작하게 한다
        private void ReleaseInPlace(float delay)
        {
            foreach (EnemyStateMachine state in _heldInPlace)
            {
                if (state != null)
                    state.ReleaseHold(delay);
            }

            _heldInPlace.Clear();
        }

        // 살아서 플레이어를 발견한 이번 웨이브 몬스터가 모두 플레이어 쪽을 바라보는지 (높이는 무시한다)
        private bool AllFacingPlayer(WavePoint wave)
        {
            IPartyMember member = _party.Current;

            if (member == null)
                return true;

            Vector3 player = member.Transform.position;
            float minDot = Mathf.Cos(_facingAngle * Mathf.Deg2Rad);

            foreach (WaveMonster monster in wave.AliveMonsters)
            {
                if (monster == null || !monster.isActiveAndEnabled)
                    continue;

                // 아직 발견 전(경계 포함)이면 돌기 시작도 안 했으므로 기다린다. 죽은 몬스터는 따지지 않는다
                if (monster.TryGetComponent(out EnemyStateMachine state))
                {
                    if (state.State == EnemyState.Dead)
                        continue;

                    if (state.State is EnemyState.Idle or EnemyState.Alert)
                        return false;
                }

                Vector3 toPlayer = player - monster.transform.position;
                toPlayer.y = 0f;
                Vector3 forward = monster.transform.forward;
                forward.y = 0f;

                if (toPlayer.sqrMagnitude < 0.01f || forward.sqrMagnitude < 0.0001f)
                    continue;

                if (Vector3.Dot(forward.normalized, toPlayer.normalized) < minDot)
                    return false;
            }

            return true;
        }

        private void ShowStartBanner(WavePoint wave)
        {
            if (_waveHud != null)
                _waveHud.ShowStartBanner(wave);
        }

        // 게임 시간을 멈춘다. 연출은 실제 시간으로 움직이고, 카메라 전환도 멈춘 시간과 상관없이 진행되게 한다
        private void Freeze()
        {
            _restTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _frozen = true;

            if (_brain != null)
            {
                _restIgnoreTimeScale = _brain.IgnoreTimeScale;
                _brain.IgnoreTimeScale = true;
            }
        }

        private void Unfreeze()
        {
            if (!_frozen)
                return;

            _frozen = false;

            if (!GamePause.IsPaused)
                Time.timeScale = _restTimeScale > 0f ? _restTimeScale : 1f;

            if (_brain != null)
                _brain.IgnoreTimeScale = _restIgnoreTimeScale;
        }

        // 이번 프레임에 연출이 움직일 시간. 멈춘 동안은 실제 시간을 쓰되 ESC 일시정지 중에는 멈추고,
        // 다른 곳(일시정지 해제, 히트스톱)이 게임 시간을 되돌려 놓았으면 다시 멈춘다
        private float Delta()
        {
            if (!_frozen)
                return Time.deltaTime;

            if (GamePause.IsPaused)
                return 0f;

            if (Time.timeScale != 0f)
                Time.timeScale = 0f;

            // 고정 프레임 녹화(Time.captureDeltaTime) 중에는 녹화 간격만큼 진행해 영상에서도 같은 길이로 보이게 한다
            return Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        }

        private IEnumerator Wait(float duration)
        {
            for (float t = 0f; t < duration; t += Delta())
                yield return null;
        }

        // 이번 웨이브 몬스터가 연출 동안 플레이어를 발견하지 않게 붙잡는다
        private void HoldMonsters()
        {
            _detectors.Clear();

            foreach (WaveMonster monster in _wave.AliveMonsters)
            {
                EnemyPlayerDetector detector = monster.GetComponentInChildren<EnemyPlayerDetector>();

                if (detector == null)
                    continue;

                detector.SetSuppressed(true);
                _detectors.Add(detector);
            }
        }

        // 붙잡아 둔 몬스터가 한꺼번에 플레이어를 발견하게 한다
        private void ReleaseMonsters()
        {
            foreach (EnemyPlayerDetector detector in _detectors)
            {
                if (detector != null)
                    detector.ForceDetect();
            }

            _detectors.Clear();
        }

        // 연출 카메라를 지금 화면 자리에 놓고 우선순위를 올린 뒤 조작을 잠근다. 시작 위치(지금 카메라 자리)를 돌려준다
        private Vector3 TakeCamera()
        {
            // 화면에 나오지 않는 동안에도 플레이어 카메라가 자리를 계속 계산하게 해, 돌아올 자리로 쓴다
            _playerStandby = _playerCamera.StandbyUpdate;
            _playerCamera.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;

            CameraState start = _playerCamera.State;
            _camera.transform.SetPositionAndRotation(start.GetFinalPosition(), start.GetFinalOrientation());
            SetFov(start.Lens.FieldOfView);

            _restPriority = _camera.Priority;
            PrioritySettings priority = _camera.Priority;
            priority.Value = _priority;
            _camera.Priority = priority;

            _party.SetControlEnabled(false);
            _cameraTaken = true;
            return start.GetFinalPosition();
        }

        private IEnumerator ReturnToPlayer(Vector3 fromPosition, Quaternion fromRotation, float fromFov)
        {
            yield return Move(fromPosition, fromRotation, fromFov, () =>
            {
                CameraState state = _playerCamera.State;
                return (state.GetFinalPosition(), state.GetFinalOrientation(), state.Lens.FieldOfView);
            }, _zoomOut);
        }

        private IEnumerator Move(Vector3 fromPosition, Quaternion fromRotation, float fromFov,
            Func<(Vector3 position, Quaternion rotation, float fov)> target, float duration)
        {
            Transform cam = _camera.transform;

            for (float t = 0f; t < duration; t += Delta())
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                var to = target();
                cam.SetPositionAndRotation(Vector3.Lerp(fromPosition, to.position, k), Quaternion.Slerp(fromRotation, to.rotation, k));
                SetFov(Mathf.Lerp(fromFov, to.fov, k));
                yield return null;
            }

            var end = target();
            cam.SetPositionAndRotation(end.position, end.rotation);
            SetFov(end.fov);
        }

        // 몬스터 무리 중심에서 지금 카메라(플레이어) 쪽으로 물러나 약간 위에서 무리를 바라보는 자리
        private void GroupShot(Vector3 viewer, out Vector3 position, out Quaternion rotation)
        {
            Vector3 center = Vector3.zero;
            int count = 0;

            foreach (WaveMonster monster in _wave.AliveMonsters)
            {
                center += monster.transform.position;
                count++;
            }

            center /= Mathf.Max(1, count);
            LookFrom(center, viewer, _distance, _height, _lookHeight, out position, out rotation);
        }

        // 엘리트 크기에 맞춰 엘리트 정면에서 크게 비추는 자리 (등을 찍지 않도록 바라보는 방향 쪽에 선다)
        private void EliteShot(WaveMonster elite, out Vector3 position, out Quaternion rotation)
        {
            float size = 2f;
            Renderer[] renderers = elite.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer r in renderers)
                {
                    if (r is SkinnedMeshRenderer || r is MeshRenderer)
                        bounds.Encapsulate(r.bounds);
                }

                size = Mathf.Max(bounds.size.y, Mathf.Max(bounds.size.x, bounds.size.z));
            }

            float distance = Mathf.Max(_eliteMinDistance, size * _eliteDistanceScale);
            Vector3 center = elite.transform.position;
            Vector3 forward = elite.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;

            // 정면부터 좌우로 조금씩 돌며, 엘리트를 가리는 것(나무, 건물 등)이 없는 첫 자리를 쓴다. 다 막혔으면 정면을 쓴다
            foreach (float angle in s_shotAngles)
            {
                Vector3 around = Quaternion.Euler(0f, angle, 0f) * forward;
                LookFrom(center, center + around * distance, distance, size * 0.55f, size * 0.45f, out position, out rotation);

                if (!IsBlocked(position, center + Vector3.up * size * 0.45f, elite.transform))
                    return;
            }

            LookFrom(center, center + forward * distance, distance, size * 0.55f, size * 0.45f, out position, out rotation);
        }

        private static readonly float[] s_shotAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };

        // 카메라 자리에서 엘리트까지 사이에 다른 물체가 있는지. 엘리트 자신과 트리거는 무시한다
        private static bool IsBlocked(Vector3 from, Vector3 to, Transform elite)
        {
            Vector3 delta = to - from;
            RaycastHit[] hits = Physics.SphereCastAll(from, 0.3f, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
            {
                if (!hit.transform.IsChildOf(elite))
                    return true;
            }

            return false;
        }

        private static void LookFrom(Vector3 center, Vector3 viewer, float distance, float height, float lookHeight,
            out Vector3 position, out Quaternion rotation)
        {
            Vector3 toViewer = viewer - center;
            toViewer.y = 0f;
            toViewer = toViewer.sqrMagnitude > 0.01f ? toViewer.normalized : Vector3.back;

            position = center + toViewer * distance + Vector3.up * height;
            Vector3 look = center + Vector3.up * lookHeight;
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
        }

        private void SetFov(float fov)
        {
            LensSettings lens = _camera.Lens;
            lens.FieldOfView = fov;
            _camera.Lens = lens;
        }

        // finished: 연출을 끝까지 봤는지. 중간에 끊겼으면 붙잡아 둔 몬스터를 원래 규칙(거리로 발견)으로 돌려 둔다
        private void Release(bool finished)
        {
            if (!finished)
            {
                foreach (EnemyPlayerDetector detector in _detectors)
                {
                    if (detector != null)
                        detector.SetSuppressed(false);
                }
            }

            _detectors.Clear();
            // 연출 없이 끝났거나 끊겼으면 붙잡아 둔 몬스터를 바로 푼다 (끝까지 봤으면 이미 풀었다)
            ReleaseInPlace(0f);
            Unfreeze();

            if (_eliteHud != null)
                _eliteHud.SetIntroHidden(false);

            _eliteHud = null;

            if (_cameraTaken)
            {
                _camera.Priority = _restPriority;

                if (_playerCamera != null)
                    _playerCamera.StandbyUpdate = _playerStandby;

                if (_party != null)
                    _party.SetControlEnabled(true);

                _cameraTaken = false;
            }

            if (_titleGroup != null)
                _titleGroup.alpha = 0f;

            _wave = null;
            _routine = null;
        }

        private void ShowTitle(WaveMonster elite)
        {
            EnsureTitle();
            _nameText.text = elite.TryGetComponent(out EliteHudBinder hud) ? hud.DisplayName : elite.name;
            UseCameraCanvas();
            _titleGroup.alpha = 0f;
        }

        // 오버레이 캔버스는 후처리를 받지 못하므로, 메인 카메라 바로 앞에 그려 HDR 글자가 블룸을 받게 한다. 카메라가 없으면 오버레이로 둔다
        private void UseCameraCanvas()
        {
            Camera cam = Camera.main;

            if (cam == null)
            {
                _titleCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                return;
            }

            _titleCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            _titleCanvas.worldCamera = cam;
            _titleCanvas.planeDistance = cam.nearClipPlane + 0.05f;
        }

        private IEnumerator Fade(float from, float to, float duration)
        {
            for (float t = 0f; t < duration; t += Delta())
            {
                _titleGroup.alpha = Mathf.Lerp(from, to, t / duration);
                yield return null;
            }

            _titleGroup.alpha = to;
        }

        // 화면 위쪽 가운데에 두 줄(작은 "엘리트 몬스터", 큰 이름)을 띄울 오버레이를 처음 쓸 때 만든다
        private void EnsureTitle()
        {
            if (_titleGroup != null)
                return;

            TMP_FontAsset font = _titleFont != null ? _titleFont : _waveHud != null ? _waveHud.BannerFont : null;

            var root = new GameObject("EliteIntroTitle", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            _titleCanvas = canvas;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _titleGroup = root.GetComponent<CanvasGroup>();
            _titleGroup.blocksRaycasts = false;
            _titleGroup.interactable = false;
            _titleGroup.alpha = 0f;

            // 위쪽 가운데에 붙은 세로 묶음 하나가 크기를 스스로 정하고, 안의 자리는 레이아웃 그룹이 잡는다
            //   [★ 엘리트 몬스터 ★]
            //   ──── 구분선 ────
            //   이름
            GameObject stack = CreateGroup(root.transform, "Stack", vertical: true, _titleSpacing);
            var stackRect = (RectTransform)stack.transform;
            stackRect.anchorMin = stackRect.anchorMax = new Vector2(0.5f, 1f);
            stackRect.pivot = new Vector2(0.5f, 1f);
            stackRect.anchoredPosition = new Vector2(0f, -_titleTopMargin);
            var stackFit = stack.AddComponent<ContentSizeFitter>();
            stackFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            stackFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject label = CreateGroup(stack.transform, "Label", vertical: false, _titleSpacing);
            CreateImage(label.transform, "StarLeft", _titleStarSprite, _titleStarHeight);
            CreateText(label.transform, "Title", EliteTitle, font, _titleLabelSize, _titleColor);
            CreateImage(label.transform, "StarRight", _titleStarSprite, _titleStarHeight);

            CreateImage(stack.transform, "Divider", _titleDividerSprite, _titleDividerHeight);
            _nameText = CreateText(stack.transform, "Name", string.Empty, font, _titleNameSize, _nameColor);
        }

        // 자식을 가운데 정렬로 한 줄(가로)이나 한 열(세로)로 늘어놓는 묶음. 자식의 크기는 자식이 정한 값을 따른다
        private static GameObject CreateGroup(Transform parent, string name, bool vertical, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            HorizontalOrVerticalLayoutGroup group = vertical
                ? go.AddComponent<VerticalLayoutGroup>()
                : go.AddComponent<HorizontalLayoutGroup>();
            group.childAlignment = TextAnchor.MiddleCenter;
            group.spacing = spacing;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            return go;
        }

        // 높이를 정해 두면 그림 비율대로 가로가 정해지는 이미지. 그림이 없으면 만들지 않는다
        private static void CreateImage(Transform parent, string name, Sprite sprite, float height)
        {
            if (sprite == null)
                return;

            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            var element = go.AddComponent<LayoutElement>();
            element.preferredHeight = height;
            element.preferredWidth = height * sprite.rect.width / sprite.rect.height;
        }

        private static TMP_Text CreateText(Transform parent, string name, string text, TMP_FontAsset font, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var label = go.AddComponent<TextMeshProUGUI>();
            if (font != null)
                label.font = font;
            label.text = text;
            label.fontSize = size;
            // 글자 정점 색은 1을 넘지 못하므로, 1을 넘는 색(HDR)은 머티리얼의 얼굴색으로 준다
            if (color.maxColorComponent > 1f)
            {
                label.color = Color.white;
                label.fontMaterial.SetColor(ShaderUtilities.ID_FaceColor, color);
            }
            else
            {
                label.color = color;
            }

            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.outlineWidth = 0.22f;
            label.outlineColor = new Color32(0, 0, 0, 230);
            return label;
        }

        // 조작 중인 캐릭터를 따라가는 카메라. 캐릭터와 카메라 받침이 같은 패키지 아래 형제로 있으므로 패키지 아래에서 찾는다
        private CinemachineCamera FindPlayerCamera()
        {
            IPartyMember member = _party.Current;

            if (member == null)
                return null;

            Transform package = member.Transform.parent != null ? member.Transform.parent : member.Transform;

            foreach (CinemachineCamera camera in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
            {
                if (camera.Follow != null && camera.Follow.IsChildOf(package))
                    return camera;
            }

            return null;
        }
    }
}
