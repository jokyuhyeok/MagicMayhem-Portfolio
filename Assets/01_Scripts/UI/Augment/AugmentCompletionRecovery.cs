using System;
using UnityEngine;

// 증강의 종류와 별개로, 신규 보상 UI가 닫힌 후 파티 전원을 회복한다.
public class AugmentCompletionRecovery : MonoBehaviour
{
    [SerializeField] private WaveAugmentReward _reward;
    [SerializeField] private PartyManager _party;
    [SerializeField] private ParticleSystem _recoveryEffect;
    [SerializeField, Min(0.1f)] private float _effectLifetime = 3f;

    // 추후 회복 안내 문구를 연결할 지점. 이미 최대 체력이었어도 발행한다.
    public event Action RecoveryCompleted;

    private void Awake()
    {
        if (_reward == null) _reward = GetComponent<WaveAugmentReward>();
        if (_party == null) _party = FindFirstObjectByType<PartyManager>();
    }

    private void OnEnable()
    {
        if (_reward != null) _reward.RewardClosed += Recover;
    }

    private void OnDisable()
    {
        if (_reward != null) _reward.RewardClosed -= Recover;
    }

    public void Recover()
    {
        if (_party == null)
        {
            Debug.LogError("[Augment] 회복할 PartyManager가 연결되지 않았습니다.", this);
            return;
        }

        // 사망 상태/조작 상태를 먼저 정상화한다. Health만 채우면 사망 상태가 남는다.
        _party.ReviveAllDead();
        for (int i = 0; i < _party.MemberCount; i++)
        {
            var member = _party.GetMember(i);
            if (member == null) continue;
            var root = member.Transform;
            var a = root.GetComponentInChildren<PlayerAHealth>(true);
            var b = root.GetComponentInChildren<PlayerBHealth>(true);
            // 현재 체력이 Max인지 검사하지 않는다. 비활성 멤버도 매번 회복한다.
            if (a != null) a.RestoreFull();
            if (b != null) b.RestoreFull();
        }

        Transform current = _party.Current?.Transform;
        if (_recoveryEffect != null && current != null)
        {
            var effect = Instantiate(_recoveryEffect, current.position + Vector3.up * 0.12f, Quaternion.identity);
            effect.Play(true);
            Destroy(effect.gameObject, _effectLifetime);
        }
        RecoveryCompleted?.Invoke();
    }
}
