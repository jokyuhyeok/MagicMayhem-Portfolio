using UnityEngine;

// 발표(프로토타입)용으로 플레이어 A의 VFX를 한꺼번에 끄는 스위치 값. Resources/PlayerAVfxSettings 에셋 하나에 저장한다.
// 에디터 메뉴 Tools > MagicMayhem > Prototype > PlayerA VFX Off 로 바꾸고, 빌드에도 에셋에 저장된 값이 그대로 들어간다.
// 에셋이 없으면 VFX는 켜진 상태다. 실제로 끄는 일은 PlayerAVfxFilter가 한다.
public class PlayerAVfxSettings : ScriptableObject
{
    public const string ResourceName = "PlayerAVfxSettings";

    [Tooltip("켜면 파티클, 트레일, 선, 이펙트 조명, 잔상을 그리지 않고 총알은 Cube로 보인다. 에디터 메뉴로 바꾼다.")]
    [SerializeField] private bool _vfxOff;

    private static PlayerAVfxSettings s_instance;
    private static bool s_searched;

    public bool VfxOff
    {
        get => _vfxOff;
        set => _vfxOff = value;
    }

    // 에셋이 없으면 false (VFX가 켜진 상태)
    public static bool IsVfxOff
    {
        get
        {
            if (!s_searched)
            {
                s_instance = Resources.Load<PlayerAVfxSettings>(ResourceName);
                s_searched = true;
            }

            return s_instance != null && s_instance.VfxOff;
        }
    }

    // 에셋을 새로 만들거나 바꿨을 때 다시 찾게 한다 (에디터 메뉴가 부른다)
    public static void Refresh()
    {
        s_instance = null;
        s_searched = false;
    }
}
