using System;
using System.Collections.Generic;
using UnityEngine;

// 조작 중인 캐릭터를 하나만 정하고, 교체 키가 오면 조작과 카메라를 다음 캐릭터로 넘기고 퇴장/등장을 연출한다.
// 캐릭터의 내부 구현은 모르고 IPartyMember에 적힌 것만 부른다. 무엇을 할지(교체 종류, 다음 캐릭터)는 PartySwitchRules가 정하고,
// 빠지는 캐릭터의 수명(충돌 무시, 무적, 퇴장, 끄기)은 PartyLeaving이 맡는다. 이 클래스는 순서와 상태 전환만 맡는다.
//
// 교체 순서:
//   1. 떠나는 캐릭터의 스냅샷(패링 신호, 이어받을 타겟)을 받고, 시점을 읽고, SetControlled(false).
//      새 캐릭터 오브젝트를 켜고 SetView, SetControlled(true)
//      (이전을 먼저 끄는 이유: 입력 장치를 같은 쪽에서 쓰면 이전의 끄기가 새 입력까지 꺼 버릴 수 있다)
//   2. 새 캐릭터는 카메라 뒤에서 이전 캐릭터가 있던 자리로 달려 들어온다 (BeginEntrance).
//      패링 타이밍이면 패링 등장으로 공격을 막아 내고 반격하고, 타겟이 있으면 전투 등장으로 타겟을 이어받는다
//   3. 이전 캐릭터는 하던 행동을 끝까지 마친 뒤 카메라 쪽으로 빠지며 퇴장하고(BeginExit), 끝나면 꺼진다
// 퇴장 중인 캐릭터와 죽은 캐릭터로는 교체할 수 없다.
// 조작 중인 캐릭터가 죽으면 살아 있는 다음 캐릭터로 자동 교체하고(퇴장 연출 없이, 죽은 캐릭터는 잠시 뒤 꺼진다),
// 모두 죽으면 AllDied를 한 번 알린다 (사망 처리는 이걸 구독해서 한다).
// 체크포인트(IRevivableParty): ReviveAt으로 죽은 캐릭터를 모두 되살려(ReviveAllDead) 부활 위치로 옮기고, SetControlEnabled로 조작을 잠시 막는다.
public class PartyManager : MonoBehaviour, IRevivableParty
{
    [Header("Members")]
    // IPartyMember를 구현한 컴포넌트를 순서대로 연결한다 (예: PlayerAPartyMember, B의 파티 멤버)
    [SerializeField] private MonoBehaviour[] _memberComponents;
    [SerializeField] private int _startIndex;

    [Header("Switch")]
    // 연속 교체를 막는 시간 (초). 게임 시간이 느려져도 줄지 않게 실제 시간으로 잰다
    [SerializeField] private float _switchCooldown = 0.5f;
    // 퇴장이 시작된 뒤 이 시간(초) 안에 끝나지 않으면 강제로 끈다 (안전장치)
    [SerializeField] private float _exitTimeout = 10f;

    [Header("Death")]
    // 죽은 캐릭터를 끄기까지 기다리는 시간 (초). 사망 모션이 들어가면 그 길이만큼 늘린다
    [SerializeField] private float _deathHideDelay = 4f;

    private readonly List<IPartyMember> _members = new List<IPartyMember>();
    private readonly List<PartyLeaving> _leaving = new List<PartyLeaving>();
    // 캐릭터마다 이벤트를 받을 처리기 (어느 캐릭터의 일인지 알기 위해)
    private readonly Dictionary<IPartyMember, Action> _exitHandlers = new Dictionary<IPartyMember, Action>();
    private readonly Dictionary<IPartyMember, Action> _deathHandlers = new Dictionary<IPartyMember, Action>();
    private int _currentIndex = -1;
    private bool _autoSwitchPending;
    private bool _switchQueued;
    private float _nextSwitchTime;
    // 체크포인트가 막아 두면(시작 전, 부활 연출 중) 조작권을 주지 않는다. Start와 체크포인트의 실행 순서에 상관없이 이 값을 따른다
    private bool _controlEnabled = true;

    public IPartyMember Current => _currentIndex >= 0 ? _members[_currentIndex] : null;

    // 지금 조작 중인 캐릭터의 파티 번호 (아직 정해지지 않았으면 -1). UI가 캐릭터별로 다른 연출을 고를 때 쓴다
    public int CurrentIndex => _currentIndex;

    // 모든 캐릭터가 죽었다 (한 번). 게임 오버 같은 사망 처리가 구독한다
    public event Action AllDied;

    public bool IsDefeated { get; private set; }

    // (이전, 새) 캐릭터. 교체가 시작된 직후에 불린다
    public event Action<IPartyMember, IPartyMember> Switched;

    // 패링 타이밍에 교체했을 때 Switched 직후에 한 번 더 불린다 (이전, 새, 막아 낸 신호)
    public event Action<IPartyMember, IPartyMember, ParrySignal> ParrySwitched;

    private void Awake()
    {
        CollectMembers();

        if (_members.Count == 0)
        {
            Debug.LogError("PartyManager에 연결된 파티 멤버가 없습니다.", this);
            enabled = false;
        }
    }

    // 슬롯 검사: 비었거나, IPartyMember가 아니거나, 같은 캐릭터가 두 번 들어 있으면 알리고 그 항목은 건너뛴다
    private void CollectMembers()
    {
        if (_memberComponents == null)
            return;

        for (int i = 0; i < _memberComponents.Length; i++)
        {
            MonoBehaviour component = _memberComponents[i];

            if (component == null)
            {
                Debug.LogError($"PartyManager의 Member Components[{i}]가 비어 있습니다.", this);
                continue;
            }

            if (!(component is IPartyMember member))
            {
                Debug.LogError($"PartyManager의 Member Components[{i}]({component.name})는 IPartyMember가 아닙니다.", this);
                continue;
            }

            if (_members.Contains(member))
            {
                Debug.LogError($"PartyManager의 Member Components[{i}]({component.name})가 중복입니다.", this);
                continue;
            }

            _members.Add(member);
            _exitHandlers[member] = () => OnExited(member);
            _deathHandlers[member] = () => OnMemberDied(member);
        }

        if (_members.Count > 0 && (_startIndex < 0 || _startIndex >= _members.Count))
            Debug.LogWarning($"PartyManager의 Start Index({_startIndex})가 범위를 벗어나 가장 가까운 캐릭터로 시작합니다.", this);
    }

    private void OnEnable()
    {
        foreach (IPartyMember member in _members)
        {
            member.SwitchRequested += OnSwitchRequested;
            member.Exited += _exitHandlers[member];
            member.Died += _deathHandlers[member];
        }
    }

    private void OnDisable()
    {
        foreach (IPartyMember member in _members)
        {
            member.SwitchRequested -= OnSwitchRequested;
            member.Exited -= _exitHandlers[member];
            member.Died -= _deathHandlers[member];
        }
    }

    // 모든 캐릭터의 Awake/OnEnable이 끝난 뒤에 조작을 정한다.
    // 전부 한 번 끈 다음 시작 캐릭터만 켠다: 씬에서 핸들러가 이미 켜져 있으면 켜기만 해서는 OnEnable이 다시 불리지 않는다.
    // 시작 캐릭터가 아닌 캐릭터는 오브젝트까지 꺼 둔다 (교체될 때 등장한다)
    private void Start()
    {
        _currentIndex = Mathf.Clamp(_startIndex, 0, _members.Count - 1);

        for (int i = 0; i < _members.Count; i++)
        {
            _members[i].SetControlled(false);

            if (i != _currentIndex)
                _members[i].Transform.gameObject.SetActive(false);
        }

        _members[_currentIndex].SetControlled(_controlEnabled);
    }

    public void SetControlEnabled(bool enabled)
    {
        _controlEnabled = enabled;

        if (_currentIndex >= 0 && !_members[_currentIndex].IsDead)
            _members[_currentIndex].SetControlled(enabled);
    }

    // 죽은 캐릭터를 모두 되살리고, 조작 중인 캐릭터를 position으로 옮긴다 (체크포인트 부활, 이어하기 시작 위치)
    public void ReviveAt(Vector3 position, float yaw)
    {
        if (_members.Count == 0)
            return;

        ReviveAllDead();

        // Start 전에 불리면 아직 조작 캐릭터가 정해지지 않았으므로 시작 캐릭터를 옮긴다
        int index = _currentIndex >= 0 ? _currentIndex : Mathf.Clamp(_startIndex, 0, _members.Count - 1);
        _members[index].PlaceAt(position, yaw);
    }

    // 입력 콜백 안에서 입력을 끄지 않도록 요청만 받아 두고 Update에서 처리한다
    private void OnSwitchRequested()
    {
        _switchQueued = true;
    }

    private void OnExited(IPartyMember member)
    {
        foreach (PartyLeaving leaving in _leaving)
        {
            if (leaving.Member == member)
                leaving.NotifyExited();
        }
    }

    // 죽은 캐릭터 처리: 퇴장 중이었다면 연출을 접고 잠시 뒤 끄고, 조작 중이었다면 자동 교체를 예약한다. 모두 죽었으면 전멸이다
    private void OnMemberDied(IPartyMember member)
    {
        foreach (PartyLeaving leaving in _leaving)
        {
            if (leaving.Member == member)
                leaving.MarkDead(Time.unscaledTime, _deathHideDelay);
        }

        if (IsAllDead())
        {
            _autoSwitchPending = false;

            if (_currentIndex >= 0)
                _members[_currentIndex].SetControlled(false);

            if (!IsDefeated)
            {
                IsDefeated = true;
                AllDied?.Invoke();
            }

            return;
        }

        if (_currentIndex >= 0 && _members[_currentIndex] == member)
        {
            member.SetControlled(false);
            _autoSwitchPending = true;
        }
    }

    private bool IsAllDead()
    {
        foreach (IPartyMember member in _members)
        {
            if (!member.IsDead)
                return false;
        }

        return true;
    }

    private void Update()
    {
        if (_autoSwitchPending)
            TryAutoSwitch();

        if (_switchQueued)
        {
            _switchQueued = false;
            TrySwitchToNext();
        }

        UpdateLeaving();
    }

    private void UpdateLeaving()
    {
        for (int i = _leaving.Count - 1; i >= 0; i--)
        {
            if (_leaving[i].Tick(Time.unscaledTime, _exitTimeout))
                _leaving.RemoveAt(i);
        }
    }

    // 퇴장 중이던 캐릭터가 아직 나가는 중이면 끝날 때까지 기다렸다가 들어온다 (쿨다운은 보지 않는다)
    private void TryAutoSwitch()
    {
        int index = FindNextAvailable();

        if (index < 0)
            return;

        _autoSwitchPending = false;
        SwitchTo(index);
    }

    // 살아 있고 퇴장 중이 아닌 다음 캐릭터. 없으면 -1
    private int FindNextAvailable()
    {
        return PartySwitchRules.FindNext(_members.Count, _currentIndex,
            index => !_members[index].IsDead && !IsLeaving(_members[index]));
    }

    // 교체 쿨타임 (HUD 표시용). 남은 시간(초)과 전체 길이
    public float SwitchCooldownRemaining => Mathf.Max(0f, _nextSwitchTime - Time.unscaledTime);
    public float SwitchCooldownDuration => _switchCooldown;

    public bool CanSwitch => !IsDefeated && _members.Count > 1 && Time.unscaledTime >= _nextSwitchTime && !IsSwitchBlocked;

    // 지금 조작 중인 캐릭터가 교체를 막고 있다 (끊기면 안 되는 스킬 중). 사망 자동 교체는 이 값과 상관없이 일어난다
    public bool IsSwitchBlocked => Current is IPartySwitchGate gate && !gate.CanSwitchOut;

    // 다음 캐릭터로 교체한다 (퇴장 중이거나 죽은 캐릭터는 건너뛴다). 교체할 수 없으면 false
    public bool TrySwitchToNext()
    {
        if (_currentIndex < 0 || !CanSwitch)
            return false;

        int index = FindNextAvailable();

        return index >= 0 && SwitchTo(index);
    }

    public bool SwitchTo(int index)
    {
        if (_currentIndex < 0 || index == _currentIndex || index < 0 || index >= _members.Count)
            return false;

        IPartyMember previous = _members[_currentIndex];
        IPartyMember next = _members[index];

        if (IsLeaving(next) || next.IsDead)
            return false;

        // 죽은 캐릭터는 패링도 타겟 이어받기도 퇴장 모션도 없다
        bool previousDead = previous.IsDead;
        PartySwitchSnapshot snapshot = previousDead ? default : previous.TakeSwitchSnapshot();
        PartySwitchKind kind = PartySwitchRules.DecideKind(snapshot);

        previous.GetView(out float yaw, out float pitch);
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 arrival = previous.Transform.position;

        previous.SetControlled(false);

        // 교체하는 순간 진행 중이던 시간 연출(슬로우, 히트스톱), FOV 펀치, 흔들림을 모두 끊는다. 새 캐릭터의 연출은 이 뒤에 나온다.
        // 죽어서 빠지는 경우는 사망 연출을 남겨 둔다
        if (!previousDead)
            GameFeel.CancelWorldEffects();

        next.Transform.gameObject.SetActive(true);
        next.SetView(yaw, pitch);
        next.SetControlled(true);

        // 등장: 카메라 뒤에서 이전 캐릭터가 있던 자리로 / 퇴장: 하던 행동을 마친 뒤 카메라 쪽으로
        next.BeginEntrance(new PartyEntranceRequest(arrival, forward, kind, snapshot.Parry,
            PartySwitchRules.GetInheritedTarget(kind, snapshot)));

        // 이전 캐릭터의 수명: 충돌 무시, 교체 순간부터 퇴장이 끝날 때까지 무적
        PartyLeaving leaving = new PartyLeaving(previous, next, -forward);
        leaving.Begin();

        if (previousDead)
            leaving.MarkDead(Time.unscaledTime, _deathHideDelay);

        _leaving.Add(leaving);

        _currentIndex = index;
        _nextSwitchTime = Time.unscaledTime + _switchCooldown;
        Switched?.Invoke(previous, next);

        if (snapshot.Parried)
            ParrySwitched?.Invoke(previous, next, snapshot.Parry.Value);

        return true;
    }

    public int MemberCount => _members.Count;

    public IPartyMember GetMember(int index) => index >= 0 && index < _members.Count ? _members[index] : null;

    // index번 캐릭터가 죽어 있으면 되살린다. 되살렸으면 true (이미 살아 있거나 잘못된 번호면 false).
    // 조작 중이던 캐릭터를 되살리면 다시 조작하고, 전멸이었다면 전멸을 풀어 다시 교체할 수 있게 한다.
    // 조작 중인 캐릭터가 죽어 있는 채로 다른 캐릭터를 되살리면 그 캐릭터로 자동 교체한다 (퇴장 중이면 끝난 뒤).
    public bool ReviveMember(int index)
    {
        if (index < 0 || index >= _members.Count)
            return false;

        IPartyMember member = _members[index];

        if (!member.IsDead)
            return false;

        member.Revive();

        if (member.IsDead)
            return false;

        IsDefeated = false;

        // 되살리면서 입력이 켜질 수 있어서 조작 여부를 다시 정한다 (조작 중인 캐릭터만 입력과 카메라를 받는다)
        bool isCurrent = index == _currentIndex;
        member.SetControlled(isCurrent && _controlEnabled);

        if (isCurrent)
            _autoSwitchPending = false;
        else if (_currentIndex >= 0 && _members[_currentIndex].IsDead)
            _autoSwitchPending = true;

        return true;
    }

    // 죽어 있는 캐릭터를 모두 되살린다
    public void ReviveAllDead()
    {
        for (int i = 0; i < _members.Count; i++)
            ReviveMember(i);
    }

    private bool IsLeaving(IPartyMember member)
    {
        foreach (PartyLeaving leaving in _leaving)
        {
            if (leaving.Member == member)
                return true;
        }

        return false;
    }

    [ContextMenu("테스트: 다음 캐릭터로 교체")]
    private void TestSwitch()
    {
        if (Application.isPlaying)
            TrySwitchToNext();
    }
}
