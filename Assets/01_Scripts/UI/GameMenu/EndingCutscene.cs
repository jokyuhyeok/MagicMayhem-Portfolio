using System.Collections;
using UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

// 보스 웨이브 클리어 뒤 엔딩 연출. EndingView가 결과·크레딧을 띄우기 전에 Play()를 기다린다.
// 1) 대화창으로 대리와 부장이 대화한다 (F로 넘김)
// 2) 전투 HUD를 숨기고, 두 캐릭터가 카메라를 바라보며 화면 앞으로 걸어온다
//    파티는 한 번에 한 명만 켜져 있으므로, 두 캐릭터의 모델만 복제해 전투 스크립트 없이 걷는 겉모습으로 쓴다
//    _video(마무리 영상)를 넣으면 걷기 대신(또는 _walkBeforeVideo면 걷기 뒤에) 화면을 검게 덮고 영상을 튼다
// 3) 대리와 부장이 멈춘 자리(영상이 있으면 영상의 마지막 장면) 위에 EndingView가 클리어 결과를 띄운다
public class EndingCutscene : MonoBehaviour
{
    private static readonly int s_speed = Animator.StringToHash("Speed");
    private static readonly int s_grounded = Animator.StringToHash("Grounded");

    [Header("Dialogue")]
    [SerializeField] private NpcDialogueView _dialogue;
    [SerializeField] private string _speaker = "대리";
    // "부장: 대사"처럼 이름을 붙이면 그 줄만 화자가 바뀐다. 이름이 없는 줄은 _speaker가 말한다
    [SerializeField, TextArea]
    private string[] _lines =
    {
        "대리: 끝났다…! 진짜 끝난 거 맞죠?",
        "부장: 그래. 수고 많았어, 대리.",
        "대리: 부장님도요. 오늘은 칼퇴해도 되는 거죠?",
        "부장: 보고서는 내일 아침까지.",
        "대리: …네.",
    };
    [SerializeField] private Key _advanceKey = Key.F;

    [Header("Walk")]
    [SerializeField] private PartyManager _party;
    [SerializeField] private RuntimeAnimatorController _controllerA; // 대리
    [SerializeField] private RuntimeAnimatorController _controllerB; // 부장
    [SerializeField, Min(0f)] private float _sideGap = 0.65f; // 두 사람 사이 간격의 절반(m)
    [SerializeField, Min(1f)] private float _cameraDistance = 7f; // 걷기 시작할 때 카메라와의 거리(m)
    [SerializeField] private float _cameraHeight = 1.35f;
    [SerializeField] private float _lookHeight = 1.1f;
    [SerializeField, Min(0.1f)] private float _walkSpeed = 1.1f; // 실제로 다가오는 속도(m/s)
    // 애니메이터 Speed 값. 대리 컨트롤러는 2.5가 걷기, 부장 컨트롤러는 Idle(0)~Run(1)뿐이라 중간값으로 천천히 걷게 한다
    [SerializeField, Min(0f)] private float _animSpeedA = 2.5f;
    [SerializeField, Min(0f)] private float _animSpeedB = 0.45f;
    [SerializeField] private string _walkStateA = "NormalLocomotion";
    [SerializeField] private string _walkStateB = "Locomotion";
    [SerializeField, Min(0.5f)] private float _walkDuration = 4.5f;

    [Header("Video")]
    // 대화가 끝난 뒤 화면 전체에 트는 마무리 영상. 비워 두면 걷기 연출만 한다
    [SerializeField] private VideoClip _video;
    // 영상이 있을 때도 걷기 연출을 먼저 보여 줄지. 끄면 대화 뒤 바로 영상으로 넘어간다
    [SerializeField] private bool _walkBeforeVideo;
    [SerializeField, Min(0f)] private float _videoFade = 0.6f;
    // 영상이 끝난 뒤 결과 창이 뜨기 전까지 마지막 장면을 보여 주는 시간(초)
    [SerializeField, Min(0f)] private float _videoHold = 0.8f;
    // 결과 창 배경으로 남길 장면의 위치(영상 끝에서 몇 초 앞). 영상 끝이 어두워지므로 그 전 장면을 남긴다. 0이면 마지막 장면
    [SerializeField, Min(0f)] private float _videoStillBeforeEnd = 1.5f;
    // 영상 화면의 정렬 순서. 다른 UI(미니맵·대화창 등)를 모두 덮도록 높게 두고, 결과 창은 이보다 한 칸 위로 올린다
    [SerializeField] private int _videoSortingOrder = 900;

    public IEnumerator Play()
    {
        if (_party == null) _party = FindFirstObjectByType<PartyManager>();
        _party?.SetControlEnabled(false);

        // 엔딩 대화 동안에도 미니맵·목표·스킬 슬롯이 보이지 않게 대화 전에 숨긴다
        HideCombatHud();
        yield return PlayDialogue();

        if (_video == null || _walkBeforeVideo) yield return PlayWalk();
        if (_video != null) yield return PlayVideo();
    }

    // 검게 덮었다가 영상을 띄우고, 끝나면 마지막 장면을 남겨 둔 채 결과 창으로 넘긴다
    private IEnumerator PlayVideo()
    {
        var root = new GameObject("EndingVideo", typeof(Canvas), typeof(VideoPlayer), typeof(AudioSource));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = _videoSortingOrder;

        var texture = new RenderTexture((int)_video.width, (int)_video.height, 0);
        var screen = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        screen.transform.SetParent(root.transform, false);
        var image = screen.GetComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        image.enabled = false;
        var fitter = screen.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = (float)_video.width / _video.height;

        var shadeObject = new GameObject("Shade", typeof(RectTransform), typeof(Image));
        shadeObject.transform.SetParent(root.transform, false);
        var shadeRect = (RectTransform)shadeObject.transform;
        shadeRect.anchorMin = Vector2.zero;
        shadeRect.anchorMax = Vector2.one;
        shadeRect.sizeDelta = Vector2.zero;
        var shade = shadeObject.GetComponent<Image>();
        shade.raycastTarget = false;
        shade.color = Color.clear;

        var audio = root.GetComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.ignoreListenerPause = true;
        audio.volume = GameSettings.SfxVolume;
        var player = root.GetComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.clip = _video;
        player.isLooping = false;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = texture;
        player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        player.audioOutputMode = VideoAudioOutputMode.AudioSource;
        player.SetTargetAudioSource(0, audio);
        player.Prepare();

        AudioManager.StopBgm(_videoFade);
        yield return FadeShade(shade, 0f, 1f);
        for (float t = 0f; !player.isPrepared && t < 5f; t += Time.unscaledDeltaTime) yield return null;

        bool ended = false;
        player.loopPointReached += _ => ended = true;
        image.enabled = true;
        player.Play();
        // 첫 장면이 그려진 뒤 걷어야 검은 화면 사이로 이전 프레임이 비치지 않는다
        for (float t = 0f; player.frame < 1 && t < 2f; t += Time.unscaledDeltaTime) yield return null;
        yield return FadeShade(shade, 1f, 0f);

        // 끝 신호를 놓쳐도 멈추지 않게 영상 길이보다 조금 더 지나면 넘어간다
        // 끝까지 재생되면 출력 화면이 비워질 수 있어, 마지막 몇 프레임 전에 멈춰 마지막 장면을 결과 창 배경으로 남긴다
        // 영상 끝이 어두워지면 배경이 검게 남으므로, 그 전 장면을 따로 담아 화면에 걸고 영상은 소리가 잘리지 않게 이어서 재생한다
        float limit = (float)_video.length + 2f;
        double stopAt = _video.length - 2.0 / Mathf.Max(1f, (float)_video.frameRate);
        double stillAt = _video.length - _videoStillBeforeEnd;
        RenderTexture still = null;
        for (float t = 0f; !ended && player.time < stopAt && t < limit; t += Time.unscaledDeltaTime)
        {
            if (still == null && player.time >= stillAt)
            {
                still = new RenderTexture(texture.descriptor);
                Graphics.Blit(texture, still);
                image.texture = still;
            }

            yield return null;
        }

        player.Pause();
        if (still != null)
        {
            player.targetTexture = null;
            texture.Release();
            Destroy(texture);
        }

        for (float t = 0f; t < _videoHold; t += Time.unscaledDeltaTime) yield return null;
        AudioManager.ResumeAutoBgm();
        // 영상 화면(마지막 장면)은 결과·크레딧 뒤 배경으로 남겨 두고, 결과 창만 그 위로 올린다. 씬이 바뀌면 함께 사라진다
        RaiseEndingAbove(_videoSortingOrder);
    }

    // 결과·크레딧(EndingView)은 전투 HUD와 같은 캔버스에 있어, 그 부분만 따로 정렬해 영상 위에 그린다
    private static void RaiseEndingAbove(int order)
    {
        EndingView view = FindFirstObjectByType<EndingView>(FindObjectsInactive.Include);
        if (view == null) return;
        if (!view.TryGetComponent(out Canvas canvas)) canvas = view.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = order + 1;
        // 따로 정렬한 캔버스는 버튼 클릭을 받을 레이캐스터가 따로 있어야 한다
        if (!view.TryGetComponent(out GraphicRaycaster _)) view.gameObject.AddComponent<GraphicRaycaster>();
    }

    private IEnumerator FadeShade(Image shade, float from, float to)
    {
        for (float t = 0f; t < _videoFade; t += Time.unscaledDeltaTime)
        {
            shade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(from, to, t / _videoFade));
            yield return null;
        }

        shade.color = new Color(0f, 0f, 0f, to);
    }

    private IEnumerator PlayDialogue()
    {
        if (_dialogue == null) _dialogue = FindFirstObjectByType<NpcDialogueView>(FindObjectsInactive.Include);
        if (_dialogue == null || _lines == null || _lines.Length == 0) yield break;

        bool done = false;
        void Finish() => done = true;
        _dialogue.DialogueFinished += Finish;
        _dialogue.StartDialogue(_speaker, _lines);

        while (!done)
        {
            if (Keyboard.current != null && Keyboard.current[_advanceKey].wasPressedThisFrame) _dialogue.Advance();
            yield return null;
        }

        _dialogue.DialogueFinished -= Finish;
    }

    private IEnumerator PlayWalk()
    {
        // 보스 쓰러진 뒤 연출이 세워 둔 동료 모델을 치운다 (걷기 연출이 새로 복제해 쓴다)
        if (BossDefeatSequence.Current != null) BossDefeatSequence.Current.ReleaseCompanion();
        Transform anchor = _party != null && _party.Current != null ? _party.Current.Transform : transform;
        // 지금 카메라 쪽으로 걸어오게 한다. 카메라가 캐릭터를 비추고 있었으니 그 사이는 막힌 데 없이 비어 있다
        Camera cam = Camera.main;
        Vector3 toCamera = cam != null ? cam.transform.position - anchor.position : anchor.forward;
        Vector3 forward = Vector3.ProjectOnPlane(toCamera, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 start = anchor.position;
        // 캐릭터 루트는 몸 가운데라 발 높이(땅)는 충돌체 바닥에서 읽는다
        if (anchor.TryGetComponent(out Collider body)) start.y = body.bounds.min.y;

        // 진짜 캐릭터는 숨기고 겉모습만 복제해 나란히 세운다 (대리 왼쪽, 부장 오른쪽: 카메라에서 볼 때)
        Animator a = CreatePuppet(0, _controllerA, _animSpeedA, _walkStateA, start + right * _sideGap, forward);
        Animator b = CreatePuppet(1, _controllerB, _animSpeedB, _walkStateB, start - right * _sideGap, forward);
        // 진짜 캐릭터는 끄지 않고 보이지만 않게 한다 (메인 카메라·오디오 등이 캐릭터 밑에 붙어 있어 끄면 같이 꺼진다)
        if (_party != null && _party.Current != null)
        {
            foreach (Renderer renderer in _party.Current.Transform.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        }

        // 카메라: 두 사람 앞쪽에서 뒤돌아 바라본다. 플레이어 카메라(Cinemachine)는 끄고 직접 옮긴다
        if (cam != null && cam.TryGetComponent(out CinemachineBrain brain)) brain.enabled = false;
        // 원래 카메라보다 멀리 가면 벽에 묻힐 수 있어 그 거리까지만 둔다
        float distance = Mathf.Min(_cameraDistance, Mathf.Max(3f, Vector3.ProjectOnPlane(toCamera, Vector3.up).magnitude));
        Vector3 camPos = start + forward * distance + Vector3.up * _cameraHeight;

        // 카메라는 그 자리에 두고, 두 사람이 카메라 바로 앞(1.8m)에 닿을 때까지만 걷는다.
        // 걸을 거리가 짧으면 시작 위치를 최대 2.5m 뒤로 물린다
        float back = Mathf.Clamp(_walkSpeed * _walkDuration - (distance - 1.8f), 0f, 2.5f);
        Move(a, -forward * back);
        Move(b, -forward * back);
        float duration = Mathf.Clamp((distance + back - 1.8f) / _walkSpeed, 1.5f, _walkDuration);
        float t = 0f;
        while (t < duration)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            Vector3 step = forward * (_walkSpeed * dt);
            Move(a, step);
            Move(b, step);

            if (cam != null)
            {
                Vector3 mid = (Position(a, start - forward * back) + Position(b, start - forward * back)) * 0.5f + Vector3.up * _lookHeight;
                cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(mid - camPos, Vector3.up));
            }

            yield return null;
        }

    }

    private Animator CreatePuppet(int index, RuntimeAnimatorController controller, float animSpeed, string walkState, Vector3 position, Vector3 forward)
    {
        if (_party == null || index >= _party.MemberCount) return null;

        Transform member = GetMember(index);
        Animator source = member != null ? member.GetComponentInChildren<Animator>(true) : null;
        if (source == null) return null;

        // 꺼진 부모 밑에 복제해 전투 스크립트의 Awake가 돌지 않게 한 뒤, 스크립트를 모두 지운다
        var holder = new GameObject("EndingPuppet_" + index);
        holder.SetActive(false);
        GameObject clone = Instantiate(source.gameObject, holder.transform);
        // RequireComponent로 묶인 스크립트는 한 번에 안 지워질 수 있어 몇 번 반복한다
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (MonoBehaviour behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(behaviour);
            foreach (Collider collider in clone.GetComponentsInChildren<Collider>(true)) DestroyImmediate(collider);
            foreach (Rigidbody body in clone.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(body);
        }

        // 모델 원점은 두 캐릭터 모두 발 위치다. 루트 기준으로 돌아가 있는 만큼만 회전을 맞춘다
        Quaternion localRot = Quaternion.Inverse(member.rotation) * source.transform.rotation;
        clone.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up) * localRot);
        clone.transform.localScale = source.transform.lossyScale;
        Animator animator = clone.GetComponent<Animator>();
        FaceForward(animator, forward);
        if (controller != null) animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.fireEvents = false; // 발소리·무기 교체 같은 이벤트를 받을 스크립트를 지웠으므로 끈다
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        holder.SetActive(true);
        animator.SetBool(s_grounded, true);
        animator.SetFloat(s_speed, animSpeed);
        // 처음 프레임에 Grounded가 꺼져 있어 공중 상태로 들어가지 않도록 기본 상태에서 바로 시작한다
        // 조준·팔 같은 위쪽 레이어는 끄고 기본 걷기 자세만 쓴다
        for (int layer = 1; layer < animator.layerCount; layer++) animator.SetLayerWeight(layer, 0f);
        animator.Play(walkState, 0, 0f);
        // Play는 다음 Update에 적용되므로 두 번 갱신해야 뼈가 걷기 자세로 바뀐 뒤 발 높이를 잴 수 있다
        animator.Update(0f);
        animator.Update(0f);
        PlaceFeetOnGround(animator, position.y);
        return animator;
    }

    // 모델마다 정면 기준이 달라(대리는 모델 정면이 루트 뒤쪽) 양쪽 골반 뼈로 진짜 정면을 구해 걸어갈 방향으로 돌린다.
    // 걷기 자세가 되기 전(복제한 그대로 서 있는 자세)에 재야 다리가 벌어져 방향이 틀어지지 않는다.
    // 아직 꺼져 있어 GetBoneTransform을 못 쓰므로 아바타의 뼈 이름으로 찾는다
    private static void FaceForward(Animator animator, Vector3 forward)
    {
        if (animator.avatar == null || !animator.avatar.isHuman) return;

        Transform left = null, right = null;
        foreach (HumanBone bone in animator.avatar.humanDescription.human)
        {
            if (bone.humanName == "LeftUpperLeg") left = FindDeep(animator.transform, bone.boneName);
            else if (bone.humanName == "RightUpperLeg") right = FindDeep(animator.transform, bone.boneName);
        }
        if (left == null || right == null) return;

        Vector3 facing = Vector3.ProjectOnPlane(Vector3.Cross(right.position - left.position, Vector3.up), Vector3.up);
        if (facing.sqrMagnitude > 0.0001f)
        {
            animator.transform.Rotate(Vector3.up, Vector3.SignedAngle(facing, forward, Vector3.up), Space.World);
        }
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true)) if (child.name == name) return child;
        return null;
    }

    // 모델마다 원점 높이가 달라(부장은 원점이 발보다 아래) 낮은 쪽 발이 땅에 닿게 높이를 옮긴다
    private static void PlaceFeetOnGround(Animator animator, float groundY)
    {
        if (!animator.isHuman) return;

        Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (leftFoot != null && rightFoot != null)
        {
            const float AnkleHeight = 0.08f; // 발목 뼈는 바닥보다 조금 위에 있다
            float lowest = Mathf.Min(leftFoot.position.y, rightFoot.position.y);
            animator.transform.position += Vector3.up * (groundY + AnkleHeight - lowest);
        }
    }

    private Transform GetMember(int index)
    {
        var field = typeof(PartyManager).GetField("_members", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(_party) is System.Collections.IList list && index < list.Count && list[index] is IPartyMember member
            ? member.Transform
            : null;
    }

    private static void Move(Animator puppet, Vector3 step)
    {
        if (puppet != null) puppet.transform.position += step;
    }

    private static Vector3 Position(Animator puppet, Vector3 fallback) => puppet != null ? puppet.transform.position : fallback;

    internal static void HideCombatHud()
    {
        CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);
        if (hud == null) return;
        GameObject root = hud.gameObject;
        if (!root.TryGetComponent(out CanvasGroup group)) group = root.AddComponent<CanvasGroup>();
        group.alpha = 0f;
    }
}
