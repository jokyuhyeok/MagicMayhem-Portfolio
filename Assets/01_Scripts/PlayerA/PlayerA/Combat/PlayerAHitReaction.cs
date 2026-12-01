using System;
using System.Collections;
using UnityEngine;

// 맞았을 때 플레이어의 반응: 피격 연출, 넉백, 피격 모션과 경직. 체력/무적 판정은 하지 않는다
// (PlayerAHurtbox가 정한 "맞았다"를 Damaged 이벤트로 받아서 반응만 한다).
// 소유권, 이동 제어, 길이, 경과 시간, 끊김 처리는 PlayerAAction이 맡는다.
//
// 피격 행동은 공격과 대시를 끊지만 스킬은 끊지 못한다 (스킬 중에는 슈퍼아머: 체력은 깎이고 연출만 나온다).
// 경직 후반(행동 취소 시작 이후)에는 이동/공격/대시 입력이 경직을 끊는다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Hit)]
public class PlayerAHitReaction : PlayerAAction
{
    // 피격 모션 이름을 비워 뒀을 때(모션 없이 경직만) 쓰는 경직 시간(초)
    private const float NoMotionStunTime = 0.4f;

    [SerializeField] private PlayerAHurtbox _hurtbox;
    [SerializeField] private PlayerAHealth _health;

    // 이번 피격이 끝나기 전까지 쓰는 행동 취소 시작 비율 (강한/가벼운 피격이 다르다)
    private float _activeMoveCancelStart;

    // 피격 모션이 시작될 때 (애니메이션이 ActiveProfile로 상태를 재생하고 길이를 알려 준다)
    public event Action HitStarted;
    // 경직이 끝까지 가거나 입력으로 끊겼을 때 (공격 등 다른 행동이 가져간 경우는 불리지 않는다)
    public event Action HitEnded;

    public bool IsStunned => IsRunning;
    // 지금(또는 마지막) 피격에서 고른 모션 상태 이름. 비어 있으면 모션 없이 경직만 한다. 애니메이션이 HitStarted에서 읽는다
    public string ActiveStateName { get; private set; }
    public PlayerAHealthStatData.HitProfile ActiveProfile => PlayerAStat.Health.Hit;

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Hit;
    protected override float EndNormalizedTime => PlayerAStat.Health.Hit.EndNormalizedTime;

    protected override void Awake()
    {
        base.Awake();

        if (!enabled)
            return;

        if (_hurtbox == null || _health == null)
        {
            Debug.LogError("PlayerAHitReaction에 PlayerAHurtbox, PlayerAHealth가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (_hurtbox != null)
            _hurtbox.Damaged += OnDamaged;
    }

    protected override void OnDisable()
    {
        if (_hurtbox != null)
            _hurtbox.Damaged -= OnDamaged;

        base.OnDisable();
    }

    private void OnDamaged(DamageInfo info)
    {
        PlayerAHealthStatData.HitProfile profile = PlayerAStat.Health.Hit;

        // 연출과 전투 상태는 스킬 중에도 낸다.
        // 치명타는 맞는 순간 이미 사망 -> 자동 교체로 조작권이 넘어가 있어서, source를 주면 연출이 막힌다. 죽을 때도 똑같이 나오도록 source 없이 낸다
        GameFeelProfile feel = _health.IsDead && profile.DeathFeel != null ? profile.DeathFeel : profile.Feel;
        GameFeel.Play(_health.IsDead ? null : PlayerState, feel, info.Direction, 1f, info.Point);
        PlayerState.NotifyCombatAction();

        // 죽었으면 경직과 모션은 사망 처리(PlayerADeath, 사망 모션)가 이어받고, 넉백만 피격과 똑같이 받는다
        if (_health.IsDead)
        {
            Vector3 deathAway = Vector3.ProjectOnPlane(info.Direction, Vector3.up).normalized;

            Motor.ClearImpulse();

            if (deathAway.sqrMagnitude > 0.0001f)
                AddKnockback(deathAway, profile);

            if (profile.DeathDust != null)
                StartCoroutine(SpawnDust(profile.DeathDust, profile.DeathDustDelay, profile.DeathDustScale));

            return;
        }

        if (!TryAcquire())
            return;

        // 피해가 크면 강한 피격 모션, 작으면 가벼운 피격 모션 중 하나를 랜덤으로 쓴다
        bool heavy = IsHeavy(info.Amount, profile);
        ActiveStateName = heavy ? profile.StateName : PickLightState(profile);
        _activeMoveCancelStart = heavy ? profile.MoveCancelStart : profile.LightMoveCancelStart;

        // 몸은 그대로 두고 제자리에 선다. 밀려나는 건 넉백 힘이 맡는다
        Vector3 away = Vector3.ProjectOnPlane(info.Direction, Vector3.up).normalized;
        Run(PlayerAMoveControl.Code(away.sqrMagnitude > 0.0001f ? away : Motor.Forward, rotateBody: false));

        Motor.ClearImpulse();

        if (away.sqrMagnitude > 0.0001f)
            AddKnockback(away, profile, heavy ? 1f : profile.LightKnockbackScale);

        if (heavy && profile.HitDust != null)
            StartCoroutine(SpawnDust(profile.HitDust, profile.HitDustDelay, profile.HitDustScale));

        if (string.IsNullOrEmpty(ActiveStateName))
        {
            SetAnimationLength(NoMotionStunTime);
            return;
        }

        HitStarted?.Invoke();
        ResolveAnimationLength("피격");
    }

    // 가벼운 피격 모션이 없거나 피해가 기준 이상이면 강한 피격이다
    private static bool IsHeavy(float amount, PlayerAHealthStatData.HitProfile profile)
    {
        return profile.HeavyDamage <= 0f
            || amount >= profile.HeavyDamage
            || profile.LightStateNames == null
            || profile.LightStateNames.Length == 0;
    }

    // 이 피해가 강한 피격 모션을 쓰는 크기인지. 피격 소리가 모션과 같은 기준으로 고르려고 공개한다
    public static bool IsHeavyHit(float amount) => IsHeavy(amount, PlayerAStat.Health.Hit);

    private static string PickLightState(PlayerAHealthStatData.HitProfile profile)
    {
        return profile.LightStateNames[UnityEngine.Random.Range(0, profile.LightStateNames.Length)];
    }

    // 몸이 바닥에 닿을 즈음, 몸이 있는 자리의 바닥에 먼지를 낸다 (넉백으로 밀려난 뒤의 위치 기준). 피격과 사망이 같이 쓴다
    private IEnumerator SpawnDust(GameObject prefab, float delay, float scale)
    {
        yield return new WaitForSeconds(delay);

        Vector3 position = Motor.transform.position;

        if (Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, 3f, ~0, QueryTriggerInteraction.Ignore))
            position = ground.point;

        GameObject dust = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
        dust.transform.localScale *= scale;
        UnityEngine.Object.Destroy(dust, 3f);
    }

    // 넉백 거리가 정해져 있으면 그 거리를 넉백 시간 안에 밀려나게 한다 (지수 감속은 시간의 약 3배 지점에 거의 멈추므로 감속 = 3 / 시간).
    // 거리가 0이면 예전처럼 넉백 힘과 공용 감속값을 쓴다
    // scale은 가벼운 피격이 넉백을 줄일 때 곱한다 (강한 피격은 1)
    private void AddKnockback(Vector3 away, PlayerAHealthStatData.HitProfile profile, float scale = 1f)
    {
        if (scale <= 0f)
            return;

        if (profile.KnockbackDistance > 0f)
        {
            float drag = 3f / Mathf.Max(0.05f, profile.KnockbackDuration);
            Motor.AddImpulse(away * (profile.KnockbackDistance * scale * drag), 0f, drag);
            return;
        }

        if (profile.KnockbackStrength > 0f)
            Motor.AddImpulse(away * (profile.KnockbackStrength * scale));
    }

    private void Update()
    {
        if (!IsRunning)
            return;

        if (HasPassed(1f) || CheckRecovery(_activeMoveCancelStart))
        {
            Finish();
            HitEnded?.Invoke();
            return;
        }

        Tick();
    }

    // 다른 행동(스킬 등)이 소유권을 가져갔을 때. 남은 넉백이 다음 행동으로 이어지지 않게 지운다
    protected override void OnInterrupted()
    {
        Motor.ClearImpulse();
    }
}
