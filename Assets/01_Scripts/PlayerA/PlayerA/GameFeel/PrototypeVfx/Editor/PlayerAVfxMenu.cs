using UnityEditor;
using UnityEngine;

// 발표용 VFX 끄기 스위치를 에디터 메뉴로 켜고 끈다. 값은 Assets/Resources/PlayerAVfxSettings.asset 에 저장된다 (에셋이 없으면 처음 켤 때 만든다).
// 플레이 중에 눌러도 바로 반영된다. 빌드에는 에셋에 저장된 값이 들어간다.
public static class PlayerAVfxMenu
{
    private const string MenuPath = "Tools/MagicMayhem/Prototype/PlayerA VFX Off (발표용)";
    private const string AssetPath = "Assets/Resources/PlayerAVfxSettings.asset";

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        PlayerAVfxSettings settings = LoadOrCreate();
        Undo.RecordObject(settings, "Toggle PlayerA VFX");
        settings.VfxOff = !settings.VfxOff;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        PlayerAVfxSettings.Refresh();
        Debug.Log(settings.VfxOff ? "[PlayerAVfx] VFX 꺼짐: 파티클/트레일/선/잔상을 그리지 않고 총알은 Cube로 보입니다." : "[PlayerAVfx] VFX 켜짐.");
    }

    [MenuItem(MenuPath, true)]
    private static bool Validate()
    {
        PlayerAVfxSettings settings = AssetDatabase.LoadAssetAtPath<PlayerAVfxSettings>(AssetPath);
        Menu.SetChecked(MenuPath, settings != null && settings.VfxOff);
        return true;
    }

    private static PlayerAVfxSettings LoadOrCreate()
    {
        PlayerAVfxSettings settings = AssetDatabase.LoadAssetAtPath<PlayerAVfxSettings>(AssetPath);

        if (settings != null)
            return settings;

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        settings = ScriptableObject.CreateInstance<PlayerAVfxSettings>();
        AssetDatabase.CreateAsset(settings, AssetPath);
        return settings;
    }
}
