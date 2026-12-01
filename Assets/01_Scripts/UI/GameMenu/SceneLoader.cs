using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// 씬을 비동기로 불러오면서 로딩 화면을 띄운다.
// 로딩 화면 프리팹은 Resources/LoadingScreen.prefab (LoadingScreenView). 없으면 로딩 화면 없이 비동기로만 불러온다.
// 사용: SceneLoader.Load("Assets/00_Scenes/BuildScene/Title.unity")  — 경로 또는 씬 이름, Build Settings에 등록돼 있어야 함
public class SceneLoader : MonoBehaviour
{
    private const string LoadingPrefabPath = "LoadingScreen";
    private const float MinShowTime = 0.5f; // 너무 빨리 끝나 깜빡이는 것을 막는 최소 표시 시간

    public static bool IsLoading { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => IsLoading = false;

    public static bool CanLoad(string scene) => Application.CanStreamedLevelBeLoaded(scene);

    public static bool Load(string scene)
    {
        if (IsLoading) return false;
        if (!CanLoad(scene))
        {
            Debug.LogError($"[SceneLoader] 씬을 열 수 없습니다 (Build Settings 확인): {scene}");
            return false;
        }

        IsLoading = true;
        if (GamePause.IsPaused) GamePause.Resume();
        Time.timeScale = 1f;

        var host = new GameObject("[SceneLoader]").AddComponent<SceneLoader>();
        DontDestroyOnLoad(host.gameObject);
        host.StartCoroutine(host.Run(scene));
        return true;
    }

    private IEnumerator Run(string scene)
    {
        LoadingScreenView view = null;
        var prefab = Resources.Load<LoadingScreenView>(LoadingPrefabPath);
        if (prefab != null)
        {
            view = Instantiate(prefab);
            DontDestroyOnLoad(view.gameObject);
            view.SetProgress(0f);
        }
        yield return null; // 로딩 화면이 한 프레임 그려진 뒤 시작

        float started = Time.unscaledTime;
        AsyncOperation op = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        op.allowSceneActivation = false;

        // allowSceneActivation=false면 progress가 0.9에서 멈춘다
        while (op.progress < 0.9f || Time.unscaledTime - started < MinShowTime)
        {
            if (view) view.SetProgress(Mathf.Clamp01(op.progress / 0.9f) * 0.95f);
            yield return null;
        }

        if (view) view.SetProgress(1f);
        op.allowSceneActivation = true;
        while (!op.isDone) yield return null;
        yield return null; // 새 씬의 Start가 한 번 돈 뒤에 화면을 걷는다

        if (view) Destroy(view.gameObject);
        IsLoading = false;
        Destroy(gameObject);
    }
}
