#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// 번개 이펙트를 더 밝은 네온 느낌으로 만들고, 필요하면 보라색 계열로 옮기는 에디터 도구.
// 메뉴: Tools > MagicMayhem > Bullet VFX > Apply Neon Boost           (밝기만 올린다)
//       Tools > MagicMayhem > Bullet VFX > Apply Neon Boost + Purple  (밝기 + 보라색 계열로 이동)
//       Tools > MagicMayhem > Bullet VFX > Revert Neon Boost          (밝기와 색 모두 원래대로 되돌린다)
// 어느 쪽을 다시 실행해도 항상 원본 값 기준으로 계산하므로 배율이 겹쳐지지 않는다.
//
// 대상: 05_VFX/PlayerA 아래 프리팹 중 에셋팩 번개 셰이더(HS_Lightning)를 쓰는 파티클이 있는 프리팹
//       (기본공격 Muzzle/Trail/Hit은 이름으로 고른다. Locomotion 폴더는 제외한다)
//       그 프리팹 안의 파티클 색(시작색/수명색/트레일색), 머티리얼 색, Light 색이 보라색 이동 대상이다.
// 보라색 이동 규칙: 파랑~하늘색 계열(BaseHue 근처)만 PurpleHue 쪽으로 옮기고, 원래의 색 차이는 Compress 비율로 남긴다.
//       빨강/주황 같은 따뜻한 색과 흰색/회색은 그대로 둔다. 밝기(HDR 세기)와 채도는 유지한다.
// 에셋팩 원본 프리팹/머티리얼은 수정하지 않는다. 머티리얼은 05_VFX/PlayerA/Bullet/Materials 아래에 복제본을 만들어 연결한다.
// 원본 값은 05_VFX/PlayerA/Bullet/NeonBoostBackup.json 에 저장된다. (지우면 되돌릴 수 없다)
public static class BulletNeonBoost
{
    private const string BulletFolder = "Assets/05_VFX/PlayerA/Bullet";
    private const string SearchFolder = "Assets/05_VFX/PlayerA";
    private const string MaterialFolder = BulletFolder + "/Materials";
    private const string BackupPath = BulletFolder + "/NeonBoostBackup.json";

    // 두께 배율 (1 = 크기를 건드리지 않음)
    private const float ThicknessScale = 1f;

    // 밝기 배율 (번개 머티리얼 Emission 값에 곱한다)
    private const float BrightnessScale = 3f;

    // 기본공격의 스파크 등 보조 파티클은 이 밝기 배율을 쓴다
    private const float SparkBrightnessScale = 2f;

    // 보라색 이동: 에셋팩 번개의 기준 색상(파랑 계열)과 목표 보라 색상 (Hue 0~1, 0.60=파랑, 0.76=보라)
    private const float BaseHue = 0.60f;
    private const float PurpleHue = 0.76f;

    // 기준 색상에서 이 거리(Hue) 안의 색만 옮긴다. 0.18이면 대략 하늘색~보랏빛 파랑까지
    private const float CoolRange = 0.18f;

    // 원래 색들 사이의 차이를 남기는 비율 (0 = 전부 같은 보라, 1 = 차이를 그대로)
    private const float Compress = 0.5f;

    // 이보다 채도가 낮은 색(흰색/회색)은 건드리지 않는다
    private const float MinSaturation = 0.15f;

    private static readonly Target[] s_targets =
    {
        new Target("VFX_PlayerABulletMuzzle", new[] { "Lightning flash" }, new[] { "Sparks" }),
        new Target("VFX_PlayerABulletTrail", new[] { "Lightning bolt 1 loop" }, new[] { "Sparks" }),
        new Target("VFX_PlayerABulletHit", new[] { "Lightning" }, new[] { "Sparks", "Lightning hit white" }),
    };

    private readonly struct Target
    {
        public readonly string PrefabName;
        public readonly string[] BoltNames;
        public readonly string[] GlowNames;

        public Target(string prefabName, string[] boltNames, string[] glowNames)
        {
            PrefabName = prefabName;
            BoltNames = boltNames;
            GlowNames = glowNames;
        }
    }

    [Serializable]
    private class SavedGradient
    {
        [SerializeField] private GradientMode _mode;
        [SerializeField] private List<Vector4> _colorKeys = new List<Vector4>();
        [SerializeField] private List<Vector2> _alphaKeys = new List<Vector2>();

        public static SavedGradient Capture(Gradient gradient)
        {
            SavedGradient saved = new SavedGradient();

            if (gradient == null)
            {
                return saved;
            }

            saved._mode = gradient.mode;

            foreach (GradientColorKey key in gradient.colorKeys)
            {
                saved._colorKeys.Add(new Vector4(key.color.r, key.color.g, key.color.b, key.time));
            }

            foreach (GradientAlphaKey key in gradient.alphaKeys)
            {
                saved._alphaKeys.Add(new Vector2(key.alpha, key.time));
            }

            return saved;
        }

        public Gradient ToGradient()
        {
            Gradient gradient = new Gradient();

            if (_colorKeys.Count == 0 || _alphaKeys.Count == 0)
            {
                return gradient;
            }

            GradientColorKey[] colorKeys = new GradientColorKey[_colorKeys.Count];

            for (int i = 0; i < colorKeys.Length; i++)
            {
                Vector4 k = _colorKeys[i];
                colorKeys[i] = new GradientColorKey(new Color(k.x, k.y, k.z, 1f), k.w);
            }

            GradientAlphaKey[] alphaKeys = new GradientAlphaKey[_alphaKeys.Count];

            for (int i = 0; i < alphaKeys.Length; i++)
            {
                alphaKeys[i] = new GradientAlphaKey(_alphaKeys[i].x, _alphaKeys[i].y);
            }

            gradient.mode = _mode;
            gradient.SetKeys(colorKeys, alphaKeys);
            return gradient;
        }
    }

    [Serializable]
    private class SavedMinMax
    {
        [SerializeField] private int _mode;
        [SerializeField] private Color _colorMin;
        [SerializeField] private Color _colorMax;
        [SerializeField] private SavedGradient _gradientMin = new SavedGradient();
        [SerializeField] private SavedGradient _gradientMax = new SavedGradient();

        public static SavedMinMax Capture(ParticleSystem.MinMaxGradient value)
        {
            SavedMinMax saved = new SavedMinMax();
            saved._mode = (int)value.mode;

            switch (value.mode)
            {
                case ParticleSystemGradientMode.Color:
                    saved._colorMax = value.color;
                    break;
                case ParticleSystemGradientMode.TwoColors:
                    saved._colorMin = value.colorMin;
                    saved._colorMax = value.colorMax;
                    break;
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    saved._gradientMax = SavedGradient.Capture(value.gradient);
                    break;
                case ParticleSystemGradientMode.TwoGradients:
                    saved._gradientMin = SavedGradient.Capture(value.gradientMin);
                    saved._gradientMax = SavedGradient.Capture(value.gradientMax);
                    break;
            }

            return saved;
        }

        public ParticleSystem.MinMaxGradient ToMinMax()
        {
            switch ((ParticleSystemGradientMode)_mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(_colorMax);
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(_colorMin, _colorMax);
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(_gradientMax.ToGradient());
                case ParticleSystemGradientMode.RandomColor:
                    ParticleSystem.MinMaxGradient random = new ParticleSystem.MinMaxGradient(_gradientMax.ToGradient());
                    random.mode = ParticleSystemGradientMode.RandomColor;
                    return random;
                default:
                    return new ParticleSystem.MinMaxGradient(_gradientMin.ToGradient(), _gradientMax.ToGradient());
            }
        }

        // 저장해 둔 원본 값을 보라색 쪽으로 옮긴 결과를 돌려준다
        public ParticleSystem.MinMaxGradient ToMappedMinMax()
        {
            switch ((ParticleSystemGradientMode)_mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(MapColor(_colorMax));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(MapColor(_colorMin), MapColor(_colorMax));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(MapGradient(_gradientMax.ToGradient()));
                case ParticleSystemGradientMode.RandomColor:
                    ParticleSystem.MinMaxGradient random = new ParticleSystem.MinMaxGradient(MapGradient(_gradientMax.ToGradient()));
                    random.mode = ParticleSystemGradientMode.RandomColor;
                    return random;
                default:
                    return new ParticleSystem.MinMaxGradient(MapGradient(_gradientMin.ToGradient()), MapGradient(_gradientMax.ToGradient()));
            }
        }
    }

    [Serializable]
    private class BackupEntry
    {
        [SerializeField] private string _prefab;
        [SerializeField] private string _path;
        [SerializeField] private float _startSizeMultiplier;
        [SerializeField] private float _startSizeXMultiplier;
        [SerializeField] private float _startSizeYMultiplier;
        [SerializeField] private float _startSizeZMultiplier;
        [SerializeField] private float _lengthScale;
        [SerializeField] private float _maxParticleSize;
        [SerializeField] private string _materialGuid;
        [SerializeField] private bool _hasColors;
        [SerializeField] private SavedMinMax _startColor;
        [SerializeField] private SavedMinMax _colorOverLifetime;
        [SerializeField] private SavedMinMax _trailColorOverLifetime;
        [SerializeField] private SavedMinMax _trailColorOverTrail;

        public string Prefab => _prefab;
        public string Path => _path;
        public float StartSizeMultiplier => _startSizeMultiplier;
        public float StartSizeXMultiplier => _startSizeXMultiplier;
        public float StartSizeYMultiplier => _startSizeYMultiplier;
        public float StartSizeZMultiplier => _startSizeZMultiplier;
        public float LengthScale => _lengthScale;
        public float MaxParticleSize => _maxParticleSize;
        public string MaterialGuid => _materialGuid;
        public bool HasColors => _hasColors;
        public SavedMinMax StartColor => _startColor;
        public SavedMinMax ColorOverLifetime => _colorOverLifetime;
        public SavedMinMax TrailColorOverLifetime => _trailColorOverLifetime;
        public SavedMinMax TrailColorOverTrail => _trailColorOverTrail;

        public BackupEntry(string prefab, string path, ParticleSystem ps, ParticleSystemRenderer renderer, string materialGuid)
        {
            ParticleSystem.MainModule main = ps.main;
            _prefab = prefab;
            _path = path;
            _startSizeMultiplier = main.startSizeMultiplier;
            _startSizeXMultiplier = main.startSizeXMultiplier;
            _startSizeYMultiplier = main.startSizeYMultiplier;
            _startSizeZMultiplier = main.startSizeZMultiplier;
            _lengthScale = renderer.lengthScale;
            _maxParticleSize = renderer.maxParticleSize;
            _materialGuid = materialGuid;
            CaptureColors(ps);
        }

        // 이전 버전 백업에는 색이 없다. 그때는 색을 바꾼 적이 없으므로 지금 값이 원본이다
        public void CaptureColors(ParticleSystem ps)
        {
            _startColor = SavedMinMax.Capture(ps.main.startColor);
            _colorOverLifetime = SavedMinMax.Capture(ps.colorOverLifetime.color);
            _trailColorOverLifetime = SavedMinMax.Capture(ps.trails.colorOverLifetime);
            _trailColorOverTrail = SavedMinMax.Capture(ps.trails.colorOverTrail);
            _hasColors = true;
        }
    }

    [Serializable]
    private class LightEntry
    {
        [SerializeField] private string _prefab;
        [SerializeField] private string _path;
        [SerializeField] private Color _color;

        public string Prefab => _prefab;
        public string Path => _path;
        public Color Color => _color;

        public LightEntry(string prefab, string path, Color color)
        {
            _prefab = prefab;
            _path = path;
            _color = color;
        }
    }

    [Serializable]
    private class BackupFile
    {
        [SerializeField] private List<BackupEntry> _entries = new List<BackupEntry>();
        [SerializeField] private List<LightEntry> _lights = new List<LightEntry>();

        public List<BackupEntry> Entries => _entries;
        public List<LightEntry> Lights => _lights;

        public BackupEntry Find(string prefab, string path)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Prefab == prefab && _entries[i].Path == path)
                {
                    return _entries[i];
                }
            }

            return null;
        }

        public LightEntry FindLight(string prefab, string path)
        {
            for (int i = 0; i < _lights.Count; i++)
            {
                if (_lights[i].Prefab == prefab && _lights[i].Path == path)
                {
                    return _lights[i];
                }
            }

            return null;
        }

        public bool HasPrefab(string prefab)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Prefab == prefab)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [MenuItem("Tools/MagicMayhem/Bullet VFX/Apply Neon Boost")]
    public static void Apply()
    {
        Run(true, false);
    }

    [MenuItem("Tools/MagicMayhem/Bullet VFX/Apply Neon Boost + Purple")]
    public static void ApplyPurple()
    {
        Run(true, true);
    }

    [MenuItem("Tools/MagicMayhem/Bullet VFX/Revert Neon Boost")]
    public static void Revert()
    {
        Run(false, false);
    }

    private static void Run(bool apply, bool recolor)
    {
        BackupFile backup = LoadBackup();

        if (!apply && backup.Entries.Count == 0)
        {
            EditorUtility.DisplayDialog("Bullet Neon Boost", "되돌릴 백업(NeonBoostBackup.json)이 없습니다.", "확인");
            return;
        }

        Directory.CreateDirectory(MaterialFolder);
        int changed = 0;
        int prefabs = 0;

        try
        {
            AssetDatabase.StartAssetEditing();

            // 1) 기본공격 Muzzle/Trail/Hit: 이름으로 고른 파티클이 밝기/두께 대상이고, 나머지 파티클은 색만 옮긴다
            for (int t = 0; t < s_targets.Length; t++)
            {
                string path = $"{BulletFolder}/{s_targets[t].PrefabName}.prefab";
                int count = ProcessPrefab(path, s_targets[t].PrefabName, s_targets[t], backup, apply, recolor);
                changed += count;
                prefabs += count > 0 ? 1 : 0;
            }

            // 2) 스킬/전투 VFX: 번개 머티리얼을 쓰는 프리팹을 자동으로 찾는다
            List<string> autoPrefabs = apply ? FindAutoPrefabs() : FindBackedUpAutoPrefabs(backup);

            for (int p = 0; p < autoPrefabs.Count; p++)
            {
                int count = ProcessPrefab(autoPrefabs[p], autoPrefabs[p], null, backup, apply, recolor);
                changed += count;
                prefabs += count > 0 ? 1 : 0;
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        if (apply)
        {
            File.WriteAllText(BackupPath, JsonUtility.ToJson(backup, true));
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        string mode = apply ? (recolor ? "적용(밝기+보라)" : "적용(밝기)") : "되돌림";
        Debug.Log($"[BulletNeonBoost] {mode} 완료: 프리팹 {prefabs}개, 파티클 {changed}개 처리");
    }

    // target이 null이면 자동 모드: 번개 머티리얼이 있는 프리팹이면 안의 파티클 전부를 처리한다
    private static int ProcessPrefab(string prefabPath, string prefabKey, Target? target, BackupFile backup, bool apply, bool recolor)
    {
        if (!File.Exists(prefabPath))
        {
            Debug.LogWarning($"[BulletNeonBoost] 프리팹이 없습니다: {prefabPath}");
            return 0;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        int count = 0;

        try
        {
            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);

            if (!target.HasValue && !backup.HasPrefab(prefabKey) && !HasLightningMaterial(systems))
            {
                return 0;
            }

            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();

                if (renderer == null)
                {
                    continue;
                }

                string path = GetPath(ps.transform, root.transform);
                BackupEntry entry = backup.Find(prefabKey, path);

                if (entry == null)
                {
                    if (!apply)
                    {
                        continue;
                    }

                    entry = new BackupEntry(prefabKey, path, ps, renderer, GetGuid(renderer.sharedMaterial));
                    backup.Entries.Add(entry);
                }
                else if (apply && !entry.HasColors)
                {
                    entry.CaptureColors(ps);
                }

                bool isBolt = false;
                float brightness = 1f;

                if (target.HasValue)
                {
                    isBolt = Array.IndexOf(target.Value.BoltNames, ps.gameObject.name) >= 0;
                    bool isGlow = Array.IndexOf(target.Value.GlowNames, ps.gameObject.name) >= 0;
                    brightness = isBolt ? BrightnessScale : (isGlow ? SparkBrightnessScale : 1f);
                }
                else if (IsLightningMaterial(LoadMaterial(entry.MaterialGuid)))
                {
                    brightness = BrightnessScale;
                }

                if (apply)
                {
                    ApplyBoost(ps, renderer, entry, isBolt, brightness, recolor);
                }
                else
                {
                    Restore(ps, renderer, entry);
                }

                count++;
            }

            count += ProcessLights(root, prefabKey, backup, apply, recolor);

            if (count > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return count;
    }

    private static int ProcessLights(GameObject root, string prefabKey, BackupFile backup, bool apply, bool recolor)
    {
        Light[] lights = root.GetComponentsInChildren<Light>(true);
        int count = 0;

        for (int i = 0; i < lights.Length; i++)
        {
            string path = GetPath(lights[i].transform, root.transform);
            LightEntry entry = backup.FindLight(prefabKey, path);

            if (entry == null)
            {
                if (!apply)
                {
                    continue;
                }

                entry = new LightEntry(prefabKey, path, lights[i].color);
                backup.Lights.Add(entry);
            }

            lights[i].color = (apply && recolor) ? MapColor(entry.Color) : entry.Color;
            count++;
        }

        return count;
    }

    // 05_VFX/PlayerA 아래에서 Bullet(기본공격, 위에서 따로 처리)과 Locomotion(이동용)을 뺀 모든 프리팹
    private static List<string> FindAutoPrefabs()
    {
        List<string> result = new List<string>();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { SearchFolder });

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);

            if (path.StartsWith(BulletFolder + "/", StringComparison.Ordinal) ||
                path.Contains("/Locomotion/"))
            {
                continue;
            }

            result.Add(path);
        }

        return result;
    }

    // Revert 때는 백업에 기록된 자동 모드 프리팹만 돌려놓는다
    private static List<string> FindBackedUpAutoPrefabs(BackupFile backup)
    {
        List<string> result = new List<string>();

        for (int i = 0; i < backup.Entries.Count; i++)
        {
            string key = backup.Entries[i].Prefab;

            if (key.StartsWith("Assets/", StringComparison.Ordinal) && !result.Contains(key))
            {
                result.Add(key);
            }
        }

        return result;
    }

    private static bool HasLightningMaterial(ParticleSystem[] systems)
    {
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystemRenderer renderer = systems[i].GetComponent<ParticleSystemRenderer>();

            if (renderer != null && IsLightningMaterial(renderer.sharedMaterial))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsLightningMaterial(Material material)
    {
        if (material == null || material.shader == null)
        {
            return false;
        }

        // 에셋팩 번개 셰이더(HS_Lightning)를 쓰는 머티리얼만 대상으로 한다
        return material.shader.name.IndexOf("Lightning", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void ApplyBoost(ParticleSystem ps, ParticleSystemRenderer renderer, BackupEntry entry, bool isBolt, float brightness, bool recolor)
    {
        // 항상 원본 값에서 계산한다 (여러 번 실행해도 배율이 누적되지 않는다)
        Restore(ps, renderer, entry);

        if (isBolt)
        {
            ParticleSystem.MainModule main = ps.main;

            if (main.startSize3D)
            {
                main.startSizeXMultiplier = entry.StartSizeXMultiplier * ThicknessScale;
                main.startSizeYMultiplier = entry.StartSizeYMultiplier * ThicknessScale;
                main.startSizeZMultiplier = entry.StartSizeZMultiplier * ThicknessScale;
            }
            else
            {
                main.startSizeMultiplier = entry.StartSizeMultiplier * ThicknessScale;
            }

            // Stretched Billboard는 길이 = 두께 x LengthScale 이라서, 두께만 키우려면 LengthScale을 같은 비율로 줄여 길이를 유지한다
            if (renderer.renderMode == ParticleSystemRenderMode.Stretch)
            {
                renderer.lengthScale = entry.LengthScale / ThicknessScale;
            }

            renderer.maxParticleSize = Mathf.Min(entry.MaxParticleSize * ThicknessScale, 1000f);
        }

        Material source = LoadMaterial(entry.MaterialGuid);

        if (source != null)
        {
            renderer.sharedMaterial = GetMaterial(source, brightness, recolor);
        }

        if (recolor && entry.HasColors)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startColor = entry.StartColor.ToMappedMinMax();

            ParticleSystem.ColorOverLifetimeModule colorModule = ps.colorOverLifetime;

            if (colorModule.enabled)
            {
                colorModule.color = entry.ColorOverLifetime.ToMappedMinMax();
            }

            ParticleSystem.TrailModule trails = ps.trails;

            if (trails.enabled)
            {
                trails.colorOverLifetime = entry.TrailColorOverLifetime.ToMappedMinMax();
                trails.colorOverTrail = entry.TrailColorOverTrail.ToMappedMinMax();
            }
        }
    }

    private static void Restore(ParticleSystem ps, ParticleSystemRenderer renderer, BackupEntry entry)
    {
        ParticleSystem.MainModule main = ps.main;

        if (main.startSize3D)
        {
            main.startSizeXMultiplier = entry.StartSizeXMultiplier;
            main.startSizeYMultiplier = entry.StartSizeYMultiplier;
            main.startSizeZMultiplier = entry.StartSizeZMultiplier;
        }
        else
        {
            main.startSizeMultiplier = entry.StartSizeMultiplier;
        }

        renderer.lengthScale = entry.LengthScale;
        renderer.maxParticleSize = entry.MaxParticleSize;

        Material original = LoadMaterial(entry.MaterialGuid);

        if (original != null)
        {
            renderer.sharedMaterial = original;
        }

        if (entry.HasColors)
        {
            main.startColor = entry.StartColor.ToMinMax();

            ParticleSystem.ColorOverLifetimeModule colorModule = ps.colorOverLifetime;

            if (colorModule.enabled)
            {
                colorModule.color = entry.ColorOverLifetime.ToMinMax();
            }

            ParticleSystem.TrailModule trails = ps.trails;

            if (trails.enabled)
            {
                trails.colorOverLifetime = entry.TrailColorOverLifetime.ToMinMax();
                trails.colorOverTrail = entry.TrailColorOverTrail.ToMinMax();
            }
        }
    }

    // 원본 머티리얼을 복제해 밝기를 올리고(brightness가 1보다 클 때), 색을 보라색 쪽으로 옮긴다(recolor일 때).
    // 바꿀 것이 없으면 복제하지 않고 원본을 그대로 쓴다
    private static Material GetMaterial(Material source, float brightness, bool recolor)
    {
        bool boost = brightness > 1f;
        bool shift = recolor && HasMappableColor(source);

        if (!boost && !shift)
        {
            return source;
        }

        string sourcePath = AssetDatabase.GetAssetPath(source);
        string fileName = Path.GetFileNameWithoutExtension(sourcePath) + "_Neon";

        if (boost)
        {
            fileName += $"_x{brightness:0.#}";
        }

        if (shift)
        {
            fileName += "_Purple";
        }

        string neonPath = $"{MaterialFolder}/{fileName}.mat";
        Material neon = AssetDatabase.LoadAssetAtPath<Material>(neonPath);

        if (neon == null)
        {
            neon = new Material(source);
            AssetDatabase.CreateAsset(neon, neonPath);
        }
        else
        {
            neon.CopyPropertiesFromMaterial(source);
        }

        if (shift)
        {
            Shader shader = source.shader;

            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color)
                {
                    string property = shader.GetPropertyName(i);
                    neon.SetColor(property, MapColor(source.GetColor(property)));
                }
            }
        }

        if (boost)
        {
            if (neon.HasProperty("_Emission"))
            {
                neon.SetFloat("_Emission", source.GetFloat("_Emission") * brightness);
            }
            else if (neon.HasProperty("_TintColor"))
            {
                Color c = neon.GetColor("_TintColor");
                neon.SetColor("_TintColor", new Color(c.r * brightness, c.g * brightness, c.b * brightness, c.a));
            }
            else if (neon.HasProperty("_Color"))
            {
                Color c = neon.GetColor("_Color");
                neon.SetColor("_Color", new Color(c.r * brightness, c.g * brightness, c.b * brightness, c.a));
            }
        }

        EditorUtility.SetDirty(neon);
        return neon;
    }

    private static bool HasMappableColor(Material material)
    {
        Shader shader = material.shader;

        for (int i = 0; i < shader.GetPropertyCount(); i++)
        {
            if (shader.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Color)
            {
                continue;
            }

            Color c = material.GetColor(shader.GetPropertyName(i));
            Color mapped = MapColor(c);

            if (!Mathf.Approximately(mapped.r, c.r) || !Mathf.Approximately(mapped.g, c.g) || !Mathf.Approximately(mapped.b, c.b))
            {
                return true;
            }
        }

        return false;
    }

    // 파랑~하늘색 계열의 색만 PurpleHue 쪽으로 옮긴다. 채도와 밝기(HDR 포함), 알파는 그대로다
    private static Color MapColor(Color color)
    {
        Color.RGBToHSV(color, out float h, out float s, out float v);

        if (s < MinSaturation || v <= 0f)
        {
            return color;
        }

        float d = Mathf.Repeat(h - BaseHue + 0.5f, 1f) - 0.5f;

        if (Mathf.Abs(d) > CoolRange)
        {
            return color;
        }

        float newHue = Mathf.Repeat(PurpleHue + (d * Compress), 1f);
        Color mapped = Color.HSVToRGB(newHue, s, v, true);
        mapped.a = color.a;
        return mapped;
    }

    private static Gradient MapGradient(Gradient gradient)
    {
        GradientColorKey[] colorKeys = gradient.colorKeys;

        for (int i = 0; i < colorKeys.Length; i++)
        {
            colorKeys[i].color = MapColor(colorKeys[i].color);
        }

        Gradient mapped = new Gradient();
        mapped.mode = gradient.mode;
        mapped.SetKeys(colorKeys, gradient.alphaKeys);
        return mapped;
    }

    private static BackupFile LoadBackup()
    {
        if (File.Exists(BackupPath))
        {
            BackupFile loaded = JsonUtility.FromJson<BackupFile>(File.ReadAllText(BackupPath));

            if (loaded != null)
            {
                return loaded;
            }
        }

        return new BackupFile();
    }

    private static string GetGuid(Material material)
    {
        if (material == null)
        {
            return string.Empty;
        }

        return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material));
    }

    private static Material LoadMaterial(string guid)
    {
        if (string.IsNullOrEmpty(guid))
        {
            return null;
        }

        return AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
    }

    private static string GetPath(Transform target, Transform root)
    {
        string path = target.name;

        while (target != root && target.parent != null)
        {
            target = target.parent;
            path = target.name + "/" + path;
        }

        return path;
    }
}
#endif
