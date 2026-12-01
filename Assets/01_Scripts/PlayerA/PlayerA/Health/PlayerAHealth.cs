using System;
using UnityEngine;

// 플레이어의 체력 수치만 맡는다. 피격 모션, 무적, 넉백, 사망 처리는 모른다 (각자의 스크립트가 이벤트를 구독해 처리한다).
//   피해를 받는 입구는 PlayerAHurtbox: 무적 판정을 거친 피해만 Damage로 들어온다
//   맞았을 때의 반응은 PlayerAHitReaction, 죽었을 때의 정지는 PlayerADeath
// 최대 체력은 캐릭터 고유 기본값(PlayerAStat)에 공통 배율(CommonStatManager)을 곱해서 정한다.
// 최대 체력 = 기본값 x 배율 + 고정값 보너스 (증강). 최대치가 바뀌어도 현재 체력은 늘지 않는다.
public class PlayerAHealth : MonoBehaviour
{
    public float Current { get; private set; }
    public float Max => CommonStatManager.Apply(CommonStat.MaxHealth, PlayerAStat.Health.MaxHealth);
    public bool IsDead => Current <= 0f;

    // (현재 체력, 최대 체력). 체력바 같은 UI가 구독한다
    public event Action<float, float> Changed;
    // 체력이 0이 된 순간 한 번
    public event Action Died;

    private float _lastMax;

    private void Awake()
    {
        _lastMax = Max;
        Current = _lastMax;
    }

    private void OnEnable()
    {
        CommonStatManager.Changed += OnCommonStatChanged;
    }

    private void OnDisable()
    {
        CommonStatManager.Changed -= OnCommonStatChanged;
    }

    // 최대 체력이 바뀌어도 현재 체력은 늘리지 않는다 (기획: 최대체력 증강은 현재체력을 증가시키지 않음). 줄어든 최대치만 넘지 않게 자른다
    private void OnCommonStatChanged(CommonStat stat)
    {
        if (stat != CommonStat.MaxHealth)
            return;

        _lastMax = Max;
        Current = Mathf.Min(Current, _lastMax);
        Changed?.Invoke(Current, _lastMax);
    }

    // 피해를 준다. 실제로 깎였으면 true (이미 죽었거나 0 이하의 피해면 false)
    public bool Damage(float amount)
    {
        // 튜토리얼 중에는 피해를 받지 않는다 (PlayerDamageGate)
        if (IsDead || amount <= 0f || PlayerDamageGate.Blocked)
            return false;

        Current = Mathf.Max(0f, Current - amount);
        Changed?.Invoke(Current, Max);

        if (IsDead)
            Died?.Invoke();

        return true;
    }

    // 회복한다. 죽은 뒤에는 회복되지 않는다 (되살리기는 RestoreFull)
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        Current = Mathf.Min(Max, Current + amount);
        Changed?.Invoke(Current, Max);
    }

    // 체력을 가득 채운다 (재시작, 부활)
    public void RestoreFull()
    {
        _lastMax = Max;
        Current = _lastMax;
        Changed?.Invoke(Current, Max);
    }
}
