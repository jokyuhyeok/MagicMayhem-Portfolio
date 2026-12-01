using Unity.Cinemachine;
using UnityEngine;

// 스킬 동안만 켜지는 스킬 카메라 1대 (A의 SkillCameraFocus와 같은 계산, 같은 규칙)
// 샷 값은 A와 같은 형식(SkillShot)이라 A 연출 값을 그대로 옮겨 쓸 수 있다
// 1. 시전 (BeginSkill) : 축 (시전 순간 B -> 스킬 중심)과 시작 높이를 기억한다. 카메라는 아직 켜지 않는다
// 2. 첫 샷 요청 (RequestShot) : 카메라를 켜고 우선 순위를 올린다 -> 평소 카메라에서 Brain이 블렌드한다 (0.4초)
//    다음 요청부터는 지금 화면에서 새 샷으로 BlendTime 동안 섞는다 (Orbit끼리는 끊지 않고 계속 돈다)
// 3. 매 프레임 : 샷 방식(Face/ Orbit / Shoulder)대로 위치, 회전, FOV를 계산해서 옮긴다 (실제 시간 -> 시간정지 때도 움직인다)
// 4. 끝 (EndSkill) : 우선 순위를 내리고 끈다 (Brain이 평소 카메라로 블렌드
// 샷 요청이 한 번도 없는 스킬은 평소 카메라 그대로다
// (B 전용) 샷 칸의 FastStart를 켜면 넘어가기가 가장 빠르게 출발해 도착할수록 느려진다 (Ease-Out)
// (B 전용) 샷 칸의 FromCastPosition을 켜면 B 대신 시전한 순간 B 자리를 기준으로 찍는다 (순간이동해도 카메라가 끌려가지 않는다)
// (B 전용) 샷 칸의 UseBlendCurve를 켜면 넘어가는 빠르기를 곡선으로 정하고, 첫 샷이어도 지금 화면 자리에서 출발한다
// 스킬 중 시점 입력·벽 당김·땅 막기는 PlayerBSkillCameraFocus.Look, 샷 위치·넘어가기 곡선 계산은 PlayerBShotMath
// 교체로 화면을 넘길 때에는 Yield (이번 스킬이 끝날 때까지 다시 켜지 않는다)
[DefaultExecutionOrder(PlayerBExecutionOrder.SkillCamera)]
public partial class PlayerBSkillCameraFocus : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CinemachineCamera _camera;  // 스킬 전용 카메라 (Position·Rotation Control 없음)
    [SerializeField] private CharacterController _body;  // B 몸. 발 위치를 구한다 (비어 있으면 같은 오브젝트에서 찾는다)

    [Header("Cinemachine")]
    [Tooltip("스킬 동안의 우선순위. 평소 카메라(10)보다 커야 화면이 넘어온다 (A와 같은 20)")]
    [SerializeField] private int _shotPriority = 20;

    private PrioritySettings _restPriority; // 꺼져 있을 때의 우선순위
    private bool _casting;                  // 스킬 진행 중인가 (BeginSkill ~ EndSkill)
    private bool _active;                   // 카메라가 켜져 화면을 찍고 있나
    private bool _holdingPose;   // HoldPose로 세워 둔 고정 구도인가
    private bool _yielded;                  // 화면을 넘겼나 (이번 스킬 동안 다시 켜지 않는다)

    private SkillShot _shot;       // 지금 찍는 샷
    private float _shotTime;       // 샷이 시작된 뒤 흐른 실제 시간 (FOV 변화용)
    private float _angle;          // 지금 각도 (Angle에서 시작해 AngleSpeed로 돈다)
    private Vector3 _axis;         // 시전 순간 B → 스킬 중심 수평 방향 (스킬 동안 고정)
    private Vector3 _anchor;       // 스킬 중심 (타겟). 스킬이 매 프레임 알려준다
    private float _startFeetY;     // 시전 순간 발 높이 (Orbit의 위아래 따라가기 기준)

    private float _blendTime;         // 이전 샷에서 넘어오는 시간
    private float _blendElapsed;      // 넘어오기 시작한 뒤 흐른 시간
    private Vector3 _fromPosition;    // 넘어오기 시작할 때의 카메라 위치
    private Quaternion _fromRotation; // 넘어오기 시작할 때의 카메라 회전
    private float _fromFov;           // 넘어오기 시작할 때의 FOV
    private float _startSlope;        // 넘어가기 첫 기울기 (0 = 천천히 출발, 3 = 가장 빠르게 출발)
    private bool _fastStart;          // 이번 넘어가기를 빠르게 출발할지 (시선도 같은 곡선으로 따라간다)

    private AnimationCurve _blendCurve; // 이번 넘어가기의 빠르기 곡선 (null = 기본 곡선)
    private bool _useCastPosition;      // 지금 샷이 B 대신 시전한 순간 B 자리를 기준으로 찍나
    private Vector3 _castFeet;          // 시전한 순간 B 발 자리
    private Vector3 _shoulderForward;   // Shoulder·FollowTarget 샷이 쓰는 (부드럽게 따라가는) B → 중심 방향
    private bool _shoulderReady;        // _shoulderForward가 이번 샷에서 정해졌나

    // B 발 위치 (A 샷 값의 높이는 발 기준이다)
    private Vector3 FeetPosition => GetFeet(_body.transform.position);

    // 샷을 계산할 기준 발 위치: 보통은 B 발, 시전 자리 기준 샷이면 시전한 순간의 발
    private Vector3 PoseFeet => _useCastPosition ? _castFeet : FeetPosition;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_body == null) _body = GetComponent<CharacterController>();

        if (_camera == null || _body == null)
        {
            Debug.LogError("PlayerBSkillCameraFocus에 스킬 카메라(CinemachineCamera)와 B 몸(CharacterController)을 연결해주세요.", this);
            enabled = false;
            return;
        }

        // 움직이는 오브젝트의 자식이면 같이 끌려가 샷이 흔들린다. 월드 위치 그대로 떼어 낸다 (A와 같음)
        if (_camera.transform.parent != null) _camera.transform.SetParent(null, true);

        if (_inputHandler == null) _inputHandler = transform.root.GetComponentInChildren<PlayerBInputHandler>(true);

        _restPriority = _camera.Priority;
        _camera.enabled = false; // 평소엔 꺼 둔다. 켜지는 순간 화면을 넘겨받는다
    }

    private void OnDisable()
    {
        _casting = false;
        _yielded = false;
        Deactivate();
    }

    private void Update()
    {
        if (!_active || _shot == null) return;

        UpdateShot();
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 시전 시작: 축과 시작 높이를 기억한다 (카메라는 첫 샷 요청 때 켠다)
    public void BeginSkill(Vector3 anchor)
    {
        Vector3 feet = FeetPosition;

        _casting = true;
        _yielded = false;
        _anchor = anchor;
        _startFeetY = feet.y;
        _castFeet = feet;

        Vector3 axis = anchor - feet;
        axis.y = 0f;

        if (axis.sqrMagnitude < 0.0001f)
        {
            axis = _body.transform.forward;
            axis.y = 0f;
        }

        _axis = axis.normalized;
    }

    // 스킬 중심이 움직이면(타겟 이동) 매 프레임 알려준다
    public void SetAnchor(Vector3 anchor)
    {
        _anchor = anchor;
    }

    // 이 샷으로 찍는다 (A와 같은 기본 샷: 폭발 샷 등). 첫 요청이면 카메라를 켠다 (평소 카메라와의 전환은 Brain이 섞는다)
    public void RequestShot(SkillShot shot)
    {
        if (!_casting || _yielded || shot == null) return;

        bool first = !_active;

        if (first) Activate();

        SetShotOptions(false, null);
        ApplyShot(shot, !first, false);
    }

    // 조각의 카메라 칸대로 찍는다 (B 전용 옵션 포함)
    // 빠르기 곡선을 쓰면 첫 샷이어도 지금 화면 자리에서 출발해 그 곡선으로 옮겨 간다 (Brain 기본 0.4초 대신)
    public void RequestShot(PlayerBCameraShotCue cue)
    {
        if (!_casting || _yielded || cue == null || cue.CameraShot == null) return;

        bool first = !_active;

        if (first) Activate();

        AnimationCurve curve = cue.UseBlendCurve ? cue.BlendCurve : null;
        SetShotOptions(cue.FromCastPosition, curve);

        bool blend = !first;

        if (first && curve != null)
        {
            CopyScreenCamera();
            blend = true;
        }

        ApplyShot(cue.CameraShot, blend, cue.FastStart);
    }

    // 스킬이 끝나거나 끊겼을 때: 끄면 Brain이 평소 카메라로 돌려보낸다
    // HoldPose로 세워 둔 고정 구도를 지금도 쓰고 있나 (다른 스킬이 카메라를 가져가면 false)
    public bool IsHoldingPose => _holdingPose;

    // 정한 자리·방향·FOV에 카메라를 그대로 세워 둔다 (샷 계산 없음. R 컷씬 끝: 영상 마지막 장면과 겹치는 고정 구도)
    // 끄려면 EndSkill
    public void HoldPose(Vector3 position, Quaternion rotation, float fieldOfView)
    {
        _casting = true;
        _yielded = false;
        Activate();

        _camera.transform.SetPositionAndRotation(position, rotation);

        LensSettings lens = _camera.Lens;
        lens.FieldOfView = fieldOfView;
        _camera.Lens = lens;
        _holdingPose = true;
    }

    public void EndSkill()
    {
        _casting = false;
        _yielded = false;
        Deactivate();
    }

    // 화면을 다른 캐릭터에 넘긴다 (교체). 이번 스킬이 끝날 때까지 다시 켜지 않는다
    public void Yield()
    {
        _yielded = true;
        Deactivate();
    }
}
