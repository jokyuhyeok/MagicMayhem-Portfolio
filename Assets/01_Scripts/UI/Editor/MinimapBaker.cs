using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace UI
{
    // 열려 있는 씬의 지형을 위에서 한 장 찍어 미니맵 이미지(PNG)와 MinimapData로 저장하는 에디터 메뉴.
    public static class MinimapBaker
    {
        private const string OutputFolder = "Assets/07_UI/Minimap";
        private const int LongSidePixels = 2048;
        private const float Padding = 5f;

        // Default + Water(도시 맵). Player, UI, WorldUI는 찍지 않는다.
        private const int TerrainLayers = (1 << 0) | (1 << 4);

        private static readonly Color s_backgroundColor = new Color(0.05f, 0.06f, 0.08f, 1f);

        [MenuItem("Tools/Minimap/Bake Current Scene")]
        private static void BakeCurrentScene()
        {
            Scene scene = SceneManager.GetActiveScene();

            if (!TryGetTerrainBounds(out Bounds bounds))
            {
                EditorUtility.DisplayDialog("Minimap", "이 씬에서 Default/Water 레이어의 지형을 찾지 못했습니다.", "확인");

                return;
            }

            bounds.Expand(new Vector3(Padding * 2f, 0f, Padding * 2f));

            float scale = LongSidePixels / Mathf.Max(bounds.size.x, bounds.size.z);
            int width = Mathf.Max(64, Mathf.RoundToInt(bounds.size.x * scale));
            int height = Mathf.Max(64, Mathf.RoundToInt(bounds.size.z * scale));

            Texture2D image = Capture(bounds, width, height);

            Directory.CreateDirectory(OutputFolder);
            string sceneName = string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name;
            string imagePath = $"{OutputFolder}/{sceneName}_Minimap.png";
            string dataPath = $"{OutputFolder}/{sceneName}_MinimapData.asset";

            File.WriteAllBytes(imagePath, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(imagePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(imagePath) is TextureImporter importer)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = LongSidePixels;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            MinimapData data = AssetDatabase.LoadAssetAtPath<MinimapData>(dataPath);

            if (data == null)
            {
                data = ScriptableObject.CreateInstance<MinimapData>();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            SerializedObject serializedData = new SerializedObject(data);
            serializedData.FindProperty("_texture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
            serializedData.FindProperty("_worldMin").vector2Value = new Vector2(bounds.min.x, bounds.min.z);
            serializedData.FindProperty("_worldSize").vector2Value = new Vector2(bounds.size.x, bounds.size.z);
            serializedData.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            int assigned = AssignToViews(data);
            string assignedText = assigned > 0
                ? $"씬의 MinimapView {assigned}개에 연결했습니다. 씬을 저장하세요."
                : "씬에 MinimapView가 없습니다. CombatHUD의 Minimap에 직접 연결하세요.";

            EditorUtility.DisplayDialog("Minimap", $"{imagePath}\n{width} x {height}px 로 구웠습니다.\n{assignedText}", "확인");
            EditorGUIUtility.PingObject(data);
        }

        private static bool TryGetTerrainBounds(out Bounds bounds)
        {
            bounds = default;
            bool found = false;

            foreach (MeshRenderer renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if ((TerrainLayers & (1 << renderer.gameObject.layer)) == 0)
                {
                    continue;
                }

                Encapsulate(ref bounds, ref found, renderer.bounds);
            }

            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain.terrainData == null || (TerrainLayers & (1 << terrain.gameObject.layer)) == 0)
                {
                    continue;
                }

                Bounds terrainBounds = terrain.terrainData.bounds;
                terrainBounds.center += terrain.transform.position;
                Encapsulate(ref bounds, ref found, terrainBounds);
            }

            return found;
        }

        private static void Encapsulate(ref Bounds bounds, ref bool found, Bounds added)
        {
            if (found)
            {
                bounds.Encapsulate(added);
            }
            else
            {
                bounds = added;
                found = true;
            }
        }

        private static Texture2D Capture(Bounds bounds, int width, int height)
        {
            GameObject cameraObject = new GameObject("MinimapBakeCamera")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            RenderTexture renderTexture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousActive = RenderTexture.active;
            bool sceneFog = RenderSettings.fog;

            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = bounds.size.z * 0.5f;
                camera.aspect = bounds.size.x / bounds.size.z;
                camera.cullingMask = TerrainLayers;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = s_backgroundColor;
                camera.allowHDR = false;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = bounds.size.y + 20f;
                camera.targetTexture = renderTexture;
                camera.transform.SetPositionAndRotation(
                    new Vector3(bounds.center.x, bounds.max.y + 10f, bounds.center.z),
                    Quaternion.Euler(90f, 0f, 0f));

                UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
                cameraData.renderShadows = false;
                cameraData.renderPostProcessing = false;

                // 멀리서 내려다보면 안개 때문에 바닥이 뿌옇게 찍히므로 굽는 동안만 끈다.
                RenderSettings.fog = false;
                camera.Render();

                RenderTexture.active = renderTexture;
                Texture2D image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                image.Apply();
                camera.targetTexture = null;

                return image;
            }
            finally
            {
                RenderSettings.fog = sceneFog;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(renderTexture);
                Object.DestroyImmediate(cameraObject);
            }
        }

        private static int AssignToViews(MinimapData data)
        {
            MinimapView[] views = Object.FindObjectsByType<MinimapView>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (MinimapView view in views)
            {
                SerializedObject serializedView = new SerializedObject(view);
                serializedView.FindProperty("_data").objectReferenceValue = data;
                serializedView.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
            }

            return views.Length;
        }
    }
}
