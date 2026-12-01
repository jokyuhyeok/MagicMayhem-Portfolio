using System;
using System.Collections.Generic;
using UnityEngine;

// 일반 공격 패링 (A의 PlayerAParry와 같은 규칙)
// 적이 신호를 보내 패링 구간(PlayerBParryWindow)이 열린 동안 좌클릭하면 바로 패링한다
//   1. 판정: 좌클릭한 순간. 구간이 열리기 전에 누른 입력은 패링이 아니다
//   2. 막기: 신호를 보낸 적의 공격을 남은 구간 + 여유(BlockGrace) 동안 막는다. PlayerBHurtbox가 TryBlock으로 묻는다
//      막은 순간 그 적에게 패링당했다고 한 번 알린다 (IParryable: 경직, 그로기)
//      입력 순간 판정 신호(ResolveOnInput: 패링되면 공격 자체를 취소해 피해가 오지 않는 적)면 패링에 성공한 순간 바로 알린다 (A와 같다)
//   3. 모션: PlayerBAttack이 패링 모션(데이터의 Motion)을 콤보의 한 타로 재생한다 → 끝나면 다음 좌클릭은 다음 타 (1타 패링 후 2타)
// 이 컴포넌트는 판정·막기·연출만 맡고, 사용권·모션은 PlayerBAttack이 맡는다
// 교체 패링(교체 키)도 같은 구간을 쓴다. 먼저 쓴 쪽이 구간을 닫는다
public class PlayerBParry : MonoBehaviour
{
    [SerializeField] private PlayerBParryData _data;
    [SerializeField] private PlayerBParryWindow _window;

    // 막을 공격을 보낸 적마다 하나씩 (여러 적을 연달아 패링해도 각자 막힌다)
    private class BlockEntry
    {
        public GameObject Source; // 공격을 보낸 적
        public float Timer;       // 그 적의 공격을 막는 남은 시간 (게임 시간)
        public bool Notified;     // 이번 패링으로 그 적에게 알렸는지
    }

    private readonly List<BlockEntry> _blocks = new List<BlockEntry>();

    public PlayerBParryData Data => _data;

    // 지금 좌클릭하면 패링이 되는가
    public bool IsReady => isActiveAndEnabled && _data != null && _data.Enabled && _window != null && _window.IsWindowOpen;

    // 패링이 시작됐을 때 (신호). 막은 순간은 PlayerBHurtbox.Parried
    public event Action<ParrySignal> Parried;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_window == null) _window = GetComponent<PlayerBParryWindow>();

        if (_data == null || !_data.IsValid() || _window == null)
        {
            Debug.LogError("PlayerBParry에 패링 데이터(모션 조각마다 Clip)와 PlayerBParryWindow를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnDisable()
    {
        _blocks.Clear();
    }

    // 막는 시간은 적의 공격(WaitForSeconds)과 같은 게임 시간으로 센다
    private void Update()
    {
        for (int i = _blocks.Count - 1; i >= 0; i--)
        {
            BlockEntry block = _blocks[i];
            block.Timer -= Time.deltaTime;

            if (block.Timer <= 0f || block.Source == null) _blocks.RemoveAt(i);
        }
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // PlayerBAttack이 사용권을 얻은 뒤 부른다. 구간을 닫고, 그 적의 공격을 막기 시작하고, 연출을 낸다
    public bool Begin(out ParrySignal signal)
    {
        signal = default;

        if (!IsReady) return false;

        // 구간은 적의 타격 순간에 닫히도록 열렸으므로, 남은 구간 길이만큼(+여유) 막는다
        float remaining = _window.Remaining;

        if (!_window.TryConsumeWindow(out signal)) return false;

        // 입력 순간 판정 신호면 지금 바로 알리고, 이후 그 적의 공격을 막을 때는 다시 알리지 않는다
        AddBlock(signal.Source, remaining + _data.BlockGrace, signal.ResolveOnInput);

        if (signal.ResolveOnInput && signal.Source != null)
        {
            IParryable parryable = signal.Source.GetComponentInParent<IParryable>();

            if (parryable != null) parryable.OnParried(gameObject);
        }

        PlayFeel(signal);
        Parried?.Invoke(signal);
        return true;
    }

    // 들어온 공격을 패링으로 막을지. PlayerBHurtbox가 피해를 받기 전에 묻는다
    public bool TryBlock(DamageInfo info)
    {
        if (info.Source == null) return false;

        for (int i = 0; i < _blocks.Count; i++)
        {
            BlockEntry block = _blocks[i];

            if (block.Timer <= 0f || block.Source != info.Source) continue;

            if (!block.Notified)
            {
                block.Notified = true;
                IParryable parryable = block.Source.GetComponentInParent<IParryable>();

                if (parryable != null) parryable.OnParried(gameObject);
            }

            return true;
        }

        return false;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 같은 적을 다시 패링하면 그 적의 항목만 새로 센다
    // notified가 참이면 이미 알린 것으로 보고, 막을 때 다시 알리지 않는다
    private void AddBlock(GameObject source, float duration, bool notified)
    {
        if (source == null) return;

        for (int i = 0; i < _blocks.Count; i++)
        {
            if (_blocks[i].Source != source) continue;

            _blocks[i].Timer = duration;
            _blocks[i].Notified = notified;
            return;
        }

        BlockEntry entry = new BlockEntry();
        entry.Source = source;
        entry.Timer = duration;
        entry.Notified = notified;
        _blocks.Add(entry);
    }

    // 히트스톱·흔들림 + 막아 낸 지점 이펙트
    private void PlayFeel(ParrySignal signal)
    {
        Vector3 away = Vector3.zero;

        if (signal.Source != null)
        {
            away = transform.position - signal.Source.transform.position;
            away.y = 0f;
        }

        bool hasDirection = away.sqrMagnitude > 0.0001f;

        if (hasDirection) away.Normalize();

        if (_data.ParryFeel != null)
        {
            if (hasDirection) GameFeel.Play(_data.ParryFeel, away);
            else GameFeel.Play(_data.ParryFeel);
        }

        if (_data.ContactEffect == null) return;

        // 적이 보낸 지점(패링 예고 이펙트 자리)이 있으면 그곳, 없으면 B 몸 중심에서 적 쪽으로 조금 앞
        Vector3 point = transform.position - away * _data.ContactDistance;

        if (signal.Point.HasValue) point = signal.Point.Value;

        PlayerBEffectCue.SpawnOnce(_data.ContactEffect, point, transform.rotation, _data.ContactEffectScale, _data.ContactEffectLifetime);
    }
}
