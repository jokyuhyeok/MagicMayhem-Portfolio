using Unity.Cinemachine;
using UnityEngine;

// 스킬을 쓰는 동안만 켜지는 "스킬 샷" 카메라. 영화처럼 찍는 방식(SkillShot)을 스킬 도중에 바꿔 가며 연출한다.
//
//   샷은 스킬 단계의 이펙트 큐에 넣은 CameraShot 효과가 정한다. 효과가 발동하면 그 샷으로 바뀌고, 다음 CameraShot 효과가 올 때까지 유지된다.
//   CameraShot 효과가 하나도 없는 스킬은 카메라 연출 없이 평소 카메라를 쓴다. 첫 CameraShot 효과가 발동하는 순간부터 스킬 카메라가 켜진다.
//   이어지는 샷이 Orbit끼리면 끊기지 않고 계속 돈다 (같은 단계가 반복되어도 같다).
//   샷이 바뀔 때 BlendTime이 0이면 컷, 0보다 크면 이전 화면에서 부드럽게 넘어간다.
//
// 이 컴포넌트는 Skill 오브젝트에 붙이고, 스킬 전용 CinemachineCamera(Position/Rotation Control이 None)를 가리킨다.
// 평소 카메라보다 우선순위가 낮으면 전환되지 않으므로, 스킬 동안만 우선순위를 높이고 끝나면 원래대로 돌려놓는다.
// 카메라는 구도가 정한 자리에 가되, Shoulder 샷만 벽에 막히면 그 앞까지 당겨 온다 (그 밖에 가려진 것은 PlayerAOcclusionFade가 투명하게 만든다).
// 이 카메라가 플레이어 같은 움직이는 오브젝트의 자식이어도 같이 따라가지 않게, 시작할 때 부모에서 떼어 낸다.
// 평소 카메라처럼 흔들림과 FOV 연출이 이 카메라에도 나오게 하려면 같은 CinemachineImpulseListener와 GameFeelCameraExtension을 붙인다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Skill + 5)]
public class SkillCameraFocus : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CinemachineCamera _camera;
    [SerializeField] private PlayerASkill _skill;

    [Header("Cinemachine")]
    [Tooltip("스킬 동안의 우선순위. 평소 카메라(보통 10)보다 커야 화면이 넘어온다")]
    [SerializeField] private int _shotPriority = 20;

    [Header("Debug")]
    [Tooltip("샷이 바뀔 때마다 카메라 위치를 정한 값들을 Console에 남긴다")]
    [SerializeField] private bool _debugLog = false;

    [Header("Sky (스킬 중 하늘 어둡게)")]
    [Tooltip("하늘이 어두워지거나 돌아오는 데 걸리는 시간(초). 0이면 바로 바뀐다")]
    [SerializeField, Min(0f)] private float _skyFadeSeconds = 0.35f;

    private static readonly int s_skyDarkId = Shader.PropertyToID("_FeelSkyDark");
    private float _skyDark;                   // 하늘이 어두워진 정도 (0~1). 셰이더의 전역 값 _FeelSkyDark로 넘긴다

    private bool _active;
    private bool _yielded;                    // 화면을 양보한 상태: 이번 스킬이 끝날 때까지 스킬 카메라를 켜지 않는다
    private PrioritySettings _restPriority;   // 꺼져 있을 때의 우선순위

    private SkillShot _requestedShot;         // 이펙트가 바꿔 달라고 요청한 샷 (다음 Update에서 적용)
    private SkillShot _shot;                  // 지금 찍고 있는 샷
    private float _shotTime;                  // 샷이 시작된 뒤 지난 실제 시간
    private float _angle;                     // 지금 도는 각도 (Angle에서 시작해 AngleSpeed로 변한다)
    private Vector3 _axis;                    // 시전 순간 플레이어 -> 기준점 수평 방향
    private float _startPlayerY;              // 스킬 시작 때 플레이어 높이
    private Vector3 _shoulderForward;         // Shoulder 샷이 쓰는 (부드럽게 따라가는) 시선 방향
    private float _smoothY;                   // 늦게 따라붙는 플레이어 높이 (VerticalSmoothTime이 0보다 클 때)
    private float _smoothYVelocity;

    [Header("Obstacle (Shoulder 샷)")]
    [Tooltip("카메라가 이 레이어에 막히면 그 앞까지 당겨 온다 (벽 뒤로 빠져 화면이 가려지는 것을 막는다). 적이 막지 않게 지형 레이어만 고른다")]
    [SerializeField] private LayerMask _obstacleMask = 1;
    [Tooltip("막힘을 검사하는 구의 반지름(m)")]
    [SerializeField] private float _obstacleRadius = 0.3f;
    [Tooltip("막혔을 때 벽에서 떨어지는 거리(m)")]
    [SerializeField] private float _obstaclePadding = 0.15f;
    [Tooltip("막혀도 플레이어에게서 이만큼은 떨어진 자리에 둔다(m)")]
    [SerializeField] private float _obstacleMinDistance = 1.2f;

    [Tooltip("벽에서 풀려 원래 자리로 돌아갈 때 걸리는 시간(초). 당겨 올 때는 바로 당기고, 풀릴 때만 천천히 돌아와 모서리에서 덜컥거리지 않는다")]
    [SerializeField] private float _obstacleReleaseTime = 0.35f;

    [Header("Look Input (스킬 중 시점 돌리기)")]
    [Tooltip("스킬 연출 카메라가 도는 중에도 시점 입력(마우스/오른쪽 스틱)으로 카메라 뷰를 조금 돌릴 수 있게 한다. 연출 구도 위에 더해지고, 스킬이 끝나면 사라진다")]
    [SerializeField] private bool _allowLookInput = true;
    [Tooltip("시점 입력을 읽는 곳. 비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerInputHandler _inputHandler;
    [Tooltip("입력 민감도 배율. 평소 시점과 같은 입력 단위를 쓰므로 1이면 평소와 비슷하게 돈다")]
    [SerializeField, Min(0f)] private float _lookSensitivity = 1f;
    [Tooltip("연출 구도에서 좌우로 돌릴 수 있는 최대 각도(도)")]
    [SerializeField, Range(0f, 90f)] private float _lookYawLimit = 45f;
    [Tooltip("연출 구도에서 위아래로 돌릴 수 있는 최대 각도(도)")]
    [SerializeField, Range(0f, 60f)] private float _lookPitchLimit = 25f;

    private float _lookYaw;     // 입력으로 더해진 좌우 각도
    private float _lookPitch;   // 입력으로 더해진 위아래 각도 (+ = 아래를 본다, 평소 시점과 같은 부호)

    private bool _shoulderReady;
    private float _pullRatio = 1f;   // 원하는 거리 중 실제로 쓰는 비율 (1 = 막힘 없음)

    private float _blendElapsed;
    private float _blendTime;
    private Vector3 _fromPosition;
    private Quaternion _fromRotation;
    private float _fromFov;

    private void Awake()
    {
        if (_camera == null || _skill == null)
        {
            Debug.LogError("SkillCameraFocus에 CinemachineCamera, PlayerASkill을 연결해주세요.", this);
            enabled = false;
            return;
        }

        // 플레이어 같은 움직이는 오브젝트의 자식이면 스킬 중에 같이 움직여 고정 샷이 되지 않는다. 월드 위치를 유지한 채 떼어 낸다
        if (_camera.transform.parent != null)
            _camera.transform.SetParent(null, true);

        if (_inputHandler == null)
            _inputHandler = _skill.transform.root.GetComponentInChildren<PlayerInputHandler>(true);

        // 평소에는 꺼 둔다. 켜지는 순간 이 카메라가 화면을 넘겨받는다
        _restPriority = _camera.Priority;
        _camera.enabled = false;
    }

    private void OnEnable()
    {
        if (_skill != null)
            _skill.ShotRequested += OnShotRequested;
    }

    private void OnDisable()
    {
        if (_skill != null)
            _skill.ShotRequested -= OnShotRequested;

        _skyDark = 0f;
        Shader.SetGlobalFloat(s_skyDarkId, 0f);
        EndShot();
    }

    private void OnShotRequested(SkillShot shot)
    {
        _requestedShot = shot;
    }

    // 화면을 다른 카메라에 넘긴다 (캐릭터 교체: 스킬은 계속 진행되지만 화면은 새 캐릭터의 카메라를 본다).
    // 켜져 있던 스킬 카메라는 바로 끄고, 이번 스킬이 끝날 때까지 다시 켜지 않는다. 다음 스킬부터는 정상으로 돌아온다
    public void Yield()
    {
        _yielded = true;
        _requestedShot = null;
        EndShot();
    }

    // PlayerASkill(Skill 순서)이 시전을 시작한 뒤에 확인해서 같은 프레임에 첫 구도를 잡는다
    private void Update()
    {
        bool casting = _skill.TryGetFocusPoint(out Vector3 anchor);

        // 스킬이 끝나면 양보 상태를 푼다
        if (!casting)
            _yielded = false;

        UpdateSkyDark(casting && !_yielded && _skill.ActiveSkill != null && _skill.ActiveSkill.DarkenSky);

        if (_yielded)
            _requestedShot = null;

        if (casting && !_active && !_yielded)
            BeginShot(anchor);
        else if (!casting && _active)
            EndShot();

        if (!_active)
            return;

        if (_requestedShot != null)
            ApplyRequestedShot(anchor, true);

        if (_shot != null)
            UpdateShot(anchor);
    }

    // 하늘 어둡게 하는 스킬이면 전역 값을 서서히 올리고, 아니면 서서히 내린다 (실제 시간 기준이라 슬로우 중에도 일정하다)
    private void UpdateSkyDark(bool dark)
    {
        float target = dark ? 1f : 0f;

        if (Mathf.Approximately(_skyDark, target))
            return;

        _skyDark = _skyFadeSeconds <= 0f ? target : Mathf.MoveTowards(_skyDark, target, Time.unscaledDeltaTime / _skyFadeSeconds);
        Shader.SetGlobalFloat(s_skyDarkId, _skyDark);
    }

    // 첫 CameraShot 효과가 요청된 순간 스킬 카메라를 켠다. 요청이 없으면 켜지 않는다 (카메라 연출이 없는 스킬)
    private void BeginShot(Vector3 anchor)
    {
        if (_requestedShot == null)
            return;

        Vector3 player = _skill.FeetPosition;

        _axis = _skill.CastAxis;
        _startPlayerY = player.y;

        _shot = null;
        _shotTime = 0f;
        _lookYaw = 0f;
        _lookPitch = 0f;

        PrioritySettings live = _camera.Priority;
        live.Enabled = true;
        live.Value = _shotPriority;
        _camera.Priority = live;

        _camera.enabled = true;
        _active = true;

        if (_debugLog)
        {
            Debug.Log($"SkillCameraFocus: 플레이어 발 {player}, 오브젝트 위치 {_skill.transform.position}", this);
        }

        // 첫 샷은 블렌드 없이 바로 시작한다 (평소 카메라와의 전환은 Cinemachine Brain이 한다)
        ApplyRequestedShot(anchor, false);
    }

    // 요청된 샷으로 바꾼다
    private void ApplyRequestedShot(Vector3 anchor, bool blend)
    {
        SkillShot requested = _requestedShot;
        _requestedShot = null;

        ApplyShot(requested, anchor, blend);
    }

    private void ApplyShot(SkillShot next, Vector3 anchor, bool blend)
    {
        if (next == null)
            return;

        // Orbit끼리 이어질 때는 각도와 시간을 이어서 끊김 없이 계속 돈다
        bool continuing = _shot != null && _shot.Mode == SkillShotMode.Orbit && next.Mode == SkillShotMode.Orbit;
        bool shoulderContinuing = _shot != null && _shot.Mode == SkillShotMode.Shoulder && next.Mode == SkillShotMode.Shoulder;

        if (!shoulderContinuing)
        {
            _shoulderReady = false;
            _pullRatio = 1f;
        }

        if (!continuing)
        {
            _angle = next.Angle;
            _shotTime = 0f;
            _smoothY = _skill.FeetPosition.y;
            _smoothYVelocity = 0f;

            Transform cameraTransform = _camera.transform;
            _fromPosition = cameraTransform.position;
            _fromRotation = cameraTransform.rotation;
            _fromFov = _camera.Lens.FieldOfView;

            _blendTime = blend ? next.BlendTime : 0f;
            _blendElapsed = 0f;
        }
        else if (blend && next.BlendWhenContinuing && next.BlendTime > 0f)
        {
            // 각도와 시간은 이어서 돌리고, 거리/FOV 같은 구도 값만 지금 화면에서 새 구도로 부드럽게 넘어간다
            Transform cameraTransform = _camera.transform;
            _fromPosition = cameraTransform.position;
            _fromRotation = cameraTransform.rotation;
            _fromFov = _camera.Lens.FieldOfView;
            _blendTime = next.BlendTime;
            _blendElapsed = 0f;

            if (next.ResetAngleWhenContinuing)
                _angle = next.Angle;
        }

        _shot = next;

        if (_debugLog)
        {
            ComputePose(_shot, anchor, out Vector3 position, out _);
            //Debug.Log($"SkillCameraFocus: 샷 {_shot.Mode}{(continuing ? " (이어서)" : "")}, 카메라 목표 위치 {position}", this);
        }
    }

    private void UpdateShot(Vector3 anchor)
    {
        // 실제 시간으로 진행한다 (슬로우나 히트스톱 중에도 카메라 연출은 일정하게 흐른다)
        // 컷신 영상이 게임을 멈춰 두는 동안은 카메라 연출도 같이 멈춘다 (영상이 끝난 뒤 이어서 흐른다)
        float deltaTime = CutsceneVideoPlayer.IsPausingGame ? 0f : Time.unscaledDeltaTime;
        _shotTime += deltaTime;
        _angle += _shot.AngleSpeed * deltaTime;

        UpdateLookOffset(deltaTime);

        if (_shot.VerticalSmoothTime > 0f)
            _smoothY = Mathf.SmoothDamp(_smoothY, _skill.FeetPosition.y, ref _smoothYVelocity, _shot.VerticalSmoothTime, Mathf.Infinity, deltaTime);

        if (_shot.Mode == SkillShotMode.Shoulder || _shot.FollowTarget)
            UpdateShoulderForward(anchor, _shot.TurnSmoothTime, deltaTime);

        ComputePose(_shot, anchor, out Vector3 position, out Quaternion rotation, deltaTime);

        float fov = _shot.FovTime <= 0f
            ? _shot.FovEnd
            : Mathf.Lerp(_shot.FovStart, _shot.FovEnd, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_shotTime / _shot.FovTime)));

        if (_blendElapsed < _blendTime)
        {
            _blendElapsed += deltaTime;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_blendElapsed / _blendTime));

            position = Vector3.Lerp(_fromPosition, position, weight);
            rotation = Quaternion.Slerp(_fromRotation, rotation, weight);
            fov = Mathf.Lerp(_fromFov, fov, weight);
        }

        _camera.transform.SetPositionAndRotation(position, rotation);
        SetFov(fov);
    }

    // 지금 쓰는 스킬이 "스킬 중 시점 고정"이면 시점 입력으로 카메라를 돌리지 않는다
    private bool IsLookLocked => _skill.ActiveSkill != null && _skill.ActiveSkill.LockLookInput;

    // 시점 입력을 읽어 연출 구도에 더할 각도를 쌓는다 (마우스는 프레임 이동량, 스틱은 초당 회전량. 평소 시점과 같은 규칙)
    private void UpdateLookOffset(float deltaTime)
    {
        if (!_allowLookInput || _inputHandler == null || IsLookLocked)
            return;

        Vector2 input = _inputHandler.LookInput;

        if (input.sqrMagnitude <= 0f)
            return;

        float inputDeltaTime = _inputHandler.LookInputFromMouse ? 1f : deltaTime;

        _lookYaw = Mathf.Clamp(_lookYaw + input.x * inputDeltaTime * _lookSensitivity, -_lookYawLimit, _lookYawLimit);
        _lookPitch = Mathf.Clamp(_lookPitch + input.y * inputDeltaTime * _lookSensitivity, -_lookPitchLimit, _lookPitchLimit);
    }

    // 카메라 자리를 시선 지점 주위로 돌려 입력으로 더해진 각도만큼 뷰를 튼다 (시선 지점은 그대로 화면 중앙 근처에 남는다)
    private Vector3 ApplyLookOffset(Vector3 position, Vector3 look)
    {
        if (Mathf.Approximately(_lookYaw, 0f) && Mathf.Approximately(_lookPitch, 0f))
            return position;

        Vector3 arm = position - look;

        if (arm.sqrMagnitude < 0.0001f)
            return position;

        arm = Quaternion.AngleAxis(_lookYaw, Vector3.up) * arm;

        Vector3 right = Vector3.Cross(Vector3.up, -arm);

        if (right.sqrMagnitude > 0.0001f)
            arm = Quaternion.AngleAxis(_lookPitch, right.normalized) * arm;

        return look + arm;
    }

    // 플레이어에서 기준점을 향하는 수평 방향
    private Vector3 GetShoulderForward(Vector3 anchor)
    {
        Vector3 forward = anchor - _skill.FeetPosition;
        forward.y = 0f;
        return forward.sqrMagnitude < 0.0001f ? _axis : forward.normalized;
    }

    // Shoulder 샷의 시선 방향을 목표 방향으로 부드럽게 돌린다 (플레이어가 타겟 주위를 빠르게 돌아도 카메라가 휙 돌지 않게)
    private void UpdateShoulderForward(Vector3 anchor, float smoothTime, float deltaTime)
    {
        Vector3 target = GetShoulderForward(anchor);

        if (!_shoulderReady || smoothTime <= 0f)
        {
            _shoulderForward = target;
            _shoulderReady = true;
            return;
        }

        _shoulderForward = Vector3.Slerp(_shoulderForward, target, 1f - Mathf.Exp(-deltaTime / smoothTime)).normalized;
    }

    // 시선 기준점에서 원하는 카메라 자리까지 벽에 막히면 막힌 곳 앞까지 당겨 온다.
    // 당겨 올 때는 바로, 풀릴 때는 _obstacleReleaseTime에 걸쳐 천천히 돌아온다. deltaTime이 0이면 상태를 바꾸지 않고 계산만 한다
    private Vector3 PullInFromObstacles(Vector3 pivot, Vector3 desired, float deltaTime)
    {
        Vector3 offset = desired - pivot;
        float distance = offset.magnitude;

        if (_shot != null && _shot.IgnoreObstacles)
        {
            _pullRatio = 1f;
            return desired;
        }

        if (distance < 0.01f || _obstacleMask.value == 0)
            return desired;

        Vector3 direction = offset / distance;
        float targetRatio = 1f;

        if (Physics.SphereCast(pivot, _obstacleRadius, direction, out RaycastHit hit, distance, _obstacleMask, QueryTriggerInteraction.Ignore))
        {
            float pulled = Mathf.Max(hit.distance - _obstaclePadding, Mathf.Min(_obstacleMinDistance, distance));
            targetRatio = pulled / distance;
        }

        float ratio = targetRatio;

        if (deltaTime > 0f)
        {
            if (targetRatio < _pullRatio || _obstacleReleaseTime <= 0f)
                _pullRatio = targetRatio;
            else
                _pullRatio = Mathf.Lerp(_pullRatio, targetRatio, 1f - Mathf.Exp(-deltaTime / _obstacleReleaseTime));

            ratio = _pullRatio;
        }

        return pivot + direction * (distance * ratio);
    }

    // 샷 방식에 따라 이번 프레임 카메라의 목표 위치와 회전을 구한다
    private void ComputePose(SkillShot shot, Vector3 anchor, out Vector3 position, out Quaternion rotation, float deltaTime = 0f)
    {
        Vector3 player = _skill.FeetPosition;
        Vector3 look;

        if (shot.VerticalSmoothTime > 0f && shot.Mode != SkillShotMode.Orbit)
            player.y = _smoothY;

        // 샷 도중 구도 변화: 거리, 카메라 높이, 시선 높이가 시간에 따라 끝 값으로 간다
        float distance = shot.Distance;
        float cameraHeight = shot.CameraHeight;
        float lookHeight = 0f;
        float lookBias = shot.LookBias;
        float verticalFollow = shot.VerticalFollow;

        if (shot.UseMotion)
        {
            float motionT = Mathf.Clamp01(_shotTime / shot.MotionTime);
            float motion = shot.FastStart ? 1f - (1f - motionT) * (1f - motionT) : Mathf.SmoothStep(0f, 1f, motionT);

            if (shot.LookBiasEnd >= 0f)
                lookBias = Mathf.Lerp(shot.LookBias, shot.LookBiasEnd, motion);

            if (shot.VerticalFollowEnd >= 0f)
                verticalFollow = Mathf.Lerp(shot.VerticalFollow, shot.VerticalFollowEnd, motion);

            distance = Mathf.Lerp(shot.Distance, shot.DistanceEnd, motion);
            cameraHeight = Mathf.Lerp(shot.CameraHeight, shot.CameraHeightEnd, motion);
            lookHeight = Mathf.Lerp(shot.LookHeightStart, shot.LookHeightEnd, motion);
        }

        // 기준 방향: 기본은 시전 순간에 고정, FollowTarget이면 지금 플레이어 -> 타겟 방향
        Vector3 axis = shot.FollowTarget && _shoulderReady ? _shoulderForward : _axis;
        Vector3 pullPivot = player;   // 벽 당김의 시작점 (Shoulder는 자기 안에서 따로 당긴다)

        switch (shot.Mode)
        {
            case SkillShotMode.Face:
                // 플레이어 얼굴 앞(타겟 쪽)에서 옆으로 벌어진 자리
                look = player + Vector3.up * shot.PivotHeight;
                Vector3 faceDirection = Quaternion.AngleAxis(_angle, Vector3.up) * axis;

                position = look + faceDirection * distance + Vector3.up * cameraHeight;
                pullPivot = look;
                look += Vector3.up * lookHeight;
                break;

            case SkillShotMode.Shoulder:
                // 플레이어 오른쪽(또는 왼쪽) 어깨 뒤에서 기준점을 본다
                Vector3 forward = _shoulderReady ? _shoulderForward : GetShoulderForward(anchor);

                Vector3 right = Vector3.Cross(Vector3.up, forward);

                Vector3 pivot = player + Vector3.up * shot.PivotHeight;
                position = pivot + right * shot.SideOffset - forward * distance + Vector3.up * (cameraHeight - shot.CameraHeight);
                look = anchor + Vector3.up * lookHeight;
                // 입력으로 튼 자리가 벽에 걸리지 않게, 튼 뒤에 벽 당김을 한다
                position = ApplyLookOffset(position, look);
                position = PullInFromObstacles(pivot, position, deltaTime);
                break;

            default:
                // Orbit: 타겟과 플레이어 사이를 시선 지점으로 두고 그 주위를 돈다
                look = Vector3.Lerp(anchor, player, lookBias);
                look.y += (player.y - _startPlayerY) * verticalFollow;

                Vector3 orbitDirection = Quaternion.AngleAxis(_angle, Vector3.up) * -axis;

                position = look + orbitDirection * distance + Vector3.up * cameraHeight;
                pullPivot = look;
                look += Vector3.up * lookHeight;
                break;
        }

        if (shot.Mode != SkillShotMode.Shoulder)
        {
            position = ApplyLookOffset(position, look);
            // Face/Orbit도 건물 벽을 뚫지 않게 시선 지점에서 벽 앞까지 당긴다
            position = PullInFromObstacles(pullPivot, position, deltaTime);
        }

        Vector3 toLook = look - position;
        rotation = toLook.sqrMagnitude < 0.0001f
            ? _camera.transform.rotation
            : Quaternion.LookRotation(toLook, Vector3.up);

        if (shot.ShakeStrength > 0f)
            rotation *= GetShake(shot);
    }

    // 샷 시간에 따라 부드럽게 변하는 노이즈로 만든 아주 작은 회전 (잔떨림)
    private Quaternion GetShake(SkillShot shot)
    {
        float t = _shotTime * shot.ShakeSpeed;
        float pitch = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f;
        float yaw = (Mathf.PerlinNoise(t, 5.71f) - 0.5f) * 2f;
        float roll = (Mathf.PerlinNoise(t, 9.13f) - 0.5f) * 2f;

        return Quaternion.Euler(pitch * shot.ShakeStrength, yaw * shot.ShakeStrength, roll * shot.ShakeStrength * 0.5f);
    }

    private void EndShot()
    {
        if (!_active)
            return;

        _active = false;
        _shot = null;
        _requestedShot = null;
        _lookYaw = 0f;
        _lookPitch = 0f;

        if (_camera != null)
        {
            _camera.Priority = _restPriority;
            _camera.enabled = false;
        }
    }

    private void SetFov(float fov)
    {
        LensSettings lens = _camera.Lens;
        lens.FieldOfView = fov;
        _camera.Lens = lens;
    }
}
