using System.Collections.Generic;
using UnityEngine;

// 대시를 시작하는 순간과 빠르게 움직이다 급정지하는 순간에만, 두 발 위치에 흙먼지 색의 물결선을 한 줄씩 긋는다.
// 만화/웹툰에서 급브레이크를 그릴 때 바닥에 남는 선 느낌이다. 걸을 때, 일반 달리기, 천천히 줄어드는 멈춤에서는 나지 않는다.
//   - 대시 시작: 회피 대시(PlayerADodge)나 스킬의 호 이동(PlayerAMotor 경로 이동)이 시작될 때
//   - 급정지: "대시 속도" 이상으로 움직이다가 "급정지 시간" 안에 "멈춤 속도" 이하로 떨어졌을 때
// 세 가지 방식이 있다 (Style).
//   - Footfall(기본): 발이 땅에 닿는 순간마다 그 접지점에서 뒤로 짧은 물결선이 한 줄 그어진다. 땅이 밀리는 느낌이다.
//   - Trail(기본): 대시 속도 이상으로 움직이는 동안 두 발 뒤에 물결선이 계속 이어지고, 멈추면 꼬리부터 사라진다.
//   - Burst: 위의 두 순간(대시 시작, 급정지)에만 한 번 긋는다.
// 선은 지나간 바닥 자리에 월드 좌표로 고정되고, 움직이던 방향의 반대쪽(뒤)으로 뻗는다.
// 땅에 서 있을 때만 낸다 (공중 대시와 도약 중에는 나지 않는다).
// VFX_PlayerAFootDust 프리팹의 루트에 붙고, 자식 LineRenderer 두 개(왼발, 오른발)를 쓴다.
// 캐릭터 아래에 두면 PlayerADodge, PlayerAMotor, Animator(발 본)를 스스로 찾는다 (프리팹 에셋에서는 씬 오브젝트를 연결할 수 없다).
public class PlayerADashDust : MonoBehaviour
{
    [Header("References")]
    [Tooltip("회피 대시. 비워 두면 캐릭터(루트) 아래에서 찾는다")]
    [SerializeField] private PlayerADodge _dodge;
    [Tooltip("모터. 스킬의 호 이동 시작과 발 높이를 알려준다. 비워 두면 캐릭터(루트) 아래에서 찾는다")]
    [SerializeField] private PlayerAMotor _motor;
    [Tooltip("전투 상태. 평화(Peace) 상태에서 선을 끄는 데 쓴다. 비워 두면 캐릭터(루트) 아래에서 찾는다")]
    [SerializeField] private PlayerAState _state;
    [Tooltip("켜면 전투 중일 때만 선을 긋는다. 평화(Peace) 상태에서는 걸어 다녀도 나오지 않는다")]
    [SerializeField] private bool _onlyInCombat = true;
    [Tooltip("선을 그을 LineRenderer. 0번이 왼발, 1번이 오른발이다 (프리팹에 이미 연결되어 있다)")]
    [SerializeField] private LineRenderer[] _lines;

    [Header("Feet")]
    [Tooltip("왼발 위치. 비워 두면 휴머노이드 Animator의 LeftToes(없으면 LeftFoot) 본을 쓰고, 그것도 없으면 몸 옆 좌우로 띄운 자리를 쓴다")]
    [SerializeField] private Transform _leftFoot;
    [Tooltip("오른발 위치. 비워 두면 휴머노이드 Animator의 RightToes(없으면 RightFoot) 본을 쓰고, 그것도 없으면 몸 옆 좌우로 띄운 자리를 쓴다")]
    [SerializeField] private Transform _rightFoot;
    [Tooltip("선이 시작되는 자리를 발 본(발목)에서 몸이 보는 방향으로 이만큼(m) 앞으로 민다. 발끝에 맞추려는 값이다. 위 슬롯에 발끝(Toes) 본을 직접 넣었다면 0으로 두세요")]
    [SerializeField, Min(0f)] private float _toeForwardOffset = 0.1f;
    [Tooltip("발 본을 찾지 못했을 때 몸 중심에서 좌우로 띄우는 거리(m)")]
    [SerializeField, Min(0f)] private float _fallbackFootSpacing = 0.15f;

    public enum LineStyle { Footfall, Trail, Burst }

    [Header("Style")]
    [Tooltip("Footfall: 발이 땅에 닿는 순간마다 그 자리에서 뒤로 짧은 선 (땅을 차고 미는 느낌). Trail: 빠르게 움직이는 동안 발끝에서 계속 이어지는 선. Burst: 대시 시작과 급정지 순간에만 한 번 긋는 선")]
    [SerializeField] private LineStyle _style = LineStyle.Footfall;

    [Header("Footfall (Style이 Footfall일 때)")]
    [Tooltip("이 속도(m/초) 이상으로 땅 위를 움직일 때만 발이 닿을 때 선이 나온다. 평소 달리기가 5라면 3이면 달릴 때도 나오고, 8로 올리면 대시처럼 빠를 때만 나온다")]
    [SerializeField, Min(0f)] private float _footfallMinSpeed = 3f;
    [Tooltip("발이 지금까지 가장 낮게 내려온 높이보다 이 값(m)만큼 안쪽이면 땅에 닿았다고 본다 (발 본의 높이 기준이 달라도 스스로 맞춘다). 너무 자주 나오면 낮추고, 안 나오면 올린다")]
    [SerializeField, Min(0.005f)] private float _contactHeight = 0.07f;
    [Tooltip("같은 발에서 선이 다시 나오기까지 최소 간격(초)")]
    [SerializeField, Min(0f)] private float _footfallInterval = 0.12f;
    [Tooltip("속도 1m/초당 선 길이(m). 빠를수록 길게 끌린다")]
    [SerializeField, Min(0f)] private float _footfallLengthPerSpeed = 0.18f;
    [Tooltip("선의 최소 길이(m)")]
    [SerializeField, Min(0.1f)] private float _footfallMinLength = 0.5f;
    [Tooltip("선의 최대 길이(m)")]
    [SerializeField, Min(0.1f)] private float _footfallMaxLength = 1.8f;
    [Tooltip("동시에 화면에 남을 수 있는 선 개수")]
    [SerializeField, Range(2, 16)] private int _footfallPoolSize = 8;

    [Header("Trail (Style이 Trail일 때)")]
    [Tooltip("이 속도(m/초) 이상으로 땅 위를 움직이는 동안 선이 이어진다. 평소 달리기가 5라면 3이면 달릴 때도 나오고, 8로 올리면 대시처럼 빠를 때만 나온다")]
    [SerializeField, Min(0f)] private float _trailMinSpeed = 3f;
    [Tooltip("선이 남아 있는 시간(초). 길수록 선이 길게 뒤에 남는다. 길이는 속도 x 이 시간이다")]
    [SerializeField, Min(0.05f)] private float _trailLifetime = 0.4f;
    [Tooltip("선의 점을 찍는 간격(m). 작을수록 곡선이 부드럽고 점이 많아진다")]
    [SerializeField, Min(0.02f)] private float _trailSpacing = 0.1f;
    [Tooltip("물결 한 주기의 길이(m). 작을수록 촘촘하게 출렁인다")]
    [SerializeField, Min(0.1f)] private float _trailWaveLength = 1.2f;
    [Tooltip("선의 머리(발쪽)가 물결 없이 곧게 붙어 있다가 물결이 완전히 퍼지기까지 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _trailRamp = 0.1f;
    [Tooltip("멈춘 뒤 선이 끊겼다고 보고 새로 시작하는 간격(초)")]
    [SerializeField, Min(0.05f)] private float _trailGap = 0.2f;

    [Header("Strand (Trail에서 선 옆에 겹쳐 흐르는 가는 보조선)")]
    [Tooltip("보조선 폭이 주선 폭의 몇 배인지. 0.35면 주선의 3분의 1 정도로 가늘다")]
    [SerializeField, Range(0.1f, 1f)] private float _strandWidthScale = 0.35f;
    [Tooltip("보조선 물결 크기가 주선의 몇 배인지. 크면 주선과 엇갈리며 꼬이는 느낌이 난다")]
    [SerializeField, Range(0.5f, 3f)] private float _strandAmplitudeScale = 1.6f;
    [Tooltip("보조선 불투명도(주선 대비)")]
    [SerializeField, Range(0f, 1f)] private float _strandAlpha = 0.55f;

    [Header("Trigger (Style이 Burst일 때)")]
    [Tooltip("이 속도(m/초) 이상으로 움직이면 대시 속도로 본다. 평소 달리기가 5라면 8 정도로 두면 대시처럼 빠를 때만 해당한다")]
    [SerializeField, Min(0f)] private float _dashSpeed = 8f;
    [Tooltip("대시 속도에서 이 속도(m/초) 이하로 떨어지면 멈춘 것으로 본다")]
    [SerializeField, Min(0f)] private float _stopSpeed = 2f;
    [Tooltip("대시 속도로 움직인 뒤 이 시간(초) 안에 멈춰야 급정지로 본다. 길수록 천천히 줄어드는 멈춤도 급정지로 본다")]
    [SerializeField, Min(0.01f)] private float _stopWindow = 0.25f;
    [Tooltip("선을 낸 뒤 다음 선까지 최소 간격(초). 연속 대시에서 겹쳐 나오는 것을 막는다")]
    [SerializeField, Min(0f)] private float _cooldown = 0.15f;
    [Tooltip("체크하면 땅에 서 있을 때만 선을 낸다")]
    [SerializeField] private bool _groundedOnly = true;
    [Tooltip("대시가 시작된 뒤 이 시간(초) 안에 움직임이 잡히지 않으면 몸이 보는 방향의 반대쪽으로 선을 긋는다")]
    [SerializeField, Min(0.01f)] private float _startDirectionWait = 0.12f;

    [Header("Line Shape")]
    [Tooltip("대시를 시작할 때 선의 길이(m)")]
    [SerializeField, Min(0.1f)] private float _startLength = 2.6f;
    [Tooltip("급정지할 때 선의 길이(m). 대시 시작보다 길게 두면 미끄러진 느낌이 난다")]
    [SerializeField, Min(0.1f)] private float _stopLength = 3.4f;
    [Tooltip("오른발 선을 왼발보다 이 비율만큼 짧게 한다 (0이면 같은 길이). 두 줄이 똑같이 보이지 않게 한다")]
    [SerializeField, Range(0f, 0.5f)] private float _footLengthVariation = 0.15f;
    [Tooltip("선의 가장 굵은 곳(발쪽)의 폭(m). 끝으로 갈수록 프리팹의 폭 곡선대로 가늘어진다")]
    [SerializeField, Min(0.005f)] private float _width = 0.07f;
    [Tooltip("물결이 좌우로 출렁이는 크기(m)")]
    [SerializeField, Min(0f)] private float _waveAmplitude = 0.07f;
    [Tooltip("선 하나에 들어가는 물결 수. 클수록 촘촘하게 출렁인다")]
    [SerializeField, Min(0.25f)] private float _waveCount = 1.5f;
    [Tooltip("물결이 선을 따라 흘러가는 속도")]
    [SerializeField] private float _waveSpeed = 14f;
    [Tooltip("선을 이루는 점 개수. 많을수록 곡선이 부드럽다")]
    [SerializeField, Range(6, 64)] private int _segments = 24;
    [Tooltip("발 위치에서 위로 띄우는 높이(m). 바닥에 파묻혀 깜빡이는 것을 막는다")]
    [SerializeField, Min(0f)] private float _heightOffset = 0.03f;

    [Header("Timing")]
    [Tooltip("선이 발에서 끝까지 뻗는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _growTime = 0.09f;
    [Tooltip("다 뻗은 뒤 진하게 머무는 시간(초)")]
    [SerializeField, Min(0f)] private float _holdTime = 0.12f;
    [Tooltip("머문 뒤 사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _fadeTime = 0.3f;

    [Header("Debug")]
    [Tooltip("체크하면 대시 시작/급정지 신호와 선을 긋는 순간을 Console에 남긴다")]
    [SerializeField] private bool _debugLog;

    [Header("Color")]
    [Tooltip("선 색. 알파는 가장 진한 곳의 불투명도다")]
    [SerializeField] private Color _color = new Color(0.95f, 0.89f, 0.78f, 1f);

    private struct Stroke
    {
        public bool Active;
        public Vector3 Start;   // 발이 있던 바닥 자리
        public Vector3 Back;    // 선이 뻗는 방향 (수평 단위 벡터)
        public float Length;
        public float Age;
        public float Phase;
    }

    private sealed class Trail
    {
        public readonly List<Vector3> Points = new List<Vector3>();   // 오래된 것이 앞, 새것이 뒤
        public readonly List<float> Times = new List<float>();
        public readonly List<float> Travelled = new List<float>();    // 선을 따라 지나온 누적 거리 (물결 위상)
        public float Distance;
    }

    private Trail[] _trails;
    private int _poolStart;                // _lines에서 발자국용 복제 선이 시작하는 번호
    private readonly bool[] _footDown = new bool[2];
    private readonly float[] _footBase = new float[2];   // 발이 지금까지 가장 낮게 내려온 높이
    private bool _footBaseReady;
    private float _footLogTimer;
    private readonly float[] _footCooldown = new float[2];
    private float _trailClock;
    private Vector3[] _pointBuffer = new Vector3[160];
    private float[] _ageBuffer = new float[160];
    private float[] _travelBuffer = new float[160];

    private Stroke[] _strokes;
    private Animator _animator;
    private Vector3 _previousPosition;   // 지난 프레임 몸 위치 (속도 계산용)
    private Vector3 _moveDirection;       // 지금 움직이는 수평 방향 (단위 벡터)
    private Vector3 _lastFastDirection;  // 대시 속도로 움직이던 마지막 방향 (수평 단위 벡터)
    private float _fastTimer;            // 대시 속도로 움직인 뒤 남은 급정지 판정 시간
    private float _cooldownTimer;

    private bool _pendingStart;          // 대시 시작을 알았지만 방향이 아직 안 잡힌 상태
    private float _pendingTimer;
    private Vector3 _pendingLeft;
    private Vector3 _pendingRight;

    private void Awake()
    {
        Transform root = transform.root;

        if (_dodge == null)
            _dodge = root.GetComponentInChildren<PlayerADodge>(true);

        if (_motor == null)
            _motor = root.GetComponentInChildren<PlayerAMotor>(true);

        if (_state == null)
            _state = root.GetComponentInChildren<PlayerAState>(true);

        if (_dodge == null || _motor == null)
        {
            Debug.LogError("PlayerADashDust가 PlayerADodge와 PlayerAMotor를 찾지 못했습니다. 캐릭터 아래에 두거나 직접 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_lines == null || _lines.Length == 0)
            _lines = GetComponentsInChildren<LineRenderer>(true);

        _trails = new Trail[2];
        _poolStart = _lines.Length;

        // 발이 닿을 때마다 쓸 선을 미리 복제해 둔다 (프리팹의 LineLeft 모양을 그대로 쓴다)
        if (_style == LineStyle.Footfall && _lines[0] != null)
        {
            var extended = new LineRenderer[_poolStart + _footfallPoolSize];
            System.Array.Copy(_lines, extended, _poolStart);

            for (int k = 0; k < _footfallPoolSize; k++)
            {
                GameObject clone = Instantiate(_lines[0].gameObject, _lines[0].transform.parent);
                clone.name = "LineFootfall" + k;
                extended[_poolStart + k] = clone.GetComponent<LineRenderer>();
            }

            _lines = extended;
        }

        _strokes = new Stroke[_lines.Length];

        for (int i = 0; i < _trails.Length; i++)
            _trails[i] = new Trail();

        for (int i = 0; i < _lines.Length; i++)
        {
            if (_lines[i] == null)
                continue;

            _lines[i].useWorldSpace = true;
            _lines[i].alignment = LineAlignment.TransformZ;   // 선이 바닥에 눕도록 면이 위를 보게 한다
            _lines[i].enabled = false;
        }

        _animator = root.GetComponentInChildren<Animator>(true);
    }

    private void OnEnable()
    {
        _dodge.DodgeStarted += OnDashStarted;
        _motor.PathMoveStarted += OnDashStarted;
        _motor.Teleported += OnTeleported;

        // 꺼져 있던 동안 움직인 거리가 속도로 튀지 않게 자리와 타이머를 새로 잡는다
        _previousPosition = _motor.transform.position;
        _fastTimer = 0f;
        _cooldownTimer = 0f;
        _pendingStart = false;
        _lastFastDirection = _motor.transform.forward;
        _footBaseReady = false;
        _footDown[0] = false;
        _footDown[1] = false;
    }

    private void OnDisable()
    {
        if (_dodge != null)
            _dodge.DodgeStarted -= OnDashStarted;

        if (_motor != null)
        {
            _motor.PathMoveStarted -= OnDashStarted;
            _motor.Teleported -= OnTeleported;
        }

        if (_strokes == null)
            return;

        for (int i = 0; i < _strokes.Length; i++)
        {
            if (i < _trails.Length)
                ClearTrail(_trails[i]);

            _strokes[i].Active = false;

            if (_lines[i] != null)
                _lines[i].enabled = false;
        }
    }

    private void Update()
    {
        float deltaTime = PlayerTime.DeltaTime;

        if (deltaTime <= 0f)
            return;

        Vector3 position = _motor.transform.position;
        Vector3 moved = position - _previousPosition;
        moved.y = 0f;
        _previousPosition = position;

        _cooldownTimer -= deltaTime;

        float speed = moved.magnitude / deltaTime;

        if (speed > 0.1f)
            _moveDirection = moved / (speed * deltaTime);

        if (speed >= _dashSpeed)
            _lastFastDirection = moved / (speed * deltaTime);

        if (_style == LineStyle.Trail)
        {
            UpdateTrail(position, speed, deltaTime);
            return;
        }

        if (_style == LineStyle.Footfall)
        {
            UpdateFootfall(speed, deltaTime);
            UpdateStrokes(deltaTime);
            return;
        }

        UpdatePendingStart(moved, deltaTime);
        UpdateStop(speed, deltaTime);
        UpdateStrokes(deltaTime);
    }

    // ───────────────────────── Footfall ─────────────────────────

    // 발이 땅에 닿는 순간(발끝 자리가 바닥 가까이로 내려오는 순간)마다, 그 접지점에서 이동 방향의 반대쪽으로 짧은 물결선을 긋는다
    private void UpdateFootfall(float speed, float deltaTime)
    {
        GetFootAnchors(out Vector3 left, out Vector3 right);

        float feetY = _motor.FeetPosition.y;
        bool canDraw = speed >= _footfallMinSpeed && CanDraw();

        float heightLeft = left.y - feetY;
        float heightRight = right.y - feetY;

        if (!_footBaseReady)
        {
            _footBase[0] = heightLeft;
            _footBase[1] = heightRight;
            _footBaseReady = true;
        }

        for (int f = 0; f < 2; f++)
        {
            Vector3 anchor = f == 0 ? left : right;
            float height = f == 0 ? heightLeft : heightRight;

            // 가장 낮은 높이를 따라가고, 조금씩 올려서 (발 본 높이가 바뀌어도) 다시 맞춘다
            _footBase[f] = Mathf.Min(_footBase[f] + 0.02f * deltaTime, height);

            // 닿았다고 보는 선과 떨어졌다고 보는 선을 다르게 둬서 경계에서 떨리지 않게 한다
            bool down = _footDown[f]
                ? height < _footBase[f] + _contactHeight * 1.8f
                : height < _footBase[f] + _contactHeight;

            _footCooldown[f] -= deltaTime;

            // 땅에 닿는 순간만 (닿아 있는 동안 계속 나오지 않는다)
            if (down && !_footDown[f] && canDraw && _footCooldown[f] <= 0f)
            {
                _footCooldown[f] = _footfallInterval;

                Vector3 start = anchor;
                start.y = feetY + _heightOffset;

                Vector3 back = _moveDirection.sqrMagnitude > 0.0001f ? -_moveDirection : -Flatten(_motor.transform.forward);
                float length = Mathf.Clamp(speed * _footfallLengthPerSpeed, _footfallMinLength, _footfallMaxLength);

                if (_debugLog)
                    Debug.Log($"PlayerADashDust: 발자국 선 ({(f == 0 ? "왼" : "오른")}발) 높이 {height:F3} 기준 {_footBase[f]:F3} 속도 {speed:F1} 길이 {length:F2}", this);

                StartStroke(AcquireStroke(), start, back, length, f == 0 ? 0f : Mathf.PI);
            }

            _footDown[f] = down;
        }

        if (_debugLog)
        {
            _footLogTimer -= deltaTime;

            if (_footLogTimer <= 0f)
            {
                _footLogTimer = 0.5f;
                Debug.Log($"PlayerADashDust: 속도 {speed:F1} (기준 {_footfallMinSpeed:F1}) 접지 {_motor.IsGroundedStable} " +
                          $"왼발높이 {heightLeft:F3} 오른발높이 {heightRight:F3} 풀 {_strokes.Length - _poolStart}개", this);
            }
        }
    }

    // 쉬는 선을 찾는다. 모두 쓰는 중이면 가장 오래된 선을 다시 쓴다
    private int AcquireStroke()
    {
        int oldest = _poolStart;
        float oldestAge = -1f;

        for (int i = _poolStart; i < _strokes.Length; i++)
        {
            if (!_strokes[i].Active)
                return i;

            if (_strokes[i].Age > oldestAge)
            {
                oldestAge = _strokes[i].Age;
                oldest = i;
            }
        }

        return oldest;
    }

    // ───────────────────────── Trail ─────────────────────────

    // 빠르게 움직이는 동안 두 발 뒤에 점을 찍어 물결선을 잇는다. 멈추면 새 점이 없어지고 오래된 점부터 사라진다
    private void UpdateTrail(Vector3 position, float speed, float deltaTime)
    {
        if (_trails.Length < 2)
            return;

        _trailClock += deltaTime;

        bool emitting = speed >= _trailMinSpeed && CanDraw();

        float y = _motor.FeetPosition.y + _heightOffset;

        // 발끝(앵커) 자리를 그대로 선의 머리로 쓴다
        GetFootAnchors(out Vector3 leftAnchor, out Vector3 rightAnchor);

        for (int i = 0; i < _trails.Length; i++)
        {
            LineRenderer line = _lines[i];

            if (line == null)
                continue;

            Trail trail = _trails[i];

            // 수명이 지난 점은 앞(오래된 쪽)에서 지운다
            int expired = 0;

            while (expired < trail.Times.Count && _trailClock - trail.Times[expired] > _trailLifetime)
                expired++;

            if (expired > 0)
            {
                trail.Points.RemoveRange(0, expired);
                trail.Times.RemoveRange(0, expired);
                trail.Travelled.RemoveRange(0, expired);
            }

            bool hasHead = false;
            Vector3 head = Vector3.zero;

            if (emitting)
            {
                head = i == 0 ? leftAnchor : rightAnchor;
                head.y = y;
                hasHead = true;

                int count = trail.Points.Count;

                // 한참 끊겼다 다시 달리면 옛 선과 이어 붙이지 않고 새로 시작한다
                if (count > 0 && _trailClock - trail.Times[count - 1] > _trailGap)
                {
                    ClearTrail(trail);
                    count = 0;
                }

                if (count == 0)
                {
                    trail.Distance = 0f;
                    AddTrailPoint(trail, head);
                }
                else
                {
                    Vector3 delta = head - trail.Points[count - 1];

                    // 발이 몸 뒤로 흔들리는 동안은 점을 새로 찍지도, 머리를 잇지도 않는다 (선이 되돌아 꼬이는 것을 막는다)
                    if (Vector3.Dot(delta, _moveDirection) < 0f)
                    {
                        hasHead = false;
                    }
                    else
                    {
                        float step = delta.magnitude;

                        if (step >= _trailSpacing)
                        {
                            trail.Distance += step;
                            AddTrailPoint(trail, head);
                        }
                    }
                }
            }

            float phase = i == 0 ? 0f : Mathf.PI;
            DrawTrail(line, trail, hasHead, head, phase, 1f, 1f, 1f);

            // 가는 보조선: 같은 자리를 따라 위상이 어긋난 물결로 주선과 엇갈려 흐른다
            int strandIndex = i + 2;

            if (strandIndex < _lines.Length && _lines[strandIndex] != null)
                DrawTrail(_lines[strandIndex], trail, hasHead, head, phase + Mathf.PI * 0.5f,
                          _strandWidthScale, _strandAmplitudeScale, _strandAlpha);
        }
    }

    private void AddTrailPoint(Trail trail, Vector3 point)
    {
        if (trail.Points.Count >= _pointBuffer.Length - 2)
        {
            trail.Points.RemoveAt(0);
            trail.Times.RemoveAt(0);
            trail.Travelled.RemoveAt(0);
        }

        trail.Points.Add(point);
        trail.Times.Add(_trailClock);
        trail.Travelled.Add(trail.Distance);
    }

    private static void ClearTrail(Trail trail)
    {
        if (trail == null)
            return;

        trail.Points.Clear();
        trail.Times.Clear();
        trail.Travelled.Clear();
        trail.Distance = 0f;
    }

    // 머리(지금 발 자리)에서 시작해 오래된 점 쪽으로 점을 놓고, 점마다 옆으로 물결 오프셋을 준다
    private void DrawTrail(LineRenderer line, Trail trail, bool hasHead, Vector3 head, float phase, float widthScale, float amplitudeScale, float alphaScale)
    {
        int stored = trail.Points.Count;
        int total = stored + (hasHead ? 1 : 0);

        if (total < 2)
        {
            line.enabled = false;
            return;
        }

        int n = 0;

        if (hasHead)
        {
            _pointBuffer[n] = head;
            _ageBuffer[n] = 0f;
            _travelBuffer[n] = trail.Distance;
            n++;
        }

        for (int k = stored - 1; k >= 0; k--)
        {
            _pointBuffer[n] = trail.Points[k];
            _ageBuffer[n] = _trailClock - trail.Times[k];
            _travelBuffer[n] = trail.Travelled[k];
            n++;
        }

        line.enabled = true;
        line.transform.rotation = Quaternion.LookRotation(Vector3.up);   // 선이 바닥에 눕도록 면이 위를 보게 한다
        line.positionCount = n;

        float waveLength = Mathf.Max(0.1f, _trailWaveLength);

        for (int k = 0; k < n; k++)
        {
            Vector3 direction = _pointBuffer[Mathf.Min(k + 1, n - 1)] - _pointBuffer[Mathf.Max(k - 1, 0)];
            direction.y = 0f;

            Vector3 side = direction.sqrMagnitude > 0.000001f
                ? Vector3.Cross(Vector3.up, direction.normalized)
                : Vector3.zero;

            float age = _ageBuffer[k];
            float envelope = Mathf.SmoothStep(0f, 1f, age / _trailRamp) * (1f - 0.6f * Mathf.Clamp01(age / _trailLifetime));
            float wave = Mathf.Sin(_travelBuffer[k] / waveLength * Mathf.PI * 2f + phase);

            line.SetPosition(k, _pointBuffer[k] + side * (_waveAmplitude * amplitudeScale * envelope * wave));
        }

        line.widthMultiplier = _width * widthScale;

        Color headColor = _color;
        headColor.a *= alphaScale;
        Color tailColor = _color;
        tailColor.a = 0f;

        line.startColor = headColor;
        line.endColor = tailColor;
    }

    // 대시 시작을 알린 뒤, 몸이 움직이기 시작한 방향을 잡아 선을 긋는다 (시작 순간에는 아직 방향을 모른다)
    private void UpdatePendingStart(Vector3 moved, float deltaTime)
    {
        if (!_pendingStart)
            return;

        _pendingTimer -= deltaTime;

        Vector3 direction;

        if (moved.sqrMagnitude > 0.0004f)
            direction = moved.normalized;
        else if (_pendingTimer <= 0f)
            direction = Flatten(_motor.transform.forward);
        else
            return;

        _pendingStart = false;
        Emit(_pendingLeft, _pendingRight, -direction, _startLength);
    }

    private void UpdateStop(float speed, float deltaTime)
    {
        if (speed >= _dashSpeed)
        {
            _fastTimer = _stopWindow;
            return;
        }

        if (_fastTimer <= 0f)
            return;

        _fastTimer -= deltaTime;

        // 대시 속도로 움직인 지 얼마 안 됐는데 거의 멈췄다 = 급정지. 오던 방향의 반대쪽, 즉 뒤에 미끄러진 자국이 남는다
        if (speed <= _stopSpeed)
        {
            _fastTimer = 0f;
            GetFootPoints(out Vector3 left, out Vector3 right);
            Emit(left, right, -_lastFastDirection, _stopLength);
        }
    }

    // 순간이동은 속도로 세지 않는다
    private void OnTeleported(Vector3 from, Vector3 to)
    {
        _previousPosition = to;
        _fastTimer = 0f;
    }

    // 플레이 중 이 컴포넌트 이름을 우클릭해 부르면, 조건과 상관없이 지금 자리에 선을 바로 그어 본다 (선이 보이는지 확인용)
    [ContextMenu("Test Draw Lines")]
    private void TestDraw()
    {
        if (!Application.isPlaying || _strokes == null)
        {
            Debug.LogWarning("PlayerADashDust: 플레이 중에만 쓸 수 있습니다.", this);
            return;
        }

        if (_style != LineStyle.Burst)
        {
            Debug.LogWarning("PlayerADashDust: Style이 Trail일 때는 Trigger 속도 이상으로 달리면 선이 나옵니다. Burst로 바꾸면 이 테스트를 쓸 수 있습니다.", this);
            return;
        }

        _cooldownTimer = 0f;
        GetFootPoints(out Vector3 left, out Vector3 right);
        Emit(left, right, -Flatten(_motor.transform.forward), _stopLength, true);
    }

    private void OnDashStarted()
    {
        if (_style != LineStyle.Burst)
            return;

        if (_debugLog)
            Debug.Log($"PlayerADashDust: 대시 시작 신호 (쿨다운 {_cooldownTimer:F2}, 접지 {_motor.IsGroundedStable})", this);

        if (_cooldownTimer > 0f || !CanDraw())
            return;

        // 시작 순간의 발 자리를 기억해 두고, 방향은 움직임이 잡힌 뒤에 정한다
        GetFootPoints(out _pendingLeft, out _pendingRight);
        _pendingStart = true;
        _pendingTimer = _startDirectionWait;
    }

    private bool CanDraw()
    {
        if (_onlyInCombat && _state != null && !_state.InCombat)
            return false;

        return !_groundedOnly || _motor.IsGroundedStable;
    }

    private void Emit(Vector3 left, Vector3 right, Vector3 back, float length, bool force = false)
    {
        if (!force && (_cooldownTimer > 0f || !CanDraw()))
        {
            if (_debugLog)
                Debug.Log($"PlayerADashDust: 선을 긋지 않음 (쿨다운 {_cooldownTimer:F2}, 접지 {_motor.IsGroundedStable})", this);

            return;
        }

        _cooldownTimer = _cooldown;

        if (_debugLog)
            Debug.Log($"PlayerADashDust: 선을 긋는다 왼발 {left} 오른발 {right} 방향 {back} 길이 {length:F2}", this);

        if (back.sqrMagnitude < 0.0001f)
            back = -Flatten(_motor.transform.forward);

        back.Normalize();

        StartStroke(0, left, back, length, 0f);
        StartStroke(1, right, back, length * (1f - _footLengthVariation), Mathf.PI);
    }

    private void StartStroke(int index, Vector3 start, Vector3 back, float length, float phase)
    {
        if (_strokes == null || index >= _strokes.Length || _lines[index] == null)
            return;

        _strokes[index] = new Stroke
        {
            Active = true,
            Start = start,
            Back = back,
            Length = length,
            Age = 0f,
            Phase = phase
        };

        _lines[index].transform.rotation = Quaternion.LookRotation(Vector3.up, back);
        _lines[index].enabled = true;
        DrawStroke(index);
    }

    private void UpdateStrokes(float deltaTime)
    {
        if (_strokes == null)
            return;

        float totalTime = _growTime + _holdTime + _fadeTime;

        for (int i = 0; i < _strokes.Length; i++)
        {
            if (!_strokes[i].Active)
                continue;

            _strokes[i].Age += deltaTime;

            if (_strokes[i].Age >= totalTime)
            {
                _strokes[i].Active = false;
                _lines[i].enabled = false;
                continue;
            }

            DrawStroke(i);
        }
    }

    // 지금 나이에 맞춰 선의 길이(뻗는 정도), 물결, 불투명도를 정해 점을 다시 놓는다
    private void DrawStroke(int index)
    {
        Stroke stroke = _strokes[index];
        LineRenderer line = _lines[index];

        float grow = Mathf.Clamp01(stroke.Age / _growTime);
        grow = 1f - (1f - grow) * (1f - grow);   // 처음에 확 뻗고 끝에서 느려진다

        float fadeProgress = Mathf.Clamp01((stroke.Age - _growTime - _holdTime) / _fadeTime);
        float alpha = 1f - fadeProgress * fadeProgress;

        // 시간이 지날수록 물결이 잦아든다
        float calm = 1f - 0.6f * Mathf.Clamp01(stroke.Age / (_growTime + _holdTime + _fadeTime));
        float phase = stroke.Phase + stroke.Age * _waveSpeed;

        Vector3 side = Vector3.Cross(Vector3.up, stroke.Back);

        int count = Mathf.Max(2, _segments);
        line.positionCount = count;

        for (int i = 0; i < count; i++)
        {
            float s = i / (float)(count - 1);

            // 발쪽은 거의 곧게 붙어 있고 가운데부터 출렁이다 끝에서 조금 잦아든다
            float envelope = Mathf.SmoothStep(0f, 1f, s * 3f) * (1f - 0.5f * s);
            float wave = Mathf.Sin(s * _waveCount * Mathf.PI * 2f - phase);

            Vector3 point = stroke.Start + stroke.Back * (stroke.Length * grow * s)
                          + side * (_waveAmplitude * calm * envelope * wave);
            line.SetPosition(i, point);
        }

        line.widthMultiplier = _width;

        // 발쪽이 가장 진하고 끝으로 갈수록 투명해진다
        Color head = _color;
        head.a *= alpha;
        Color tail = _color;
        tail.a = 0f;

        line.startColor = head;
        line.endColor = tail;
    }

    // 두 발끝 자리(월드 좌표). 발끝 본이 있으면 그 자리, 발 본(발목)만 있으면 몸이 보는 방향으로 조금 민 자리, 없으면 몸 옆 좌우 자리
    private void GetFootAnchors(out Vector3 left, out Vector3 right)
    {
        Transform body = _motor.transform;
        Vector3 rightAxis = Flatten(body.right);

        if (!TryGetAnchor(_leftFoot, HumanBodyBones.LeftToes, HumanBodyBones.LeftFoot, out left))
            left = body.position - rightAxis * _fallbackFootSpacing;

        if (!TryGetAnchor(_rightFoot, HumanBodyBones.RightToes, HumanBodyBones.RightFoot, out right))
            right = body.position + rightAxis * _fallbackFootSpacing;
    }

    private bool TryGetAnchor(Transform slot, HumanBodyBones toes, HumanBodyBones foot, out Vector3 position)
    {
        Vector3 forward = Flatten(_motor.transform.forward) * _toeForwardOffset;

        // 직접 넣은 슬롯은 발목이라고 보고 발끝 쪽으로 민다 (발끝 본을 넣었다면 오프셋을 0으로 둔다)
        if (slot != null)
        {
            position = slot.position + forward;
            return true;
        }

        if (_animator != null && _animator.isHuman)
        {
            Transform toeBone = _animator.GetBoneTransform(toes);

            if (toeBone != null)
            {
                position = toeBone.position;
                return true;
            }

            Transform footBone = _animator.GetBoneTransform(foot);

            if (footBone != null)
            {
                position = footBone.position + forward;
                return true;
            }
        }

        position = Vector3.zero;
        return false;
    }

    // 발끝 자리를 바닥 높이로 눌러 가져온다 (선은 바닥에 눕는다)
    private void GetFootPoints(out Vector3 left, out Vector3 right)
    {
        float y = _motor.FeetPosition.y + _heightOffset;

        GetFootAnchors(out left, out right);
        left.y = y;
        right.y = y;
    }

    private static Vector3 Flatten(Vector3 vector)
    {
        vector.y = 0f;
        return vector.sqrMagnitude > 0.0001f ? vector.normalized : Vector3.forward;
    }
}
