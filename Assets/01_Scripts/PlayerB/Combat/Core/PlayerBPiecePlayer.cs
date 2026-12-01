using UnityEngine;

// 모션 조각 하나를 재생하는 도우미 (공격·스킬이 똑같이 쓰는 부분을 한 곳에 모았다)
// MonoBehaviour가 아니라서 행동이 new로 만들어 들고 있는다
//
// 조각 하나 동안 하는 일:
//   1. 시작: 애니메이션 재생, 이동 방식 적용(루트모션 켜기/끄기, 모션 회전 켜기/끄기), 판정·연출 기록 초기화
//   2. 매 프레임(Tick): 진행도 계산(속도 곡선이 있으면 속도도 바꾼다) → 판정 구간 안이면 칼 판정 켜기 → 정한 시점의 연출·이펙트 내기
//      끝 지점(ClipEnd)에 닿으면 HoldTime 동안 HoldSpeed로 아주 느리게 재생하며 자세를 유지하다가 끝난다
//   3. 맞혔을 때(HandleHit): 맞은 적마다 타격 이펙트, 지금 구간의 타격 연출은 한 번만 낸다
//   4. 멈춤(Stop): 칼 판정·루트모션·모션 회전 끄기
// 다음 조각으로 넘길지, 행동을 끝낼지는 행동(공격·스킬)이 IsAtEnd를 보고 정한다
public class PlayerBPiecePlayer
{
    private const float HitEffectLifetime = 1.5f; // 타격 이펙트를 지우기까지의 시간(초)

    private readonly PlayerBMotor _motor;
    private readonly PlayerBAnimator _animator;
    private readonly PlayerBSwordHitbox _hitbox; // 없으면 휘두르기만 하고 피해는 주지 않는다

    private PlayerBMotionPiece _piece;  // 재생 중인 조각 (null이면 멈춤)
    private float _lastTime;            // 지난 Tick의 시각 (행동의 Elapsed 기준). 진행도를 프레임마다 쌓는다
    private float _currentSpeed;        // 지금 Animator에 넣은 재생 속도 (속도 곡선이 바뀔 때만 다시 넣는다)
    private int _activeWindow = -1;     // 지금 켜져 있는 판정 구간 번호 (-1이면 꺼짐)
    private bool _windowFeelPlayed;     // 지금 구간의 타격 연출을 이미 냈나
    private ulong _playedFeels;         // 이번 조각에서 이미 낸 시점 연출 기록 (A의 FeelCue가 쓰는 형식)
    private ulong _playedEffects;       // 이번 조각에서 이미 낸 이펙트 기록 (번호 i = i번째 비트)
    private ulong _playedSounds;        // 이번 조각에서 이미 낸 소리 기록
    private ulong _playedWaves;         // 이번 조각에서 이미 날린 검기 기록 (LaunchWaves일 때만)
    private float _holdStartTime = -1f; // 끝 자세로 멈추기 시작한 시각 (-1 = 아직 안 멈춤)
    private bool _holdDone;             // 끝 자세 유지(HoldTime)까지 끝났나
    private float _speedScale = 1f;     // 이번 조각의 추가 재생 배율 (공격 속도 증강. 1 = 그대로)
    private bool _rootRotationOn;       // 이 재생기가 모션 회전(UseRootRotation)을 켜 두었나

    // 판정 구간 피해 배율 (스킬 강화. 1 = 그대로). 스킬이 시전할 때 정한다
    public float DamageScale { get; set; } = 1f;

    // 켜면 조각의 Waves(검기)도 여기서 날린다 (일반 공격). 스킬은 PlayerBSkillCuePlayer가 중심(타겟)과 함께 날리므로 끈다
    public bool LaunchWaves { get; set; }

    public PlayerBMotionPiece Piece => _piece;

    // 지금 진행도 (클립 전체 길이 기준 0~1)
    public float Progress { get; private set; }

    // 조각이 끝났나 (끝 지점 ClipEnd에 닿고, 끝 자세 유지 HoldTime까지 지났나)
    public bool IsAtEnd => _piece != null && _holdDone;

    // 끝 지점(ClipEnd)에 닿아 끝 자세를 유지하는 중인가 (콤보 예약이 있으면 스킬이 이 자세를 건너뛴다)
    public bool IsHolding => _piece != null && _holdStartTime >= 0f && !_holdDone;

    public PlayerBPiecePlayer(PlayerBMotor motor, PlayerBAnimator animator, PlayerBSwordHitbox hitbox)
    {
        _motor = motor;
        _animator = animator;
        _hitbox = hitbox;
    }

    // --------------------- 행동이 부르는 함수 --------------------------------------------

    // 조각을 처음부터 재생한다. now = 행동의 Elapsed
    // speedScale = 추가 재생 배율 (공격 속도). 모션·진행도·판정 구간·끝 자세 유지가 모두 같은 배율로 빨라진다
    public void Play(PlayerBMotionPiece piece, float now, float speedScale = 1f)
    {
        _piece = piece;
        _speedScale = speedScale > 0f ? speedScale : 1f;
        _lastTime = now;
        Progress = piece.ClipStart;
        _currentSpeed = piece.GetSpeedAt(piece.ClipStart) * _speedScale;
        _activeWindow = -1;
        _playedFeels = 0;
        _playedEffects = 0;
        _playedWaves = 0;
        _playedSounds = 0;
        _holdStartTime = -1f;
        _holdDone = false;
        SetHitboxActive(false);

        // 클립을 공용 상태에 끼워 재생한다 (StateName은 공용 상태가 없을 때만 쓴다)
        _animator.PlayClip(piece.Clip, piece.StateName, piece.BlendTime, piece.ClipStart * piece.Clip.length, _currentSpeed);

        // 이동 방식: 루트모션이면 켜고, 아니면(스킬의 코드 이동) 끈다
        if (piece.Movement == PlayerBPieceMove.RootMotion)
        {
            _motor.SetRootMotion(piece.RootMotionScale, piece.RootMotionForwardOnly);
        }
        else
        {
            _motor.StopRootMotion();
        }

        // 모션 속 회전: 켠 조각만 몸에 적용한다 (앞 조각이 켰으면 여기서 꺼진다)
        if (piece.UseRootRotation || _rootRotationOn) _motor.SetRootRotation(piece.UseRootRotation);
        _rootRotationOn = piece.UseRootRotation;
    }

    // 매 프레임 행동의 Update에서 부른다. 진행도를 계산하고 판정·연출을 처리한 뒤 진행도를 돌려준다
    public float Tick(float now)
    {
        if (_piece == null) return 0f;

        // 이번 프레임에 흐른 시간 동안 속도 곡선을 따라 진행도를 쌓는다 (프레임이 느려도 곡선대로)
        // Animator는 이 Update 뒤에 같은 시간만큼 재생하므로, 이번 프레임의 평균 속도를 넣으면 진행도와 정확히 같이 간다
        float deltaTime = now - _lastTime;
        _lastTime = now;

        if (_holdStartTime < 0f && deltaTime > 0f)
        {
            float before = Progress;
            Progress = _piece.Advance(Progress, deltaTime * _speedScale);

            float speed = (Progress - before) * _piece.Clip.length / deltaTime;

            if (Mathf.Abs(speed - _currentSpeed) > 0.001f)
            {
                _currentSpeed = speed;
                _animator.SetActionSpeed(speed);
            }
        }

        // 끝 지점에 닿으면 진행도를 거기서 멈추고, 처음 닿은 순간 모션을 아주 느리게 바꿔 자세를 유지한다
        if (Progress >= _piece.ClipEnd)
        {
            Progress = _piece.ClipEnd;

            if (_holdStartTime < 0f)
            {
                _holdStartTime = now;

                if (_piece.HoldTime > 0f) _animator.SetActionSpeed(_piece.Speed * _piece.HoldSpeed * _speedScale);
            }

            _holdDone = (now - _holdStartTime) * _speedScale >= _piece.HoldTime;
        }

        UpdateHitWindow();
        FeelCue.PlayDue(_piece.TimedFeels, ref _playedFeels, Progress);
        SpawnDueEffects();
        PlayDueSounds();

        if (LaunchWaves) LaunchDueWaves();

        return Progress;
    }

    // 칼 판정이 적을 맞혔을 때 행동이 넘겨준다
    // 판정 구간 안의 명중이면 true (처음 맞힌 것이면 타격 연출도 낸다)
    public bool HandleHit(DamageInfo info)
    {
        if (_piece == null || _activeWindow < 0) return false;

        // 타격 이펙트: 맞은 적마다 맞은 자리에, 공격이 날아온 방향을 보게
        PlayerBHitWindow window = _piece.HitWindows[_activeWindow];
        Quaternion rotation = info.Direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(info.Direction) : Quaternion.identity;
        PlayerBEffectCue.SpawnOnce(window.HitEffect, info.Point, rotation, window.HitEffectScale, HitEffectLifetime);

        if (!_windowFeelPlayed)
        {
            _windowFeelPlayed = true;
            GameFeel.Play(_piece.HitWindows[_activeWindow].HitFeel, info.Direction);
        }

        return true;
    }

    // 재생을 멈춘다: 칼 판정과 루트모션을 끈다 (행동이 끝나거나 끊길 때)
    public void Stop()
    {
        _piece = null;
        _activeWindow = -1;
        SetHitboxActive(false);
        _motor.StopRootMotion();

        // 이 재생기가 켠 모션 회전만 끈다 (회피의 뒤돌기가 켠 것은 건드리지 않는다)
        if (_rootRotationOn) _motor.SetRootRotation(false);
        _rootRotationOn = false;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 진행도가 들어 있는 판정 구간을 찾아 칼 판정을 켜고 끈다
    // 새 구간에 들어서면 새로 휘두르는 것으로 본다 (앞 구간에서 맞은 적도 다시 맞는다)
    private void UpdateHitWindow()
    {
        int found = FindHitWindow(_piece.HitWindows, Progress);

        if (found != _activeWindow)
        {
            _activeWindow = found;

            // 휘두르는 소리: 구간이 시작되는 순간 한 번
            if (found >= 0 && !string.IsNullOrEmpty(_piece.HitWindows[found].SwingSound))
            {
                AudioManager.Play(_piece.HitWindows[found].SwingSound, _motor.transform.position);
            }

            if (found >= 0 && _hitbox != null)
            {
                _hitbox.SetShape(_piece.HitShape, _piece.PathRadius, _piece.HitWindows[found]);
                _hitbox.BeginSwing(_piece.HitWindows[found].Damage * DamageScale, _piece.HitWindows[found].ElementAmount);
                _windowFeelPlayed = false;
            }
        }

        SetHitboxActive(found >= 0);
    }

    // 진행도가 At을 지난 이펙트 중 아직 안 낸 것을 낸다 (조각마다 한 번씩)
    private void SpawnDueEffects()
    {
        PlayerBEffectCue[] effects = _piece.Effects;

        if (effects == null) return;

        for (int i = 0; i < effects.Length && i < 64; i++)
        {
            ulong bit = 1UL << i;

            if (Progress < effects[i].At || (_playedEffects & bit) != 0) continue;

            _playedEffects |= bit;
            effects[i].Spawn(_motor.transform, _hitbox);
        }
    }

    // 진행도가 At을 지난 소리 중 아직 안 낸 것을 낸다 (조각마다 한 번씩, Count만큼 겹쳐서)
    private void PlayDueSounds()
    {
        PlayerBSoundCue[] sounds = _piece.Sounds;

        if (sounds == null) return;

        for (int i = 0; i < sounds.Length && i < 64; i++)
        {
            ulong bit = 1UL << i;

            if (Progress < sounds[i].At || (_playedSounds & bit) != 0) continue;

            _playedSounds |= bit;

            for (int k = 0; k < sounds[i].Count; k++) AudioManager.Play(sounds[i].Sound, _motor.transform.position);
        }
    }

    // 진행도가 At을 지난 검기 중 아직 안 날린 것을 날린다 (일반 공격 3타의 부채꼴 검기)
    private void LaunchDueWaves()
    {
        PlayerBWaveCue[] waves = _piece.Waves;

        if (waves == null) return;

        for (int i = 0; i < waves.Length && i < 64; i++)
        {
            ulong bit = 1UL << i;

            if (Progress < waves[i].At || (_playedWaves & bit) != 0) continue;

            _playedWaves |= bit;
            waves[i].Launch(_motor.transform, DamageScale);
        }
    }

    // progress가 들어 있는 구간 번호. 없으면 -1
    private static int FindHitWindow(PlayerBHitWindow[] windows, float progress)
    {
        if (windows == null) return -1;

        for (int i = 0; i < windows.Length; i++)
        {
            if (progress >= windows[i].Start && progress <= windows[i].End) return i;
        }

        return -1;
    }

    private void SetHitboxActive(bool active)
    {
        if (_hitbox != null)
        {
            _hitbox.SetActive(active);
        }
    }
}
