using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// 전체 증강 목록과 등급 가중치를 한 에셋에 보관함
[CreateAssetMenu(menuName = "Augment/Augment Database", fileName = "AugmentDatabase")]
public class AugmentDatabase : ScriptableObject
{
    [FormerlySerializedAs("Perks")] public List<AugmentData> Augments = new();
    // 인덱스 = AugmentGrade 순서 (Silver, Gold, Prism). 상대 가중치라 합이 100일 필요 없음
    public float[] GradeWeights = { 60, 30, 10 };

    public bool CanReroll(int shownCount)
    {
        return Augments.FindAll(p => p != null && p.Available).Count > shownCount;
    }

    // 패널마다 등급을 한 번 뽑고, 같은 등급의 서로 다른 증강 count개
    public AugmentOffer[] Roll(int count)
    {
        AugmentGrade grade = RollGrade();
        var pool = Augments.FindAll(p => p != null && p.Available);
        var result = new AugmentOffer[Mathf.Min(count, pool.Count)];
        for (int i = 0; i < result.Length; i++)
        {
            int pick = Random.Range(0, pool.Count);
            result[i] = new AugmentOffer(pool[pick], grade);
            pool.RemoveAt(pick);
        }

        return result;
    }

    // 리롤: 지금 보이는 증강을 뺀 나머지에서 증강을 뽑고, 등급도 가중치로 다시 뽑는다 (같은 등급이 다시 나와도 됨)
    public AugmentOffer RollReplacement(AugmentOffer[] current)
    {
        var pool = Augments.FindAll(p => p != null && p.Available);
        foreach (AugmentOffer offer in current) pool.Remove(offer.Data);

        AugmentData pick = pool[Random.Range(0, pool.Count)];
        return new AugmentOffer(pick, RollGrade());
    }

    public AugmentOffer Resolve(AugmentOffer offer)
    {
        if (offer.Data.Stat != AugmentStat.RandomAugment) return offer;
        var pool = Augments.FindAll(p => p != null && p.Available &&
            (p.Stat == AugmentStat.ElementGain || p.Stat == AugmentStat.MaxHp || p.Stat == AugmentStat.MaxHealth ||
             p.Stat == AugmentStat.AttackPower || p.Stat == AugmentStat.BasicAttackPower || p.Stat == AugmentStat.SkillDamage));
        if (pool.Count == 0) throw new System.InvalidOperationException("랜덤 증강 대상이 없습니다.");
        return new AugmentOffer(pool[Random.Range(0, pool.Count)], RollGrade());
    }

    private AugmentGrade RollGrade()
    {
        float total = 0;
        foreach (float w in GradeWeights) total += w;
        float r = Random.value * total;
        for (int i = 0; i < GradeWeights.Length; i++)
        {
            r -= GradeWeights[i];
            if (r <= 0)
            {
                return (AugmentGrade)i;
            }
        }

        return AugmentGrade.Silver;
    }
}