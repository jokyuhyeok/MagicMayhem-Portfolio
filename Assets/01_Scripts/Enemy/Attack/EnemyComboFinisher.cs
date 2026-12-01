using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 지금 주는 피해가 콤보의 마지막 타인지 알리는 표시. 마지막 타의 판정을 감싸 켜 두면,
    /// 같은 호출 안에서 피해를 받아 처리하는 쪽(플레이어 피격 이벤트를 듣는 <see cref="EnemyAttackHitStop"/> 등)이 이 값을 읽는다.
    /// 피해 정보(DamageInfo)를 바꾸지 않고 적 쪽에서만 구분하기 위해 둔다. 판정이 끝나면 바로 꺼지므로 다른 피해에 남지 않는다.
    /// </summary>
    public static class EnemyComboFinisher
    {
        private static int s_depth;

        public static bool IsActive => s_depth > 0;

        // Enter Play Mode에서 도메인을 다시 불러오지 않아도 남지 않게 시작 때 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_depth = 0;
        }

        // using으로 감싼다. active가 false면 아무것도 켜지 않는다
        public static Scope Begin(bool active = true)
        {
            if (active)
                s_depth++;

            return new Scope(active);
        }

        public readonly struct Scope : IDisposable
        {
            private readonly bool _active;

            public Scope(bool active)
            {
                _active = active;
            }

            public void Dispose()
            {
                if (_active && s_depth > 0)
                    s_depth--;
            }
        }
    }
}
