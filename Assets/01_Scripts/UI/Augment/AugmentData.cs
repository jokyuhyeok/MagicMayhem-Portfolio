using System;
using UnityEngine;

public enum AugmentGrade
{
    Silver,
    Gold,
    Prism
}

public enum AugmentStat
{
    Heal,
    AttackSpeed,
    MoveSpeed,
    AttackPower,
    MaxHealth, // 기존 직렬화 값 유지
    MaxHp,
    SkillDamage,
    RandomAugment,
    BasicAttackPower, // 기본 공격(평타) 피해 증가. 기존 번호가 밀리지 않도록 맨 뒤에 둔다
    ElementGain // 속성 누적치 증가 (적 게이지, 속성 기믹). 기존 번호가 밀리지 않도록 맨 뒤에 둔다
}

public enum AugmentValueKind
{
    Flat,
    Percent
}

// CSV 한 행을 나타내는 데이터. AugmentDatabase 목록에 저장하며 아이콘은 Inspector에서 관리함
[Serializable]
public class AugmentData
{
    public bool Available = true;
    public string Id;
    public string DisplayName;
    public AugmentStat Stat;
    public AugmentValueKind Kind;
    public float Silver, Gold, Prism;
    [TextArea] public string DescriptionTemplate;
    [TextArea] public string ConfirmDescriptionTemplate;
    public Sprite Icon;

    public float GetValue(AugmentGrade grade)
    {
        switch (grade)
        {
            case AugmentGrade.Gold: return Gold;
            case AugmentGrade.Prism: return Prism;
            default: return Silver;
        }
    }

    // {value}를 등급 수치로 치환. 퍼센트 기호는 템플릿에 이미 들어 있음
    public string Describe(AugmentGrade grade)
    {
        return DescriptionTemplate.Replace("{value}", GetValue(grade).ToString("0.##"));
    }
}

// 한 번 뽑힌 카드 1장 (증강 + 등급)
public readonly struct AugmentOffer
{
    public readonly AugmentData Data;
    public readonly AugmentGrade Grade;

    public AugmentOffer(AugmentData data, AugmentGrade grade)
    {
        Data = data;
        Grade = grade;
    }

    public string Description => Data.Describe(Grade);
    public float Value => Data.GetValue(Grade);
}
