using UnityEngine;

// 일반 공격 패링 데이터 (PlayerBParry가 끼워 쓴다). 만들기: Create > PlayerB > Parry Data
// 패링 구간 길이는 적이 신호에 담아 보내므로 여기에 없다
// 패링 모션은 콤보의 한 타와 같은 모양(조각·판정 구간·다음 타 입력 지점)이라 PlayerBAttack이 그대로 재생한다
[CreateAssetMenu(fileName = "Parry_PlayerB", menuName = "PlayerB/Parry Data")]
public class PlayerBParryData : ScriptableObject
{
    [Tooltip("끄면 구간 안 좌클릭도 일반 공격이 된다 (교체 패링은 그대로)")]
    public bool Enabled = true;

    [Header("Motion")]
    [Tooltip("패링 모션 (막기 + 받아치기). 끝나면 다음 좌클릭은 콤보의 다음 타다")]
    public PlayerBAttackStep Motion;

    [Tooltip("켜면 패링하는 순간 공격한 적 쪽으로 몸을 돌린다")]
    public bool FaceAttacker = true;

    [Header("Block")]
    [Tooltip("막는 시간 여유(초). 적의 타격이 구간 끝보다 조금 늦게 들어와도 막는다")]
    [Min(0f)] public float BlockGrace = 0.15f;

    [Header("Feel")]
    [Tooltip("패링 순간 연출 (히트스톱, 흔들림). 흔들림 방향은 적에게서 B 쪽이다. 비워 두면 없음")]
    public GameFeelProfile ParryFeel;

    [Tooltip("막아 낸 지점에 낼 이펙트. 적이 지점을 안 보내면 B 몸에서 적 쪽으로 ContactDistance만큼 앞")]
    public GameObject ContactEffect;

    [Min(0.01f)] public float ContactEffectScale = 1f;
    [Min(0.1f)] public float ContactEffectLifetime = 2f;

    [Tooltip("적이 지점을 안 보냈을 때 이펙트를 B 몸 중심에서 적 쪽으로 얼마나 앞에 낼지(m)")]
    [Min(0f)] public float ContactDistance = 0.8f;

    // 재생할 수 있는 데이터인가
    public bool IsValid()
    {
        return Motion != null && Motion.IsValid();
    }
}
