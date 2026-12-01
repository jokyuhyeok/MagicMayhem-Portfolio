using System;
using UnityEngine;

// B의 체력 숫자만 맡는다 (A의 PlayerAHealth와 같은 모양)
// 피격 모션·무적·밀림·사망 처리는 모른다. 각자의 스크립트가 이벤트를 구독해 처리한다
//   피해가 들어오는 입구는 PlayerBHurtbox: 무적 판정을 통과한 피해만 Damage로 들어온다
//
// 최대 체력 = B 기본값(PlayerBStat.Health.MaxHealth) x 공통 배율 + 고정값 보너스 (CommonStatManager, 증강)
// 최대치가 바뀌어도 현재 체력은 늘지 않는다
public class PlayerBHealth : MonoBehaviour
{
    public float Current { get; private set; }
    public float Max => CommonStatManager.Apply(CommonStat.MaxHealth, PlayerBStat.Health.MaxHealth);
    public bool IsDead => Current <= 0f;

    // (현재 체력, 최대 체력). 체력바 같은 UI가 구독한다
    public event Action<float, float> Changed;

    // 체력이 0이 된 순간 한 번
    public event Action Died;

    private float _lastMax; // 배율이 바뀌기 전 최대 체력 (현재 체력 비율 계산용)

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _lastMax = Max;
        Current = _lastMax;
    }

    private void OnEnable()
    {
        CommonStatManager.Changed += HandleCommonStatChanged;
    }

    private void OnDisable()
    {
        CommonStatManager.Changed -= HandleCommonStatChanged;
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // 피해를 준다. 실제로 깎였으면 true (이미 죽었거나 0 이하의 피해면 false)
    public bool Damage(float amount)
    {
        // 튜토리얼 중에는 피해를 받지 않는다 (PlayerDamageGate)
        if (IsDead || amount <= 0f || PlayerDamageGate.Blocked) return false;

        Current = Mathf.Max(0f, Current - amount);
        Changed?.Invoke(Current, Max);

        if (IsDead) Died?.Invoke();

        return true;
    }

    // 회복한다. 죽은 뒤에는 회복되지 않는다 (되살리기는 RestoreFull)
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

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

    // --------------------- 내부 처리 ---------------------------------------------------

    // 최대 체력이 바뀌어도 현재 체력은 늘리지 않는다 (기획: 최대체력 증강은 현재체력을 증가시키지 않음). 줄어든 최대치만 넘지 않게 자른다
    private void HandleCommonStatChanged(CommonStat stat)
    {
        if (stat != CommonStat.MaxHealth) return;

        _lastMax = Max;
        Current = Mathf.Min(Current, _lastMax);
        Changed?.Invoke(Current, _lastMax);
    }
}
