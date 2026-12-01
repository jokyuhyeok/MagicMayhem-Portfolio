using Unity.Cinemachine;
using UnityEngine;

// PlayerBSkillCameraFocus의 샷 계산·섞기 (파일만 나눔. 본체·필드는 PlayerBSkillCameraFocus.cs)
public partial class PlayerBSkillCameraFocus
{
    // --------------------- 내부 처리 ---------------------------------------------------

    private void Activate()
    {
        PrioritySettings live = _camera.Priority;
        live.Enabled = true;
        live.Value = _shotPriority;
        _camera.Priority = live;

        _camera.enabled = true;
        _active = true;
        _holdingPose = false;
        _shot = null;
        _lookYaw = 0f;
        _lookPitch = 0f;
    }

    private void Deactivate()
    {
        if (!_active) return;

        _active = false;
        _holdingPose = false;
        _shot = null;
        SetShotOptions(false, null);

        if (_camera == null) return;

        _camera.Priority = _restPriority;
        _camera.enabled = false;
    }

    // (B 전용) 샷 옵션: 시전 자리 기준·빠르기 곡선
    private void SetShotOptions(bool useCastPosition, AnimationCurve blendCurve)
    {
        _useCastPosition = useCastPosition;
        _blendCurve = blendCurve;
    }

    // 스킬 카메라를 지금 화면을 찍는 카메라와 같은 자리·각도·FOV로 맞춘다 (첫 샷을 우리 곡선으로 옮겨 갈 때 출발점)
    private void CopyScreenCamera()
    {
        CinemachineBrain brain = CinemachineCore.FindPotentialTargetBrain(_camera);

        if (brain == null || brain.OutputCamera == null) return;

        Camera screen = brain.OutputCamera;
        _camera.transform.SetPositionAndRotation(screen.transform.position, screen.transform.rotation);

        LensSettings lens = _camera.Lens;
        lens.FieldOfView = screen.fieldOfView;
        _camera.Lens = lens;
    }

    // 새 샷으로 바꾼다. blend = 지금 화면에서 섞어 넘어올지 (첫 샷은 Brain이 섞으므로 false, 빠르기 곡선을 쓰면 true)
    private void ApplyShot(SkillShot next, bool blend, bool fastStart)
    {
        // Orbit끼리 이어지고 구도(거리·높이·시선)가 같으면 각도·시간을 이어서 끊김 없이 계속 돈다
        // 구도가 다르면 지금 화면에서 섞어 넘어간다 (거리만 다른 Orbit으로 바꿀 때 한 프레임에 튀지 않게)
        bool continuing = _shot != null && _shot.Mode == SkillShotMode.Orbit && next.Mode == SkillShotMode.Orbit
            && Mathf.Approximately(_shot.Distance, next.Distance)
            && Mathf.Approximately(_shot.CameraHeight, next.CameraHeight)
            && Mathf.Approximately(_shot.LookBias, next.LookBias);

        // Shoulder끼리 이어질 때만 부드럽게 따라가던 방향을 이어 쓴다 (A와 같음)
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

            Transform cameraTransform = _camera.transform;
            _fromPosition = cameraTransform.position;
            _fromRotation = cameraTransform.rotation;
            _fromFov = _camera.Lens.FieldOfView;

            _blendTime = blend ? next.BlendTime : 0f;
            _blendElapsed = 0f;

            // 빠르게 출발: 첫 기울기를 가장 크게(3) → 곡선이 1 - (1 - t)^3 이 된다 (처음 20% 시간에 절반쯤 감)
            _fastStart = fastStart;
            _startSlope = fastStart ? 3f : 0f;
        }

        _shot = next;
    }

    // 실제 시간으로 진행한다 (시간정지·슬로·히트스톱 중에도 카메라 연출은 일정하게 흐른다)
    private void UpdateShot()
    {
        float deltaTime = Time.unscaledDeltaTime;
        _shotTime += deltaTime;
        _angle += _shot.AngleSpeed * deltaTime;

        if (_shot.Mode == SkillShotMode.Shoulder || _shot.FollowTarget) UpdateShoulderForward(_shot.TurnSmoothTime, deltaTime);

        UpdateLookOffset(deltaTime);
        ComputePose(_shot, out Vector3 position, out Quaternion rotation, deltaTime);

        // FOV: 시작값 → 끝값으로 FovTime 동안 부드럽게
        float fov = _shot.FovTime <= 0f
            ? _shot.FovEnd
            : Mathf.Lerp(_shot.FovStart, _shot.FovEnd, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_shotTime / _shot.FovTime)));

        // 이전 샷에서 넘어오는 중이면 섞는다
        if (_blendElapsed < _blendTime)
        {
            _blendElapsed += deltaTime;
            float progress = Mathf.Clamp01(_blendElapsed / _blendTime);
            float weight = PlayerBShotMath.BlendWeight(progress, _startSlope);
            // 시선: 보통은 천천히 돌기 시작한다 (화면이 휙 돌지 않게). 빠르게 출발이면 위치와 같이 움직인다
            float lookWeight = _fastStart ? weight : Mathf.SmoothStep(0f, 1f, progress);

            // 빠르기 곡선을 정했으면 위치·시선 모두 그 곡선대로
            if (_blendCurve != null)
            {
                weight = Mathf.Clamp01(_blendCurve.Evaluate(progress));
                lookWeight = weight;
            }

            position = Vector3.Lerp(_fromPosition, position, weight);
            rotation = Quaternion.Slerp(_fromRotation, rotation, lookWeight);
            fov = Mathf.Lerp(_fromFov, fov, weight);
        }

        _camera.transform.SetPositionAndRotation(position, rotation);

        LensSettings lens = _camera.Lens;
        lens.FieldOfView = fov;
        _camera.Lens = lens;
    }

    // 샷 방식에 따라 이번 프레임 카메라의 목표 위치와 회전을 구한다 (계산은 PlayerBShotMath) + 시점 입력·벽·땅
    // deltaTime = 이번 프레임 시간 (0이면 벽 당김 상태를 바꾸지 않고 계산만 한다)
    private void ComputePose(SkillShot shot, out Vector3 position, out Quaternion rotation, float deltaTime)
    {
        PlayerBShotMath.ComputePose(shot, PoseFeet, _anchor, GetShotAxis(shot), _angle, _startFeetY, _camera.transform.rotation, _shotTime,
            out position, out rotation, out Vector3 look);

        ApplyLookAndObstacle(shot, look, deltaTime, ref position, ref rotation);
    }

    // 샷의 기준 방향 (A와 같은 규칙): Shoulder·FollowTarget이면 지금 B → 중심 방향을 부드럽게 따라간 방향, 아니면 시전 순간 축
    private Vector3 GetShotAxis(SkillShot shot)
    {
        if (shot.Mode != SkillShotMode.Shoulder && !shot.FollowTarget) return _axis;

        return _shoulderReady ? _shoulderForward : GetShoulderForward();
    }

    // B에서 중심을 향하는 수평 방향 (겹치면 시전 순간 축)
    private Vector3 GetShoulderForward()
    {
        Vector3 forward = _anchor - PoseFeet;
        forward.y = 0f;
        return forward.sqrMagnitude < 0.0001f ? _axis : forward.normalized;
    }

    // 기준 방향을 지금 B → 중심 방향으로 TurnSmoothTime에 걸쳐 돌린다 (B가 적 주위로 순간이동해도 카메라가 휙 돌지 않게, A와 같음)
    private void UpdateShoulderForward(float smoothTime, float deltaTime)
    {
        Vector3 target = GetShoulderForward();

        if (!_shoulderReady || smoothTime <= 0f)
        {
            _shoulderForward = target;
            _shoulderReady = true;
            return;
        }

        _shoulderForward = Vector3.Slerp(_shoulderForward, target, 1f - Mathf.Exp(-deltaTime / smoothTime)).normalized;
    }

    // 몸 기준점 자리에서의 발 위치
    private Vector3 GetFeet(Vector3 bodyPosition)
    {
        return bodyPosition + _body.center + Vector3.down * (_body.height * 0.5f);
    }
}
