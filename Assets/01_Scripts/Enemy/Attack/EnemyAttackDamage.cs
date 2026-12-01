using UnityEngine;

namespace Enemy
{
    internal static class EnemyAttackDamage
    {
        public static int Calculate(float damageAfterMultipliers)
        {
            return Mathf.CeilToInt(damageAfterMultipliers * 0.5f);
        }
    }
}
