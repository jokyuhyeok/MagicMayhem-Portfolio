using UnityEngine;
using System;

// -------------------------------------------------------
// "지금 누가 B를 쓰고 있는지"를 정하는 심판
// 
// 왜 필요한가?
//  공격 중에 스킬을 누르면? 회피 중에 맞으면?
//  두 행동이 동시에 캐릭터를 움직이면 모션과 이동이 꼬인다
//  따라서 공격, 스킬, 회피, 피격은 시작하기 전에 반드시 여기서 B 사용 허락을 받는다.
//
// 우선순위 - 숫자가 클수록 강하다
//  공격 = 급강하 베기 = 스킬 - 1, 회피 - 2, 피격 = 3, 교체 퇴장·등장 = 4
//
// 허락하는 규칙
//  1. 같은 행동이면 -> 허락 (예시 : 1타 중에 2타로 콤보 이어가기)
//  2. 아무도 안 쓰고 있으면 -> 허락
//  3. 지금 행동이 후반 구간이면 -> 누구든 허락
//  4. 그 외에는 -> 우선순위가 "더 높으면" 허락
//  5. 공격·급강하 베기 중에 스킬 -> 거절. 단, 공격이 후반 구간이면 허락 (A와 같음. 공격 중 누른 스킬은 PlayerBSkill이 잠깐 기억했다가 이때 쓴다)
//  6. 스킬 중에 피격 -> 스킬 데이터의 슈퍼아머가 켜져 있으면 거절 (체력은 깎이고 연출만 난다). 끄면 피격이 스킬을 끊는다
//  7. 스킬 중에 회피 -> 스킬 데이터의 회피 취소가 꺼져 있으면 거절. 켜면 회피가 스킬을 끊는다
//     기본값은 11/13 회의대로 모든 스킬 슈퍼아머 켬·회피 취소 끔 (A와 같다). 스킬이 SetSkillProtection으로 알린다
//  0. 죽어 있으면 -> 모두 거절 (Die로 진행 중인 행동도 끊는다. Revive로 풀린다)
//
// 예시
// 공격 중 (1)에 스킬 (1) -> 같은 숫자라 거절. 단, 공격이 후반 구간이면 허락
//
// 후반 구간이란?
// 모션의 뒷 부분(칼을 거두거나 자세를 정리하는 부분)
// 행동이 직접 "지금부터 후반 구간"이라고 알려준다
// 후반 구간에는 다음 행동이 바로 이어질 수 있게 열어둔다
// -------------------------------------------------------------------------
public class PlayerBActionOwner : MonoBehaviour
{
    public PlayerBActionType CurrentAction { get; private set; } = PlayerBActionType.None;

    // 지금 행동이 "후반 구간" 인지 판단
    // true면 끊고 들어올 수 있음. 행동이 바뀌면 자동으로 false
    public bool IsInRecovery { get; private set; }

    // 지금 스킬의 보호 (스킬이 시작할 때 알린다. 행동이 바뀌면 기본값으로 돌아간다)
    private bool _skillSuperArmor = true;
    private bool _skillDodgeCancel;

    // 죽어 있는가 (PlayerBDeath가 켜고 끈다). 죽어 있으면 어떤 행동도 시작하지 못한다
    public bool IsDead { get; private set; }

    // 행동이 바뀔 때 알려준다 (이전 행동, 새 행동)
    // 예: 공격 중 회피 -> (Attack, Dodge) 전달, 공격 - "아, 내가 끊겼구나"
    public event Action<PlayerBActionType, PlayerBActionType> ActionChanged;

    // ------------ 행동이 부르는 함수 -----------

    // B 사용권을 요청한다 (받으면 true)
    public bool TryBeginAction(PlayerBActionType next)
    {
        if (!CanBegin(next)) return false;

        ChangeAction(next);
        return true;
    }

    // 행동이 끝나면 사용권을 돌려준다 (owner - 내가 B를 쓰고 있는 행동이다)
    public bool EndAction(PlayerBActionType owner)
    {
        if (CurrentAction != owner) return false;

        ChangeAction(PlayerBActionType.None);
        return true;
    }

    // 후반 구간을 켜고 끈다
    // 현재 B 사용자만 바꿀 수 있다
    public void SetRecovery(PlayerBActionType owner, bool inRecovery)
    {
        if (CurrentAction == owner)
        {
            IsInRecovery = inRecovery;
        }
    }

    // 스킬이 사용권을 얻은 뒤 부른다: 슈퍼아머(피격으로 안 끊김), 회피 취소(회피로 끊김)
    public void SetSkillProtection(bool superArmor, bool canDodgeCancel)
    {
        if (CurrentAction != PlayerBActionType.Skill) return;

        _skillSuperArmor = superArmor;
        _skillDodgeCancel = canDodgeCancel;
    }

    // ------------ 사망이 부르는 함수 -----------

    // 죽음: 진행 중인 행동을 끊고(사용권을 비우면 그 행동의 OnInterrupted가 불린다) 이후 시작을 막는다
    public void Die()
    {
        IsDead = true;
        ChangeAction(PlayerBActionType.None);
    }

    // 되살아남: 다시 행동을 시작할 수 있다
    public void Revive()
    {
        IsDead = false;
    }

    // ------------ 내부 규칙 -------------

    // 이 행동을 시작해도 되는지 허락 (위의 "허락하는 규칙" 0~7)
    private bool CanBegin(PlayerBActionType next)
    {
        if (IsDead || next == PlayerBActionType.None) return false;

        if (CurrentAction == next) return true;

        if (CurrentAction == PlayerBActionType.None) return true;

        bool attacking = CurrentAction == PlayerBActionType.Attack || CurrentAction == PlayerBActionType.AirAttack;

        if (attacking && next == PlayerBActionType.Skill) return IsInRecovery;

        // 스킬 중: 슈퍼아머면 피격을, 회피 취소가 꺼져 있으면 회피를 거절한다
        if (CurrentAction == PlayerBActionType.Skill)
        {
            if (next == PlayerBActionType.Hit && _skillSuperArmor) return false;
            if (next == PlayerBActionType.Dodge && !_skillDodgeCancel) return false;
        }

        if (IsInRecovery) return true;

        return GetPriority(next) > GetPriority(CurrentAction);
    }

    // 행동의 우선순위 세기 (숫자가 클수록 우선순위가 높다)
    private static int GetPriority(PlayerBActionType action)
    {
        if (action == PlayerBActionType.Attack || action == PlayerBActionType.AirAttack || action == PlayerBActionType.Skill) return 1;

        if (action == PlayerBActionType.Dodge) return 2;

        if (action == PlayerBActionType.Hit) return 3;

        if (action == PlayerBActionType.Transition) return 4;

        return 0; // None
    }

    // B 사용자를 바꾸고, 구독자에게 알린다
    private void ChangeAction(PlayerBActionType next)
    {
        if (CurrentAction == next) return;

        PlayerBActionType previous = CurrentAction;
        CurrentAction = next;
        IsInRecovery = false; // 새 행동 시작 시, 후반 구간 끄기
        _skillSuperArmor = true; // 스킬 보호는 기본값으로 (새 스킬이 다시 알린다)
        _skillDodgeCancel = false;

        // 행동이 바뀌었다고 알림
        ActionChanged?.Invoke(previous, next);
    }
}