using System.Collections.Generic;
using UnityEngine;

// 증강 웜홀 하나. SpawnWormholeEffect가 빈 오브젝트(웜홀 자리)에 붙이고 Begin으로 설정을 넘긴다.
//
//   자리:   이 오브젝트의 위치가 웜홀이 열리는 점이다. 웜홀 VFX 프리팹은 시작 지연이 지나면 이 오브젝트의 자식으로 만든다.
//           프리팹의 "웜홀 위치(EmitterLocalOffset)"가 이 점에 오도록 자식을 옮겨 둔다
//   방향:   프리팹의 "발사 축(FireAxisLocal)"이 타겟을 향하도록 이 오브젝트를 돌린다 (회전 속도 제한 안에서 계속 따라간다)
//   수명:   시작 지연 + 수명이 지나면 새 입자를 멈추고 잠시 뒤 지운다. 외부 에셋 VFX가 루프라서 스스로 끝나지 않으므로 루프를 끈다
//   피해:   충돌 메시지가 켜진 파티클에 WormholeLaserDamage를 붙인다
//
// 시간은 Time.deltaTime을 쓴다 (월드 슬로우와 같이 느려진다). 활성 웜홀 목록은 간격 검사와 동시 상한에 쓴다
public class WormholeVfxInstance : MonoBehaviour
{
    // SpawnWormholeEffect가 넘기는 설정
    public struct Config
    {
        public GameObject VfxPrefab;
        // 프리팹 로컬 기준: 웜홀과 레이저가 나오는 점, 레이저가 나가는 방향
        public Vector3 EmitterLocalOffset;
        public Vector3 FireAxisLocal;
        // 바라볼 지점을 매번 알려 준다 (타겟이 움직여도 따라간다)
        public System.Func<Vector3> GetAimPoint;
        public float TurnSpeed;
        public float StartDelay;
        public float Lifetime;
        // VFX 재생 속도 배율 (1이면 원래 속도)
        public float PlaybackSpeed;
        // VFX 전체 크기 배율 (1이면 원래 크기)
        public float VfxScale;
        // 피해 (Damage는 이미 배율이 곱해진 최종 피해량)
        public float Damage;
        public DamageElement Element;
        public float HitInterval;
        public GameObject Source;
        public Transform Owner;
        public LayerMask DamageMask;
        // 레이저가 부딪힐 레이어 (평소 총알이 맞는 레이어). 플레이어 자신은 빠진다
        public LayerMask CollisionMask;
        // 0이면 VFX 원래 방향, 1이면 레이저가 전부 타겟 지점으로 향한다
        public float AimConvergence;
        // 비어 있지 않으면 웜홀만 먼저 열고, 이 이름의 애니메이션 이벤트(OnFeel)가 올 때 레이저를 발사한다. Lifetime은 발사한 때부터 센다
        public string TriggerEvent;
        // 이벤트를 기다리는 최대 시간(초). 넘으면 발사하지 않고 닫는다
        public float MaxWait;
        // 레이저 월드 속도(m/s). 0이면 VFX 원래 속도
        public float LaserSpeed;
        // 적에게 맞았을 때 띄울 이펙트 (비어 있으면 원래 프리팹의 이펙트가 모든 충돌에 뜬다)
        public GameObject EnemyHitPrefab;
        // 웜홀(열림 부분)이 작게 시작해 커지는 시간(초)과 시작 크기 배율. 0이면 연출 없음
        public float PortalGrowTime;
        public float PortalStartScale;
        // 웜홀이 발사 축을 중심으로 한 방향으로 도는 처음 속도(도/초)와, 그 속도가 0으로 줄어드는 시간(초). 0이면 회전 없음
        public float PortalSpinSpeed;
        public float PortalSpinTime;
        public float EnemyHitLifetime;
        // 레이저 입자 하나가 나올 때마다 같이 내보내는 번개 트레일 수 (0이면 없음)
        public int LaserLightningCount;
    }

    // 웜홀 프리팹 안에서 레이저 파티클 아래에 둔 따라가는 파티클의 이름. 레이저 입자가 나올 때 코드가 같은 위치와 속도로 이 파티클들을 직접 내보낸다
    //   LaserLightning: 레이저 둘레에 감기는 번개 트레일 (한 입자당 LaserLightningCount개)
    //   LaserGlow:      레이저 바깥에 번지는 보랏빛 (한 입자당 1개)
    public const string LaserLightningName = "LaserLightning";
    public const string LaserGlowName = "LaserGlow";

    private struct Follower
    {
        public ParticleSystem System;
        public int Count;
    }

    private const float CloseLingerTime = 0.5f;

    private static readonly List<WormholeVfxInstance> s_active = new List<WormholeVfxInstance>();
    // 웜홀마다 플로팅 데미지 숫자를 따로 보이도록 도트 채널을 돌려가며 나눠 준다 (채널 0은 다른 도트(피니시 장판)가 쓴다)
    private const int DotChannelCount = 6;
    private static int s_nextDotChannel;

    private static readonly List<WormholeVfxInstance> s_notifyBuffer = new List<WormholeVfxInstance>();

    private Config _config;
    private readonly List<ParticleSystem> _heldSystems = new List<ParticleSystem>();
    private bool _waitingForEvent;
    private bool _eventArrived;
    private float _waitAge;
    private float _closeAt;
    private readonly List<Transform> _portalTransforms = new List<Transform>();
    private float _portalAge;
    private bool _portalDone = true;
    private readonly List<ParticleSystem> _laserSystems = new List<ParticleSystem>();
    private readonly Dictionary<ParticleSystem, List<Follower>> _followersOf = new Dictionary<ParticleSystem, List<Follower>>();
    private readonly HashSet<uint> _steered = new HashSet<uint>();
    private ParticleSystem.Particle[] _particleBuffer;
    private GameObject _vfx;
    private float _age;
    private bool _begun;
    private bool _spawned;
    private bool _closing;
    private int _dotChannel = 1;

    // 도메인 리로드를 끈 상태로 플레이를 다시 시작해도 이전 플레이의 목록이 남지 않게 한다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_active.Clear();
        s_nextDotChannel = 0;
    }

    // 지금 열려 있는(시작 지연 중인 것 포함) 웜홀 수
    public static int ActiveCount => s_active.Count;

    // point에서 spacing 안에 이미 열린 웜홀이 있는가
    public static bool IsTooClose(Vector3 point, float spacing)
    {
        float sqrSpacing = spacing * spacing;

        for (int i = 0; i < s_active.Count; i++)
        {
            if (s_active[i] != null && (s_active[i].transform.position - point).sqrMagnitude < sqrSpacing)
                return true;
        }

        return false;
    }

    // 애니메이션 이벤트가 불렸을 때 PlayerAAugmentController가 부른다. 그 이름을 기다리던 웜홀이 레이저를 발사한다
    public static void NotifyEvent(string eventName)
    {
        if (string.IsNullOrEmpty(eventName))
            return;

        s_notifyBuffer.Clear();
        s_notifyBuffer.AddRange(s_active);

        for (int i = 0; i < s_notifyBuffer.Count; i++)
        {
            if (s_notifyBuffer[i] != null)
                s_notifyBuffer[i].OnEvent(eventName);
        }

        s_notifyBuffer.Clear();
    }

    private void OnEvent(string eventName)
    {
        if (!_begun || _closing || _config.TriggerEvent != eventName || _eventArrived)
            return;

        _eventArrived = true;

        if (_waitingForEvent)
            ReleaseHeld();
    }

    public void Begin(Config config)
    {
        if (_begun)
            return;

        _config = config;
        _config.FireAxisLocal = config.FireAxisLocal.sqrMagnitude > 0.0001f ? config.FireAxisLocal.normalized : Vector3.down;
        _begun = true;
        _closeAt = _config.StartDelay + _config.Lifetime;

        s_active.Add(this);
        _dotChannel = 1 + s_nextDotChannel++ % DotChannelCount;

        // 처음에는 바로 타겟 쪽을 본다 (회전 속도 제한은 그 뒤부터)
        AimAt(360f);

        if (_config.StartDelay <= 0f)
            SpawnVfx();
    }

    private void Update()
    {
        if (!_begun || _closing)
            return;

        float deltaTime = Time.deltaTime;

        _age += deltaTime;

        if (!_spawned && _age >= _config.StartDelay)
            SpawnVfx();

        UpdatePortal(deltaTime);

        if (_config.TurnSpeed > 0f)
            AimAt(_config.TurnSpeed * deltaTime);

        if (_waitingForEvent)
        {
            _waitAge += deltaTime;

            if (_waitAge >= _config.MaxWait)
            {
                Close();
                return;
            }
        }

        if (!_waitingForEvent && _age >= _closeAt)
            Close();
    }

    // 새로 생긴 레이저 입자의 방향을 타겟 쪽으로 돌리고, 그 입자와 같은 위치와 속도로 번개 트레일을 내보낸다
    private void LateUpdate()
    {
        if (_laserSystems.Count == 0 || _config.GetAimPoint == null)
            return;

        bool steer = _config.AimConvergence > 0f;

        if (!steer && _followersOf.Count == 0)
            return;

        Vector3 aim = _config.GetAimPoint();
        int alive = 0;

        for (int s = 0; s < _laserSystems.Count; s++)
        {
            ParticleSystem particles = _laserSystems[s];

            if (particles == null)
                continue;

            int capacity = particles.main.maxParticles;

            if (_particleBuffer == null || _particleBuffer.Length < capacity)
                _particleBuffer = new ParticleSystem.Particle[capacity];

            int count = particles.GetParticles(_particleBuffer);
            bool changed = false;
            bool local = particles.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            Transform space = particles.transform;

            _followersOf.TryGetValue(particles, out List<Follower> followers);

            alive += count;

            for (int i = 0; i < count; i++)
            {
                if (!_steered.Add(_particleBuffer[i].randomSeed))
                    continue;

                Vector3 velocity = _particleBuffer[i].velocity;
                float speed = velocity.magnitude;

                if (speed < 0.0001f)
                    continue;

                if (steer)
                {
                    // 속도를 지정했으면 월드 속도가 그 값이 되도록 입자 로컬 속도로 바꾼다 (프리팹 크기와 재생 속도 배율이 곱해지는 것을 보정한다)
                    if (_config.LaserSpeed > 0f)
                    {
                        float scale = local ? Mathf.Max(0.0001f, space.lossyScale.x) : 1f;
                        float sim = Mathf.Max(0.0001f, particles.main.simulationSpeed);

                        speed = _config.LaserSpeed / (scale * sim);
                    }

                    Vector3 position = local ? space.TransformPoint(_particleBuffer[i].position) : _particleBuffer[i].position;
                    Vector3 toAim = aim - position;

                    if (toAim.sqrMagnitude >= 0.0001f)
                    {
                        Vector3 current = local ? space.TransformDirection(velocity) : velocity;
                        Vector3 wanted = Vector3.Slerp(current.normalized, toAim.normalized, _config.AimConvergence);

                        _particleBuffer[i].velocity = (local ? space.InverseTransformDirection(wanted) : wanted) * speed;
                        changed = true;
                    }
                }

                if (followers != null)
                {
                    for (int f = 0; f < followers.Count; f++)
                        EmitFollower(followers[f], _particleBuffer[i]);
                }
            }

            if (changed)
                particles.SetParticles(_particleBuffer, count);
        }

        if (alive == 0)
            _steered.Clear();
    }

    // 레이저 입자와 같은 위치, 같은 속도로 따라가는 파티클(번개 트레일, 번짐)의 머리를 내보낸다. 이 파티클은 레이저와 같은 자리(자식, 같은 변환)라 값을 그대로 쓴다
    private static void EmitFollower(Follower follower, ParticleSystem.Particle laser)
    {
        if (follower.System == null || follower.Count <= 0)
            return;

        var emit = new ParticleSystem.EmitParams
        {
            position = laser.position,
            velocity = laser.velocity,
            applyShapeToPosition = false,
            startLifetime = Mathf.Max(0.05f, laser.remainingLifetime) * 1.15f
        };

        follower.System.Emit(emit, follower.Count);
    }

    private void OnDestroy()
    {
        s_active.Remove(this);
    }

    // 발사 축이 바라볼 지점을 향하도록 maxDegrees 안에서 돌린다
    private void AimAt(float maxDegrees)
    {
        if (_config.GetAimPoint == null)
            return;

        Vector3 toAim = _config.GetAimPoint() - transform.position;

        if (toAim.sqrMagnitude < 0.0001f)
            return;

        Quaternion wanted = Quaternion.FromToRotation(_config.FireAxisLocal, toAim.normalized);

        transform.rotation = Quaternion.RotateTowards(transform.rotation, wanted, maxDegrees);
    }

    private void SpawnVfx()
    {
        _spawned = true;

        if (_config.VfxPrefab == null)
        {
            Close();
            return;
        }

        _vfx = Instantiate(_config.VfxPrefab, transform);

        // 프리팹의 웜홀 위치가 이 오브젝트의 위치에 오도록 옮긴다
        float scale = _config.VfxScale > 0f ? _config.VfxScale : 1f;

        _vfx.transform.localScale = _vfx.transform.localScale * scale;
        _vfx.transform.localPosition = -_config.EmitterLocalOffset * scale;
        _vfx.transform.localRotation = Quaternion.identity;

        ParticleSystem[] systems = _vfx.GetComponentsInChildren<ParticleSystem>(true);
        bool waitForEvent = !string.IsNullOrEmpty(_config.TriggerEvent) && _config.MaxWait > 0f;

        // 따라가는 파티클(번개, 번짐)은 레이저 파티클 아래에 붙은 채로 둔다 (레이저와 같은 변환이어야 입자 값을 그대로 쓸 수 있다)
        var isLightning = new bool[systems.Length];
        _followersOf.Clear();

        for (int i = 0; i < systems.Length; i++)
        {
            int followCount;

            if (systems[i].name == LaserLightningName)
                followCount = _config.LaserLightningCount;
            else if (systems[i].name == LaserGlowName)
                followCount = 1;
            else
                continue;

            ParticleSystem parent = systems[i].transform.parent != null ? systems[i].transform.parent.GetComponent<ParticleSystem>() : null;

            if (parent == null)
                continue;

            isLightning[i] = true;

            if (followCount <= 0)
                continue;

            if (!_followersOf.TryGetValue(parent, out List<Follower> list))
            {
                list = new List<Follower>();
                _followersOf[parent] = list;
            }

            list.Add(new Follower { System = systems[i], Count = followCount });
        }

        // 발사 연출인지는 터짐 시각을 바꾸기 전에 한 번만 가려 둔다
        var isFire = new bool[systems.Length];

        for (int i = 0; i < systems.Length; i++)
            isFire[i] = !isLightning[i] && IsFireSystem(systems[i]);

        SetupPortal(systems, isFire, isLightning);

        // 루프를 끄고 처음부터 다시 재생한다 (루프면 2초마다 다시 발사하고 스스로 끝나지 않는다)
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = systems[i].main;
            main.loop = false;
            main.stopAction = ParticleSystemStopAction.None;
            main.simulationSpeed *= _config.PlaybackSpeed > 0f ? _config.PlaybackSpeed : 1f;
        }

        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.CollisionModule collision = systems[i].collision;

            if (collision.enabled && _config.CollisionMask.value != 0)
                collision.collidesWith = _config.CollisionMask;

            if (collision.enabled && !isLightning[i])
                _laserSystems.Add(systems[i]);

            AttachDamage(systems[i]);

            // 이벤트를 기다릴 때는 발사 연출(터짐이 0.1초 이후인 파티클)을 붙잡아 둔다. 웜홀 열림만 먼저 재생한다
            if (waitForEvent && isFire[i])
            {
                HoldBurstsAtStart(systems[i]);
                _heldSystems.Add(systems[i]);
                continue;
            }

            systems[i].Play(false);
        }

        if (!waitForEvent)
            return;

        if (_eventArrived)
        {
            ReleaseHeld();
            return;
        }

        _waitingForEvent = true;
    }

    // 웜홀 열림 부분만 크기와 회전을 움직인다. 발사 연출(레이저 등)은 그 아래에 붙어 있으므로 먼저 떼어 내서 같이 움직이지 않게 한다
    private void SetupPortal(ParticleSystem[] systems, bool[] isFire, bool[] isLightning)
    {
        _portalTransforms.Clear();
        _portalDone = true;

        if (_config.PortalGrowTime <= 0f && (_config.PortalSpinSpeed <= 0f || _config.PortalSpinTime <= 0f))
            return;

        for (int i = 0; i < systems.Length; i++)
        {
            if (isFire[i])
                systems[i].transform.SetParent(_vfx.transform, true);
        }

        for (int i = 0; i < systems.Length; i++)
        {
            if (!isFire[i] && !isLightning[i])
                _portalTransforms.Add(systems[i].transform);
        }

        _portalAge = 0f;
        _portalDone = _portalTransforms.Count == 0;
        ApplyPortal(0f);
    }

    private void UpdatePortal(float deltaTime)
    {
        if (_portalDone)
            return;

        _portalAge += deltaTime;
        ApplyPortal(_portalAge);

        float end = Mathf.Max(_config.PortalGrowTime, _config.PortalSpinSpeed > 0f ? _config.PortalSpinTime : 0f);

        if (_portalAge >= end)
            _portalDone = true;
    }

    // 웜홀 위치(프리팹 로컬의 EmitterLocalOffset)를 중심으로 크기를 키우고 발사 축으로 돌린다
    private void ApplyPortal(float age)
    {
        float scale = 1f;

        if (_config.PortalGrowTime > 0f)
        {
            float t = Mathf.Clamp01(age / _config.PortalGrowTime);
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);

            scale = Mathf.Lerp(Mathf.Clamp(_config.PortalStartScale, 0.01f, 1f), 1f, eased);
        }

        float angle = 0f;

        if (_config.PortalSpinSpeed > 0f && _config.PortalSpinTime > 0f)
        {
            // 각속도가 (1 - t)^2로 줄어 스르륵 멈춘다. 돈 각도는 그 적분
            float t = Mathf.Clamp01(age / _config.PortalSpinTime);
            float remain = 1f - t;

            angle = _config.PortalSpinSpeed * _config.PortalSpinTime / 3f * (1f - remain * remain * remain);
        }

        Quaternion rotation = Quaternion.AngleAxis(angle, _config.FireAxisLocal);
        Vector3 pivot = _config.EmitterLocalOffset;

        for (int i = 0; i < _portalTransforms.Count; i++)
        {
            Transform portal = _portalTransforms[i];

            if (portal == null)
                continue;

            portal.localRotation = rotation;
            portal.localScale = Vector3.one * scale;
            portal.localPosition = pivot - rotation * (pivot * scale);
        }
    }

    private static bool IsFireSystem(ParticleSystem particles)
    {
        ParticleSystem.EmissionModule emission = particles.emission;

        return emission.enabled && emission.burstCount > 0 && emission.GetBurst(0).time >= 0.1f;
    }

    // 붙잡아 둔 파티클의 터짐 시각을 0으로 당겨, 재생을 시작하는 순간 바로 나가게 한다
    private static void HoldBurstsAtStart(ParticleSystem particles)
    {
        ParticleSystem.EmissionModule emission = particles.emission;
        var bursts = new ParticleSystem.Burst[emission.burstCount];

        emission.GetBursts(bursts);

        for (int i = 0; i < bursts.Length; i++)
            bursts[i].time = 0f;

        emission.SetBursts(bursts);
    }

    private void ReleaseHeld()
    {
        _waitingForEvent = false;
        _closeAt = _age + _config.Lifetime;

        for (int i = 0; i < _heldSystems.Count; i++)
        {
            if (_heldSystems[i] != null)
                _heldSystems[i].Play(false);
        }

        _heldSystems.Clear();
    }

    // 충돌 메시지를 보내는 파티클(레이저)에 피해 컴포넌트를 붙인다
    private void AttachDamage(ParticleSystem particles)
    {
        if (_config.Damage <= 0f)
            return;

        ParticleSystem.CollisionModule collision = particles.collision;

        if (!collision.enabled || !collision.sendCollisionMessages)
            return;

        if (!particles.TryGetComponent(out WormholeLaserDamage damage))
            damage = particles.gameObject.AddComponent<WormholeLaserDamage>();

        damage.Setup(_config.Damage, _config.Element, _config.HitInterval, _config.Source, _config.Owner, _config.DamageMask);
        damage.SetHitEffects(_config.EnemyHitPrefab, _config.EnemyHitLifetime);
        damage.SetDotChannel(_dotChannel);
    }

    // 새 입자를 멈추고 남은 입자가 사라질 시간을 준 뒤 지운다
    private void Close()
    {
        if (_closing)
            return;

        _closing = true;
        s_active.Remove(this);

        if (_vfx != null)
        {
            ParticleSystem[] systems = _vfx.GetComponentsInChildren<ParticleSystem>(true);

            for (int i = 0; i < systems.Length; i++)
                systems[i].Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, CloseLingerTime);
    }
}
