using UnityEngine;

// Player B 공용 수치를 어디서든 읽는 창구. 영역별로 읽는다: PlayerBStat.Locomotion.MoveSpeed, PlayerBStat.Health.MaxHealth ...
// 영역마다 에셋이 따로 있고(Assets/Resources/Stat/PlayerB/<클래스 이름>.asset), 처음 읽을 때 한 번 불러와 기억한다 (A의 PlayerAStat과 같은 방식)
// 수치를 추가할 때는 해당 영역의 *StatData 클래스에만 칸을 더하면 된다 (이 파일은 고치지 않는다)
// 행동별 수치(회피, 콤보, 급강하, 교체, 스킬)는 각 컴포넌트에 끼우는 데이터 에셋에 따로 있다
public static class PlayerBStat
{
    private const string ResourceFolder = "Stat/PlayerB/"; // Resources 폴더 기준 경로

    private static PlayerBLocomotionStatData s_locomotion;
    private static PlayerBCameraStatData s_camera;
    private static PlayerBTargetingStatData s_targeting;
    private static PlayerBHealthStatData s_health;
    private static PlayerBAirSkillStatData s_airSkill;

    // 에디터에서 Domain Reload를 끈 경우에도 Play마다 새로 불러오도록 비운다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_locomotion = null;
        s_camera = null;
        s_targeting = null;
        s_health = null;
        s_airSkill = null;
    }

    // 이동, 점프, 중력
    public static PlayerBLocomotionStatData Locomotion
    {
        get
        {
            if (s_locomotion == null) s_locomotion = Load<PlayerBLocomotionStatData>();
            return s_locomotion;
        }
    }

    // 시점, 카메라 추적
    public static PlayerBCameraStatData Camera
    {
        get
        {
            if (s_camera == null) s_camera = Load<PlayerBCameraStatData>();
            return s_camera;
        }
    }

    // 적 고정 (휠 클릭)
    public static PlayerBTargetingStatData Targeting
    {
        get
        {
            if (s_targeting == null) s_targeting = Load<PlayerBTargetingStatData>();
            return s_targeting;
        }
    }

    // 체력, 피격
    public static PlayerBHealthStatData Health
    {
        get
        {
            if (s_health == null) s_health = Load<PlayerBHealthStatData>();
            return s_health;
        }
    }

    // 공중 스킬 시전 (내리꽂기·착지)
    public static PlayerBAirSkillStatData AirSkill
    {
        get
        {
            if (s_airSkill == null) s_airSkill = Load<PlayerBAirSkillStatData>();
            return s_airSkill;
        }
    }

    // Resources/Stat/PlayerB/<클래스 이름>을 불러온다
    // 에셋을 못 찾으면 게임이 멈추지 않게 코드에 적힌 기본값으로 임시 데이터를 만들고 에러를 남긴다
    private static T Load<T>() where T : ScriptableObject
    {
        string path = ResourceFolder + typeof(T).Name;
        T loaded = Resources.Load<T>(path);

        if (loaded != null) return loaded;

        Debug.LogError($"Resources/{path}.asset 을 찾지 못했습니다. 기본값을 사용합니다. " +
                       "Project 창에서 Create > PlayerB > Stat 으로 만들어 Assets/Resources/Stat/PlayerB 에 두세요");

        return ScriptableObject.CreateInstance<T>();
    }
}
