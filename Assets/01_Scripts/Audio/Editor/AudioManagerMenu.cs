using System.IO;
using UnityEditor;
using UnityEngine;

// Tools/Audio/오디오 매니저 열기 — 프리팹이 없으면 만들고, 인스펙터에 띄운다
public static class AudioManagerMenu
{
    public const string PrefabPath = "Assets/06_Audio/Resources/AudioManager.prefab";

    [MenuItem("Tools/Audio/오디오 매니저 열기", priority = 0)]
    public static void Open()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) prefab = CreatePrefab();
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
    }

    public static GameObject CreatePrefab()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath)!);
        var go = new GameObject("AudioManager");
        go.AddComponent<AudioManager>();
        go.AddComponent<AudioEventHooks>();
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        return prefab;
    }
}
