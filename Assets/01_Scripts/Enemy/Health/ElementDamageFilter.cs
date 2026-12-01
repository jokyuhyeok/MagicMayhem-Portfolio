using UnityEngine;

namespace Enemy
{
    // 속성 기믹 몬스터용. 지정한 속성의 피해만 받고 나머지 명중은 무시한다 (불 몬스터는 전기만, 전기 몬스터는 불만)
    // EnemyHealth와 같은 오브젝트에 붙인다. 없으면 기존처럼 모든 피해를 받는다
    [RequireComponent(typeof(EnemyHealth))]
    public class ElementDamageFilter : MonoBehaviour
    {
        [Tooltip("이 속성의 피해만 받는다")]
        [SerializeField] private DamageElement _vulnerableElement = DamageElement.Lightning;

        public bool Accepts(DamageInfo info)
        {
            return info.Element == _vulnerableElement;
        }
    }
}
