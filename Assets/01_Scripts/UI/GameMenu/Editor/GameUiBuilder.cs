using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 게임 UI 프리팹·타이틀 씬을 임시 그래픽(단색 + 기본 UI 스프라이트)으로 만들어 주는 에디터 도구.
// 리소스는 나중에 프리팹을 열어 Image 스프라이트·폰트만 바꾸면 된다 (스크립트 연결은 그대로 유지됨).
//
//   Tools/Game UI/1. UI 프리팹 만들기          → Assets/07_UI/GameUI/ 에 GameUI, TitleMenu, Resources/LoadingScreen 생성
//   Tools/Game UI/2. 열린 씬에 GameUI 넣기      → 게임 씬에 일시정지·설정·웨이브 알림·엔딩 UI 추가 (EventSystem이 없으면 같이)
//   Tools/Game UI/3. 타이틀 씬 만들기           → Assets/00_Scenes/BuildScene/Title.unity 생성 + Build Settings 맨 앞에 등록
public static class GameUiBuilder
{
    private const string Root = "Assets/07_UI/GameUI";
    private const string GameUiPath = Root + "/GameUI.prefab";
    private const string TitlePath = Root + "/TitleMenu.prefab";
    private const string LoadingPath = Root + "/Resources/LoadingScreen.prefab";
    private const string TitleScenePath = "Assets/00_Scenes/BuildScene/Title.unity";
    private const string GameTitleLogoPath = "Assets/07_UI/MagicTheme/Branding/MagicMayhemTitleLogo.png";

    private static readonly string[] s_fontPaths =
    {
        "Assets/07_UI/MagicTheme/Fonts/A2Z/A2Z Regular SDF.asset",
        "Assets/07_UI/MagicTheme/Fonts/MagicSans SDF.asset",
        "Assets/11_Fonts/MaruBuri-Regular SDF.asset",
    };

    // 임시 색
    private static readonly Color s_dim = new(0f, 0f, 0f, 0.6f);
    private static readonly Color s_panelColor = new(0.12f, 0.12f, 0.18f, 0.95f);
    private static readonly Color s_buttonColor = new(0.25f, 0.27f, 0.38f, 1f);
    private static readonly Color s_accent = new(0.95f, 0.75f, 0.3f, 1f);

    private static TMP_FontAsset s_font;
    private static Sprite s_sprite;
    private static TMP_DefaultControls.Resources s_tmpRes;
    private static DefaultControls.Resources s_uiRes;
    private static Scene s_buildScene;

    // ───────────────────────── 메뉴 ─────────────────────────

    [MenuItem("Tools/Game UI/1. UI 프리팹 만들기", priority = 1)]
    public static void BuildPrefabs()
    {
        bool exists = File.Exists(GameUiPath) || File.Exists(TitlePath) || File.Exists(LoadingPath);
        if (exists && !EditorUtility.DisplayDialog("Game UI",
                "GameUI / TitleMenu / LoadingScreen 프리팹을 다시 만듭니다.\n프리팹에 직접 바꾼 내용은 사라집니다.", "다시 만들기", "취소"))
            return;
        BuildPrefabsWithoutPrompt();
    }

    // 확인 창 없이 바로 다시 만든다 (자동화·스크립트용)
    public static void BuildPrefabsWithoutPrompt()
    {
        Prepare();
        EnsureFolder(Root + "/Resources");

        // 열린 씬을 더럽히지 않도록 프리뷰 씬에서 조립한 뒤 프리팹으로 저장하고 닫는다
        s_buildScene = EditorSceneManager.NewPreviewScene();
        try
        {
            Save(BuildGameUi(), GameUiPath);
            Save(BuildTitleMenu(), TitlePath);
            Save(BuildLoadingScreen(), LoadingPath);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(s_buildScene);
            s_buildScene = default;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[GameUI] 프리팹 생성 완료: {Root}");
    }

    [MenuItem("Tools/Game UI/2. 열린 씬에 GameUI 넣기", priority = 2)]
    public static void AddGameUiToScene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameUiPath);
        if (prefab == null) { BuildPrefabs(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameUiPath); }
        if (prefab == null) return;

        if (Object.FindFirstObjectByType<PauseMenuView>(FindObjectsInactive.Include) != null)
        {
            EditorUtility.DisplayDialog("Game UI", "이 씬에는 이미 PauseMenuView가 있습니다.", "확인");
            return;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(instance, "Add GameUI");
        EnsureEventSystem(SceneManager.GetActiveScene());
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = instance;
        Debug.Log("[GameUI] GameUI를 씬에 넣었습니다. EndingView의 Final Stage Id에 마지막(보스) 스테이지 ID를 넣으세요.", instance);
    }

    [MenuItem("Tools/Game UI/3. 타이틀 씬 만들기", priority = 3)]
    public static void BuildTitleScene()
    {
        // 저장된 적 없는 빈 씬(Untitled)만 열려 있으면 묻지 않고 넘어간다
        bool onlyUntitled = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
        if (!onlyUntitled && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (File.Exists(TitleScenePath) && !EditorUtility.DisplayDialog("Game UI", $"{TitleScenePath}가 이미 있습니다. 새로 만들까요?", "새로 만들기", "취소"))
            return;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TitlePath);
        if (prefab == null) { BuildPrefabs(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TitlePath); }
        if (prefab == null) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cam.tag = "MainCamera";
        var camera = cam.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.05f, 0.05f, 0.08f);
        PrefabUtility.InstantiatePrefab(prefab, scene);
        EnsureEventSystem(scene);
        EditorSceneManager.SaveScene(scene, TitleScenePath);

        RegisterBuildScenes();
        Debug.Log($"[GameUI] 타이틀 씬 생성: {TitleScenePath} (Build Settings 0번)");
    }

    // 타이틀을 0번으로, 없는 파일은 빼고, 게임 씬은 유지
    private static void RegisterBuildScenes()
    {
        var list = new List<EditorBuildSettingsScene> { new(TitleScenePath, true) };
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.path == TitleScenePath || !File.Exists(s.path)) continue;
            list.Add(s);
        }
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ───────────────────────── GameUI (게임 씬) ─────────────────────────

    private static GameObject BuildGameUi()
    {
        GameObject canvas = NewCanvas("GameUI", 100);

        // 웨이브 알림
        RectTransform waveRoot = Rect("WaveHud", canvas.transform); Stretch(waveRoot);
        var waveHud = waveRoot.gameObject.AddComponent<WaveHudView>();

        RectTransform banner = Rect("Banner", waveRoot);
        Place(banner, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(900f, 160f));
        Img(banner, s_panelColor * new Color(1, 1, 1, 0.7f));
        var bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.blocksRaycasts = false; bannerGroup.interactable = false;
        TMP_Text bannerTitle = Text(banner, "Title", "WAVE START", 64, TextAlignmentOptions.Center, s_accent);
        Place(bannerTitle.rectTransform, new Vector2(0, 0.4f), Vector2.one, Vector2.zero, Vector2.zero);
        TMP_Text bannerSub = Text(banner, "Sub", "웨이브 1", 30, TextAlignmentOptions.Center, Color.white);
        Place(bannerSub.rectTransform, Vector2.zero, new Vector2(1, 0.45f), Vector2.zero, Vector2.zero);

        RectTransform progress = Rect("Progress", waveRoot);
        Place(progress, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-180f, -300f), new Vector2(320f, 130f));
        Img(progress, s_panelColor * new Color(1, 1, 1, 0.7f));
        VerticalList(progress, 6, new RectOffset(16, 16, 10, 10), TextAnchor.UpperLeft);
        TMP_Text waveName = Row(Text(progress, "WaveName", "웨이브 1", 28, TextAlignmentOptions.Left, s_accent), 36);
        TMP_Text enemyCount = Row(Text(progress, "EnemyCount", "남은 적 0", 26, TextAlignmentOptions.Left, Color.white), 32);
        TMP_Text timeLeft = Row(Text(progress, "TimeLeft", "0:00", 26, TextAlignmentOptions.Left, Color.white), 32);

        Set(waveHud, "_banner", bannerGroup);
        Set(waveHud, "_bannerTitle", bannerTitle);
        Set(waveHud, "_bannerSub", bannerSub);
        Set(waveHud, "_progressRoot", progress.gameObject);
        Set(waveHud, "_waveName", waveName);
        Set(waveHud, "_enemyCount", enemyCount);
        Set(waveHud, "_timeLeft", timeLeft);

        // 엔딩 (결과 → 크레딧)
        EndingView ending = BuildEnding(canvas.transform);

        // 일시정지
        RectTransform pauseRoot = FullScreen("PauseMenu", canvas.transform, s_dim);
        // ESC를 받는 컴포넌트는 항상 켜져 있는 캔버스에 둔다 (메뉴 화면을 끄면 Update도 멈추므로)
        var pause = canvas.gameObject.AddComponent<PauseMenuView>();
        RectTransform pausePanel = Panel("Panel", pauseRoot, new Vector2(520f, 560f));
        VerticalList(pausePanel, 18, new RectOffset(48, 48, 40, 40), TextAnchor.UpperCenter);
        Row(Text(pausePanel, "Title", "일시정지", 48, TextAlignmentOptions.Center, s_accent), 80);
        Button resume = Btn(pausePanel, "계속하기");
        Button pauseSettings = Btn(pausePanel, "설정");
        Button toTitle = Btn(pausePanel, "타이틀로");
        Button quit = Btn(pausePanel, "게임 종료");

        // 설정 / 확인 팝업 (맨 위)
        SettingsView settings = BuildSettings(canvas.transform);
        ConfirmPopupView confirm = BuildConfirm(canvas.transform);

        Set(pause, "_root", pauseRoot.gameObject);
        Set(pause, "_resumeButton", resume);
        Set(pause, "_settingsButton", pauseSettings);
        Set(pause, "_titleButton", toTitle);
        Set(pause, "_quitButton", quit);
        Set(pause, "_settings", settings);
        Set(pause, "_confirm", confirm);

        _ = ending;
        return canvas;
    }

    private static EndingView BuildEnding(Transform parent)
    {
        RectTransform root = Rect("Ending", parent); Stretch(root);
        var ending = root.gameObject.AddComponent<EndingView>();

        RectTransform result = FullScreen("Result", root, new Color(0, 0, 0, 0.8f));
        RectTransform panel = Panel("Panel", result, new Vector2(700f, 560f));
        VerticalList(panel, 18, new RectOffset(48, 48, 40, 40), TextAnchor.UpperCenter);
        Row(Text(panel, "Title", "GAME CLEAR", 72, TextAlignmentOptions.Center, s_accent), 110);
        TMP_Text playTime = Row(Text(panel, "PlayTime", "플레이 시간  0:00:00", 32, TextAlignmentOptions.Center, Color.white), 48);
        TMP_Text cleared = Row(Text(panel, "ClearedWaves", "클리어한 웨이브  0", 32, TextAlignmentOptions.Center, Color.white), 48);
        TMP_Text augments = Row(Text(panel, "Augments", "획득한 증강  0", 32, TextAlignmentOptions.Center, Color.white), 48);
        Button creditsButton = Btn(panel, "크레딧 보기");

        RectTransform credits = FullScreen("Credits", root, Color.black);
        RectTransform viewport = Rect("Viewport", credits); Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Rect("Content", viewport);
        content.anchorMin = new Vector2(0.5f, 1f); content.anchorMax = new Vector2(0.5f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = new Vector2(900f, 0f);
        VerticalList(content, 24, new RectOffset(0, 0, 0, 0), TextAnchor.UpperCenter);
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        CreateGameTitleLogo(content, "GameTitleLogo", new Vector2(560f, 315f));
        string[] lines =
        {

            "<color=#F2BF4D>웨이브 · 맵</color>", "An-Shine", "",
            "<color=#F2BF4D>적 · 보스</color>", "Esyurin", "",
            "<color=#F2BF4D>PlayerA</color>", "JaeWonChoi", "",
            "<color=#F2BF4D>PlayerB</color>", "jokyuhyeok", "",
            "<color=#F2BF4D>UI</color>", "Jitiger", "", "",
            "Thank you for playing",
        };
        foreach (string line in lines) Row(Text(content, "Line", line, 36, TextAlignmentOptions.Center, Color.white), 48);

        Button skip = Btn(credits, "건너뛰기", false);
        Place((RectTransform)skip.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-150f, 60f), new Vector2(240f, 60f));
        Button title = Btn(credits, "타이틀로", false);
        Place((RectTransform)title.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0f, 120f), new Vector2(320f, 70f));

        Set(ending, "_resultRoot", result.gameObject);
        Set(ending, "_playTime", playTime);
        Set(ending, "_clearedWaves", cleared);
        Set(ending, "_augments", augments);
        Set(ending, "_creditsButton", creditsButton);
        Set(ending, "_creditsRoot", credits.gameObject);
        Set(ending, "_creditsContent", content);
        Set(ending, "_skipButton", skip);
        Set(ending, "_titleButton", title);
        return ending;
    }

    // ───────────────────────── 설정 / 확인 팝업 (공용) ─────────────────────────

    private static SettingsView BuildSettings(Transform parent)
    {
        RectTransform root = FullScreen("Settings", parent, s_dim);
        var view = root.gameObject.AddComponent<SettingsView>();
        RectTransform panel = Panel("Panel", root, new Vector2(860f, 900f));
        VerticalList(panel, 14, new RectOffset(48, 48, 36, 36), TextAnchor.UpperCenter);
        Row(Text(panel, "Title", "설정", 48, TextAlignmentOptions.Center, s_accent), 70);

        Row(Text(panel, "SoundHeader", "사운드", 30, TextAlignmentOptions.Left, s_accent), 40);
        Slider master = SliderRow(panel, "마스터 볼륨", 0f, 1f);
        Slider bgm = SliderRow(panel, "배경음", 0f, 1f);
        Slider sfx = SliderRow(panel, "효과음", 0f, 1f);

        Row(Text(panel, "ControlHeader", "조작", 30, TextAlignmentOptions.Left, s_accent), 40);
        Slider sensitivity = SliderRow(panel, "마우스 감도", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, out TMP_Text sensitivityValue);

        Row(Text(panel, "GraphicsHeader", "그래픽", 30, TextAlignmentOptions.Left, s_accent), 40);
        TMP_Dropdown quality = DropdownRow(panel, "그래픽 품질");
        TMP_Dropdown resolution = DropdownRow(panel, "해상도");
        Toggle fullscreen = ToggleRow(panel, "전체 화면");
        Toggle vsync = ToggleRow(panel, "수직 동기화");

        RectTransform buttons = Rect("Buttons", panel);
        Row(buttons, 64);
        var h = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 20; h.childForceExpandWidth = true; h.childControlWidth = true; h.childControlHeight = true;
        Button reset = Btn(buttons, "기본값");
        Button close = Btn(buttons, "닫기");

        Set(view, "_root", root.gameObject);
        Set(view, "_masterVolume", master);
        Set(view, "_bgmVolume", bgm);
        Set(view, "_sfxVolume", sfx);
        Set(view, "_mouseSensitivity", sensitivity);
        Set(view, "_sensitivityValue", sensitivityValue);
        Set(view, "_quality", quality);
        Set(view, "_resolution", resolution);
        Set(view, "_fullscreen", fullscreen);
        Set(view, "_vsync", vsync);
        Set(view, "_resetButton", reset);
        Set(view, "_closeButton", close);
        return view;
    }

    private static ConfirmPopupView BuildConfirm(Transform parent)
    {
        RectTransform root = FullScreen("ConfirmPopup", parent, s_dim);
        var view = root.gameObject.AddComponent<ConfirmPopupView>();
        RectTransform panel = Panel("Panel", root, new Vector2(720f, 340f));
        VerticalList(panel, 24, new RectOffset(40, 40, 40, 32), TextAnchor.UpperCenter);
        TMP_Text message = Row(Text(panel, "Message", "계속할까요?", 32, TextAlignmentOptions.Center, Color.white), 150);
        message.textWrappingMode = TextWrappingModes.Normal;

        RectTransform buttons = Rect("Buttons", panel);
        Row(buttons, 64);
        var h = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 24; h.childForceExpandWidth = true; h.childControlWidth = true; h.childControlHeight = true;
        Button yes = Btn(buttons, "예");
        Button no = Btn(buttons, "아니오");

        Set(view, "_root", root.gameObject);
        Set(view, "_message", message);
        Set(view, "_yesButton", yes);
        Set(view, "_noButton", no);
        return view;
    }

    // ───────────────────────── 타이틀 / 로딩 ─────────────────────────

    private static GameObject BuildTitleMenu()
    {
        GameObject canvas = NewCanvas("TitleMenu", 0);
        RectTransform bg = FullScreen("Background", canvas.transform, new Color(0.08f, 0.08f, 0.14f, 1f));
        var view = bg.gameObject.AddComponent<StartMenuView>();

        RectTransform title = CreateGameTitleLogo(bg, "Title", new Vector2(900f, 506.5f));
        Place(title, new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(900f, 506.5f));

        RectTransform menu = Rect("Menu", bg);
        Place(menu, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 330f), new Vector2(440f, 360f));
        VerticalList(menu, 16, new RectOffset(0, 0, 0, 0), TextAnchor.UpperCenter);
        Button newGame = Btn(menu, "새 게임");
        Button cont = Btn(menu, "이어하기");
        Button settingsButton = Btn(menu, "설정");
        Button quit = Btn(menu, "게임 종료");

        TMP_Text status = Text(bg, "Status", "", 26, TextAlignmentOptions.Center, new Color(1f, 0.5f, 0.5f));
        Place(status.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0f, 80f), new Vector2(0f, 50f));

        SettingsView settings = BuildSettings(canvas.transform);
        ConfirmPopupView confirm = BuildConfirm(canvas.transform);

        Set(view, "_newGameButton", newGame);
        Set(view, "_continueButton", cont);
        Set(view, "_settingsButton", settingsButton);
        Set(view, "_quitButton", quit);
        Set(view, "_status", status);
        Set(view, "_confirm", confirm);
        Set(view, "_settings", settings);
        return canvas;
    }

    private static GameObject BuildLoadingScreen()
    {
        GameObject canvas = NewCanvas("LoadingScreen", 1000);
        var view = canvas.AddComponent<LoadingScreenView>();
        RectTransform bg = FullScreen("Background", canvas.transform, Color.black);

        TMP_Text loading = Text(bg, "Loading", "LOADING", 56, TextAlignmentOptions.Center, s_accent);
        Place(loading.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(800f, 80f));

        RectTransform barBg = Rect("Bar", bg);
        Place(barBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(900f, 24f));
        Img(barBg, new Color(0.2f, 0.2f, 0.25f, 1f));
        RectTransform fillRt = Rect("Fill", barBg); Stretch(fillRt);
        Image fill = Img(fillRt, s_accent);
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 0f;

        TMP_Text percent = Text(bg, "Percent", "0%", 28, TextAlignmentOptions.Center, Color.white);
        Place(percent.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(300f, 40f));
        TMP_Text tip = Text(bg, "Tip", "팁", 28, TextAlignmentOptions.Center, new Color(0.8f, 0.8f, 0.85f));
        Place(tip.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0f, 100f), new Vector2(-200f, 60f));

        Set(view, "_progressFill", fill);
        Set(view, "_progressText", percent);
        Set(view, "_tipText", tip);
        return canvas;
    }

    // ───────────────────────── 위젯 만들기 ─────────────────────────

    private static void Prepare()
    {
        s_font = null;
        foreach (string path in s_fontPaths)
        {
            s_font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (s_font != null) break;
        }
        if (s_font == null) s_font = TMP_Settings.defaultFontAsset;

        s_sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        var background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        var knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        var check = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
        var arrow = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd");
        var mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd");
        var input = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");

        s_tmpRes = new TMP_DefaultControls.Resources { standard = s_sprite, background = background, knob = knob, checkmark = check, dropdown = arrow, mask = mask, inputField = input };
        s_uiRes = new DefaultControls.Resources { standard = s_sprite, background = background, knob = knob, checkmark = check, dropdown = arrow, mask = mask, inputField = input };
    }

    private static void Save(GameObject root, string path)
    {
        foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
            if (s_font != null) t.font = s_font;
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    private static RectTransform CreateGameTitleLogo(Transform parent, string name, Vector2 size)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(GameTitleLogoPath);
        if (sprite == null)
        {
            throw new System.InvalidOperationException($"게임 타이틀 로고를 찾을 수 없습니다: {GameTitleLogoPath}");
        }

        RectTransform rect = Rect(name, parent);
        rect.sizeDelta = size;
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = size.x;
        layout.minHeight = size.y;
        layout.preferredHeight = size.y;
        return rect;
    }

    private static GameObject NewCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        scaler.matchWidthOrHeight = 0.5f;
        if (s_buildScene.IsValid()) SceneManager.MoveGameObjectToScene(go, s_buildScene);
        return go;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
    {
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position; rt.sizeDelta = size;
    }

    private static Image Img(RectTransform rt, Color color)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s_sprite; img.type = Image.Type.Sliced; img.color = color;
        return img;
    }

    private static RectTransform FullScreen(string name, Transform parent, Color color)
    {
        RectTransform rt = Rect(name, parent); Stretch(rt);
        Img(rt, color); // 뒤쪽 클릭을 막는 배경
        return rt;
    }

    private static RectTransform Panel(string name, RectTransform parent, Vector2 size)
    {
        RectTransform rt = Rect(name, parent);
        Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        Img(rt, s_panelColor);
        return rt;
    }

    private static void VerticalList(RectTransform rt, float spacing, RectOffset padding, TextAnchor align)
    {
        var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing; v.padding = padding; v.childAlignment = align;
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;
    }

    private static T Row<T>(T component, float height) where T : Component
    {
        if (!component.TryGetComponent(out LayoutElement le)) le = component.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        return component;
    }

    private static TMP_Text Text(Transform parent, string name, string value, float size, TextAlignmentOptions align, Color color)
    {
        RectTransform rt = Rect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = value; t.fontSize = size; t.alignment = align; t.color = color;
        t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap;
        if (s_font != null) t.font = s_font;
        return t;
    }

    private static Button Btn(Transform parent, string label, bool inLayout = true)
    {
        GameObject go = TMP_DefaultControls.CreateButton(s_tmpRes);
        go.name = $"Button_{label}";
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = s_buttonColor;
        var text = go.GetComponentInChildren<TMP_Text>();
        if (s_font != null) text.font = s_font; // 한글을 넣기 전에 폰트부터 (기본 폰트에 한글이 없어 경고가 남)
        text.text = label; text.fontSize = 30; text.color = Color.white;
        if (inLayout) Row(go.GetComponent<RectTransform>(), 64);
        var button = go.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.selectedColor = new Color(1.2f, 1.2f, 1.2f);
        colors.colorMultiplier = 1.5f;
        button.colors = colors;
        return button;
    }

    private static RectTransform LabeledRow(RectTransform parent, string label)
    {
        RectTransform row = Rect($"Row_{label}", parent);
        Row(row, 48);
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 20; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
        TMP_Text t = Text(row, "Label", label, 28, TextAlignmentOptions.Left, Color.white);
        var le = t.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = 260; le.preferredHeight = 40;
        return row;
    }

    private static void Fill(GameObject control, float height)
    {
        if (!control.TryGetComponent(out LayoutElement le)) le = control.AddComponent<LayoutElement>();
        le.flexibleWidth = 1; le.preferredHeight = height; le.minHeight = height;
    }

    // 볼륨용: 옆 숫자를 0~100%로 표시
    private static Slider SliderRow(RectTransform parent, string label, float min, float max)
    {
        Slider slider = SliderRow(parent, label, min, max, out TMP_Text value);
        var valueText = slider.transform.parent.gameObject.AddComponent<SliderValueText>();
        Set(valueText, "_slider", slider);
        Set(valueText, "_text", value);
        var so = new SerializedObject(valueText);
        so.FindProperty("_percent").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        value.text = "100%";
        return slider;
    }

    private static Slider SliderRow(RectTransform parent, string label, float min, float max, out TMP_Text valueLabel)
    {
        RectTransform row = LabeledRow(parent, label);
        GameObject go = DefaultControls.CreateSlider(s_uiRes);
        go.transform.SetParent(row, false);
        Fill(go, 24);
        var slider = go.GetComponent<Slider>();
        slider.minValue = min; slider.maxValue = max; slider.value = Mathf.Clamp(1f, min, max);
        valueLabel = Text(row, "Value", "1.00", 26, TextAlignmentOptions.Right, Color.white);
        var le = valueLabel.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = 80; le.preferredHeight = 40;
        return slider;
    }

    private static TMP_Dropdown DropdownRow(RectTransform parent, string label)
    {
        RectTransform row = LabeledRow(parent, label);
        GameObject go = TMP_DefaultControls.CreateDropdown(s_tmpRes);
        go.transform.SetParent(row, false);
        Fill(go, 44);
        foreach (TMP_Text t in go.GetComponentsInChildren<TMP_Text>(true)) { t.fontSize = 24; t.color = Color.black; }
        var dropdown = go.GetComponent<TMP_Dropdown>();
        dropdown.ClearOptions();
        return dropdown;
    }

    private static Toggle ToggleRow(RectTransform parent, string label)
    {
        RectTransform row = LabeledRow(parent, label);
        GameObject go = DefaultControls.CreateToggle(s_uiRes);
        go.transform.SetParent(row, false);
        Transform legacyLabel = go.transform.Find("Label"); // 기본 Toggle은 옛 Text 라벨을 만든다 → 왼쪽 TMP 라벨을 쓰므로 지움
        if (legacyLabel) Object.DestroyImmediate(legacyLabel.gameObject);
        var le = go.AddComponent<LayoutElement>();
        le.preferredWidth = 40; le.preferredHeight = 40;
        var bg = go.transform.Find("Background") as RectTransform;
        if (bg) { bg.anchorMin = new Vector2(0, 0.5f); bg.anchorMax = new Vector2(0, 0.5f); bg.pivot = new Vector2(0, 0.5f); bg.anchoredPosition = Vector2.zero; bg.sizeDelta = new Vector2(32, 32); }
        return go.GetComponent<Toggle>();
    }

    private static void Set(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[GameUI] {target.GetType().Name}에 {field} 필드가 없습니다."); return; }
        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureEventSystem(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<EventSystem>(true) != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        SceneManager.MoveGameObjectToScene(es, scene);
        Undo.RegisterCreatedObjectUndo(es, "Add EventSystem");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
