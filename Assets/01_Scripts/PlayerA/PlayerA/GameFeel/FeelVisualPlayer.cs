using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 게임필의 눈에 보이는 연출(후처리 Volume, 셰이더 전역 값, 월드 VFX, 머티리얼 값)을 돌리는 곳. GameFeelRunner가 가지고 매 프레임 돌린다.
// 연출 하나(Run)마다 곡선 값(0~1)을 계산해서 네 가지에 똑같이 적용한다.
// 여러 연출이 같은 셰이더 프로퍼티나 같은 대상의 머티리얼 프로퍼티를 쓰면 가장 큰 값을 쓴다. 더 이상 아무도 쓰지 않는 값은 0(또는 원래 값)으로 되돌린다.
internal sealed class FeelVisualPlayer
{
    // 크기를 키우거나 카메라에 맞춰 돌리는 VFX (FeelVfx.GrowFrom/GrowTo/FaceCamera)
    private sealed class AnimatedVfx
    {
        public Transform Instance;
        public FeelVfx Settings;
        public Vector3 BaseScale;
        public Camera Camera;
    }

    private sealed class Run
    {
        public int Id;
        public FeelVisualSettings Settings;
        public float Scale;
        public float In;
        public float Hold;                 // 음수면 Release할 때까지 유지
        public float Out;
        public float Elapsed;
        public bool Sticky;                // 프로필의 "이전 연출 끄기"로는 꺼지지 않는 연출 (스킬 분위기 톤). 풀어 주거나 캐릭터가 빠질 때만 끝난다
        public bool Released;
        public float ReleasedAt;
        public Transform Anchor;           // 시작할 때 연출 기준이 있었는데 사라지면 유지형 연출을 스스로 푼다
        public bool HadAnchor;
        public bool OutCenterSet;          // 줄어들기 시작할 때 화면 중심을 다시 넣었는지
        public Volume Volume;
        public FeelMaterialTarget Materials;
        public bool MaterialsOnly;
        public readonly List<GameObject> Vfx = new List<GameObject>();
        public readonly List<AnimatedVfx> Animated = new List<AnimatedVfx>();
        public int[] ShaderIds;
        public int[] MaterialIds;
    }

    // 풀어 주는 쪽이 사라져도 유지형 연출이 영원히 남지 않게 하는 안전 시간(초)
    private const float HeldSafetyLimit = 30f;

    // 타겟 기준 VFX를 못 만들었다고 이미 알려 준 프리팹 (같은 경고를 프레임마다 반복하지 않는다)
    private static readonly HashSet<GameObject> s_warnedMissingTarget = new HashSet<GameObject>();

    // 캐릭터의 화면 위치(xy = 0~1)를 담는 전역 Vector 프로퍼티. 풀스크린 셰이더가 원의 중심으로 읽는다
    private static readonly int s_screenCenterId = Shader.PropertyToID("_GameFeelCenter");

    private readonly Transform _root;
    private readonly List<Run> _runs = new List<Run>();
    private int _nextId = 1;

    // 매 프레임 쓰는 임시 모음 (할당을 줄이려고 재사용한다)
    private readonly Dictionary<int, float> _shaderValues = new Dictionary<int, float>();
    private readonly HashSet<int> _drivenShaderIds = new HashSet<int>();
    private readonly Dictionary<FeelMaterialTarget, Dictionary<int, float>> _materialValues =
        new Dictionary<FeelMaterialTarget, Dictionary<int, float>>();
    private readonly HashSet<FeelMaterialTarget> _drivenTargets = new HashSet<FeelMaterialTarget>();
    private readonly List<int> _scratchIds = new List<int>();

    // 씬 안개: 연출 중에만 RenderSettings를 바꾸고, 끝나면 원래 값으로 되돌린다
    private bool _fogActive;
    private bool _savedFog;
    private FogMode _savedFogMode;
    private float _savedFogDensity;
    private Color _savedFogColor;
    private float _fogWeight;
    private float _fogDensityTarget;
    private Color _fogColorTarget;
    private readonly List<FeelMaterialTarget> _scratchTargets = new List<FeelMaterialTarget>();

    public FeelVisualPlayer(Transform root)
    {
        _root = root;
    }

    // 한 번 내는 연출. hold가 음수가 아니면 그 시간만큼 유지하고 끝난다
    public void Play(FeelVisualSettings settings, float hold, FeelAnchors anchors, float scale)
    {
        if (settings == null || !settings.HasAny)
            return;

        Start(settings, hold, anchors, scale, materialsOnly: false);
    }

    // 풀어 줄 때까지 유지하는 연출. 돌려준 번호를 Release에 넘긴다
    // sticky가 true면 다른 연출 프로필의 "이전 연출 끄기"(Cancel의 skipSticky)로는 꺼지지 않는다
    public int Hold(FeelVisualSettings settings, FeelAnchors anchors, float scale, bool sticky = false)
    {
        if (settings == null || !settings.HasAny)
            return 0;

        Run run = Start(settings, -1f, anchors, scale, materialsOnly: false);
        run.Sticky = sticky;
        return run.Id;
    }

    // 머티리얼 값만 지정한 대상에 낸다 (적 피격 플래시 등)
    public void PlayOnTarget(FeelVisualSettings settings, float hold, FeelMaterialTarget target, float scale)
    {
        if (settings == null || !settings.HasMaterialPulses || target == null)
            return;

        Start(settings, hold, new FeelAnchors(null, null, target, default), scale, materialsOnly: true);
    }

    public void Release(int id)
    {
        if (id == 0)
            return;

        foreach (Run run in _runs)
        {
            if (run.Id != id || run.Released)
                continue;

            run.Released = true;
            run.ReleasedAt = run.Elapsed;
        }
    }

    // anchor(연출을 낸 캐릭터의 기준)가 낸 연출을 blendOut초 안에 줄여서 끝낸다 (교체돼 빠질 때 슬로우처럼 바로 꺼지게 한다).
    // 아직 줄어들기 전이면 지금 세기에서 줄어들기 시작하고, 이미 줄어드는 중이면 남은 줄어드는 시간만 짧게 한다
    // skipSticky가 true면 Hold의 sticky 연출은 그대로 둔다 (프로필이 재생될 때 이전 연출을 끄는 경우)
    public void Cancel(Transform anchor, float blendOut, bool skipSticky = false)
    {
        if (anchor == null)
            return;

        foreach (Run run in _runs)
        {
            if (run.Anchor != anchor || (skipSticky && run.Sticky))
                continue;

            if (run.Elapsed < GetEndStart(run))
            {
                run.Hold = -1f;
                run.Released = true;
                run.ReleasedAt = run.Elapsed;
            }

            run.Out = Mathf.Min(run.Out, blendOut);
        }
    }

    // 줄어들기 시작하는 시각(연출 시작 후 초)
    private static float GetEndStart(Run run)
    {
        if (run.Hold >= 0f)
            return run.In + run.Hold;

        return run.Released ? run.ReleasedAt : float.PositiveInfinity;
    }

    public void Clear()
    {
        for (int i = _runs.Count - 1; i >= 0; i--)
            End(_runs[i]);

        _runs.Clear();
        ResetDriven();
        RestoreFog();
    }

    public void Update(float dt)
    {
        if (_runs.Count == 0 && _drivenShaderIds.Count == 0 && _drivenTargets.Count == 0 && !_fogActive)
            return;

        _shaderValues.Clear();
        _fogWeight = 0f;

        foreach (KeyValuePair<FeelMaterialTarget, Dictionary<int, float>> pair in _materialValues)
            pair.Value.Clear();

        for (int i = _runs.Count - 1; i >= 0; i--)
        {
            Run run = _runs[i];
            run.Elapsed += dt;

            ReleaseIfOrphaned(run);

            float endStart = GetEndStart(run);

            if (run.Elapsed >= endStart + run.Out)
            {
                End(run);
                _runs.RemoveAt(i);
                continue;
            }

            // 줄어들기 시작하는 순간 한 번만 중심을 다시 잡는다 (매 프레임 갱신하지 않는다)
            if (!run.OutCenterSet && run.Elapsed >= endStart)
            {
                run.OutCenterSet = true;
                SetScreenCenter(run);
            }

            Apply(run, GetWeight(run, endStart));
            AnimateVfx(run, endStart);
        }

        FlushShaderValues();
        FlushMaterialValues();
        FlushFog();
    }

    private Run Start(FeelVisualSettings settings, float hold, FeelAnchors anchors, float scale, bool materialsOnly)
    {
        Run run = new Run
        {
            Id = _nextId++,
            Settings = settings,
            Scale = scale,
            In = settings.In,
            Hold = hold,
            Out = settings.Out,
            Materials = anchors.Materials,
            Anchor = anchors.Source,
            HadAnchor = anchors.Source != null,
            MaterialsOnly = materialsOnly,
            ShaderIds = ToIds(settings.ShaderPulses),
            MaterialIds = ToIds(settings.MaterialPulses)
        };

        if (!materialsOnly)
        {
            CreateVolume(run);
            SpawnVfx(run, anchors);
            SetScreenCenter(run);
        }

        _runs.Add(run);
        return run;
    }

    // 연출 기준 위치(캐릭터)의 화면 좌표를 전역 프로퍼티에 넣는다. 설정이 꺼져 있거나 기준이 없거나 카메라 뒤쪽이면 건너뛴다
    private static void SetScreenCenter(Run run)
    {
        if (!run.Settings.ScreenCenter || run.Anchor == null)
            return;

        Camera camera = Camera.main;

        if (camera == null)
            return;

        Vector3 viewport = camera.WorldToViewportPoint(run.Anchor.position);

        if (viewport.z <= 0f)
            return;

        Shader.SetGlobalVector(s_screenCenterId, new Vector4(viewport.x, viewport.y, 0f, 0f));
    }

    // 유지형 연출인데 기준이 사라졌거나 너무 오래 풀리지 않았으면 풀어 준다 (스킬이 도중에 끊기는 경우의 안전장치)
    private static void ReleaseIfOrphaned(Run run)
    {
        if (run.Hold >= 0f || run.Released)
            return;

        bool anchorLost = run.HadAnchor && run.Anchor == null;

        if (anchorLost || run.Elapsed >= HeldSafetyLimit)
        {
            run.Released = true;
            run.ReleasedAt = run.Elapsed;
        }
    }

    private static int[] ToIds(FeelShaderPulse[] pulses)
    {
        if (pulses == null)
            return new int[0];

        int[] ids = new int[pulses.Length];

        for (int i = 0; i < pulses.Length; i++)
            ids[i] = pulses[i] != null && !string.IsNullOrEmpty(pulses[i].Property) ? Shader.PropertyToID(pulses[i].Property) : 0;

        return ids;
    }

    private static int[] ToIds(FeelMaterialPulse[] pulses)
    {
        if (pulses == null)
            return new int[0];

        int[] ids = new int[pulses.Length];

        for (int i = 0; i < pulses.Length; i++)
            ids[i] = pulses[i] != null && !string.IsNullOrEmpty(pulses[i].Property) ? Shader.PropertyToID(pulses[i].Property) : 0;

        return ids;
    }

    private void CreateVolume(Run run)
    {
        if (run.Settings.PostVolume == null)
            return;

        GameObject go = new GameObject("[GameFeelVolume]");
        go.transform.SetParent(_root, false);

        Volume volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = run.Settings.PostPriority;
        volume.sharedProfile = run.Settings.PostVolume;
        volume.weight = 0f;

        run.Volume = volume;
    }

    // 기준은 VFX마다 정한다 (FeelVfx.Reference).
    //   Source: 맞은 지점이 있으면 그 지점, 없으면 캐릭터의 연출 기준 위치
    //   Target: 넘겨 준 타겟의 위치 (맞은 지점은 쓰지 않는다). 타겟이 없으면 넘겨 준 지점 (스킬은 카메라 중앙 지점)
    //   LeftMuzzle / RightMuzzle: 캐릭터의 총구 (맞은 지점은 쓰지 않는다). 총구를 찾지 못하면 캐릭터의 연출 기준 위치
    // 기준이 없으면 그 VFX는 내지 않는다. 회전과 오프셋은 기준(캐릭터/타겟)의 방향을 따른다
    private static void SpawnVfx(Run run, FeelAnchors anchors)
    {
        FeelVfx[] list = run.Settings.Vfx;

        if (list == null)
            return;

        foreach (FeelVfx vfx in list)
        {
            if (vfx == null || vfx.Prefab == null)
                continue;

            bool onTarget = vfx.Reference == FeelVfxReference.Target;
            bool onMuzzle = vfx.Reference == FeelVfxReference.LeftMuzzle || vfx.Reference == FeelVfxReference.RightMuzzle;
            Transform reference = onTarget ? anchors.Target.Transform
                : onMuzzle ? GetMuzzle(anchors.Source, vfx.Reference == FeelVfxReference.LeftMuzzle ? 0 : 1)
                : anchors.Source;
            // 타겟 기준인데 타겟이 없으면 넘겨 준 지점을 쓴다. 지점에는 붙을 수 없어 제자리에 두고, 회전은 없고 오프셋은 월드 방향이다
            bool atPoint = onTarget && reference == null && anchors.Target.Point.HasValue;
            Quaternion rotation = reference != null ? reference.rotation : Quaternion.identity;
            bool oriented = TryGetVfxRotation(vfx, anchors, reference, atPoint, ref rotation);
            GameObject instance;

            if (vfx.Space == FeelVfxSpace.FollowSource && reference != null)
            {
                instance = Object.Instantiate(vfx.Prefab, reference);
                instance.transform.localPosition = vfx.Offset;

                if (oriented)
                    instance.transform.rotation = rotation;
                else
                    instance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                // 붙어야 하는데 붙을 곳도 지점도 없으면 내지 않는다
                if (vfx.Space == FeelVfxSpace.FollowSource && !atPoint)
                {
                    WarnMissingTarget(vfx, onTarget);
                    continue;
                }

                Vector3 basePosition;

                if (atPoint)
                    basePosition = anchors.Target.Point.Value;
                else if (!onTarget && !onMuzzle && anchors.HitPoint.HasValue)
                    basePosition = anchors.HitPoint.Value;
                else if (reference != null)
                    basePosition = reference.position;
                else
                {
                    WarnMissingTarget(vfx, onTarget);
                    continue;
                }

                if (vfx.SnapToGround)
                    basePosition = FindGround(basePosition, anchors.Source);

                instance = Object.Instantiate(vfx.Prefab, basePosition + rotation * vfx.Offset, rotation);
            }

            if (vfx.GrowTo != vfx.GrowFrom || vfx.FaceCamera || vfx.KeepUpright)
            {
                AnimatedVfx animated = new AnimatedVfx { Instance = instance.transform, Settings = vfx, BaseScale = instance.transform.localScale, Camera = FindCamera(anchors.Source) };
                run.Animated.Add(animated);
                ApplyAnimated(run, animated, GetEndStart(run));
            }

            if (!Mathf.Approximately(vfx.PlaySpeed, 1f))
                SetPlaySpeed(instance, vfx.PlaySpeed);

            if (vfx.StartAge > 0f)
                Prewarm(instance, vfx.StartAge);

            if (vfx.Lifetime > 0f)
                Object.Destroy(instance, Mathf.Max(0.1f, vfx.Lifetime - vfx.StartAge));
            else
                run.Vfx.Add(instance);
        }
    }

    // 파티클 재생 속도를 배율로 바꾼다 (프리팹의 원래 속도에 곱한다)
    private static void SetPlaySpeed(GameObject instance, float speed)
    {
        foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = particles.main;
            main.simulationSpeed *= speed;
        }
    }

    // 파티클을 age초만큼 미리 돌려 둔다. 이어서 정상적으로 재생되며 줄어든다
    private static void Prewarm(GameObject instance, float age)
    {
        foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            particles.Simulate(age, false, true, true);
            particles.Play(false);
        }
    }

    private static readonly RaycastHit[] s_groundHits = new RaycastHit[16];

    // position에서 아래로 쏜 레이가 처음 닿는 바닥 지점. 타겟(ITargetable)과 연출을 낸 캐릭터의 콜라이더는 건너뛴다. 못 찾으면 position 그대로
    private static Vector3 FindGround(Vector3 position, Transform source)
    {
        CharacterController sourceBody = source != null ? source.GetComponentInParent<CharacterController>() : null;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * 0.5f, Vector3.down, s_groundHits, 100f, ~0, QueryTriggerInteraction.Ignore);
        float bestDistance = float.MaxValue;
        Vector3 ground = position;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_groundHits[i];

            if (hit.collider.GetComponentInParent<ITargetable>() != null)
                continue;

            if (sourceBody != null && hit.collider.transform.IsChildOf(sourceBody.transform))
                continue;

            if (hit.distance < bestDistance)
            {
                bestDistance = hit.distance;
                ground = hit.point;
            }
        }

        return ground;
    }

    // VFX의 방향 옵션이 켜져 있으면 캐릭터와 기준 사이의 방향으로 rotation을 정한다 (기본은 수평 방향만, 높낮이 반영을 켜면 위아래 각도도). 정했으면 true
    private static bool TryGetVfxRotation(FeelVfx vfx, FeelAnchors anchors, Transform reference, bool atPoint, ref Quaternion rotation)
    {
        if (vfx.Orientation == FeelVfxOrientation.Reference || anchors.Source == null)
            return false;

        Vector3 referencePosition;

        if (atPoint)
            referencePosition = anchors.Target.Point.Value;
        else if (reference != null)
            referencePosition = vfx.IncludePitch ? GetAimPosition(reference) : reference.position;
        else
            return false;

        Vector3 direction = referencePosition - anchors.Source.position;
        Vector3 flat = new Vector3(direction.x, 0f, direction.z);

        if (!vfx.IncludePitch)
            direction = flat;

        if (direction.sqrMagnitude < 0.0001f)
            return false;

        if (vfx.Orientation == FeelVfxOrientation.TowardSource)
        {
            direction = -direction;
            flat = -flat;
        }

        Vector3 forward = direction.normalized;

        // 거의 수직이면 위쪽 축과 겹쳐 회전이 불안정하다: 수평 방향을 위쪽 기준으로 쓴다 (수평 방향도 없으면 캐릭터가 보던 쪽)
        Vector3 up = Vector3.up;

        if (Mathf.Abs(forward.y) > 0.98f)
        {
            up = flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.ProjectOnPlane(anchors.Source.forward, Vector3.up).normalized;

            if (up.sqrMagnitude < 0.0001f)
                up = Vector3.forward;
        }

        rotation = Quaternion.LookRotation(forward, up) * Quaternion.Euler(0f, vfx.YawOffset, 0f);
        return true;
    }

    // 타겟의 조준 위치 (보통 가슴 높이). 캐릭터 몸 중심과 높이를 맞춰 평지에서는 위아래로 기울지 않게 한다. 조준 정보가 없으면 오브젝트 위치
    private static Vector3 GetAimPosition(Transform reference)
    {
        ITargetable targetable = reference.GetComponentInParent<ITargetable>();

        if (targetable is Object unityObject && unityObject == null)
            targetable = null;

        return targetable != null ? targetable.AimPosition : reference.position;
    }

    // 연출을 낸 캐릭터에 붙은 카메라 (2인 플레이에서 Camera.main이 상대 카메라일 수 있다). 없으면 null
    private static Camera FindCamera(Transform source)
    {
        if (source == null)
            return null;

        foreach (Camera camera in source.root.GetComponentsInChildren<Camera>(true))
        {
            if (camera.isActiveAndEnabled)
                return camera;
        }

        return null;
    }

    // 커지는 VFX의 크기와 카메라 정렬 VFX의 회전을 매 프레임 갱신한다
    private static void AnimateVfx(Run run, float endStart)
    {
        for (int i = run.Animated.Count - 1; i >= 0; i--)
        {
            AnimatedVfx animated = run.Animated[i];

            if (animated.Instance == null)
            {
                run.Animated.RemoveAt(i);
                continue;
            }

            ApplyAnimated(run, animated, endStart);
        }
    }

    private static void ApplyAnimated(Run run, AnimatedVfx animated, float endStart)
    {
        FeelVfx vfx = animated.Settings;

        if (vfx.GrowTo != vfx.GrowFrom)
        {
            float duration = vfx.GrowTime > 0f ? vfx.GrowTime : endStart;
            float t = float.IsInfinity(duration) || duration <= 0f ? 1f : Mathf.Clamp01(run.Elapsed / duration);
            animated.Instance.localScale = animated.BaseScale * Mathf.Lerp(vfx.GrowFrom, vfx.GrowTo, t);
        }

        if (vfx.KeepUpright)
            animated.Instance.rotation = Quaternion.identity;

        if (vfx.FaceCamera)
        {
            Camera camera = animated.Camera != null && animated.Camera.isActiveAndEnabled ? animated.Camera : Camera.main;

            if (camera != null)
                animated.Instance.rotation = camera.transform.rotation * Quaternion.Euler(0f, 0f, vfx.CameraRoll);
        }
    }

    // 연출을 낸 캐릭터의 총구 (0 = 왼쪽, 1 = 오른쪽). 캐릭터에서 총구를 아는 컴포넌트(PlayerAFire)를 찾아 물어본다.
    // 총구를 찾지 못하면 캐릭터의 연출 기준 위치로 대신한다 (VFX가 아예 안 나오는 것보다 낫다)
    private static Transform GetMuzzle(Transform source, int index)
    {
        if (source == null)
            return null;

        IFeelMuzzles muzzles = source.root.GetComponentInChildren<IFeelMuzzles>(true);
        Transform muzzle = muzzles != null ? muzzles.GetFirePoint(index) : null;

        return muzzle != null ? muzzle : source;
    }

    // 타겟 기준 VFX인데 타겟도 지점도 없어 만들지 못했을 때, 프리팹마다 한 번만 알려 준다 (조용히 사라지면 원인을 찾기 어렵다)
    private static void WarnMissingTarget(FeelVfx vfx, bool onTarget)
    {
        if (!onTarget || !s_warnedMissingTarget.Add(vfx.Prefab))
            return;

        Debug.LogWarning(
            $"GameFeel: 타겟 기준 VFX '{vfx.Prefab.name}'를 만들지 못했습니다. 이 연출을 부른 쪽이 타겟이나 지점을 넘기지 않았습니다. "
            + "스킬, 평타, 대시는 넘기지만 점프나 패링 같은 곳에서는 넘기지 않으니 기준을 '내 몸'으로 바꾸세요.",
            vfx.Prefab);
    }

    // 곡선 값 0~1: 커지는 동안 SmoothStep으로 오르고, 끝 시점부터 SmoothStep으로 내려간다
    private static float GetWeight(Run run, float endStart)
    {
        float up = run.In > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(run.Elapsed / run.In)) : 1f;
        float down = 1f;

        if (run.Elapsed > endStart)
            down = run.Out > 0f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((run.Elapsed - endStart) / run.Out)) : 0f;

        return up * down;
    }

    private void Apply(Run run, float weight)
    {
        // 발표용 날것 화면: 후처리 Volume, 셰이더 전역 값, 머티리얼 펄스, 안개 변화를 모두 쓰지 않는다
        if (PlayerAVfxSettings.IsVfxOff)
            return;

        if (!run.MaterialsOnly)
        {
            if (run.Volume != null)
                run.Volume.weight = weight * run.Settings.PostWeight * Mathf.Clamp01(run.Scale);

            // 안개는 씬에 하나뿐이라 여러 연출이 겹치면 가장 센 연출을 따른다
            float fogStrength = weight * Mathf.Clamp01(run.Scale);

            if (run.Settings.FogDensity > 0f && fogStrength > _fogWeight)
            {
                _fogWeight = fogStrength;
                _fogDensityTarget = run.Settings.FogDensity;
                _fogColorTarget = run.Settings.FogColor;
            }

            FeelShaderPulse[] shader = run.Settings.ShaderPulses;

            for (int i = 0; i < run.ShaderIds.Length; i++)
            {
                int id = run.ShaderIds[i];

                if (id == 0)
                    continue;

                float value = weight * shader[i].Peak * run.Scale;

                if (!_shaderValues.TryGetValue(id, out float current) || value > current)
                    _shaderValues[id] = value;
            }
        }

        if (run.Materials == null)
            return;

        FeelMaterialPulse[] material = run.Settings.MaterialPulses;

        if (material == null)
            return;

        if (!_materialValues.TryGetValue(run.Materials, out Dictionary<int, float> values))
        {
            values = new Dictionary<int, float>();
            _materialValues[run.Materials] = values;
        }

        for (int i = 0; i < run.MaterialIds.Length; i++)
        {
            int id = run.MaterialIds[i];

            if (id == 0)
                continue;

            float value = weight * material[i].Peak * run.Scale;

            if (!values.TryGetValue(id, out float current) || value > current)
                values[id] = value;
        }
    }

    // 이번 프레임 값을 셰이더에 쓰고, 지난 프레임에는 썼는데 이번에는 아무도 안 쓴 프로퍼티는 0으로 되돌린다
    private void FlushShaderValues()
    {
        foreach (KeyValuePair<int, float> pair in _shaderValues)
            Shader.SetGlobalFloat(pair.Key, pair.Value);

        _scratchIds.Clear();

        foreach (int id in _drivenShaderIds)
        {
            if (!_shaderValues.ContainsKey(id))
            {
                Shader.SetGlobalFloat(id, 0f);
                _scratchIds.Add(id);
            }
        }

        foreach (int id in _scratchIds)
            _drivenShaderIds.Remove(id);

        foreach (int id in _shaderValues.Keys)
            _drivenShaderIds.Add(id);
    }

    private void FlushMaterialValues()
    {
        foreach (KeyValuePair<FeelMaterialTarget, Dictionary<int, float>> pair in _materialValues)
        {
            if (pair.Key == null)
                continue;

            if (pair.Value.Count > 0)
            {
                pair.Key.Apply(pair.Value);
                _drivenTargets.Add(pair.Key);
            }
        }

        _scratchTargets.Clear();

        foreach (FeelMaterialTarget target in _drivenTargets)
        {
            if (target == null)
            {
                _scratchTargets.Add(target);
                continue;
            }

            if (!_materialValues.TryGetValue(target, out Dictionary<int, float> values) || values.Count == 0)
            {
                target.Clear();
                _scratchTargets.Add(target);
            }
        }

        foreach (FeelMaterialTarget target in _scratchTargets)
            _drivenTargets.Remove(target);

        // 이번 프레임 값이 없는 대상(끝났거나 사라진 대상)은 딕셔너리에서 지운다
        _scratchTargets.Clear();

        foreach (KeyValuePair<FeelMaterialTarget, Dictionary<int, float>> pair in _materialValues)
        {
            if (pair.Key == null || pair.Value.Count == 0)
                _scratchTargets.Add(pair.Key);
        }

        foreach (FeelMaterialTarget target in _scratchTargets)
            _materialValues.Remove(target);
    }

    // 이번 프레임에 안개를 쓰는 연출이 있으면 원래 값에서 목표 값으로 섞고, 없으면 원래 값으로 되돌린다
    private void FlushFog()
    {
        if (_fogWeight <= 0f)
        {
            RestoreFog();
            return;
        }

        if (!_fogActive)
        {
            _savedFog = RenderSettings.fog;
            _savedFogMode = RenderSettings.fogMode;
            _savedFogDensity = RenderSettings.fogDensity;
            _savedFogColor = RenderSettings.fogColor;
            _fogActive = true;
        }

        // 원래 안개가 꺼져 있었으면 밀도 0에서, 켜져 있었으면 원래 값에서 출발한다
        float baseDensity = _savedFog && _savedFogMode != FogMode.Linear ? _savedFogDensity : 0f;
        Color baseColor = _savedFog ? _savedFogColor : _fogColorTarget;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = Mathf.Lerp(baseDensity, _fogDensityTarget, _fogWeight);
        RenderSettings.fogColor = Color.Lerp(baseColor, _fogColorTarget, _fogWeight);
    }

    private void RestoreFog()
    {
        if (!_fogActive)
            return;

        RenderSettings.fog = _savedFog;
        RenderSettings.fogMode = _savedFogMode;
        RenderSettings.fogDensity = _savedFogDensity;
        RenderSettings.fogColor = _savedFogColor;
        _fogActive = false;
    }

    private static void End(Run run)
    {
        if (run.Volume != null)
            Object.Destroy(run.Volume.gameObject);

        foreach (GameObject vfx in run.Vfx)
        {
            if (vfx != null)
                Object.Destroy(vfx);
        }
    }

    private void ResetDriven()
    {
        foreach (int id in _drivenShaderIds)
            Shader.SetGlobalFloat(id, 0f);

        _drivenShaderIds.Clear();

        foreach (FeelMaterialTarget target in _drivenTargets)
        {
            if (target != null)
                target.Clear();
        }

        _drivenTargets.Clear();
        _materialValues.Clear();
    }
}
