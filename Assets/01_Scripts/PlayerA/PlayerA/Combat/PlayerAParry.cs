using System;
using System.Collections.Generic;
using UnityEngine;

// 패링에 쓸 수 있는 입력. 지금은 좌클릭(공격 입력)만 쓴다.
// 캐릭터 변경 키를 쓰게 되면 값을 더하고, PlayerAParryStatData.GetProfile 분기와 PlayerAParry의 입력 구독을 늘린다.
public enum ParryInput
{
    Attack
}

// 패링: 적이 보낸 신호(IParryReceiver)를 받은 뒤, 공격이 부딪치는 순간(예고 원이 겹치는 순간) 앞뒤 허용 시간 안에 패링 입력을 누르면 바로 패링 모션을 재생한다.
//   신호를 받으면 부딪치는 순간 뒤 허용 시간까지 구간이 열린다. 허용 시간보다 일찍 누르면 그 공격은 패링하지 못하고 구간이 닫힌다(연타로 뚫지 못하게 한다).
//   구간 밖에서 누른 입력은 패링이 아니다 (일반 공격 등으로 처리된다).
//   패링 행동은 공격과 대시를 끊고 시작한다. 스킬 중에는 시작하지 못한다 (구간은 그대로 열려 있다).
// 소유권, 이동 제어, 길이, 경과 시간, 끊김 처리는 PlayerAAction이 맡는다.
// 패링 순간 연출(Feel)과 모션 진행도 연출(Cues)은 패링 모션 설정에서 정한다.
// 피해 차단: 패링하면 신호를 보낸 적의 공격을 구간이 원래 닫힐 때(=부딪치는 순간 + 허용 시간, 적이 피해를 판정하는 순간)까지 막는다. PlayerAHurtbox가 TryBlock으로 묻는다.
//   막은 순간 그 적에게 패링당했다고 알린다 (IParryable, 적이 경직 등으로 반응한다). 입력 순간 판정 신호(ResolveOnInput)면 패링 입력이 성공한 순간 알린다. 패링한 적마다 따로 기억하므로 여러 적을 연달아 패링해도 각자 막힌다.
//   패링하지 않은 적의 공격은 막지 않는다. 반격은 아직 없다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Parry)]
public class PlayerAParry : PlayerAAction, IParryReceiver
{
    // 신호를 받아 구간이 열려 있는지 (예고가 시작된 때부터 부딪치는 순간 뒤 허용 시간까지)
    public bool IsWindowOpen => _windowTimer > 0f;
    // 공격이 부딪치기까지 남은 시간(초). 부딪친 뒤에는 음수다
    public float TimeToHit => _windowTimer - _signal.AcceptAfter;
    // 지금 누르면 패링으로 받아 주는지 (부딪치는 순간 앞뒤 허용 시간 안)
    public bool IsInAcceptRange => IsWindowOpen && TimeToHit <= _signal.AcceptBefore;
    // 패링 모션이 재생 중인지
    public bool IsParrying => IsRunning;
    // 지금 패링이 교체 지원 패링인지 (카메라 확대 등 직접 패링 전용 연출을 건너뛸 때 읽는다)
    public bool IsAssistParry => _assist;
    // 지금(또는 마지막) 패링의 모션 설정. 애니메이션이 ParryStarted에서 읽는다
    public PlayerAParryStatData.ParryProfile ActiveProfile { get; private set; }

    // 신호를 받아 패링 구간이 열렸을 때
    public event Action<ParrySignal> WindowOpened;
    // 패링 구간이 닫혔을 때 (시간이 지났거나 패링에 쓰였을 때)
    public event Action WindowClosed;
    // 패링이 성공해서 모션이 시작될 때 (신호와 누른 입력). 애니메이션이 모션을 재생하고 길이를 알려 준다
    public event Action<ParrySignal, ParryInput> ParryStarted;
    // 패링 모션이 끝까지 갔거나 입력으로 끊겼을 때 (다른 행동이 가져간 경우는 불리지 않는다)
    public event Action ParryEnded;
    // 교체 지원 패링 모션이 끝까지 갔을 때 (등장한 캐릭터가 이어서 반격한다). 이때는 ParryEnded가 불리지 않는다
    public event Action AssistParryEnded;

    // 패링 연출 VFX를 몸 중심에서 적 쪽으로 얼마나 앞에 만들지(m)
    private const float ContactDistance = 0.8f;
    // 막는 시간 여유(초). 적의 타격이 구간 끝보다 조금 늦게 들어와도(프레임 차이) 막는다
    private const float BlockGrace = 0.15f;

    private ParrySignal _signal;
    private float _windowTimer;
    private bool _assist;  // 지금 모션이 교체 지원 패링인지 (이동 입력으로 끊기지 않고, 끝나면 AssistParryEnded를 보낸다)
    private float _assistHoldLeft;  // 교체 지원 패링 모션이 끝난 뒤 막은 자세로 버티는 남은 시간 (음수면 아직 버티기 시작 전)
    // 패링으로 막을 공격을 보낸 적마다 하나씩. 겹친 구간에 연달아 패링해도 먼저 한 패링의 차단이 사라지지 않는다
    private sealed class BlockEntry
    {
        public GameObject Source;  // 공격을 보낸 적
        public float Timer;        // 그 적의 공격을 막는 남은 시간 (게임 시간)
        public bool Notified;      // 이번 패링으로 그 적에게 패링당했다고 알렸는지
    }

    private readonly List<BlockEntry> _blocks = new List<BlockEntry>();
    private bool _feelPending;  // 패링 순간 연출을 발사 시점까지 미뤘는지
    private Vector3? _feelAway;
    private Vector3? _feelPoint;
    private Vector3 _retreatDir;  // 패링 중 물러나는 방향 (수평). 영이면 물러나지 않는다
    private GameObject _counterTarget;  // 발사 시점에 반격 피해를 줄 적 (패링한 신호의 주인)
    private PlayerAFire _fire;          // 발사 시점에 반격 총알을 쏘는 총
    private ulong _cuesFiredMask;  // 이번 패링에서 이미 낸 게임필 큐 (시작할 때 0으로 되돌린다)

    // 지금 패링 모션의 재생 배속. 발사 시점 전에는 PreFireSpeed로 빠르게 들어가고, 쏜 뒤에는 1이다. 애니메이션이 읽는다
    public float PlaybackSpeed => IsRunning && _feelPending && ActiveProfile != null ? ActiveProfile.PreFireSpeed : 1f;

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Parry;
    protected override float EndNormalizedTime => ActiveProfile != null ? ActiveProfile.EndNormalizedTime : 1f;

    protected override void Awake()
    {
        base.Awake();

        // 반격 총알을 쏘는 총. 없으면 총알 없이 직접 피해만 준다
        _fire = transform.root.GetComponentInChildren<PlayerAFire>(true);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
            InputHandler.AttackPressed += OnAttackPressed;
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
            InputHandler.AttackPressed -= OnAttackPressed;

        base.OnDisable();

        _windowTimer = 0f;
        _blocks.Clear();
    }

    // 적이 부른다. 이미 열려 있으면 새 신호로 바꾼다
    public void ReceiveParrySignal(ParrySignal signal)
    {
        if (!isActiveAndEnabled || signal.Duration <= 0f)
            return;

        _signal = signal;
        _windowTimer = signal.Duration + signal.AcceptAfter;
        WindowOpened?.Invoke(signal);
    }

    // 허용 시간 안이면 구간을 닫고 신호(부딪치기까지 남은 시간으로 바꾼)를 돌려준다. 이 캐릭터의 패링 모션 대신 다른 방식으로 패링을 쓸 때 부른다
    // (캐릭터 교체 키: 새로 등장하는 캐릭터가 패링한다). 허용 시간보다 이르면 이번 공격은 패링하지 못하게 구간을 닫는다
    public bool TryConsumeWindow(out ParrySignal signal)
    {
        signal = _signal;

        if (!IsWindowOpen)
            return false;

        bool accepted = IsInAcceptRange;
        signal = _signal.WithDuration(Mathf.Max(0f, TimeToHit));
        CloseWindow();
        return accepted;
    }

    private void OnAttackPressed() => TryParry(ParryInput.Attack);

    // 테스트용: 입력 없이, 허용 시간 판정도 건너뛰고 신호를 받자마자 패링에 성공시킨다 (패링 모션/연출/차단 확인용).
    // 신호의 부딪치는 순간까지를 허용 범위 안으로 당겨 열고 바로 패링 입력을 한 것처럼 처리한다. 스킬 중처럼 소유권을 못 얻으면 false
    public bool ForceParry(ParrySignal signal)
    {
        ReceiveParrySignal(signal.WithDuration(Mathf.Min(signal.Duration, signal.AcceptBefore)));
        TryParry(ParryInput.Attack);

        return IsParrying;
    }

    // 교체 지원 패링 모션을 시작한다: 등장해서 도착한 자리에서 신호를 보낸 적을 향해 서서 기본 패링 모션으로 막는다.
    // 막는 기록은 등장을 시작할 때 RegisterAssistParry가 이미 남겼다. 소유권을 얻지 못하면 false. 모션이 끝까지 가면 AssistParryEnded를 보낸다
    public bool BeginAssistParry(ParrySignal signal)
    {
        if (!TryAcquire())
            return false;

        FaceSource(signal);

        ActiveProfile = PlayerAStat.Parry.GetProfile(ParryInput.Attack);
        _assist = true;
        _cuesFiredMask = 0;

        Vector3? away = GetShakeDirection(signal);
        BeginParryFeel(away, signal.Point ?? GetContactPoint(away), signal.Source);

        // 어깨 밀기: 도착하는 순간 적 쪽으로 쏠리고, 부딪치는 연출을 한 번 더 낸다
        PlayerAParryStatData stat = PlayerAStat.Parry;
        _assistHoldLeft = -1f;

        RunParryMove(away);

        Motor.ClearImpulse();

        if (_retreatDir == Vector3.zero)
            PushImpulse(Motor.Forward, Vector2.up, stat.AssistShoulderPush, 0f);
        GameFeel.Play(PlayerState, stat.AssistImpactFeel, away, point: signal.Point ?? GetContactPoint(away));

        ParryStarted?.Invoke(signal, ParryInput.Attack);
        ResolveAnimationLength("패링");
        return true;
    }

    // 신호를 보낸 적을 향해 몸을 돌린다 (수평으로만). 패링 모션이 적을 보고 나가게 한다
    private void FaceSource(ParrySignal signal)
    {
        if (signal.Source == null)
            return;

        Vector3 toSource = signal.Source.transform.position - Motor.Position;
        toSource.y = 0f;

        if (toSource.sqrMagnitude > 0.0001f)
            Motor.FaceSnap(toSource);
    }

    // 패링 모션의 이동 제어를 시작한다: 물러나는 거리가 있으면 코드가 적 반대쪽으로 밀고, 없으면 루트모션에 맡긴다
    private void RunParryMove(Vector3? away)
    {
        _retreatDir = Vector3.zero;

        if (ActiveProfile.RetreatDistance > 0f)
        {
            Vector3 dir = away ?? -Motor.Forward;
            dir.y = 0f;

            if (dir.sqrMagnitude > 0.0001f)
            {
                _retreatDir = dir.normalized;
                Run(PlayerAMoveControl.Code(_retreatDir, rotateBody: false));
                return;
            }
        }

        Run(PlayerAMoveControl.RootMotion(Motor.Forward, rotateBody: false));
    }

    // 패링 순간 연출: 발사 시점이 정해져 있으면 그때까지 미루고, 아니면 바로 낸다
    private void BeginParryFeel(Vector3? away, Vector3? point, GameObject source)
    {
        _counterTarget = source;

        if (ActiveProfile.FireNormalizedTime > 0f)
        {
            _feelPending = true;
            _feelAway = away;
            _feelPoint = point;
            return;
        }

        _feelPending = false;
        GameFeel.Play(PlayerState, ActiveProfile.Feel, away, point: point);
        FireCounter(point);
    }

    // 쳐내는 순간: 패링한 적에게 총알을 실제로 쏜다. 쏠 수 없으면(총이나 대상이 없음) 총알 없이 직접 피해만 준다
    private void FireCounter(Vector3? point)
    {
        if (TryFireCounterBullets())
        {
            _counterTarget = null;
            return;
        }

        DealCounterDamage(point);
    }

    // 양쪽 총구에서 한 발씩 쏜다. 반격 피해(기본 공격 피해 x 배율)를 두 발이 나눠 갖는다. 배율이 0이면 일반 총알 피해로 쏜다
    private bool TryFireCounterBullets()
    {
        GameObject target = _counterTarget;

        if (_fire == null || target == null)
            return false;

        ITargetable targetable = target.GetComponentInParent<ITargetable>();
        Vector3 aimPoint = targetable != null ? targetable.AimPosition : target.transform.position + Vector3.up;
        float multiplier = ActiveProfile.CounterDamageMultiplier > 0f ? ActiveProfile.CounterDamageMultiplier : 1f;
        float perBullet = multiplier * 0.5f;

        bool fired = false;

        for (int muzzle = 0; muzzle < 2; muzzle++)
            fired |= _fire.FireAt(muzzle, aimPoint, targetable, perBullet);

        return fired;
    }

    // 쳐내는 순간 총알이 패링한 적에게 들어간다: 기본 공격 피해의 배율만큼, 치명타로
    private void DealCounterDamage(Vector3? point)
    {
        GameObject target = _counterTarget;
        _counterTarget = null;

        if (target == null || ActiveProfile.CounterDamageMultiplier <= 0f)
            return;

        IDamageable damageable = target.GetComponentInParent<IDamageable>();

        if (damageable == null)
            return;

        Vector3 hitPoint = point ?? target.transform.position;
        Vector3 direction = target.transform.position - Motor.Position;
        direction.y = 0f;
        float amount = PlayerADamageFalloff.Apply(
            PlayerAStat.Combat.AttackDamage * ActiveProfile.CounterDamageMultiplier,
            hitPoint, damageable, PlayerAStat.Combat.DamageRadius, out float quality);

        damageable.TakeDamage(new DamageInfo
        {
            Amount = amount,
            Element = DamageElement.Lightning,
            Point = hitPoint,
            Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Motor.Forward,
            Source = gameObject,
            IsCritical = true,
            HasDamageQuality = true,
            DamageQuality = quality
        });
    }

    private void TryParry(ParryInput input)
    {
        // 구간이 열린 뒤에 누른 입력만 인정한다 (미리 누른 입력은 패링이 아니다)
        if (!IsWindowOpen)
            return;

        // 허용 시간보다 일찍 누르면 이번 공격은 패링하지 못한다
        if (!IsInAcceptRange)
        {
            CloseWindow();
            return;
        }

        if (!TryAcquire())
            return;

        ActiveProfile = PlayerAStat.Parry.GetProfile(input);
        ParrySignal signal = _signal;

        // 구간은 적이 피해를 판정하는 순간(부딪치는 순간 + 허용 시간)에 닫히도록 열렸으므로, 남은 구간 길이만큼(+여유) 그 적의 공격을 막는다.
        // 입력 순간 판정 신호면 지금 바로 알리고, 이후 그 적의 공격을 막을 때는 다시 알리지 않는다
        AddBlock(signal.Source, _windowTimer + BlockGrace, signal.ResolveOnInput);

        if (signal.ResolveOnInput && signal.Source != null)
            signal.Source.GetComponentInParent<IParryable>()?.OnParried(gameObject);

        CloseWindow();

        _cuesFiredMask = 0;
        Vector3? away = GetShakeDirection(signal);
        BeginParryFeel(away, signal.Point ?? GetContactPoint(away), signal.Source);

        // 몸은 적을 향해 돌려 두고, 이동은 모션의 루트모션이 맡는다 (루트모션이 없는 모션이면 제자리에 선다)
        FaceSource(signal);
        _assist = false;
        RunParryMove(away);

        ParryStarted?.Invoke(signal, input);
        ResolveAnimationLength("패링");
    }

    // 교체 지원 패링(다른 캐릭터의 패링 구간에 교체해 이 캐릭터가 들어옴)이 성공했을 때 등장하는 쪽이 부른다.
    // 직접 패링처럼 신호를 보낸 적의 공격을 막는 기록을 남기고, 그 적에게 패링당했다고 바로 알린다.
    // 신호에는 부딪치기까지 남은 시간이 담겨 온다. 적이 피해를 판정하는 순간(+허용 시간, +여유)까지 막는다
    public void RegisterAssistParry(ParrySignal signal)
    {
        if (signal.Source == null)
            return;

        AddBlock(signal.Source, signal.Duration + signal.AcceptAfter + BlockGrace, true);
        signal.Source.GetComponentInParent<IParryable>()?.OnParried(gameObject);
    }

    // 들어온 공격을 패링으로 막을지. PlayerAHurtbox가 피해를 받기 전에 묻는다.
    // 막으면 그 적에게 패링당했다고 알린다 (IParryable). 같은 패링으로 여러 번 막아도 알림은 한 번이다
    public bool TryBlock(DamageInfo info)
    {
        if (info.Source == null)
            return false;

        foreach (BlockEntry block in _blocks)
        {
            if (block.Timer <= 0f || block.Source != info.Source)
                continue;

            if (!block.Notified)
            {
                block.Notified = true;
                block.Source.GetComponentInParent<IParryable>()?.OnParried(gameObject);
            }

            return true;
        }

        return false;
    }

    // 같은 적을 다시 패링하면 그 적의 항목만 새로 센다. 다른 적의 항목은 건드리지 않는다
    // notified가 참이면 이미 알린 것으로 보고, 막을 때 다시 알리지 않는다
    private void AddBlock(GameObject source, float duration, bool notified)
    {
        if (source == null)
            return;

        foreach (BlockEntry block in _blocks)
        {
            if (block.Source != source)
                continue;

            block.Timer = duration;
            block.Notified = notified;
            return;
        }

        _blocks.Add(new BlockEntry { Source = source, Timer = duration, Notified = notified });
    }

    // 막는 시간은 적의 공격(WaitForSeconds)과 같은 게임 시간으로 센다. 스킬 슬로우로 플레이어 시간만 빨라져도 타격보다 먼저 끝나지 않는다
    private void TickBlocks()
    {
        for (int i = _blocks.Count - 1; i >= 0; i--)
        {
            BlockEntry block = _blocks[i];
            block.Timer -= Time.deltaTime;

            if (block.Timer <= 0f || block.Source == null)
                _blocks.RemoveAt(i);
        }
    }

    private void Update()
    {
        if (_windowTimer > 0f)
        {
            _windowTimer -= PlayerTime.DeltaTime;

            if (_windowTimer <= 0f)
                CloseWindow();
        }

        TickBlocks();

        if (!IsRunning)
            return;

        // 교체 지원 패링: 모션이 끝나도 막은 자세로 잠깐 버틴 뒤에 빠진다 (모션은 마지막 자세에 머문다)
        float end = _assist ? PlayerAStat.Parry.AssistExitNormalizedTime : 1f;

        if (_assist && HasPassed(end) && PlayerAStat.Parry.AssistHold > 0f)
        {
            if (_assistHoldLeft < 0f)
                _assistHoldLeft = PlayerAStat.Parry.AssistHold;

            _assistHoldLeft -= PlayerTime.DeltaTime;

            if (_assistHoldLeft > 0f)
                return;
        }

        if (HasPassed(end) || (!_assist && CheckRecovery(ActiveProfile.MoveCancelStart)))
        {
            bool assist = _assist;
            _assist = false;
            _feelPending = false;
            Finish();

            if (assist)
                AssistParryEnded?.Invoke();
            else
                ParryEnded?.Invoke();

            return;
        }

        Tick(PlaybackSpeed);

        // 뒤로 물러남: 처음이 빠르고 끝으로 갈수록 느려진다 (속도 = 거리 x 2(1-t) / 길이, 합치면 정확히 거리)
        if (_retreatDir != Vector3.zero && ActiveDuration > 0f)
        {
            float t = Mathf.Clamp01(Elapsed / ActiveDuration);
            PlayerMove.SetControlSpeed(ActiveProfile.RetreatDistance * 2f * (1f - t) / ActiveDuration * PlaybackSpeed);
        }

        float progress = ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f;

        if (_feelPending && progress >= ActiveProfile.FireNormalizedTime)
        {
            _feelPending = false;
            GameFeel.Play(PlayerState, ActiveProfile.Feel, _feelAway, point: _feelPoint);
            FireCounter(_feelPoint);
        }

        // 게임필 큐: 진행도가 지난 것을 한 번씩 낸다
        FeelCue.PlayDue(ActiveProfile.Cues, ref _cuesFiredMask, progress, PlayerState);
    }

    // 애니메이션 이벤트 OnFeel(이름)이 오면 PlayerAFeelEvents가 부른다. 진행 중인 패링의 이벤트 큐 중 이름이 같은 것을 낸다
    public void PlayFeelEvent(string eventName)
    {
        if (!IsRunning || ActiveProfile == null)
            return;

        FeelCue.PlayEvent(ActiveProfile.Cues, eventName, PlayerState);
    }

    // 흔들림 방향: 신호를 보낸 적에게서 플레이어 쪽 (수평). 적이 없거나 겹쳐 있으면 프로필의 기본 방향을 쓴다
    private Vector3? GetShakeDirection(ParrySignal signal)
    {
        if (signal.Source == null)
            return null;

        Vector3 away = Motor.Position - signal.Source.transform.position;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f)
            return null;

        return away.normalized;
    }

    // 막아 낸 지점: 신호에 지점(적의 패링 예고 이펙트 자리)이 없을 때 쓴다. 연출 기준 위치(몸 중심)에서 신호를 보낸 적 쪽으로 조금 나간 곳.
    // 패링은 몸을 돌리지 않으므로 적 방향으로 정한다. 적 방향을 모르면 null을 돌려준다 (연출 VFX가 몸 중심에 생긴다)
    private Vector3? GetContactPoint(Vector3? away)
    {
        Transform anchor = PlayerState.FeelAnchor;

        if (!away.HasValue || anchor == null)
            return null;

        return anchor.position - away.Value * ContactDistance;
    }

    private void CloseWindow()
    {
        bool wasOpen = _windowTimer > 0f;
        _windowTimer = 0f;

        if (wasOpen)
            WindowClosed?.Invoke();
    }

    // 다른 행동(피격, 스킬 등)이 소유권을 가져갔을 때. 이동 제어는 새 소유자가 덮어쓰므로 정리할 것이 없다
    protected override void OnInterrupted()
    {
        _assist = false;
        _feelPending = false;
    }

    // 적 없이 패링을 시험하는 용도: 컴포넌트 메뉴(⋮)에서 실행하면 신호가 들어온 것처럼 1초간 구간이 열린다
    [ContextMenu("테스트: 패링 신호 1초")]
    private void DebugSendSignal() => ReceiveParrySignal(new ParrySignal(1f, gameObject));
}
