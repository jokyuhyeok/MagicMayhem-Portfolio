using UnityEngine;

// PlayerBSkill의 입력·명중·컷씬 이벤트 처리 (파일만 나눔. 본체·필드는 PlayerBSkill.cs)
public partial class PlayerBSkill
{
    // ---------------- 이벤트 ---------------------------------------------------------

    private void HandleSkillPressed()
    {
        _skillRequested = true;
    }

    // 시전 중에 누른 공격만 기억한다 (입력 대기 조각용). 평소 좌클릭은 일반 공격이 맡는다
    // 콤보 예약이 있었다면 취소한다 (같은 프레임에 누른 스킬 키도)
    private void HandleAttackPressed()
    {
        if (!IsRunning) return;

        _attackPressed = true;
        _skillRequested = false;
        _combo.CancelQueue();
    }

    // 회피 입력은 콤보 예약을 취소한다 (같은 프레임에 누른 스킬 키, 공격 중에 눌러 둔 스킬도)
    private void HandleDodgePressed()
    {
        _skillRequested = false;
        _bufferedUntil = -1f;
        _combo?.CancelQueue();
    }

    // 조각의 범위 타격을 친 순간 (도우미가 알려 준다 → 밖으로 전한다)
    private void HandleAreaHitPlayed()
    {
        AreaHitPlayed?.Invoke();
    }

    // 칼이 적을 맞혔을 때: 타격 연출은 조각 재생 도우미가 낸다
    private void HandleHit(DamageInfo info)
    {
        if (!IsRunning) return;

        _pieces.HandleHit(info);
    }

    // 컷씬이 화면을 덮었을 때: 보이지 않는 사이 카메라를 영상 끝 구도로 옮겨 둔다 (평소 카메라에서 넘어가는 모습은 가려진다)
    // 카메라는 마무리 조각 동안 그 자리에 있다가, 스킬이 끝나면 평소 카메라로 돌아간다
    private void HandleCutsceneCovered()
    {
        PlayerBSkillCutsceneData data = Data.Cutscene;

        if (!data.UseEndCamera || _cameraFocus == null) return;

        PlaceForEndCamera(data.EndTargetDistance);

        // B 기준 고정 자리 (B 몸 방향 기준 오른쪽·위·앞). 보는 곳도 B 기준 한 점
        Vector3 position = transform.TransformPoint(data.EndCameraOffset);
        Vector3 look = transform.TransformPoint(data.EndLookOffset);
        _cameraFocus.HoldPose(position, Quaternion.LookRotation(look - position, Vector3.up), data.EndFov);
    }

    // 컷씬의 피해 시점: B 앞쪽 부채꼴 안의 적 모두를 조건 없이 (벽도 막지 않는다). 맞은 적마다 몸 가운데에 이펙트
    private void HandleCutsceneDamage()
    {
        PlayerBSkillCutsceneData data = Data.Cutscene;

        Vector3 front = PlayerBSector.GetDirection(transform, 0f); // B 정면 = 0도 (시전할 때 타겟 쪽을 봤다)
        PlayerBSkillAreaDamage.HitSector(transform.position, front, data.Range, data.Angle, data.Damage * _damageScale, data.ElementAmount, 0, transform, _cutsceneHits);

        if (!string.IsNullOrEmpty(data.HitSound)) AudioManager.Play(data.HitSound, transform.position);

        for (int i = 0; i < _cutsceneHits.Count; i++)
        {
            Quaternion rotation = Quaternion.LookRotation(front, Vector3.up);
            PlayerBEffectCue.SpawnOnce(data.HitEffect, _cutsceneHits[i], rotation, data.HitEffectScale, data.HitEffectLifetime);
        }

        if (data.HitFeel != null) GameFeel.Play(data.HitFeel);

        // 고정 구도는 유지 시간(EndCameraHold)과 피해 연출(히트스톱 멈춤 + 풀림, 흔들림) 중 긴 쪽이 끝난 뒤에 푼다
        // (흔들림을 짧게 해도 구도가 바로 풀리지 않게 따로 정한다)
        if (data.UseEndCamera) _endCameraRelease = Time.unscaledTime + Mathf.Max(data.EndCameraHold, GetFeelLength(data.HitFeel));
    }

    // 영상에 가려진 사이 B를 타겟에서 distance만큼 떨어진 자리로 옮기고 타겟을 보게 한다 (끝 구도에서 적이 늘 같은 화면 자리에 오게)
    // 타겟이 없거나 distance가 0이면 그대로 둔다
    private void PlaceForEndCamera(float distance)
    {
        if (distance <= 0f || !_move.HasTarget) return;

        Vector3 away = transform.position - _move.Center;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f) away = -transform.forward;

        away.y = 0f;
        away.Normalize();

        Vector3 body = _move.Center + away * distance;
        body.y = transform.position.y;

        CharacterController controller = _motor.GetComponent<CharacterController>();
        float feetOffset = controller != null ? controller.center.y - controller.height * 0.5f : 0f;

        _motor.TeleportFeet(body + Vector3.up * feetOffset);
        transform.rotation = Quaternion.LookRotation(-away, Vector3.up);
    }

    // 연출이 끝나기까지의 시간(초): 히트스톱(멈춤 + 풀림)과 흔들림 중 긴 쪽
    private static float GetFeelLength(GameFeelProfile feel)
    {
        if (feel == null) return 0f;

        return Mathf.Max(feel.TimeDuration + feel.TimeBlendOut, feel.ShakeDuration);
    }

    // 컷씬 끝 고정 구도 풀기: 영상이 끝났고, 피해 연출도 다 끝났으면 평소 카메라로 돌려보낸다
    private void UpdateEndCamera()
    {
        if (_endCameraRelease < 0f || _cutscene.IsPlaying || Time.unscaledTime < _endCameraRelease) return;

        _endCameraRelease = -1f;

        // 그사이 다른 스킬이 카메라를 가져갔으면 건드리지 않는다
        if (_cameraFocus != null && _cameraFocus.IsHoldingPose) _cameraFocus.EndSkill();
    }
}
