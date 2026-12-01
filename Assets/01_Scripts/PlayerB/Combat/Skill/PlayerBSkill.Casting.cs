using UnityEngine;

// PlayerBSkill의 시전·진행·끝 (파일만 나눔. 본체·필드는 PlayerBSkill.cs)
public partial class PlayerBSkill
{
    // ---------------- 시전 ---------------------------------------------------------

    private void BeginSkill()
    {
        // 다른 스킬이 진행 중이면 버린다 (같은 종류라 사용권 심판이 허락해 버리므로 여기서 막는다)
        if (ActionOwner.CurrentAction == PlayerBActionType.Skill) return;

        // 사용권을 못 얻으면 입력을 버린다 (공격 중이면 팀 합의로 항상 거절, 회피·피격 중이면 우선순위로 거절)
        if (!TryAcquire()) return;

        // 이번 시전의 데이터: 강화 스킬 데이터가 있으면 그것으로 통째로 바꾼다 (모션·이펙트·검기·판정)
        // 쿨타임·충전·피해 배율·폭발 불은 원래 데이터(_skill)의 강화 칸 값을 쓴다
        _cast = _skill.GetCastData(_enhance);

        // 이 스킬의 보호를 사용권 심판에 알린다 (슈퍼아머, 회피 취소)
        ActionOwner.SetSkillProtection(_cast.SuperArmor, _cast.CanDodgeCancel);

        // 충전 1개를 쓰고, 이번에 재생할 콤보 묶음을 정한다
        _charges.Use(CurrentCooldown);
        _cast.GetComboRange(_combo.Begin(), out _firstPiece, out int count);
        _lastPiece = _firstPiece + count - 1;

        _damageScale = CommonStatManager.Apply(CommonStat.SkillPower, _skill.GetDamageScale(_enhance)); // 스킬 피해 증강: 칼·범위·검기·후속타가 모두 이 배율을 받는다
        _pieces.DamageScale = _damageScale;
        _cues.DamageScale = _damageScale;

        _explosion.Reset(_cast);
        _mirrorClones.Reset(_cast);
        _attackPressed = false;
        SetCastingInvincible(true);

        // 누르던 방향을 먼저 본다 (잠금 전에 읽어야 입력이 남아 있다)
        TurnToInputDirection();

        // 공중이면 먼저 바로 아래로 내리꽂는다. 착지 팡 뒤 UpdateCasting이 StartCasting을 부른다
        if (!_motor.IsGroundedStable)
        {
            Run(); // 이동·점프 잠금 (사용권은 이미 스킬: 스킬 데이터의 보호가 적용된다)
            _motor.StopRootMotion();
            _airStart.Begin();
            return;
        }

        StartCasting();
    }

    // 실제 시전: 타겟(중심점)을 정하고 컷씬 또는 첫 조각
    private void StartCasting()
    {
        // 정해 준 대상이 있으면 그 적 (사거리 무시), 없으면 휠 고정 대상 → (최근에 때린 적) → 가까운 적
        ITargetable locked = _lockOn != null ? _lockOn.Current : null;
        float range = _cast.TargetRange;

        if (_castTarget != null && _castTarget.IsTargetable)
        {
            locked = _castTarget;
            range = CastTargetRange;
        }

        // 고정한 적이 없으면 최근에 때린 적 (데이터에서 시간을 정한 스킬만. 0이면 null)
        ITargetable recent = PlayerBRecentTarget.Get(_cast.RecentTargetTime);

        _move.ChooseCenter(range, _cast.NoTargetDistance, locked, recent);
        _castTarget = null;

        // 적이 없으면 이번 한 번으로 남은 충전을 모두 쓴다 (Q 이동기 남용 방지. 콤보 예약도 버린다)
        _noTargetCast = _cast.NoTargetUsesAllCharges && !_move.HasTarget;

        if (_noTargetCast)
        {
            _charges.UseAll(CurrentCooldown);
            _combo.CancelQueue();
        }

        Run(); // 시간 0, 이동·점프 잠금
        SkillStarted?.Invoke(this);

        // 컷씬 스킬(R): 컷씬이 끝나면 UpdateCasting이 첫 조각을 시작한다
        if (_cast.Cutscene.Use)
        {
            _motor.StopRootMotion();
            _cutscene.Begin(_cast.Cutscene);
            return;
        }

        StartPieces();
    }

    // 스킬 카메라를 켜고 이번 묶음의 첫 조각
    private void StartPieces()
    {
        // 컷씬 스킬: 고정 구도는 피해 연출이 끝나면 UpdateEndCamera가 푼다 (피해가 없었으면 지금 푼다)
        // 마무리 조각에서는 스킬 카메라를 켜지 않는다
        if (_cameraFocus != null)
        {
            if (!_cast.Cutscene.Use) _cameraFocus.BeginSkill(_move.Center);
            else if (_endCameraRelease < 0f) _cameraFocus.EndSkill();
        }

        PlayPiece(_firstPiece);
    }

    // ---------------- 진행 ---------------------------------------------------------

    private void UpdateCasting()
    {
        // 공중 시전: 착지 팡과 대기가 끝나면 그때 시작
        if (_airStart.IsActive)
        {
            if (_airStart.Tick(PlayerTime.DeltaTime)) StartCasting();
            return;
        }

        // 컷씬: 게임 시간이 멈춰 있으므로 실제 시간으로 센다. 끝나면 마무리 모션
        if (_cutscene.IsPlaying)
        {
            if (_cutscene.Tick(Time.unscaledDeltaTime)) StartPieces();
            return;
        }

        Tick();
        float progress = _pieces.Tick(Elapsed);
        PlayerBMotionPiece piece = _cast.Pieces[_pieceIndex];

        if (_cameraFocus != null) _cameraFocus.SetAnchor(_move.Center);

        // 움직임 먼저: 순간이동한 프레임에 같은 시점의 검기가 도착 자리에서 나가게
        _move.UpdatePiece(piece, progress);
        _cues.Update(piece, progress);
        _followUps.UpdatePiece(piece, progress, _damageScale);
        _pathEffects.UpdatePiece(progress);
        _explosion.Update(_pieceIndex, progress, _damageScale, _skill.GetExplosionElement(_enhance));
        _mirrorClones.Update(_pieceIndex, _move.Center, PlayerTime.DeltaTime);

        bool hasNext = _pieceIndex < _lastPiece;

        // 공격 입력 대기 조각: 모션이 끝 지점(ClipEnd)에 닿은 뒤 자세를 유지하며 기다린다
        // 그 전에 눌렀어도 기억해 뒀다가 끝 지점에서 바로 다음 조각으로 (막는 자세는 끝까지 보여 준다)
        if (piece.WaitForAttack && _attackPressed && progress >= piece.ClipEnd && hasNext)
        {
            _attackPressed = false;
            PlayPiece(_pieceIndex + 1);
            return;
        }

        // 콤보 예약이 있으면 마지막 조각의 끝 자세를 건너뛰고 바로 다음 묶음으로 (연타감. 후속 피해는 이어서 나간다)
        // 적 없이 쓴 시전(이동기)도 끝 자세를 기다리지 않고 바로 끝낸다 (11/24: 빠른 이동 느낌)
        if ((_combo.HasQueued || _noTargetCast) && !hasNext && _pieces.IsHolding)
        {
            EndSkill(true);
            return;
        }

        if (!_pieces.IsAtEnd) return;

        // 공격 입력 대기 조각을 끝까지 안 눌렀으면 남은 조각 없이 끝낸다
        if (piece.WaitForAttack)
        {
            EndSkill(false);
            return;
        }

        // 끝 지점: 이번 묶음에 다음 조각이 있으면 넘기고, 없으면 끝낸다
        if (hasNext) PlayPiece(_pieceIndex + 1);
        else EndSkill(true);
    }

    private void PlayPiece(int pieceIndex)
    {
        _pieceIndex = pieceIndex;
        PlayerBMotionPiece piece = _cast.Pieces[pieceIndex];

        _pieces.Play(piece, Elapsed); // 애니메이션, 루트모션 켜기/끄기
        if (_swordGrip != null) _swordGrip.SetSheathe(piece.SheatheGrip); // 납도 칼 잡기 켜기/끄기
        _move.BeginPiece(piece);      // 몸 방향, 코드 이동 출발점
        _cues.BeginPiece(piece);      // 시작 시점의 구도·슬로우 (몸 방향이 정해진 뒤)
        _followUps.BeginPiece();      // 돌진 출발 자리
        _pathEffects.BeginPiece(piece); // 돌진 길 이펙트 (붙일 것은 붙인다)
    }

    // ---------------- 끝·끊김 ---------------------------------------------------------

    // 이번 묶음의 마지막 조각까지 끝났을 때. completed = 끝까지 갔나 (콤보를 이어 쓸 수 있다)
    private void EndSkill(bool completed)
    {
        Finish(); // 사용권 반납, 잠금 해제
        StopCasting(_cast.TimeResumeTime);
        _animator.PlayLocomotion(ReturnBlendTime);
        _charges.EndCast(CurrentCooldown);
        _combo.End(completed, _skill.ComboInterval);

        // 예약이 있고 다음 묶음을 쓸 수 있으면 바로 이어서 시작한다
        if (_combo.TakeQueued() && _charges.CanCast) BeginSkill();
    }

    // 다른 행동(회피 등)이 사용권을 가져갔을 때. 끊겨도 쿨타임은 이때부터 시작하고, 콤보는 처음부터
    // 남은 폭발·후속 피해는 나가지 않는다 (기획서: 끊기면 아직 안 맞은 타격 취소)
    // 애니메이션은 새 행동이 자기 모션을 재생하므로 건드리지 않는다
    protected override void OnInterrupted()
    {
        _combo.CancelQueue();
        _followUps.Clear();
        _airStart.Cancel();
        StopCasting(0f);
        _charges.EndCast(CurrentCooldown);
        _combo.End(false, _skill.ComboInterval);
    }

    // 끝·끊김·꺼짐 공통 정리. slowRelease = 남은 슬로우가 풀리는 시간(초)
    private void StopCasting(float slowRelease)
    {
        _pieceIndex = -1;
        _pieces?.Stop();                // 칼 판정·루트모션 끄기
        _pathEffects?.Stop();           // B에 붙여 둔 길 이펙트 떼어 내기
        _mirrorClones?.Hide();          // 분신 숨기기
        _cutscene.Stop();
        _slow.Release(slowRelease);     // 데이터에서 안 풀었어도 남지 않게
        SetCastingInvincible(false);

        if (_swordGrip != null) _swordGrip.SetSheathe(false);

        if (_motor != null)
        {
            _motor.StopPassThrough();       // 마지막 조각이 돌진이었어도 적과의 충돌을 되돌린다
            _motor.SetHeightControl(false); // 공중이었으면 중력을 되돌린다 (끊기면 그 자리에서 떨어진다)
        }

        // 스킬 카메라를 끈다 → Brain이 평소 카메라로 섞어 돌려보낸다 (A와 같이 여운 없음)
        // 컷씬 끝 고정 구도가 피해 연출을 기다리는 중이면 UpdateEndCamera가 끝낸 뒤 푼다
        if (_cameraFocus != null && (_endCameraRelease < 0f || !_cameraFocus.IsHoldingPose)) _cameraFocus.EndSkill();
    }

    // 시전 중 무적 (켰을 때만)
    private void SetCastingInvincible(bool invincible)
    {
        if (_invincibleWhileCasting && _hurtbox != null) _hurtbox.SetSkillInvincible(invincible);
    }
}
