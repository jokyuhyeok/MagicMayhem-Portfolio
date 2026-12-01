using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace UI
{
    // 미니맵을 "지도처럼" 굽는다. 실제 모습 대신 종류별 단색으로 칠해 위에서 찍는다.
    //   길은 밝은 회보라, 건물은 라벤더, 녹지와 물은 색을 눌러 구분한다.
    //   나무·차량·전선·소품처럼 지도에 필요 없는 것은 빼고 찍는다.
    // 종류는 계층 이름(City/Buildings, Roads, Streets…)과 셰이더 이름으로 고른다. 맵 구성이 바뀌면 아래 키워드를 고친다.
    // 굽는 동안만 머티리얼·렌더러를 바꾸고 끝나면 모두 되돌린다 (씬은 저장하지 않는다).
    public static class MinimapStylizedBaker
    {
        private const string OutputFolder = "Assets/07_UI/Minimap";
        private const int LongSidePixels = 2048;
        private const float Margin = 8f;

        private enum Kind
        {
            Hidden,
            Ground,
            Green,
            Water,
            Road,
            Rail,
            Building,
        }

        private static readonly Dictionary<Kind, Color> s_colors = new()
        {
            { Kind.Ground, new Color32(113, 104, 131, 255) },
            { Kind.Green, new Color32(124, 133, 139, 255) },
            { Kind.Water, new Color32(111, 137, 174, 255) },
            { Kind.Road, new Color32(216, 206, 230, 255) },
            { Kind.Rail, new Color32(138, 126, 155, 255) },
            { Kind.Building, new Color32(168, 153, 191, 255) },
        };

        private static readonly Color s_background = new Color32(98, 87, 119, 255);
        private static readonly Color s_buildingOutline = new Color32(110, 94, 139, 255);

        // 계층의 가장 안쪽 이름부터 바깥쪽으로 올라가며 검사하고, 한 이름 안에서는 위 규칙이 이긴다
        // (예: "Road and Sidewalks"는 그 이름에서 길로 정해지고, 이름이 애매한 "Wall"은 부모 "Houses"에서 건물로 정해진다)
        private static readonly (Kind Kind, string[] Words)[] s_rules =
        {
            (Kind.Hidden, new[] { "WavePoint", "ArenaBoundar", "PlayAreaBounds", "Infrastructure", "Wire", "Cable", "Pole", "Catenary", "Feeder", "Signal", "Vehicles", "Car", "Train", "Bicycle", "Vending", "Tree", "Bush", "Lamp", "Light", "Bench", "Fence", "Rack", "Toilet", "NPC", "Barrier", "Blocker", "Far" }),
            (Kind.Water, new[] { "Water", "Riverbed" }),
            (Kind.Rail, new[] { "Railway", "Track", "Rail" }),
            (Kind.Road, new[] { "Roads", "Road", "Street", "Lane", "Sidewalk", "Paving", "Bridge", "Junction", "Ramp", "Connector", "Link", "Entry", "Exit", "Crossing" }),
            (Kind.Building, new[] { "Buildings", "Building", "Station", "Shop", "House", "Apartment", "Roof", "Shrine", "Interior", "Landmarks" }),
            (Kind.Green, new[] { "Park", "Field", "Garden", "Grass", "Levee", "Flower", "Nature", "Yard" }),
            (Kind.Ground, new[] { "Terrain", "Chunk", "Environment" }),
        };

        [MenuItem("Tools/Minimap/Bake Stylized (Current Scene)")]
        private static void BakeFromMenu()
        {
            string path = Bake(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Minimap", path != null ? $"{path}\n지도 스타일 미니맵을 구워 MinimapView에 연결했습니다. 씬을 저장하세요." : "구울 지형을 찾지 못했습니다.", "확인");
        }

        // 씬의 지도 스타일 미니맵을 굽고 그 씬의 MinimapView에 연결한다. 만든 PNG 경로를 돌려준다 (실패하면 null)
        public static string Bake(Scene scene)
        {
            if (!TryGetBounds(scene, out Bounds bounds)) return null;

            float scale = LongSidePixels / Mathf.Max(bounds.size.x, bounds.size.z);
            int width = Mathf.Max(64, Mathf.RoundToInt(bounds.size.x * scale));
            int height = Mathf.Max(64, Mathf.RoundToInt(bounds.size.z * scale));

            Texture2D image = Capture(scene, bounds, width, height);
            AddBuildingOutlines(image);

            Directory.CreateDirectory(OutputFolder);
            string sceneName = Path.GetFileNameWithoutExtension(scene.path);
            if (string.IsNullOrEmpty(sceneName))
            {
                sceneName = "Untitled";
            }

            string imagePath = $"{OutputFolder}/{sceneName}_MinimapStylized.png";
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
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            MinimapData data = AssetDatabase.LoadAssetAtPath<MinimapData>(dataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<MinimapData>();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            var serializedData = new SerializedObject(data);
            serializedData.FindProperty("_texture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
            serializedData.FindProperty("_worldMin").vector2Value = new Vector2(bounds.min.x, bounds.min.z);
            serializedData.FindProperty("_worldSize").vector2Value = new Vector2(bounds.size.x, bounds.size.z);
            serializedData.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(data);

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MinimapView view in root.GetComponentsInChildren<MinimapView>(true))
                {
                    var serializedView = new SerializedObject(view);
                    SerializedProperty dataProperty = serializedView.FindProperty("_data");
                    if (dataProperty.objectReferenceValue == data)
                    {
                        continue;
                    }

                    dataProperty.objectReferenceValue = data;
                    serializedView.ApplyModifiedProperties();
                    EditorSceneManager.MarkSceneDirty(scene);
                }
            }

            return imagePath;
        }

        // 플레이 구역 벽(PlayAreaBounds)이 있으면 그 범위, 없으면 지형 전체
        private static bool TryGetBounds(Scene scene, out Bounds bounds)
        {
            bounds = default;
            bool found = false;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform candidate in root.GetComponentsInChildren<Transform>())
                {
                    if (candidate.name != "PlayAreaBounds")
                    {
                        continue;
                    }

                    foreach (Collider wall in candidate.GetComponentsInChildren<Collider>())
                    {
                        if (!wall.enabled || wall.isTrigger)
                        {
                            continue;
                        }

                        Bounds wallBounds = GetWallBounds(wall);
                        if (wallBounds.size == Vector3.zero)
                        {
                            continue;
                        }

                        if (found)
                        {
                            bounds.Encapsulate(wallBounds);
                        }
                        else
                        {
                            bounds = wallBounds;
                            found = true;
                        }
                    }
                }
            }

            if (!found)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
                    {
                        if (Classify(renderer) != Kind.Ground) continue;
                        if (found) bounds.Encapsulate(renderer.bounds);
                        else { bounds = renderer.bounds; found = true; }
                    }
                }
            }

            if (!found) return false;
            bounds.Expand(new Vector3(Margin * 2f, 0f, Margin * 2f));
            bounds.SetMinMax(new Vector3(bounds.min.x, -50f, bounds.min.z), new Vector3(bounds.max.x, 200f, bounds.max.z));
            return true;
        }

        private static Bounds GetWallBounds(Collider wall)
        {
            if (wall is not BoxCollider box)
            {
                return wall.bounds;
            }

            Vector3 half = box.size * 0.5f;
            Transform wallTransform = box.transform;
            Vector3 x = wallTransform.TransformVector(new Vector3(half.x, 0f, 0f));
            Vector3 y = wallTransform.TransformVector(new Vector3(0f, half.y, 0f));
            Vector3 z = wallTransform.TransformVector(new Vector3(0f, 0f, half.z));
            var extent = new Vector3(
                Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            return new Bounds(wallTransform.TransformPoint(box.center), 2f * extent);
        }

        private static Kind Classify(Renderer renderer)
        {
            if (renderer is not MeshRenderer) return Kind.Hidden;

            foreach (Material material in renderer.sharedMaterials)
            {
                if (material != null && material.shader != null && material.shader.name.Contains("Water")) return Kind.Water;
            }

            for (Transform t = renderer.transform; t != null; t = t.parent)
            {
                // "RiverBridge" 같은 이름과 헷갈리지 않게 강 묶음은 이름이 정확히 River일 때만
                if (t.name == "River") return Kind.Water;

                foreach ((Kind kind, string[] words) in s_rules)
                {
                    foreach (string word in words)
                    {
                        if (t.name.Contains(word)) return kind;
                    }
                }
            }

            return Kind.Hidden;
        }

        private static Texture2D Capture(Scene scene, Bounds bounds, int width, int height)
        {
            var materials = new Dictionary<Kind, Material>();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (KeyValuePair<Kind, Color> pair in s_colors)
            {
                var material = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                material.SetColor("_BaseColor", pair.Value);
                materials[pair.Key] = material;
            }

            var originalMaterials = new Dictionary<Renderer, Material[]>();
            var originalEnabled = new Dictionary<Renderer, bool>();
            var hiddenOthers = new List<GameObject>();
            var features = new List<(ScriptableRendererFeature Feature, bool Active)>();

            GameObject cameraObject = new GameObject("MinimapStylizedBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture renderTexture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previousActive = RenderTexture.active;
            bool sceneFog = RenderSettings.fog;
            bool isPreviewScene = EditorSceneManager.IsPreviewScene(scene);
            if (isPreviewScene)
            {
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
            }

            try
            {
                // 다른 열린 씬은 찍히지 않게 잠시 끈다
                for (int i = 0; !isPreviewScene && i < SceneManager.sceneCount; i++)
                {
                    Scene other = SceneManager.GetSceneAt(i);
                    if (other == scene || !other.isLoaded) continue;
                    foreach (GameObject root in other.GetRootGameObjects())
                    {
                        if (!root.activeSelf) continue;
                        root.SetActive(false);
                        hiddenOthers.Add(root);
                    }
                }

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
                    {
                        originalEnabled[renderer] = renderer.enabled;
                        Kind kind = Classify(renderer);
                        if (kind == Kind.Hidden)
                        {
                            renderer.enabled = false;
                            continue;
                        }

                        originalMaterials[renderer] = renderer.sharedMaterials;
                        var replaced = new Material[renderer.sharedMaterials.Length];
                        for (int m = 0; m < replaced.Length; m++) replaced[m] = materials[kind];
                        renderer.sharedMaterials = replaced;
                    }
                }

                // 외곽선·화면 어둡게 같은 화면 효과가 단색을 바꾸지 않게 굽는 동안만 끈다
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                {
                    var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(urp) as ScriptableRendererData[];
                    if (list != null)
                    {
                        foreach (ScriptableRendererData data in list)
                        {
                            if (data == null) continue;
                            foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                            {
                                if (feature == null) continue;
                                features.Add((feature, feature.isActive));
                                feature.SetActive(false);
                            }
                        }
                    }
                }

                Camera camera = cameraObject.AddComponent<Camera>();
                if (isPreviewScene)
                {
                    camera.scene = scene;
                }

                camera.orthographic = true;
                camera.orthographicSize = bounds.size.z * 0.5f;
                camera.aspect = bounds.size.x / bounds.size.z;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = s_background;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = bounds.size.y + 20f;
                camera.targetTexture = renderTexture;
                camera.transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.max.y + 10f, bounds.center.z), Quaternion.Euler(90f, 0f, 0f));

                UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
                cameraData.renderShadows = false;
                cameraData.renderPostProcessing = false;
                cameraData.antialiasing = AntialiasingMode.None;

                RenderSettings.fog = false;
                camera.Render();

                RenderTexture.active = renderTexture;
                var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                image.Apply();
                camera.targetTexture = null;
                return image;
            }
            finally
            {
                foreach ((ScriptableRendererFeature feature, bool active) in features) feature.SetActive(active);
                foreach (KeyValuePair<Renderer, Material[]> pair in originalMaterials)
                {
                    if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
                }
                foreach (KeyValuePair<Renderer, bool> pair in originalEnabled)
                {
                    if (pair.Key != null) pair.Key.enabled = pair.Value;
                }
                foreach (GameObject root in hiddenOthers)
                {
                    if (root != null) root.SetActive(true);
                }
                foreach (Material material in materials.Values) Object.DestroyImmediate(material);

                RenderSettings.fog = sceneFog;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(renderTexture);
                Object.DestroyImmediate(cameraObject);
            }
        }

        // 건물 색 픽셀 중 가장자리(이웃이 건물이 아님)를 진하게 칠해 네모가 또렷하게 보이게 한다
        private static void AddBuildingOutlines(Texture2D image)
        {
            int width = image.width;
            int height = image.height;
            Color32[] pixels = image.GetPixels32();
            Color32 building = s_colors[Kind.Building];
            Color32 outline = s_buildingOutline;
            var isBuilding = new bool[pixels.Length];

            for (int i = 0; i < pixels.Length; i++) isBuilding[i] = Near(pixels[i], building);

            var result = (Color32[])pixels.Clone();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    if (!isBuilding[index]) continue;

                    bool edge = x == 0 || y == 0 || x == width - 1 || y == height - 1
                        || !isBuilding[index - 1] || !isBuilding[index + 1]
                        || !isBuilding[index - width] || !isBuilding[index + width];
                    if (edge) result[index] = outline;
                }
            }

            image.SetPixels32(result);
            image.Apply();
        }

        private static bool Near(Color32 a, Color32 b)
        {
            return Mathf.Abs(a.r - b.r) <= 6 && Mathf.Abs(a.g - b.g) <= 6 && Mathf.Abs(a.b - b.b) <= 6;
        }
    }
}
