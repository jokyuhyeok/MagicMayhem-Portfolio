#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// 이동용 VFX(점프 원형 먼지, 대시 잔상, 대시 시작/급정지 발 물결선)를 만들어 주는 에디터 도구.
// 메뉴: Tools > MagicMayhem > Create Locomotion VFX (전부 다시 만든다)
//       Tools > MagicMayhem > Rebuild FootDust VFX (발 물결선 프리팹만 다시 만든다. 점프/잔상 프리팹을 Inspector에서 고쳤다면 이쪽을 쓴다)
// 05_VFX/PlayerA/Locomotion 아래에 텍스처(Textures), 머티리얼(Materials), 프리팹을 만든다.
//   - 텍스처는 이미 있으면 덮어쓰지 않는다 (직접 바꾼 것을 지키려는 것이다)
//   - 머티리얼과 프리팹은 다시 실행하면 같은 파일을 새 값으로 덮어쓴다 (파일 GUID는 유지되어 연결은 그대로다)
// 숫자(색, 크기, 개수, 속도)는 아래 상수와 각 Build 함수에서 바꾼 뒤 다시 실행하면 된다. 프리팹을 Inspector에서 직접 고쳐도 된다.
public static class LocomotionVfxBuilder
{
    private const string Root = "Assets/05_VFX/PlayerA/Locomotion";
    private const string TextureFolder = Root + "/Textures";
    private const string MaterialFolder = Root + "/Materials";

    // 채도를 낮춘 따뜻한 흙빛 (귀여운 카툰보다 한 톤 차분하게)
    private static readonly Color s_dirtDark = new Color(0.34f, 0.27f, 0.21f, 1f);
    private static readonly Color s_dirtMid = new Color(0.58f, 0.47f, 0.36f, 1f);
    private static readonly Color s_dirtLight = new Color(0.80f, 0.71f, 0.60f, 1f);

    // 점프/대시 먼지용 어두운 회색: 보일 듯 말 듯 가라앉은 톤 (흙색보다 눈에 덜 띈다)
    private static readonly Color s_ashDark = new Color(0.18f, 0.18f, 0.20f, 1f);
    private static readonly Color s_ashMid = new Color(0.27f, 0.27f, 0.29f, 1f);
    private static readonly Color s_ashLight = new Color(0.38f, 0.38f, 0.40f, 1f);

    // 피격 충격: 흰색 위주 (순백 섬광 + 아주 옅게 푸른 기가 도는 흰 불꽃, 연기는 밝은 회백색)
    private static readonly Color s_hitCore = new Color(1.00f, 1.00f, 1.00f, 1f);
    private static readonly Color s_hitHot = new Color(0.90f, 0.94f, 1.00f, 1f);
    private static readonly Color s_hitSmoke = new Color(0.80f, 0.82f, 0.86f, 1f);

    [MenuItem("Tools/MagicMayhem/Create Locomotion VFX")]
    public static void CreateAll()
    {
        Shader toonShader = Shader.Find("MagicMayhem/VFX/ToonParticle");
        Shader ghostShader = Shader.Find("MagicMayhem/VFX/Afterimage");

        if (toonShader == null || ghostShader == null)
        {
            EditorUtility.DisplayDialog("Locomotion VFX",
                "셰이더(MagicMayhem/VFX/ToonParticle, MagicMayhem/VFX/Afterimage)를 찾지 못했습니다.\n" +
                "05_VFX/PlayerA/Locomotion/Shaders 폴더의 .shader 파일 컴파일이 끝났는지(Console 에러 확인) 보고 다시 실행해 주세요.", "확인");
            return;
        }

        EnsureFolder(Root);
        EnsureFolder(TextureFolder);
        EnsureFolder(MaterialFolder);

        Texture2D ring = CreateTexture("T_RingThin", 256, RingThinPixel);
        Texture2D smoke = CreateTexture("T_SmokeSoft", 256, SmokePixel);
        Texture2D speck = CreateTexture("T_Speck", 64, SpeckPixel);

        Material ringMaterial = CreateMaterial("M_RingThin", toonShader, ring, false);
        Material puffMaterial = CreateMaterial("M_SmokeSoft", toonShader, smoke, false);
        Material speckMaterial = CreateMaterial("M_Speck", toonShader, speck, false);
        Material boltMaterial = CreateMaterial("M_ToonBolt", toonShader, null, true);
        Material ghostMaterial = CreateGhostMaterial("M_Afterimage", ghostShader);
        Texture2D lineTexture = CreateTexture("T_LineSoft", 64, LineSoftPixel);
        Material lineMaterial = CreateMaterial("M_FootLine", toonShader, lineTexture, false);

        BuildJumpRing(ringMaterial, puffMaterial, speckMaterial);
        BuildHitImpact(ringMaterial, puffMaterial, speckMaterial);
        BuildDashAfterimage(ghostMaterial, boltMaterial);
        BuildFootDust(lineMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"Locomotion VFX를 만들었습니다: {Root} (VFX_PlayerAJumpRing, VFX_PlayerAHit, VFX_PlayerADashAfterimage, VFX_PlayerAFootDust)");
    }

    // 점프 링만 다시 만든다. 머티리얼은 이미 있는 것을 쓰고, 다른 프리팹은 건드리지 않는다
    [MenuItem("Tools/MagicMayhem/Rebuild JumpRing VFX")]
    public static void RebuildJumpRing()
    {
        var ringMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_RingThin.mat");
        var smokeMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_SmokeSoft.mat");
        var speckMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Speck.mat");

        if (ringMaterial == null || smokeMaterial == null || speckMaterial == null)
        {
            EditorUtility.DisplayDialog("Locomotion VFX",
                "M_RingThin, M_SmokeSoft, M_Speck 머티리얼이 없습니다. 먼저 Tools > MagicMayhem > Create Locomotion VFX를 한 번 실행해 주세요.", "확인");
            return;
        }

        BuildJumpRing(ringMaterial, smokeMaterial, speckMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"점프 링 VFX를 다시 만들었습니다: {Root}/VFX_PlayerAJumpRing.prefab");
    }

    // 피격 충격만 다시 만든다. 머티리얼은 점프 링과 같은 것을 쓰고, 다른 프리팹은 건드리지 않는다
    [MenuItem("Tools/MagicMayhem/Rebuild HitImpact VFX")]
    public static void RebuildHitImpact()
    {
        var ringMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_RingThin.mat");
        var smokeMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_SmokeSoft.mat");
        var speckMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Speck.mat");

        if (ringMaterial == null || smokeMaterial == null || speckMaterial == null)
        {
            EditorUtility.DisplayDialog("Locomotion VFX",
                "M_RingThin, M_SmokeSoft, M_Speck 머티리얼이 없습니다. 먼저 Tools > MagicMayhem > Create Locomotion VFX를 한 번 실행해 주세요.", "확인");
            return;
        }

        BuildHitImpact(ringMaterial, smokeMaterial, speckMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"피격 충격 VFX를 다시 만들었습니다: {Root}/VFX_PlayerAHit.prefab");
    }

    // 발 물결선(대시 시작/급정지)만 다시 만든다. 다른 프리팹은 건드리지 않는다
    [MenuItem("Tools/MagicMayhem/Rebuild FootDust VFX")]
    public static void RebuildFootDust()
    {
        Shader toonShader = Shader.Find("MagicMayhem/VFX/ToonParticle");

        if (toonShader == null)
        {
            EditorUtility.DisplayDialog("Locomotion VFX",
                "셰이더(MagicMayhem/VFX/ToonParticle)를 찾지 못했습니다. 컴파일이 끝났는지 확인하고 다시 실행해 주세요.", "확인");
            return;
        }

        EnsureFolder(MaterialFolder);
        EnsureFolder(TextureFolder);
        Texture2D lineTexture = CreateTexture("T_LineSoft", 64, LineSoftPixel);
        Material lineMaterial = CreateMaterial("M_FootLine", toonShader, lineTexture, false);

        BuildFootDust(lineMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"발 물결선 VFX를 다시 만들었습니다: {Root}/VFX_PlayerAFootDust.prefab");
    }

    // ───────────────────────── 프리팹 ─────────────────────────

    // 점프: 바닥에 아주 옅은 어두운 회색 충격파 고리가 작게 퍼지고, 흐릿한 먼지가 살짝 일었다 사라진다.
    // 눈에 띄지 않게: 작고, 투명하고, 짧고, 파편은 적게 (보일 듯 말 듯한 정도)
    private static void BuildJumpRing(Material ringMaterial, Material smokeMaterial, Material speckMaterial)
    {
        var root = new GameObject("VFX_PlayerAJumpRing", typeof(ParticleSystem));

        // 바깥 충격파 고리 (얇고 옅게, 빨리 사라진다)
        ParticleSystem ring = root.GetComponent<ParticleSystem>();
        ring.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        SetupMain(ring, 1.0f, false, 0.3f, 0f, 3.0f, WithAlpha(s_ashLight, 0.38f), 0f);
        SetBurst(ring, 1);
        DisableShape(ring);
        SetFade(ring, 1f, 0.1f);
        SetSizeCurve(ring, new AnimationCurve(
            new Keyframe(0f, 0.1f), new Keyframe(0.2f, 0.75f), new Keyframe(1f, 1f)));
        SetRenderer(ring, ParticleSystemRenderMode.HorizontalBillboard, ringMaterial);

        // 안쪽 고리 (더 작고 더 옅게)
        ParticleSystem inner = NewSystem("RingInner", root.transform);
        SetupMain(inner, 1.0f, false, 0.25f, 0f, 1.7f, WithAlpha(s_ashMid, 0.22f), 0.03f);
        SetBurst(inner, 1);
        DisableShape(inner);
        SetFade(inner, 1f, 0.1f);
        SetSizeCurve(inner, new AnimationCurve(
            new Keyframe(0f, 0.1f), new Keyframe(0.2f, 0.75f), new Keyframe(1f, 1f)));
        SetRenderer(inner, ParticleSystemRenderMode.HorizontalBillboard, ringMaterial);

        // 먼지: 몇 덩이만, 작고 흐리게 바닥을 따라 살짝 밀려난다
        ParticleSystem smoke = NewSystem("Smoke", root.transform);
        SetupMain(smoke, 1.0f, false, 0f, 0f, 0f, s_ashMid, 0f);
        var smokeMain = smoke.main;
        smokeMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        smokeMain.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.0f);
        smokeMain.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
        smokeMain.startColor = new ParticleSystem.MinMaxGradient(WithAlpha(s_ashDark, 0.2f), WithAlpha(s_ashMid, 0.16f));
        smokeMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        SetBurst(smoke, 4);
        SetFlatCircleShape(smoke, 0.25f);
        SetSlowDown(smoke, 1f, 0.04f);
        SetSpin(smoke, -0.5f, 0.5f);
        SetFade(smoke, 1f, 0.12f);
        SetSizeCurve(smoke, new AnimationCurve(
            new Keyframe(0f, 0.5f), new Keyframe(0.5f, 1f), new Keyframe(1f, 1.2f)));
        SetRenderer(smoke, ParticleSystemRenderMode.Billboard, smokeMaterial);

        // 가는 파편: 아주 적게, 작고 어둡게 (눈에 거의 안 띄는 정도)
        ParticleSystem specks = NewSystem("Specks", root.transform);
        SetupMain(specks, 1.0f, false, 0f, 0f, 0f, s_ashLight, 0f);
        var speckMain = specks.main;
        speckMain.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.35f);
        speckMain.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4.5f);
        speckMain.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
        speckMain.startColor = new ParticleSystem.MinMaxGradient(WithAlpha(s_ashLight, 0.4f), WithAlpha(s_ashMid, 0.3f));
        speckMain.gravityModifier = 1.6f;
        SetBurst(specks, 6);

        var speckShape = specks.shape;
        speckShape.enabled = true;
        speckShape.shapeType = ParticleSystemShapeType.Cone;
        speckShape.angle = 50f;
        speckShape.radius = 0.2f;
        speckShape.rotation = new Vector3(-90f, 0f, 0f);   // 위로 쏜다

        SetSizeCurve(specks, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));
        SetRenderer(specks, ParticleSystemRenderMode.Stretch, speckMaterial);
        StretchRenderer(specks, 0.08f, 1.4f);

        Save(root, "VFX_PlayerAJumpRing");
    }

    // 피격: 맞은 지점에서 흰 충격 고리가 순간 퍼지고, 섬광과 불꽃이 사방으로 튀고, 옅은 연기가 인다.
    // 점프 링과 같은 머티리얼(고리, 연기, 파편)을 쓰고 색과 속도만 다르다. 점프보다 짧고 세게 (0.2~0.5초)
    private static void BuildHitImpact(Material ringMaterial, Material smokeMaterial, Material speckMaterial)
    {
        var root = new GameObject("VFX_PlayerAHit", typeof(ParticleSystem));

        // 충격 고리: 카메라를 향한 얇은 고리가 순간 커졌다 사라진다
        ParticleSystem ring = root.GetComponent<ParticleSystem>();
        ring.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        SetupMain(ring, 0.5f, false, 0.18f, 0f, 2.4f, WithAlpha(s_hitHot, 0.7f), 0f);
        SetBurst(ring, 1);
        DisableShape(ring);
        SetFade(ring, 1f, 0.1f);
        SetSizeCurve(ring, new AnimationCurve(
            new Keyframe(0f, 0.15f), new Keyframe(0.25f, 0.7f), new Keyframe(1f, 1f)));
        SetRenderer(ring, ParticleSystemRenderMode.Billboard, ringMaterial);

        // 연기/먼지는 넣지 않는다: 먼지는 몸이 바닥에 닿는 순간에만 나온다 (PlayerAHitReaction의 피격/사망 먼지)

        // 섬광: 맞는 순간 한 번 번쩍이는 밝은 덩이
        ParticleSystem flash = NewSystem("Flash", root.transform);
        SetupMain(flash, 0.5f, false, 0.12f, 0f, 1.2f, WithAlpha(s_hitCore, 0.55f), 0f);
        SetBurst(flash, 1);
        DisableShape(flash);
        SetFade(flash, 1f, 0.05f);
        SetSizeCurve(flash, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 1f)));
        SetRenderer(flash, ParticleSystemRenderMode.Billboard, smokeMaterial);

        // 불꽃: 사방으로 빠르게 튀고 중력으로 떨어진다
        ParticleSystem sparks = NewSystem("Sparks", root.transform);
        SetupMain(sparks, 0.5f, false, 0f, 0f, 0f, s_hitHot, 0f);
        var sparkMain = sparks.main;
        sparkMain.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
        sparkMain.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
        sparkMain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
        sparkMain.startColor = new ParticleSystem.MinMaxGradient(WithAlpha(s_hitCore, 0.9f), WithAlpha(s_hitHot, 0.8f));
        sparkMain.gravityModifier = 1.4f;
        SetBurst(sparks, 14);

        var sparkShape = sparks.shape;
        sparkShape.enabled = true;
        sparkShape.shapeType = ParticleSystemShapeType.Sphere;
        sparkShape.radius = 0.1f;

        SetSizeCurve(sparks, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));
        SetRenderer(sparks, ParticleSystemRenderMode.Stretch, speckMaterial);
        StretchRenderer(sparks, 0.1f, 1.6f);

        Save(root, "VFX_PlayerAHit");
    }

    // 대시: 캐릭터 모양 푸른 잔상이 뒤에 남고 번개가 튄다 (PlayerAAfterimage가 한다)
    private static void BuildDashAfterimage(Material ghostMaterial, Material boltMaterial)
    {
        var root = new GameObject("VFX_PlayerADashAfterimage");
        var afterimage = root.AddComponent<PlayerAAfterimage>();

        var so = new SerializedObject(afterimage);
        so.FindProperty("_ghostMaterial").objectReferenceValue = ghostMaterial;
        so.FindProperty("_boltMaterial").objectReferenceValue = boltMaterial;
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, "VFX_PlayerADashAfterimage");
    }

    // 발 물결선: 두 발 뒤에 가는 물결선이 이어진다 (만화의 급브레이크 선 느낌).
    // 걸을 때와 일반 달리기에는 나지 않게 속도로 조절한다. 언제, 어디에, 어떻게 그을지는 PlayerADashDust(이 프리팹 루트에 붙는다)가 정한다.
    // 자식 LineRenderer 네 개: 주선 두 개(LineLeft, LineRight)와 그 옆에 겹쳐 흐르는 가는 보조선 두 개(LineLeftStrand, LineRightStrand).
    // 폭 곡선은 여기서 정한다: 발쪽은 뾰족하게 시작해 곧 가장 굵어지고, 끝으로 갈수록 가늘게 사라진다 (붓으로 그은 선 모양)
    private static void BuildFootDust(Material lineMaterial)
    {
        var root = new GameObject("VFX_PlayerAFootDust");
        var dust = root.AddComponent<PlayerADashDust>();

        LineRenderer left = NewLine("LineLeft", root.transform, lineMaterial);
        LineRenderer right = NewLine("LineRight", root.transform, lineMaterial);
        LineRenderer leftStrand = NewLine("LineLeftStrand", root.transform, lineMaterial);
        LineRenderer rightStrand = NewLine("LineRightStrand", root.transform, lineMaterial);

        var so = new SerializedObject(dust);
        SerializedProperty lines = so.FindProperty("_lines");
        lines.arraySize = 4;
        lines.GetArrayElementAtIndex(0).objectReferenceValue = left;
        lines.GetArrayElementAtIndex(1).objectReferenceValue = right;
        lines.GetArrayElementAtIndex(2).objectReferenceValue = leftStrand;
        lines.GetArrayElementAtIndex(3).objectReferenceValue = rightStrand;
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, "VFX_PlayerAFootDust");
    }

    private static LineRenderer NewLine(string name, Transform parent, Material material)
    {
        var go = new GameObject(name, typeof(LineRenderer));
        go.transform.SetParent(parent, false);

        LineRenderer line = go.GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.TransformZ;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 0;       // 끝은 폭 곡선으로 뾰족하게 만든다
        line.numCornerVertices = 4;
        line.positionCount = 2;
        line.widthMultiplier = 0.07f;
        line.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.1f), new Keyframe(0.12f, 1f), new Keyframe(0.45f, 0.55f), new Keyframe(1f, 0f));
        line.sharedMaterial = material;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    // ───────────────────────── 파티클 헬퍼 ─────────────────────────

    private static ParticleSystem NewSystem(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(ParticleSystem));
        go.transform.SetParent(parent, false);

        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    // 월드 좌표로 시뮬레이션하고(캐릭터가 움직여도 먼지가 따라가지 않는다) 켜지면 바로 재생한다
    private static void SetupMain(ParticleSystem ps, float duration, bool loop, float lifetime, float speed, float size, Color color, float delay)
    {
        var main = ps.main;
        main.duration = duration;
        main.loop = loop;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startDelay = delay;
        main.startLifetime = lifetime;
        main.startSpeed = speed;
        main.startSize = size;
        main.startColor = color;
        main.maxParticles = 200;
        main.stopAction = ParticleSystemStopAction.None;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 0f;
    }

    private static void SetBurst(ParticleSystem ps, int count)
    {
        var emission = ps.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
    }

    private static void DisableShape(ParticleSystem ps)
    {
        var shape = ps.shape;
        shape.enabled = false;
    }

    // 바닥(XZ 평면) 위의 원 가장자리에서 바깥으로 퍼진다
    private static void SetFlatCircleShape(ParticleSystem ps, float radius)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.radiusThickness = 0f;
        shape.arc = 360f;
        shape.rotation = new Vector3(90f, 0f, 0f);
    }

    // 수명 동안 속도를 from배에서 to배로 줄인다 (처음엔 튀어나가고 금방 느려진다)
    private static void SetSlowDown(ParticleSystem ps, float from, float to)
    {
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        velocity.x = 0f;
        velocity.y = 0f;
        velocity.z = 0f;
        velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, from), new Keyframe(1f, to)));
    }

    // 수명 동안 알파를 startAlpha에서 시작해 fadeStart 지점부터 0으로 줄인다
    private static void SetFade(ParticleSystem ps, float startAlpha, float fadeStart)
    {
        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;

        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(startAlpha, 0f),
                new GradientAlphaKey(startAlpha, Mathf.Clamp01(fadeStart)),
                new GradientAlphaKey(0f, 1f)
            });

        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);
    }

    private static void SetSizeCurve(ParticleSystem ps, AnimationCurve curve)
    {
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, curve);
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    // 수명 동안 천천히 돈다 (초당 회전, 라디안). 연기 덩이가 굳어 보이지 않게 한다
    private static void SetSpin(ParticleSystem ps, float min, float max)
    {
        var rotation = ps.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(min, max);
    }

    // Stretch 렌더에서 속도에 따라 길게 늘어나는 정도
    private static void StretchRenderer(ParticleSystem ps, float velocityScale, float lengthScale)
    {
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.velocityScale = velocityScale;
        renderer.lengthScale = lengthScale;
    }

    private static void SetRenderer(ParticleSystem ps, ParticleSystemRenderMode mode, Material material)
    {
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = mode;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void Save(GameObject root, string name)
    {
        string path = $"{Root}/{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
    }

    // ───────────────────────── 머티리얼 ─────────────────────────

    private static Material CreateMaterial(string name, Shader shader, Texture2D texture, bool additive)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.shader = shader;
        material.SetTexture("_MainTex", texture);
        material.SetColor("_Color", Color.white);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)(additive
            ? UnityEngine.Rendering.BlendMode.One
            : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material CreateGhostMaterial(string name, Shader shader)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.shader = shader;
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        EditorUtility.SetDirty(material);
        return material;
    }

    // ───────────────────────── 텍스처 ─────────────────────────

    private static Texture2D CreateTexture(string name, int size, Func<float, float, float, Color> pixel)
    {
        string assetPath = $"{TextureFolder}/{name}.png";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);

        if (existing != null)
            return existing;

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var colors = new Color32[size * size];
        float pixelWidth = 2f / size;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // 가운데가 (0, 0)이고 가장자리가 -1~1인 좌표
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                colors[y * size + x] = pixel(u, v, pixelWidth);
            }
        }

        texture.SetPixels32(colors);
        texture.Apply();

        string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
        File.WriteAllBytes(Path.Combine(projectRoot, assetPath), texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(assetPath);

        var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
        importer.textureType = TextureImporterType.Default;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static float Coverage(float signedDistance, float pixelWidth)
    {
        return Mathf.Clamp01(signedDistance / pixelWidth + 0.5f);
    }

    // 얇은 충격파 고리: 바깥 가장자리는 또렷하고 안쪽으로 갈수록 흐려지는 꼬리가 있고, 군데군데 끊겨 보인다
    private static Color RingThinPixel(float u, float v, float pixelWidth)
    {
        float r = Mathf.Sqrt(u * u + v * v);

        float edge = Coverage(0.97f - r, pixelWidth);
        float tail = Mathf.SmoothStep(0.74f, 0.96f, r);
        float broken = Mathf.Clamp01(0.55f + Fbm(u * 2.4f + 7.1f, v * 2.4f + 3.3f) * 0.9f);

        return new Color(1f, 1f, 1f, Mathf.Clamp01(edge * tail * broken * 1.15f));
    }

    // 흐릿하고 불규칙한 연기: 가장자리가 부드럽게 풀어지고 안쪽에 옅은 명암이 있다 (동글동글한 구름 모양이 아니다)
    private static Color SmokePixel(float u, float v, float pixelWidth)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        float falloff = 1f - Mathf.SmoothStep(0.25f, 1f, r);

        float n = Fbm(u * 2.2f + 11.7f, v * 2.2f + 4.9f);
        float density = Mathf.Clamp01((falloff * 1.5f - 0.2f) * (0.45f + n * 1.1f));
        float alpha = Mathf.SmoothStep(0f, 1f, density);

        float tone = Mathf.Lerp(0.72f, 1f, n);

        return new Color(tone, tone, tone, alpha);
    }

    // 선의 단면: 폭 방향(세로축)으로 가운데가 또렷하고 밝은 가는 심, 바깥은 부드럽게 번지는 가장자리.
    // 가로축(선 길이 방향)은 그대로 둔다. 거친 단색 띠가 아니라 붓결처럼 부드러운 선이 된다
    private static Color LineSoftPixel(float u, float v, float pixelWidth)
    {
        float d = Mathf.Abs(v);

        float core = 1f - Mathf.SmoothStep(0.05f, 0.32f, d);
        float halo = (1f - Mathf.SmoothStep(0.2f, 1f, d)) * 0.4f;

        return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(core, halo)));
    }

    // 작은 알갱이: 가운데가 밝고 가장자리가 부드럽다 (Stretch 렌더로 늘이면 짧은 줄기가 된다)
    private static Color SpeckPixel(float u, float v, float pixelWidth)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        float alpha = Mathf.SmoothStep(1f, 0.25f, r);

        return new Color(1f, 1f, 1f, alpha);
    }

    // 값 노이즈를 겹친 프랙탈 노이즈 (0~1). 연기와 고리의 불규칙한 결에 쓴다
    private static float Fbm(float x, float y)
    {
        float sum = 0f;
        float amplitude = 0.5f;
        float frequency = 1f;

        for (int i = 0; i < 4; i++)
        {
            sum += ValueNoise(x * frequency, y * frequency) * amplitude;
            amplitude *= 0.5f;
            frequency *= 2f;
        }

        return Mathf.Clamp01(sum / 0.9375f);
    }

    private static float ValueNoise(float x, float y)
    {
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float fx = x - ix;
        float fy = y - iy;

        float a = Hash(ix, iy);
        float b = Hash(ix + 1, iy);
        float c = Hash(ix, iy + 1);
        float d = Hash(ix + 1, iy + 1);

        float ux = fx * fx * (3f - 2f * fx);
        float uy = fy * fy * (3f - 2f * fy);

        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
    }

    private static float Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    // ───────────────────────── 폴더 ─────────────────────────

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
#endif
