using System.Collections.Generic;
using UnityEngine;

// 공중 좌클릭 급강하 베기
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction, 내리꽂는 움직임은 PlayerBDive가 맡는다
//
// 흐름: 치켜들기(In, 공중에 멈춤) → 내리꽂기(Loop) → 착지 "팡"(범위 피해·연출·맞은 적마다 피격 이펙트) → 착지 모션(Out) → 끝
//       치켜들 때부터 착지까지 몸에 불꽃(교체 퇴장과 같은 것)이 붙어 따라다니고, 착지하면 그 자리에 떼어 놓는다
//       데이터에 한 클립(AttackClip)을 넣으면 세 단계를 그 클립의 구간으로 재생한다 (11/26: Run_Attack_01 달려 베기)
//       PassThrough를 켜면 적 앞에 멈추지 않고 적을 통과해 뒤에 착지한다 (적을 등진 채로)
// 1. 언제 시작할까: 공중(IsGroundedStable 아님)에서 좌클릭. 한 번 뜰 때 1번 (땅에 닿으면 다시 충전)
// 2. 어디로 내릴까: PlayerBDive.ChooseLandingPoint (휠 고정 → 가까운 적 → 바로 아래 살짝 앞)
// 3. 끊기: 공격과 같은 우선순위(1)라 회피·피격이 끊는다. 스킬은 사용권 심판이 거절한다
//    착지 모션 후반 구간부터는 이동·다음 공격·회피로 바로 끊을 수 있다
// 4. 끝나면: 다음 좌클릭은 2타로 이어진다 (PlayerBAttack.ContinueFrom)
[DefaultExecutionOrder(PlayerBExecutionOrder.AirAttack)]
public class PlayerBPlunge : PlayerBAction
{
    private const float ReturnBlendTime = 0.15f; // 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)
    private const float InputThreshold = 0.1f;   // 이보다 작은 이동 입력은 "입력 없음"
    private const int NextComboStep = 1;         // 착지 뒤 이어질 일반 공격 (0 = 1타, 1 = 2타)

    private enum Phase
    {
        None,
        In,   // 치켜들기 (공중에 멈춤)
        Dive, // 내리꽂기
        Out   // 착지 모션
    }

    [Header("Plunge")]
    [SerializeField] private PlayerBPlungeData _plunge;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;
    [SerializeField] private PlayerBLockOn _lockOn; // 휠 고정. 비어 있으면 가까운 적만 본다
    [SerializeField] private PlayerBAttack _attack; // 끝나고 2타로 이어 줄 일반 공격. 비어 있으면 이어 주지 않는다

    private readonly List<Vector3> _hitCenters = new List<Vector3>(); // 착지 피해에 맞은 적의 몸 가운데 (피격 이펙트 자리)

    private GameObject _bodyEffect; // 급강하하는 동안 몸에 붙은 불꽃 (착지하면 떼어 낸다)
    private PlayerBDive _dive;      // 내리꽂기 도우미
    private bool _attackRequested;  // 이번 프레임에 좌클릭이 눌렸나
    private bool _airUsed;          // 이번에 떠 있는 동안 이미 썼나 (땅에 닿으면 false)
    private bool _recovering;       // 후반 구간에 들어섰나
    private Phase _phase;
    private float _phaseStart;      // 지금 단계가 시작된 Elapsed
    private Vector3 _landingPoint;  // 고른 수평 착지 지점

    protected override PlayerBActionType OwnedAction => PlayerBActionType.AirAttack;

    private float PhaseTime => Elapsed - _phaseStart;

    // ---------------- Unity 함수 ---------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();
        if (_attack == null) _attack = GetComponent<PlayerBAttack>();

        if (_motor == null || _animator == null || _plunge == null || !_plunge.IsValid())
        {
            Debug.LogError("PlayerBPlunge에 Motor, Animator, 급강하 데이터(상태 이름 3개)를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _dive = new PlayerBDive(_motor, transform, _lockOn);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
        {
            InputHandler.AttackPressed += HandleAttackPressed;
        }
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
        {
            InputHandler.AttackPressed -= HandleAttackPressed;
        }

        base.OnDisable();

        _attackRequested = false;
        Cleanup();
    }

    private void Update()
    {
        bool request = _attackRequested;
        _attackRequested = false;

        if (IsRunning)
        {
            UpdatePlunge();
            return;
        }

        if (_motor.IsGrounded) _airUsed = false; // 땅에 닿으면 다시 충전

        if (request) TryStartPlunge();
    }

    // ---------------- 진행 ---------------------------------------------------------

    private void TryStartPlunge()
    {
        if (_motor.IsGroundedStable) return; // 땅 좌클릭은 PlayerBAttack이 맡는다
        if (_airUsed) return;                // 한 번 뜰 때 1번
        if (!TryAcquire()) return;           // 회피·피격 중 등

        _airUsed = true;
        _recovering = false;

        Run();                         // 시간 0, 이동·점프 잠금
        _motor.StopRootMotion();       // 위치는 코드로만 움직인다
        _motor.SetRootRotation(false);
        _motor.SetHeightControl(true); // 치켜드는 동안 공중에 멈춘다

        // 교체 퇴장 때처럼 몸에 붙어 따라다니는 불꽃 (착지하면 ReleaseBodyEffect가 떼어 낸다)
        ReleaseBodyEffect();
        if (_plunge.BodyEffect != null) _bodyEffect = Instantiate(_plunge.BodyEffect, transform.position, transform.rotation, transform);

        // 입력 방향을 먼저 보고(적이 없을 때 그 앞에 내린다), 노린 적이 있으면 그 적을 본다
        Vector3 input = PlayerMove.ActionInputDirection;
        if (input.sqrMagnitude > InputThreshold * InputThreshold) TurnTo(input);

        // 통과: 멈출 거리를 음수로 주면 적 중심을 지나 그만큼 뒤에 내린다 (최대 수평 거리도 그만큼 늘린다)
        bool pass = _plunge.PassThrough;
        float stop = pass ? -_plunge.PassDistance : _plunge.StopDistance;
        float maxHorizontal = pass ? _plunge.MaxHorizontal + _plunge.PassDistance : _plunge.MaxHorizontal;

        _landingPoint = _dive.ChooseLandingPoint(_plunge.SearchRange, stop, _plunge.ForwardOffset, maxHorizontal, out ITargetable target);

        // 노린 적을 본다. 통과하면 그대로 그 방향으로 지나가 착지하므로 적을 등지게 된다
        if (target != null) TurnTo(target.AimPosition - transform.position);

        EnterPhase(Phase.In);

        AnimationClip clip = _plunge.AttackClip;

        if (clip != null)
        {
            // 한 클립: 치켜들기 = 0 ~ SlashStart를 InDuration에 맞춰
            float inSpeed = Mathf.Max(0.05f, _plunge.SlashStart * clip.length / _plunge.InDuration);
            _animator.PlayClip(clip, _plunge.InStateName, _plunge.BlendTime, 0f, inSpeed);
        }
        else
        {
            float inSpeed = _plunge.InClip != null ? _plunge.InClip.length / _plunge.InDuration : 1f;
            _animator.PlayAction(_plunge.InStateName, _plunge.BlendTime, 0f, inSpeed);
        }
    }

    private void UpdatePlunge()
    {
        Tick();

        switch (_phase)
        {
            case Phase.In:
                // 다 치켜들었으면 내리꽂기 시작
                if (PhaseTime >= _plunge.InDuration) StartDive();
                break;

            case Phase.Dive:
                if (_dive.Tick(PlayerTime.DeltaTime)) Land();
                break;

            case Phase.Out:
                UpdateOut();
                break;
        }
    }

    private void StartDive()
    {
        EnterPhase(Phase.Dive);
        _dive.Begin(_landingPoint, _plunge.MaxDiveTime, _plunge.MinDiveSpeed, _plunge.AccelerateDive);

        // 통과: 가는 길의 적과 부딪히지 않게 한다 (착지할 때 되돌린다)
        if (_plunge.PassThrough) _motor.PassThroughEnemies(transform.position, _dive.LandingPoint);

        AnimationClip clip = _plunge.AttackClip;

        if (clip != null)
        {
            // 한 클립: 베기 = SlashStart ~ SlashEnd를 돌진하는 동안에 맞춰 (착지하는 순간 베기가 끝난다)
            float slash = (_plunge.SlashEnd - _plunge.SlashStart) * clip.length;
            _animator.PlayClip(clip, _plunge.LoopStateName, 0.02f, _plunge.SlashStart * clip.length, Mathf.Max(0.05f, slash / _dive.ExpectedTime));
        }
        else
        {
            _animator.PlayAction(_plunge.LoopStateName, _plunge.BlendTime, 0f, 1f);
        }
    }

    // 착지 "팡": 범위 피해 → 연출 → 이펙트 → 착지 모션
    private void Land()
    {
        _dive.End();
        _motor.SetHeightControl(false);
        _motor.StopPassThrough();

        Vector3 center = transform.position;
        PlayerBSkillAreaDamage.HitCircle(center, _plunge.ImpactRadius, CommonStatManager.Apply(CommonStat.BasicAttackPower, _plunge.ImpactDamage), _plunge.ImpactElementAmount, _plunge.ImpactWallMask, transform, _hitCenters);

        if (_plunge.ImpactFeel != null) GameFeel.Play(_plunge.ImpactFeel);

        // 몸 불꽃을 착지 자리에 떼어 놓는다 (남은 불꽃이 흩어지며 꺼진다)
        ReleaseBodyEffect();

        // 착지 이펙트 (반복 재생을 끄고 한 번만)
        PlayerBEffectCue.SpawnOnce(_plunge.ImpactEffect, center, transform.rotation, 1f, _plunge.ImpactEffectLifetime);

        if (!string.IsNullOrEmpty(_plunge.ImpactSound)) AudioManager.Play(_plunge.ImpactSound, center);

        // 맞은 적마다 몸 가운데에 피격 이펙트 (B 쪽을 보게)
        for (int i = 0; i < _hitCenters.Count; i++)
        {
            Vector3 toBody = center - _hitCenters[i];
            toBody.y = 0f;
            Quaternion rotation = toBody.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toBody) : transform.rotation;
            PlayerBEffectCue.SpawnOnce(_plunge.HitEffect, _hitCenters[i], rotation, _plunge.HitEffectScale, _plunge.HitEffectLifetime);
        }

        // 착지 모션 도중 후반 구간에서 좌클릭하면 바로 2타가 나가도록 미리 알려 둔다
        if (_attack != null) _attack.ContinueFrom(NextComboStep);

        EnterPhase(Phase.Out);

        AnimationClip clip = _plunge.AttackClip;

        if (clip != null) _animator.PlayClip(clip, _plunge.OutStateName, 0.02f, _plunge.SlashEnd * clip.length, 1f); // 한 클립: 벤 뒤 자세 SlashEnd ~ OutEnd
        else _animator.PlayAction(_plunge.OutStateName, _plunge.BlendTime, 0f, 1f);
    }

    private void UpdateOut()
    {
        float progress = PhaseTime / _plunge.OutDuration;

        // 후반 구간에 들어서면 한 번만: 끊기 허용, 이동·점프 잠금 해제
        if (!_recovering && progress >= _plunge.RecoveryStart)
        {
            _recovering = true;
            EnterRecovery();
        }

        // 후반 구간에서 이동하거나 점프해서 땅을 떠나면 바로 끝낸다. 아니면 착지 모션 끝에서
        if (_recovering && (PlayerMove.HasMoveInput || !_motor.IsGroundedStable))
        {
            EndPlunge();
            return;
        }

        if (progress >= 1f) EndPlunge();
    }

    // 스스로 끝낼 때 (착지 모션 끝, 후반 구간 이동)
    private void EndPlunge()
    {
        Cleanup();
        Finish(); // 사용권 반납, 잠금 해제
        _animator.PlayLocomotion(ReturnBlendTime);

        // 콤보 유지 시간을 끝난 시점부터 새로 센다
        if (_attack != null) _attack.ContinueFrom(NextComboStep);
    }

    // 다른 행동(회피·피격·2타)이 사용권을 가져갔을 때. 애니메이션은 새 행동이 바꾼다
    protected override void OnInterrupted()
    {
        Cleanup();
    }

    // 공중에 멈춰 있거나 내리꽂는 중이었으면 중력을 다시 켠다
    private void Cleanup()
    {
        if (_phase == Phase.In || _phase == Phase.Dive)
        {
            _dive?.End();
            if (_motor != null) _motor.SetHeightControl(false);
        }

        if (_phase == Phase.Dive && _motor != null) _motor.StopPassThrough();

        ReleaseBodyEffect();
        _phase = Phase.None;
        _recovering = false;
    }

    // 몸 불꽃을 떼어 내고 새 불꽃만 멈춘다 (이미 튄 불꽃은 남았다가 사라진다)
    private void ReleaseBodyEffect()
    {
        if (_bodyEffect == null) return;

        ParticleSystem[] systems = _bodyEffect.GetComponentsInChildren<ParticleSystem>();

        for (int i = 0; i < systems.Length; i++) systems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);

        _bodyEffect.transform.SetParent(null, true);
        Destroy(_bodyEffect, _plunge.BodyEffectLifetime);
        _bodyEffect = null;
    }

    private void EnterPhase(Phase phase)
    {
        _phase = phase;
        _phaseStart = Elapsed;
    }

    // ---------------- 이벤트 ---------------------------------------------------------

    private void HandleAttackPressed()
    {
        _attackRequested = true;
    }

    // ---------------- 에디터 표시 ---------------------------------------------------

    // 선택했을 때 Scene 뷰에 착지 피해 범위를 주황 원으로 보여준다
    private void OnDrawGizmosSelected()
    {
        if (_plunge == null) return;

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, _plunge.ImpactRadius);
    }
}
