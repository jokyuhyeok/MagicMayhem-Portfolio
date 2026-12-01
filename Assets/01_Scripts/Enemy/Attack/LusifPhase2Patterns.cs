using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifPhase2Step
    {
        // 근거리 1: 휘두르기 시작(타격 순서 0, 1, 2), 타격(0, 1, 2. 2는 바닥 내리치기)
        Melee1Swing,
        Melee1Hit,
        // 원거리 1: 전조 시작, 장판 생성(순서: 생성 회차)
        Ranged1Charge,
        Ranged1Zones,
        // 원거리 2: 눈에 전기 모으기, 레이저 시작, 레이저 끝
        LaserCharge,
        LaserStart,
        LaserEnd,
        // 근거리 2: 처음 사라진 순간. 이후 회차의 진행 알림은 LusifStabSequence가 낸다
        Vanish,
        // 이전 근거리 2의 단계. 지금은 내지 않지만 연출 설정의 값(정수)을 지키기 위해 남겨 둔다
        Appear,
        Dash,
        Stab,
        // 공격이 꺼지거나 리셋되어 중간에 끊김
        Cancel
    }

    /// <summary>
    /// 보스 Lusif 2페이즈(번개 속성) 공격 패턴 4개의 설정과 진행. 진행은 LusifAttack의 공격 코루틴 안에서 이어 돌리므로
    /// 공격이 꺼지면 함께 멈춘다(스스로 코루틴을 시작하지 않는다). 타격 판정, 3타 패링 신호, 번개 장판 생성,
    /// 레이저 조준·피해를 직접 처리하고 단계 알림을 낸다. 근거리 2(사라졌다 찌르기)는 마지막 전환과 같은 LusifStabSequence에 회차 수를 넘겨 진행하고,
    /// 숨은 동안만 무적으로 두며, 찌르기 동안 패링 처리를 넘겨받아 패링 알림을 LusifStabSequence에 전달한다.
    /// 3페이즈에서는 강화 설정(근거리 2 3회, 원거리 1 장판 3회, 빠른 레이저)으로 진행하고, LusifAttack이 넘긴 피해 배율을 모든 피해에 적용한다.
    /// 끊기면 숨김·무적·패링 처리 넘겨받기·레이저를 되돌린다. 시간은 각 패턴 시작(모션 시작)부터 잰다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector), typeof(NavMeshAgent), typeof(EnemyHealth))]
    [RequireComponent(typeof(LusifStabSequence), typeof(EnemyParryReaction))]
    public class LusifPhase2Patterns : MonoBehaviour
    {
        [Serializable]
        private class MeleeHit
        {
            [Min(0f)] public float Damage = 20f;
            [Min(0.1f)] public float Reach = 4f;
            [Min(0.1f)] public float Width = 4f;
            [Min(0.1f)] public float Height = 4f;
        }

        [Header("Common")]
        [SerializeField] private LayerMask _targetLayers = ~0;
        // 휘두르기 알림을 타격보다 이만큼 앞서 낸다 (할퀴기 이펙트가 여기서 재생된다)
        [SerializeField, Min(0f)] private float _swingLeadTime = 0.12f;
        [SerializeField, Required, AssetsOnly] private LusifGroundStrike _lightningPrefab;

        [Header("Melee 1 (Lusif_P2Melee1: left, right, left slam)")]
        [SerializeField] private float[] _melee1HitTimes = { 0.583f, 1.15f, 1.75f };
        [SerializeField]
        private MeleeHit[] _melee1Hits =
        {
            new MeleeHit { Damage = 18f }, new MeleeHit { Damage = 20f }, new MeleeHit { Damage = 26f, Reach = 4.5f, Width = 5f }
        };
        // 3타(내리치기)까지 이만큼 남았을 때 입력 판정 패링 신호를 보낸다
        [SerializeField, Min(0f)] private float _melee1ParryWindow = 0.4f;
        // 내리친 지점(보스 앞 이 거리)에 번개가 떨어진다
        [SerializeField, Min(0f)] private float _melee1SlamDistance = 2.2f;
        // 내리친 뒤 번개가 떨어지기까지(예고 시간). 플레이어 피격 무적(0.6초)보다 길게 둬야 내리치기를 맞은 뒤에도 번개가 따로 위협이 된다
        [SerializeField, Min(0f)] private float _melee1SlamStrikeDelay = 0.65f;
        [SerializeField, Min(0f)] private float _melee1Duration = 2.5f;
        [SerializeField] private Transform _parryPoint;

        [Header("Ranged 1 (Lusif_P2Ranged1: telegraph, lightning zones)")]
        // 장판 번개. 근거리 1의 내리친 지점 번개보다 반경이 넓다
        [SerializeField, Required, AssetsOnly] private LusifGroundStrike _ranged1LightningPrefab;
        [SerializeField, Min(0f)] private float _ranged1ZoneTime = 1f;
        [SerializeField, Min(1)] private int _ranged1ZoneCount = 5;
        // 플레이어 발밑 하나를 뺀 나머지는 이 반경 안 랜덤 위치에 깐다
        [SerializeField, Min(0f)] private float _ranged1ZoneRadius = 4.5f;
        [SerializeField, Min(0f)] private float _ranged1StrikeDelay = 1f;
        [SerializeField, Min(0f)] private float _ranged1Duration = 2.4f;

        [Header("Ranged 2 (Lusif_P2Ranged2: eye laser)")]
        [SerializeField, Required] private LusifEyeLaser _laser;
        [SerializeField, Min(0f)] private float _laserStartTime = 0.7f;
        // 수평에서 잰 각도. 음수는 아래쪽이다. 시작 각도에서 최대 각도까지 올라가고 닿으면 끝난다
        [SerializeField, Range(-89f, 0f)] private float _laserStartAngle = -70f;
        [SerializeField, Range(-30f, 60f)] private float _laserMaxAngle = 25f;
        [SerializeField, Min(1f)] private float _laserRiseSpeed = 60f;
        [SerializeField, Min(0.02f)] private float _laserTickInterval = 0.15f;
        [SerializeField, Min(0f)] private float _laserTickDamage = 8f;
        // 레이저가 끝난 뒤 패턴이 끝날 때까지
        [SerializeField, Min(0f)] private float _laserRecovery = 0.8f;

        [Header("Melee 2 (vanish, LusifStabSequence rounds)")]
        // 패턴 시작부터 사라지기까지. 찌르기 클립의 사라지는 시각과 맞춘다
        [SerializeField, Min(0f)] private float _vanishTime = 0.9f;
        [SerializeField, Min(1)] private int _stabRounds = 1;

        [Header("Phase 3 (enhanced)")]
        [SerializeField, Min(1)] private int _phase3StabRounds = 3;
        // 원거리 1에서 장판을 까는 횟수와 간격(초). 매번 그 순간 플레이어 위치를 중심으로 깐다
        [SerializeField, Min(1)] private int _phase3ZoneWaves = 3;
        [SerializeField, Min(0f)] private float _phase3ZoneInterval = 1.2f;
        [SerializeField, Min(1f)] private float _phase3LaserRiseSpeed = 110f;

        private EnemyPlayerDetector _detector;
        private EnemyHealth _health;
        private EnemyParryReaction _parryReaction;
        private LusifStabSequence _stab;
        // 없으면 회피 예고를 띄우지 않는다. 끊길 때 지우는 일은 LusifAttack이 한다
        private EnemyDodgeCue _dodgeCue;
        private Action<GameObject> _parryHandler;
        private Action<bool, float> _hiddenHandler;
        private Vector3 _attackDirection;
        // 근거리 2가 진행 중이라 무적·패링 처리 넘겨받기를 쥐고 있는가
        private bool _isStabbing;

        // 단계와 그 단계의 순서(근거리 1의 타격 순서, 원거리 1의 생성 회차, 그 밖에는 0)를 알린다
        public event Action<LusifPhase2Step, int> OnStep;
        // 패링 신호를 실제로 보낸 순간 구간 길이(초)와 함께 알린다
        public event Action<float> OnParrySignalSent;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _health = GetComponent<EnemyHealth>();
            _parryReaction = GetComponent<EnemyParryReaction>();
            _stab = GetComponent<LusifStabSequence>();
            TryGetComponent(out _dodgeCue);
            _parryHandler = _ => _stab.NotifyParried();
            _hiddenHandler = (hidden, _) => _health.SetInvulnerable(hidden);
        }

        private void OnDestroy()
        {
            if (_parryReaction != null)
                _parryReaction.Release(_parryHandler);
        }

        // enhanced는 3페이즈 강화 설정으로 진행할지, damageMultiplier는 모든 피해에 곱할 배율이다
        public IEnumerator Run(LusifAttackPattern pattern, Transform target, bool enhanced, float damageMultiplier)
        {
            LockDirection(target);
            float start = Time.time;
            ScheduleDodgeCue(pattern);

            switch (pattern)
            {
                case LusifAttackPattern.Phase2Melee1:
                    for (int i = 0; i < _melee1HitTimes.Length; i++)
                    {
                        bool isSlam = i == _melee1HitTimes.Length - 1;

                        if (isSlam && _melee1ParryWindow > 0f)
                        {
                            yield return WaitUntilTime(start, _melee1HitTimes[i] - _melee1ParryWindow);
                            // 대기는 프레임 단위로 끝나 예정보다 늦게 깨므로, 타격까지 실제로 남은 시간을 보내야 플레이어의 구간과 판정 시각이 맞는다
                            SendParrySignal(Mathf.Max(0.01f, _melee1HitTimes[i] - (Time.time - start)));
                        }

                        yield return WaitUntilTime(start, _melee1HitTimes[i] - _swingLeadTime);
                        OnStep?.Invoke(LusifPhase2Step.Melee1Swing, i);
                        // 내려치기는 부딪치는 순간(예고 원이 겹치는 순간) 뒤 허용 시간까지 패링을 받은 뒤 피해를 판정한다
                        float acceptDelay = isSlam && _melee1ParryWindow > 0f ? ParrySignal.DefaultAcceptTime : 0f;
                        yield return WaitUntilTime(start, _melee1HitTimes[i] + acceptDelay);
                        MeleeHit hit = _melee1Hits[Mathf.Min(i, _melee1Hits.Length - 1)];
                        // 마지막 타(내리치기)는 콤보 마지막 타로 표시한다. 뒤이어 떨어지는 번개는 포함하지 않는다
                        using (EnemyComboFinisher.Begin(isSlam))
                            EnemyMeleeHitBox.Apply(transform, _attackDirection, hit.Reach, hit.Width, hit.Height, _targetLayers, hit.Damage * damageMultiplier, DamageElement.Lightning);
                        OnStep?.Invoke(LusifPhase2Step.Melee1Hit, i);

                        // 내리친 지점에 예고가 깔리고 정한 시간 뒤 번개가 떨어진다
                        if (isSlam)
                            SpawnStrike(_lightningPrefab, transform.position + _attackDirection * _melee1SlamDistance, _melee1SlamStrikeDelay, damageMultiplier);
                    }

                    yield return WaitUntilTime(start, _melee1Duration);
                    break;

                case LusifAttackPattern.Phase2Ranged1:
                    {
                        int waves = enhanced ? _phase3ZoneWaves : 1;
                        float interval = enhanced ? _phase3ZoneInterval : 0f;
                        OnStep?.Invoke(LusifPhase2Step.Ranged1Charge, 0);

                        for (int wave = 0; wave < waves; wave++)
                        {
                            yield return WaitUntilTime(start, _ranged1ZoneTime + interval * wave);
                            SpawnZones(_detector.CurrentTarget, damageMultiplier);
                            OnStep?.Invoke(LusifPhase2Step.Ranged1Zones, wave);
                        }

                        yield return WaitUntilTime(start, _ranged1Duration + interval * (waves - 1));
                        break;
                    }

                case LusifAttackPattern.Phase2Ranged2:
                    {
                        float riseSpeed = enhanced ? _phase3LaserRiseSpeed : _laserRiseSpeed;
                        OnStep?.Invoke(LusifPhase2Step.LaserCharge, 0);
                        yield return WaitUntilTime(start, _laserStartTime);

                        // 수평 방향은 발사할 때 고정하고, 각도만 아래에서 최대 각도까지 올린다
                        target = _detector.CurrentTarget;

                        if (target != null)
                            LockDirection(target);

                        float angle = _laserStartAngle;
                        float nextTick = 0f;
                        OnStep?.Invoke(LusifPhase2Step.LaserStart, 0);

                        while (true)
                        {
                            _laser.Aim(Quaternion.AngleAxis(-angle, Vector3.Cross(Vector3.up, _attackDirection)) * _attackDirection);

                            if (Time.time >= nextTick && _laser.Targets.Count > 0)
                            {
                                nextTick = Time.time + _laserTickInterval;
                                DamageLaserTargets(damageMultiplier);
                            }

                            if (angle >= _laserMaxAngle)
                                break;

                            yield return null;
                            angle = Mathf.Min(_laserMaxAngle, angle + riseSpeed * Time.deltaTime);
                        }

                        _laser.Stop();
                        OnStep?.Invoke(LusifPhase2Step.LaserEnd, 0);
                        yield return new WaitForSeconds(_laserRecovery);
                        break;
                    }

                case LusifAttackPattern.Phase2Melee2:
                    {
                        int rounds = enhanced ? _phase3StabRounds : _stabRounds;

                        // 숨은 동안만 무적이고, 찌르기 패링은 경직 대신 튕겨남이 되도록 패링 처리를 넘겨받는다
                        _isStabbing = true;
                        _stab.OnHiddenChanged += _hiddenHandler;
                        _parryReaction.TakeOver(_parryHandler);

                        yield return WaitUntilTime(start, _vanishTime);
                        _stab.SetHidden(true, _stab.GetRound(0).HiddenDuration);
                        OnStep?.Invoke(LusifPhase2Step.Vanish, 0);

                        yield return _stab.Run(rounds, damageMultiplier);
                        EndStab();
                        break;
                    }
            }
        }

        // 회피 예고에 첫 타격(장판은 생성, 레이저는 발사)까지 남은 시간을 넘긴다. 근거리 1은 1타 기준이고, 1타가 곧 패링 내려치기(한 타짜리)면 띄우지 않는다.
        // 근거리 2(사라졌다 찌르기)는 모든 회차가 패링 공격이라 띄우지 않는다
        private void ScheduleDodgeCue(LusifAttackPattern pattern)
        {
            if (_dodgeCue == null)
                return;

            switch (pattern)
            {
                case LusifAttackPattern.Phase2Melee1:
                    bool firstIsParry = _melee1HitTimes.Length == 1 && _melee1ParryWindow > 0f;

                    if (_melee1HitTimes.Length > 0 && !firstIsParry)
                        _dodgeCue.Schedule(_melee1HitTimes[0]);

                    break;
                case LusifAttackPattern.Phase2Ranged1:
                    _dodgeCue.Schedule(_ranged1ZoneTime);
                    break;
                case LusifAttackPattern.Phase2Ranged2:
                    _dodgeCue.Schedule(_laserStartTime);
                    break;
            }
        }

        // 공격이 꺼지거나 리셋되어 끊긴 경우. 무적·조준 불가·패링 넘겨받기가 남으면 보스를 잡을 수 없으므로 반드시 되돌린다
        public void Cancel()
        {
            _stab.Cancel();
            EndStab();
            _laser.Stop();
            OnStep?.Invoke(LusifPhase2Step.Cancel, 0);
        }

        private void EndStab()
        {
            if (!_isStabbing)
                return;

            _isStabbing = false;
            _stab.OnHiddenChanged -= _hiddenHandler;
            _parryReaction.Release(_parryHandler);
            _health.SetInvulnerable(false);
        }

        private void SpawnZones(Transform target, float damageMultiplier)
        {
            Vector3 center = target != null ? target.position : transform.position + _attackDirection * 6f;

            for (int i = 0; i < _ranged1ZoneCount; i++)
            {
                Vector3 point = center;

                if (i > 0)
                {
                    Vector2 offset = UnityEngine.Random.insideUnitCircle * _ranged1ZoneRadius;
                    point += new Vector3(offset.x, 0f, offset.y);
                }

                SpawnStrike(_ranged1LightningPrefab, point, _ranged1StrikeDelay, damageMultiplier);
            }
        }

        private void SpawnStrike(LusifGroundStrike prefab, Vector3 point, float delay, float damageMultiplier)
        {
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                point = hit.position;

            LusifGroundStrike strike = Instantiate(prefab, point, Quaternion.identity);
            strike.Begin(delay, gameObject, damageMultiplier);
        }

        private void DamageLaserTargets(float damageMultiplier)
        {
            foreach (IDamageable damageable in _laser.Targets)
            {
                damageable.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(_laserTickDamage * damageMultiplier),
                    Element = DamageElement.Lightning,
                    Point = _laser.EndPoint,
                    Direction = _laser.Direction,
                    Source = gameObject
                });
            }
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 입력 판정 신호로 보낸다. 패링 입력이 성공하는 순간 경직으로 공격이 끊겨 3타와 번개가 나오지 않는다
        private void SendParrySignal(float duration)
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
                return;

            IParryReceiver receiver = target.GetComponentInChildren<IParryReceiver>();

            if (receiver == null)
                return;

            Vector3? point = _parryPoint != null ? _parryPoint.position : (Vector3?)null;
            receiver.ReceiveParrySignal(new ParrySignal(duration, gameObject, point, resolveOnInput: true));
            OnParrySignalSent?.Invoke(duration);
        }

        private void LockDirection(Transform target)
        {
            if (target == null)
                return;

            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
        }

        private static WaitForSeconds WaitUntilTime(float start, float time)
        {
            float remaining = time - (Time.time - start);
            return remaining > 0f ? new WaitForSeconds(remaining) : null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.7f, 0.4f, 1f);
            Gizmos.DrawWireSphere(transform.position + transform.forward * _melee1SlamDistance, 0.5f);
        }
    }
}
