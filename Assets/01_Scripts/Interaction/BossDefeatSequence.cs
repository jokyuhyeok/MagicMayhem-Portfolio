using System;
using System.Collections;
using Enemy;
using Spawn.Wave;
using UI;
using Unity.Cinemachine;
using UnityEngine;

// 보스 웨이브를 클리어한 뒤의 연출. 엔딩(EndingView)은 이 연출이 끝난 뒤에 이어진다.
//   - 1차 페이즈 전환(Lusif 2페이즈 진입)의 폭발 순간, 어두운 기운이 광장 중앙에서 광장 범위(_auraRadius)까지 퍼져 맵을 뒤덮는다.
//     화면 효과는 DarkAuraEffect(전체 화면 패스 Hidden/MagicMayhem/DarkAura)가 그린다. 보스가 쓰러질 때까지 유지한다.
//     (지표면 안개를 계속 깔면 전투 중 플레이어·보스가 가려져 기본은 끈다. _keepFogDuringBattle)
// 1) 보스 웨이브를 클리어하면 HUD를 숨기고 조작을 잠근 뒤, 카메라가 플레이어 시점에서 공중으로 올라가 맵 전체를 내려다본다
// 2) 어두운 기운이 점차 사라진다 (세기를 줄이면 얼룩지며 걷히고, 안개는 내보내기를 멈춰 입자가 수명대로 걷힌다).
//    그동안 플레이어를 광장 한가운데에 세우고, 출전하지 않은 동료(모델 복제)를 플레이어 앞에 서로 마주 보게 세워 Idle 모션으로 둔다
// 3) 기운이 다 사라지면 카메라가 플레이어 시점으로 돌아온다. 조작은 돌려주지 않고 대화 연출(EndingCutscene)이 이어받는다
// 동료는 전투 스크립트 없이 겉모습만 복제한다. 파티는 한 번에 한 명만 켜져 있어 진짜 동료를 켜면 전투 스크립트·카메라·오디오가 함께 켜지기 때문이다
public class BossDefeatSequence : MonoBehaviour
{
    private static readonly int s_speed = Animator.StringToHash("Speed");
    private static readonly int s_grounded = Animator.StringToHash("Grounded");

    [Serializable]
    private class PuppetStyle
    {
        // 이 파티 번호의 동료를 세울 때 쓰는 애니메이터 컨트롤러와 Idle 상태 (EndingCutscene이 쓰는 값과 같다)
        public RuntimeAnimatorController Controller;
        public string IdleState;
    }

    [Header("Trigger")]
    [SerializeField] private WavePoint _wave;
    [SerializeField] private WaveController _controller;
    [SerializeField] private PartyManager _party;
    // 2페이즈 전환(폭발) 알림. 폭발 순간부터 안개가 계속 깔리게 한다
    [SerializeField] private LusifPhaseTransition _transition;

    [Header("Plaza")]
    // 광장 중앙 기준. 이 오브젝트의 수평 위치를 광장 한가운데로 쓰고, 바닥 높이는 아래로 쏘아 찾는다
    [SerializeField] private Transform _plazaCenter;
    [SerializeField, Min(0.5f)] private float _companionDistance = 2.2f;
    // 광장 중앙에서 동료를 세울 방향(월드 기준 각도, 0 = +Z 북쪽, 시계 방향). 플레이어는 동료를 바라본다
    [SerializeField] private float _faceBearing = 45f;
    // 플레이어 카메라를 동료 방향에서 옆으로 돌리는 각도(도)와 위아래 각도(도, 아래를 볼 때 +). 0이면 카메라·플레이어·동료가 일직선이라 동료가 플레이어 몸에 가린다
    [SerializeField] private float _viewYawOffset = 35f;
    [SerializeField] private float _viewPitch = 8f;

    [Header("Dark Aura")]
    // 기운이 퍼질 광장 범위(수평 반지름, m). 결계 돔 반지름과 같게 둔다
    [SerializeField, Min(1f)] private float _auraRadius = 90f;
    // 폭발 순간부터 광장 범위까지 퍼지는 시간(초)
    [SerializeField, Min(0.05f)] private float _auraSpread = 1.6f;
    // 전투 중 기운의 어둡기(0~1). 플레이어와 보스는 기운에서 제외되지만 바닥·배경 시야를 확보하도록 약하게 둔다
    [SerializeField, Range(0f, 1f)] private float _battleDarkness = 0.35f;
    // 보스를 쓰러뜨린 뒤 카메라가 오르는 동안 이 어둡기까지 짙어져, 공중에서 광장 전체가 어둡게 보인다
    [SerializeField, Range(0f, 1f)] private float _clearDarkness = 1f;

    [Header("Character Safe Volume")]
    // 기운에서 뺄 캐릭터 몸체 부피(발 위치 기준 원기둥). 플레이어와 보스가 어두운 기운에 가려지지 않게 한다
    [SerializeField, Min(0.1f)] private float _playerSafeRadius = 1.2f;
    [SerializeField, Min(0.1f)] private float _playerSafeHeight = 2.6f;
    [SerializeField, Min(0.1f)] private float _bossSafeRadius = 4f;
    [SerializeField, Min(0.1f)] private float _bossSafeHeight = 8f;
    // 부피 가장자리가 부드럽게 이어지는 폭(m)
    [SerializeField, Min(0.01f)] private float _safeSoftness = 0.5f;

    [Header("Fog")]
    // 전투 중에도 안개(BlastFog)를 계속 깔아 둘지. 안개는 투명 이펙트라 어둠에서 제외한 플레이어·보스까지 덮어 화면이 붉고 어두워지므로 끈다.
    // 전환 폭발이 자체로 재생하는 5초 분량의 안개는 그대로 나온다
    [SerializeField] private bool _keepFogDuringBattle;
    // 안개 파티클(2페이즈 전환 폭발의 BlastFog). 비반복 5초짜리라, 전환 뒤 계속 깔아 두려면 반복으로 바꿔 쓴다
    [SerializeField] private ParticleSystem[] _fog;

    [Header("Aerial Camera")]
    // 광장을 내려다보는 카메라 (Position/Rotation Control 없음, 이 스크립트가 직접 옮긴다)
    [SerializeField] private CinemachineCamera _camera;
    [SerializeField] private int _priority = 100;
    // 광장 중앙에서 물러날 수평 거리(m), 높이(m), 방향(월드 기준 각도), 바라보는 높이(m), 화각
    [SerializeField, Min(1f)] private float _backDistance = 120f;
    [SerializeField] private float _height = 110f;
    [SerializeField] private float _bearing = 225f;
    [SerializeField] private float _lookHeight = 0f;
    [SerializeField, Range(10f, 90f)] private float _fov = 60f;

    [Header("Timing")]
    // 보스가 쓰러진 뒤 카메라가 오르기 시작할 때까지, 오르는 시간, 올라간 뒤 안개가 걷히기 시작할 때까지(초)
    [SerializeField, Min(0f)] private float _startDelay = 0.5f;
    [SerializeField, Min(0.1f)] private float _riseDuration = 4f;
    [SerializeField, Min(0f)] private float _fogDelay = 0.6f;
    // 안개가 걷히는 시간, 다 걷힌 뒤 머무는 시간, 플레이어 시점으로 돌아오는 시간(초)
    [SerializeField, Min(0.1f)] private float _fogClearDuration = 5f;
    [SerializeField, Min(0f)] private float _holdAfterClear = 0.4f;
    [SerializeField, Min(0.1f)] private float _returnDuration = 1.6f;

    [Header("Companion")]
    // 파티 번호별 동료 모델 설정 (대리 = 0, 부장 = 1)
    [SerializeField] private PuppetStyle[] _puppets = new PuppetStyle[2];

    private PrioritySettings _restPriority;
    private CinemachineCamera _playerCamera;
    private CinemachineVirtualCameraBase.StandbyUpdateMode _playerStandby;
    private Coroutine _routine;
    private GameObject _companion;
    private bool _cameraTaken;
    private bool _auraOn;
    private Vector3 _auraCenter;
    private float _auraCurrentRadius;
    private float _auraCurrentStrength;
    private float _auraCurrentDarkness;
    private Coroutine _spreadRoutine;

    public static BossDefeatSequence Current { get; private set; }

    // 쓰러진 뒤 연출이 진행 중이다 (엔딩이 이 연출이 끝나기를 기다린다)
    public static bool IsPlaying => Current != null && Current._routine != null;

    // 연출이 끝나 플레이어 시점으로 돌아온 순간
    public event Action Finished;

    // 어두운 기운이 다 걷힌 순간 (필드 BGM이 이때 다시 나온다)
    public event Action DarknessCleared;

    private void Awake()
    {
        Current = this;
        DarkAuraEffect.Clear();

        if (_controller == null)
            _controller = FindFirstObjectByType<WaveController>();

        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            _controller.OnWaveCleared += OnWaveCleared;
            _controller.OnWaveAborted += OnWaveAborted;
        }

        if (_transition != null)
            _transition.OnStep += OnTransitionStep;
    }

    private void OnDisable()
    {
        if (_controller != null)
        {
            _controller.OnWaveCleared -= OnWaveCleared;
            _controller.OnWaveAborted -= OnWaveAborted;
        }

        if (_transition != null)
            _transition.OnStep -= OnTransitionStep;

        if (_routine != null)
        {
            StopCoroutine(_routine);
            Cleanup(true);
        }

        HideAura();
    }

    private void OnDestroy()
    {
        if (Current == this)
            Current = null;

        DarkAuraEffect.Clear();
    }

    // 엔딩의 걷기 연출이 시작될 때 불러, 세워 둔 동료 복제 모델을 치운다 (걷기 연출이 새로 복제해 쓴다)
    public void ReleaseCompanion()
    {
        if (_companion != null)
            Destroy(_companion);

        _companion = null;
    }

    // 1차 페이즈 전환 폭발: 어두운 기운이 광장 범위로 퍼지고, 안개를 계속 깔아 둔다
    private void OnTransitionStep(LusifPhaseTransitionStep step, bool blocked)
    {
        if (step == LusifPhaseTransitionStep.Blast)
            BeginAura();
    }

    // 어두운 기운을 광장 중앙에서 광장 범위까지 퍼뜨리고 안개를 깐다. 전환 폭발이 부르며, 테스트 스위치도 부른다
    public void BeginAura()
    {
        if (_routine != null)
            return;

        if (_keepFogDuringBattle)
            SetFogLoop(true);

        if (_spreadRoutine != null)
            StopCoroutine(_spreadRoutine);

        _auraCenter = PlazaGround();
        _auraOn = true;
        _spreadRoutine = StartCoroutine(SpreadAura());
    }

    // 폭발 순간 광장 중앙에서 광장 범위까지 퍼진다
    private IEnumerator SpreadAura()
    {
        _auraCurrentStrength = 1f;
        _auraCurrentDarkness = _battleDarkness;

        for (float t = 0f; t < _auraSpread; t += Time.deltaTime)
        {
            _auraCurrentRadius = _auraRadius * Mathf.SmoothStep(0f, 1f, t / _auraSpread);
            ApplyAura();
            yield return null;
        }

        _auraCurrentRadius = _auraRadius;
        ApplyAura();
        _spreadRoutine = null;
    }

    private void ApplyAura()
    {
        DarkAuraEffect.Set(_auraCenter, _auraCurrentRadius, _auraCurrentStrength, _auraCurrentDarkness);
    }

    // 기운이 켜져 있는 동안 캐릭터가 움직이므로 매 프레임 몸체 부피를 따라가게 한다
    private void LateUpdate()
    {
        if (!_auraOn)
            return;

        IPartyMember member = _party != null ? _party.Current : null;

        if (member != null)
            DarkAuraEffect.SetSafe(0, FeetOf(member.Transform), _playerSafeRadius, _playerSafeHeight, _safeSoftness);

        Transform boss = FindBoss();

        if (boss != null)
            DarkAuraEffect.SetSafe(1, FeetOf(boss), _bossSafeRadius, _bossSafeHeight, _safeSoftness);
        else
            DarkAuraEffect.SetSafe(1, Vector3.zero, 0f, 0f, _safeSoftness);
    }

    // 보스 웨이브에서 살아 있는 보스. 없으면 null
    private Transform FindBoss()
    {
        if (_wave == null)
            return null;

        foreach (WaveMonster monster in _wave.AliveMonsters)
        {
            if (monster != null && monster.Type == MonsterType.Boss && monster.isActiveAndEnabled)
                return monster.transform;
        }

        return null;
    }

    // 캐릭터 루트는 몸 가운데에 있는 경우가 많아, 발 높이는 충돌체 바닥에서 읽는다
    private static Vector3 FeetOf(Transform target)
    {
        Vector3 feet = target.position;

        if (target.TryGetComponent(out Collider body))
            feet.y = body.bounds.min.y;

        return feet;
    }

    // 카메라가 오르는 동안 기운을 전투 때의 어둡기에서 짙게 만든다
    private IEnumerator DarkenAura(float duration)
    {
        float from = _auraCurrentDarkness;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            _auraCurrentDarkness = Mathf.Lerp(from, _clearDarkness, Mathf.SmoothStep(0f, 1f, t / duration));
            ApplyAura();
            yield return null;
        }

        _auraCurrentDarkness = _clearDarkness;
        ApplyAura();
    }

    // 세기를 줄여 얼룩지며 사라지게 한다 (퍼지는 중이면 그 자리에서 이어서 걷는다)
    private IEnumerator FadeAura(float duration)
    {
        if (!_auraOn)
            yield break;

        if (_spreadRoutine != null)
        {
            StopCoroutine(_spreadRoutine);
            _spreadRoutine = null;
        }

        float from = _auraCurrentStrength;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            _auraCurrentStrength = from * (1f - Mathf.SmoothStep(0f, 1f, t / duration));
            ApplyAura();
            yield return null;
        }

        HideAura();
    }

    private void HideAura()
    {
        _auraOn = false;

        if (_spreadRoutine != null)
        {
            StopCoroutine(_spreadRoutine);
            _spreadRoutine = null;
        }

        DarkAuraEffect.Clear();
    }

    private void SetFogLoop(bool on)
    {

        foreach (ParticleSystem fog in _fog)
        {
            if (fog == null)
                continue;

            // 안개 묶음 아래 파티클도 모두 함께 반복한다
            foreach (ParticleSystem system in fog.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = system.main;
                main.loop = on;
            }
        }
    }

    // 보스전이 중단되면(체크포인트 부활, 이탈) 안개를 치우고 연출을 되돌린다
    private void OnWaveAborted(WavePoint wave)
    {
        if (wave != _wave)
            return;

        if (_routine != null)
            StopCoroutine(_routine);

        Cleanup(true);
        ClearFogNow();
        HideAura();
    }

    private void OnWaveCleared(int stageId)
    {
        if (_wave == null || stageId != _wave.StageId)
            return;

        Play();
    }

    // 쓰러진 뒤 연출을 시작한다. 웨이브 클리어가 부르며, 테스트 스위치는 웨이브 기록(저장)을 건드리지 않으려고 이것을 직접 부른다.
    // 시작했으면 true
    public bool Play()
    {
        if (_routine != null || _camera == null || _party == null)
            return false;

        _playerCamera = FindPlayerCamera();

        if (_playerCamera == null)
            return false;

        _routine = StartCoroutine(Run());
        return true;
    }

    // 광장 중앙(바닥) 위치. 테스트 스위치가 플레이어를 옮길 기준으로 쓴다
    public Vector3 PlazaCenter => PlazaGround();

    // 연출 도중 예외가 나도 조작·HUD가 잠긴 채 남지 않게, 예외를 잡아 원래대로 돌려 놓는다
    private IEnumerator Run()
    {
        IEnumerator routine = Routine();

        while (true)
        {
            object current;

            try
            {
                if (!routine.MoveNext())
                    yield break;

                current = routine.Current;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                Cleanup(true);
                yield break;
            }

            yield return current;
        }
    }

    private IEnumerator Routine()
    {
        // 1) HUD를 숨기고 조작을 잠근 뒤 광장 위로 올라간다
        SetCombatHudVisible(false);
        _party.SetControlEnabled(false);

        if (_startDelay > 0f)
            yield return new WaitForSeconds(_startDelay);

        Vector3 center = PlazaGround();
        Vector3 shotPosition = center + Quaternion.Euler(0f, _bearing, 0f) * Vector3.forward * _backDistance + Vector3.up * _height;
        Quaternion shotRotation = Quaternion.LookRotation(center + Vector3.up * _lookHeight - shotPosition, Vector3.up);

        TakeCamera();

        if (_auraOn)
            StartCoroutine(DarkenAura(_riseDuration));

        CameraState from = _playerCamera.State;
        yield return Move(from.GetFinalPosition(), from.GetFinalOrientation(), from.Lens.FieldOfView,
            () => (shotPosition, shotRotation, _fov), _riseDuration);

        if (_fogDelay > 0f)
            yield return new WaitForSeconds(_fogDelay);

        // 2) 어두운 기운이 점차 사라지는 동안 플레이어와 동료를 광장 한가운데에 세운다 (카메라가 높이 떠 있어 자리를 옮기는 모습은 보이지 않는다)
        StopFog();
        PlaceCharacters(center);
        yield return FadeAura(_fogClearDuration);
        DarknessCleared?.Invoke();

        if (_holdAfterClear > 0f)
            yield return new WaitForSeconds(_holdAfterClear);

        // 3) 플레이어 시점으로 돌아온다
        yield return Move(shotPosition, shotRotation, _fov, () =>
        {
            CameraState state = _playerCamera.State;
            return (state.GetFinalPosition(), state.GetFinalOrientation(), state.Lens.FieldOfView);
        }, _returnDuration);

        ReleaseCamera();
        _routine = null;
        Finished?.Invoke();

        // 엔딩이 이어받지 않는 씬에서는 조작과 HUD를 돌려준다
        if (FindFirstObjectByType<EndingView>(FindObjectsInactive.Include) == null)
        {
            SetCombatHudVisible(true);
            _party.SetControlEnabled(true);
        }
    }

    // 안개 내보내기를 멈춰 이미 나온 입자가 수명(약 5초)대로 걷히게 한다
    private void StopFog()
    {
        SetFogLoop(false);

        foreach (ParticleSystem fog in _fog)
        {
            if (fog != null)
                fog.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void ClearFogNow()
    {
        SetFogLoop(false);

        foreach (ParticleSystem fog in _fog)
        {
            if (fog != null)
                fog.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private Vector3 PlazaGround()
    {
        Vector3 point = _plazaCenter != null ? _plazaCenter.position : transform.position;
        Vector3 origin = point + Vector3.up * 6f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        Vector3 ground = point;

        foreach (RaycastHit hit in hits)
        {
            // 플레이어·몬스터처럼 움직이는 대상은 땅으로 치지 않는다
            if (hit.collider.attachedRigidbody != null || hit.collider is CharacterController)
                continue;

            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                ground = hit.point;
            }
        }

        return ground;
    }

    // 플레이어는 광장 한가운데에서 동료를 바라보고, 동료는 그 앞에서 플레이어를 마주 본다
    private void PlaceCharacters(Vector3 center)
    {
        Vector3 toCompanion = Quaternion.Euler(0f, _faceBearing, 0f) * Vector3.forward;
        IPartyMember player = _party.Current;
        player.PlaceAt(center + Vector3.up * 0.1f, _faceBearing);
        player.SetView(_faceBearing + _viewYawOffset, _viewPitch);

        CreateCompanion(center + toCompanion * _companionDistance, -toCompanion);
    }

    private void CreateCompanion(Vector3 position, Vector3 forward)
    {
        ReleaseCompanion();

        int index = -1;

        for (int i = 0; i < _party.MemberCount; i++)
        {
            if (i != _party.CurrentIndex)
            {
                index = i;
                break;
            }
        }

        IPartyMember member = index >= 0 ? _party.GetMember(index) : null;
        Animator source = member != null ? member.Transform.GetComponentInChildren<Animator>(true) : null;

        if (source == null)
            return;

        PuppetStyle style = _puppets != null && index < _puppets.Length ? _puppets[index] : null;

        // 꺼진 부모 밑에 복제해 전투 스크립트의 Awake가 돌지 않게 한 뒤, 스크립트를 모두 지운다
        var holder = new GameObject("BossDefeatCompanion_" + index);
        holder.SetActive(false);
        GameObject clone = Instantiate(source.gameObject, holder.transform);

        // RequireComponent로 묶인 스크립트는 한 번에 안 지워질 수 있어 몇 번 반복한다
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (MonoBehaviour behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
                DestroyImmediate(behaviour);

            foreach (Collider collider in clone.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(collider);

            foreach (Rigidbody body in clone.GetComponentsInChildren<Rigidbody>(true))
                DestroyImmediate(body);
        }

        // 모델 원점은 발 위치다. 루트 기준으로 돌아가 있는 만큼만 회전을 맞춘다
        Quaternion localRotation = Quaternion.Inverse(member.Transform.rotation) * source.transform.rotation;
        clone.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up) * localRotation);
        clone.transform.localScale = source.transform.lossyScale;

        Animator animator = clone.GetComponent<Animator>();
        FaceForward(animator, forward);

        if (style != null && style.Controller != null)
            animator.runtimeAnimatorController = style.Controller;

        animator.applyRootMotion = false;
        animator.fireEvents = false; // 발소리·무기 교체 같은 이벤트를 받을 스크립트를 지웠으므로 끈다
        holder.SetActive(true);
        animator.SetBool(s_grounded, true);
        animator.SetFloat(s_speed, 0f);

        // 조준·팔 같은 위쪽 레이어는 끄고 기본 Idle 자세만 쓴다
        for (int layer = 1; layer < animator.layerCount; layer++)
            animator.SetLayerWeight(layer, 0f);

        if (style != null && !string.IsNullOrEmpty(style.IdleState))
            animator.Play(style.IdleState, 0, 0f);

        // Play는 다음 Update에 적용되므로 두 번 갱신해야 뼈가 Idle 자세로 바뀐 뒤 발 높이를 잴 수 있다
        animator.Update(0f);
        animator.Update(0f);
        PlaceFeetOnGround(animator, position.y);
        _companion = holder;
    }

    // 모델마다 정면 기준이 달라(대리는 모델 정면이 루트 뒤쪽) 양쪽 골반 뼈로 진짜 정면을 구해 바라볼 방향으로 돌린다.
    // 아직 꺼져 있어 GetBoneTransform을 못 쓰므로 아바타의 뼈 이름으로 찾는다
    private static void FaceForward(Animator animator, Vector3 forward)
    {
        if (animator.avatar == null || !animator.avatar.isHuman)
            return;

        Transform left = null;
        Transform right = null;

        foreach (HumanBone bone in animator.avatar.humanDescription.human)
        {
            if (bone.humanName == "LeftUpperLeg")
                left = FindDeep(animator.transform, bone.boneName);
            else if (bone.humanName == "RightUpperLeg")
                right = FindDeep(animator.transform, bone.boneName);
        }

        if (left == null || right == null)
            return;

        Vector3 facing = Vector3.ProjectOnPlane(Vector3.Cross(right.position - left.position, Vector3.up), Vector3.up);

        if (facing.sqrMagnitude > 0.0001f)
            animator.transform.Rotate(Vector3.up, Vector3.SignedAngle(facing, forward, Vector3.up), Space.World);
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
                return child;
        }

        return null;
    }

    // 모델마다 원점 높이가 달라 낮은 쪽 발이 땅에 닿게 높이를 옮긴다
    private static void PlaceFeetOnGround(Animator animator, float groundY)
    {
        if (!animator.isHuman)
            return;

        Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        if (leftFoot == null || rightFoot == null)
            return;

        const float AnkleHeight = 0.08f; // 발목 뼈는 바닥보다 조금 위에 있다
        float lowest = Mathf.Min(leftFoot.position.y, rightFoot.position.y);
        animator.transform.position += Vector3.up * (groundY + AnkleHeight - lowest);
    }

    // 연출 카메라를 지금 화면 자리에 놓고 우선순위를 올린다
    private void TakeCamera()
    {
        // 화면에 나오지 않는 동안에도 플레이어 카메라가 자리를 계속 계산하게 해, 돌아올 자리로 쓴다
        _playerStandby = _playerCamera.StandbyUpdate;
        _playerCamera.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;

        CameraState start = _playerCamera.State;
        _camera.transform.SetPositionAndRotation(start.GetFinalPosition(), start.GetFinalOrientation());
        SetFov(start.Lens.FieldOfView);

        _restPriority = _camera.Priority;
        PrioritySettings priority = _camera.Priority;
        priority.Value = _priority;
        _camera.Priority = priority;
        _cameraTaken = true;
    }

    private void ReleaseCamera()
    {
        if (!_cameraTaken)
            return;

        _camera.Priority = _restPriority;

        if (_playerCamera != null)
            _playerCamera.StandbyUpdate = _playerStandby;

        _cameraTaken = false;
    }

    private IEnumerator Move(Vector3 fromPosition, Quaternion fromRotation, float fromFov,
        Func<(Vector3 position, Quaternion rotation, float fov)> target, float duration)
    {
        Transform cam = _camera.transform;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            var to = target();
            cam.SetPositionAndRotation(Vector3.Lerp(fromPosition, to.position, k), Quaternion.Slerp(fromRotation, to.rotation, k));
            SetFov(Mathf.Lerp(fromFov, to.fov, k));
            yield return null;
        }

        var end = target();
        cam.SetPositionAndRotation(end.position, end.rotation);
        SetFov(end.fov);
    }

    private void SetFov(float fov)
    {
        LensSettings lens = _camera.Lens;
        lens.FieldOfView = fov;
        _camera.Lens = lens;
    }

    // 끊겼을 때: 카메라·HUD·조작·동료를 되돌린다
    private void Cleanup(bool restoreControl)
    {
        ReleaseCamera();
        ReleaseCompanion();
        _routine = null;

        if (!restoreControl)
            return;

        SetCombatHudVisible(true);

        if (_party != null)
            _party.SetControlEnabled(true);
    }

    private static void SetCombatHudVisible(bool visible)
    {
        CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);

        if (hud == null)
            return;

        GameObject root = hud.transform.root.gameObject;

        if (!root.TryGetComponent(out CanvasGroup group))
            group = root.AddComponent<CanvasGroup>();

        group.alpha = visible ? 1f : 0f;
    }

    // 조작 중인 캐릭터를 따라가는 카메라. 캐릭터와 카메라 받침이 같은 패키지 아래 형제로 있으므로 패키지 아래에서 찾는다
    private CinemachineCamera FindPlayerCamera()
    {
        IPartyMember member = _party.Current;

        if (member == null)
            return null;

        Transform package = member.Transform.parent != null ? member.Transform.parent : member.Transform;

        foreach (CinemachineCamera camera in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if (camera.Follow != null && camera.Follow.IsChildOf(package))
                return camera;
        }

        return null;
    }
}
