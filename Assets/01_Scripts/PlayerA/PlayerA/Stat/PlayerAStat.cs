using UnityEngine;

// PlayerA 수치의 단일 진입점. 영역별로 읽는다: PlayerAStat.Locomotion.MoveSpeed, PlayerAStat.Dodge.Peace ...
// 영역마다 ScriptableObject 에셋이 따로 있고(Assets/Resources/Stat/PlayerA/<클래스 이름>.asset), 처음 접근할 때 한 번 불러온다.
// 수치를 추가할 때는 해당 영역의 *StatData 클래스에만 필드를 더하면 된다 (이 파일은 고치지 않는다).
public static class PlayerAStat
{
    private const string ResourceFolder = "Stat/PlayerA/";

    private static PlayerALocomotionStatData s_locomotion;
    private static PlayerADodgeStatData s_dodge;
    private static PlayerACombatStatData s_combat;
    private static PlayerATargetingStatData s_targeting;
    private static PlayerACameraStatData s_camera;
    private static PlayerAHealthStatData s_health;
    private static PlayerAParryStatData s_parry;
    private static PlayerAPartyStatData s_party;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 새로 불러오도록 비운다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_locomotion = null;
        s_dodge = null;
        s_combat = null;
        s_targeting = null;
        s_camera = null;
        s_health = null;
        s_parry = null;
        s_party = null;
    }

    // 이동, 점프/중력, 시점
    public static PlayerALocomotionStatData Locomotion => Get(ref s_locomotion);
    // 대시 (평화/전투 프로필, 타이밍 대시)
    public static PlayerADodgeStatData Dodge => Get(ref s_dodge);
    // 전투 상태, 콤보, 총격
    public static PlayerACombatStatData Combat => Get(ref s_combat);
    // 타겟팅
    public static PlayerATargetingStatData Targeting => Get(ref s_targeting);
    // 카메라 추적
    public static PlayerACameraStatData Camera => Get(ref s_camera);
    // 체력, 피격 반응
    public static PlayerAHealthStatData Health => Get(ref s_health);
    // 패링 모션
    public static PlayerAParryStatData Parry => Get(ref s_parry);
    // 캐릭터 교체 때의 퇴장/등장
    public static PlayerAPartyStatData Party => Get(ref s_party);

    private static T Get<T>(ref T cache) where T : ScriptableObject
    {
        if (cache == null)
            cache = Load<T>();

        return cache;
    }

    private static T Load<T>() where T : ScriptableObject
    {
        string name = typeof(T).Name;
        T loaded = Resources.Load<T>(ResourceFolder + name);

        if (loaded != null)
            return loaded;

        // 에셋이 없어도 멈추지 않도록 기본값 인스턴스를 쓴다
        Debug.LogError(
            $"Resources/{ResourceFolder}{name}.asset 을 찾지 못했습니다. 기본값을 사용합니다. " +
            "기존 PlayerAStatData 에셋이 있다면 메뉴 Tools > PlayerA > Migrate Stat Data 로 값을 옮기거나, " +
            "Project 창에서 Create > PlayerA > Stat 로 만들어 Assets/Resources/Stat/PlayerA 에 두세요.");

        return ScriptableObject.CreateInstance<T>();
    }
}
