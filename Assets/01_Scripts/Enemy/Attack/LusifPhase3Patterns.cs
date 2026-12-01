using System;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifPhase3Step
    {
        // 휘두르기 시작(타격 순서), 타격 판정(타격 순서)
        Swing,
        Hit,
        // 강화 근거리 2: 올려 베기로 참격을 날린 순간
        SlashRelease,
        // 강화 원거리: 창을 쏜 순간(발사 순서)
        SpearFire,
        // 공격이 꺼지거나 리셋되어 중간에 끊김
        Cancel,
        // 강화 원거리: 보스 위 원에 창이 하나 펼쳐진 순간(펼친 순서)
        SpearDeploy,
        // 강화 근거리 2: 뒤로 물러나기 시작한 순간
        Backstep
    }

    /// <summary>
    /// 보스 Lusif 3페이즈 강화 패턴 3개(강화 근거리 1·2, 강화 원거리)의 설정과 진행. 진행은 LusifAttack의 공격 코루틴 안에서 이어 돌리므로
    /// 공격이 꺼지면 함께 멈춘다(스스로 코루틴을 시작하지 않는다). 타격 판정, 내려치기 패링 신호, 불기둥 장판 생성, 참격·창 발사를 직접 처리하고 단계 알림을 낸다.
    /// LusifAttack이 넘긴 피해 배율을 판정과 생성물(장판, 참격, 창)에 적용한다. 이미 생성된 장판·참격과 발사된 창은 공격이 끊겨도 끝까지 진행하고,
    /// 펼쳐 둔 채 아직 쏘지 않은 창은 끊기면 지운다.
    /// 시간은 각 패턴 시작(모션 시작)부터 잰다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector), typeof(NavMeshAgent))]
    public class LusifPhase3Patterns : MonoBehaviour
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
        // 공격이 부딪칠 지점. 비워 두면 플레이어 쪽이 정한다
        [SerializeField] private Transform _parryPoint;
        // 불기둥 장판과, 장판이 깔린 뒤 불기둥이 터지기까지
        [SerializeField, Required, AssetsOnly] private LusifGroundStrike _firePillarPrefab;
        [SerializeField, Min(0f)] private float _pillarDelay = 1f;

        [Header("Melee 1 (Lusif_P3Melee1: left, right, two-hand slam + fire pillar)")]
        [SerializeField] private float[] _melee1HitTimes = { 0.583f, 1.15f, 1.83f };
        [SerializeField]
        private MeleeHit[] _melee1Hits =
        {
            new MeleeHit { Damage = 18f }, new MeleeHit { Damage = 24f }, new MeleeHit { Damage = 26f, Reach = 4.5f, Width = 5f }
        };
        // 내려치기까지 이만큼 남았을 때 입력 판정 패링 신호를 보낸다
        [SerializeField, Min(0f)] private float _melee1ParryWindow = 0.4f;
        // 내려친 지점(보스 앞 이 거리)에 장판이 깔린다
        [SerializeField, Min(0f)] private float _melee1SlamDistance = 2.2f;
        [SerializeField, Min(0f)] private float _melee1Duration = 2.65f;

        [Header("Melee 2 (Lusif_P3Melee2: slam, upward slash wave)")]
        [SerializeField, Min(0f)] private float _melee2HitTime = 0.48f;
        // Lusif_AttackB와 같이 내리치기 0.08초 전에 양 발톱을 내리치기 시작한다
        [SerializeField, Min(0f)] private float _melee2SwingLeadTime = 0.08f;
        [SerializeField] private MeleeHit _melee2Hit = new MeleeHit { Damage = 26f, Reach = 4.5f, Width = 5f };
        // 내리친 뒤 뒤로 물러나는 시작 시각, 시간, 거리. OutCubic의 앞 절반(0~0.5) 구간으로 움직인다
        [SerializeField, Min(0f)] private float _backstepTime = 0.75f;
        [SerializeField, Min(0.01f)] private float _backstepDuration = 0.75f;
        [SerializeField, Min(0f)] private float _backstepDistance = 12f;
        // 손을 아래에서 위로 휘두르기 시작하는 시각과 참격이 나가는 시각
        [SerializeField, Min(0f)] private float _slashSwingTime = 1.5f;
        [SerializeField, Min(0f)] private float _slashReleaseTime = 1.65f;
        [SerializeField, Required, AssetsOnly] private EnemyProjectile _slashPrefab;
        [SerializeField, Min(0f)] private float _slashDamage = 24f;
        // 참격이 나가는 곳(보스 기준 로컬 위치)
        [SerializeField] private Vector3 _slashOrigin = new Vector3(0f, 0.6f, 2f);
        [SerializeField, Min(0f)] private float _melee2Duration = 2.5f;

        [Header("Ranged (Lusif_P3Ranged: spear halo, barrage)")]
        [SerializeField, Required, AssetsOnly] private EnemyProjectile _spearPrefab;
        [SerializeField, Min(1)] private int _spearCount = 12;
        // 창이 펼쳐지는 원의 중심(보스 위치에서 보스가 바라보는 방향 기준으로 잰 미터 단위 위치)과 반지름. 플레이어 쪽에서 볼 때 12시 방향부터 시계 방향으로 펼친다
        [SerializeField] private Vector3 _haloCenter = new Vector3(0f, 6f, -1f);
        [SerializeField, Min(0f)] private float _haloRadius = 2.6f;
        // 첫 창이 펼쳐지는 시각과 펼치는 간격
        [SerializeField, Min(0f)] private float _deployTime = 0.4f;
        [SerializeField, Min(0f)] private float _deployInterval = 0.1f;
        // 모두 펼친 뒤 쏘기 시작하기까지와 쏘는 간격
        [SerializeField, Min(0f)] private float _fireDelay = 1f;
        [SerializeField, Min(0f)] private float _fireInterval = 0.2f;
        // 창이 날아가는 베지어 곡선의 조절점. 펼친 창이 바라보는 바깥 방향으로 이만큼(m) 나간 뒤, 목표 쪽으로 비율만큼 더 당긴다
        [SerializeField, Min(0f)] private float _spearCurveOut = 3f;
        [SerializeField, Range(0f, 1f)] private float _spearCurveToward = 0.25f;
        // 조절점의 최저 높이(m). 아래쪽 창이 바닥 아래로 휘어 들어가지 않게 한다
        [SerializeField, Min(0f)] private float _spearCurveMinHeight = 1.5f;
        // 창이 꽂힌 자리에 불기둥 장판을 깔지 여부. 지금은 창의 착탄 폭발만 남기기로 해 꺼 둔다
        [SerializeField] private bool _spearPillars;
        [SerializeField, Min(0f)] private float _spearDamage = 22f;
        // 마지막 창을 쏜 뒤 패턴이 끝날 때까지
        [SerializeField, Min(0f)] private float _rangedRecovery = 0.8f;

        private readonly List<EnemyProjectile> _heldSpears = new List<EnemyProjectile>();

        private EnemyPlayerDetector _detector;
        private NavMeshAgent _agent;
        // 없으면 회피 예고를 띄우지 않는다. 끊길 때 지우는 일은 LusifAttack이 한다
        private EnemyDodgeCue _dodgeCue;
        private Vector3 _attackDirection;

        // 패턴, 단계, 그 단계의 순서(타격 순서, 발사 순서, 그 밖에는 0)를 알린다
        public event Action<LusifAttackPattern, LusifPhase3Step, int> OnStep;
        // 패링 신호를 실제로 보낸 순간 구간 길이(초)와 함께 알린다
        public event Action<float> OnParrySignalSent;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _agent = GetComponent<NavMeshAgent>();
            TryGetComponent(out _dodgeCue);
        }

        public IEnumerator Run(LusifAttackPattern pattern, Transform target, float damageMultiplier)
        {
            LockDirection(target);
            float start = Time.time;
            ScheduleDodgeCue(pattern);

            switch (pattern)
            {
                case LusifAttackPattern.Phase3Melee1:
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
                        OnStep?.Invoke(pattern, LusifPhase3Step.Swing, i);
                        // 내려치기는 부딪치는 순간(예고 원이 겹치는 순간) 뒤 허용 시간까지 패링을 받은 뒤 판정한다.
                        // 패링에 성공하면 그 순간 경직으로 공격이 꺼져 판정과 장판이 나오지 않는다
                        float acceptDelay = isSlam && _melee1ParryWindow > 0f ? ParrySignal.DefaultAcceptTime : 0f;
                        yield return WaitUntilTime(start, _melee1HitTimes[i] + acceptDelay);
                        MeleeHit hit = _melee1Hits[Mathf.Min(i, _melee1Hits.Length - 1)];
                        // 마지막 타(내려치기)는 콤보 마지막 타로 표시한다. 뒤이어 터지는 불기둥은 포함하지 않는다
                        using (EnemyComboFinisher.Begin(isSlam))
                            EnemyMeleeHitBox.Apply(transform, _attackDirection, hit.Reach, hit.Width, hit.Height, _targetLayers, hit.Damage * damageMultiplier);
                        OnStep?.Invoke(pattern, LusifPhase3Step.Hit, i);

                        if (isSlam)
                            SpawnPillar(transform.position + _attackDirection * _melee1SlamDistance, damageMultiplier);
                    }

                    yield return WaitUntilTime(start, _melee1Duration);
                    break;

                case LusifAttackPattern.Phase3Melee2:
                    yield return WaitUntilTime(start, _melee2HitTime - _melee2SwingLeadTime);
                    OnStep?.Invoke(pattern, LusifPhase3Step.Swing, 0);
                    yield return WaitUntilTime(start, _melee2HitTime);
                    EnemyMeleeHitBox.Apply(transform, _attackDirection, _melee2Hit.Reach, _melee2Hit.Width, _melee2Hit.Height, _targetLayers, _melee2Hit.Damage * damageMultiplier);
                    OnStep?.Invoke(pattern, LusifPhase3Step.Hit, 0);

                    // 내려친 자리에서 플레이어 반대쪽으로 낮게 뛰어 물러난다. 높이는 애니메이션이 맡고, 수평 이동은 빠르게 출발해 조금씩 느려진다
                    yield return WaitUntilTime(start, _backstepTime);
                    OnStep?.Invoke(pattern, LusifPhase3Step.Backstep, 0);
                    yield return Move(-_attackDirection, _backstepDistance, _backstepDuration, BackstepEase);

                    yield return WaitUntilTime(start, _slashSwingTime);
                    OnStep?.Invoke(pattern, LusifPhase3Step.Swing, 1);

                    // 참격은 나가는 순간 플레이어 쪽 수평 방향으로 날아간다
                    yield return WaitUntilTime(start, _slashReleaseTime);
                    target = _detector.CurrentTarget;

                    if (target != null)
                        LockDirection(target);

                    EnemyProjectile slash = Instantiate(_slashPrefab, transform.TransformPoint(_slashOrigin), Quaternion.LookRotation(_attackDirection, Vector3.up));
                    slash.Launch(_attackDirection, gameObject, _slashDamage * damageMultiplier);
                    OnStep?.Invoke(pattern, LusifPhase3Step.SlashRelease, 0);

                    yield return WaitUntilTime(start, _melee2Duration);
                    break;

                case LusifAttackPattern.Phase3Ranged:
                    {
                        // 보스 위 원에 12시 방향부터 시계 방향으로 하나씩 펼친다. 펼친 창은 시계 바늘처럼 바깥을 향하고, 쏘는 순간 플레이어를 향해 돈다
                        _heldSpears.Clear();
                        float fireStart = _deployTime + _deployInterval * (_spearCount - 1) + _fireDelay;

                        for (int i = 0; i < _spearCount; i++)
                        {
                            yield return WaitUntilTime(start, _deployTime + _deployInterval * i);
                            _heldSpears.Add(DeploySpear(i));
                            OnStep?.Invoke(pattern, LusifPhase3Step.SpearDeploy, i);
                        }

                        // 펼친 순서대로 쏜다. 창마다 쏘는 순간의 플레이어 위치를 목표로 펼친 창이 그대로 휘어 날아간다
                        for (int i = 0; i < _heldSpears.Count; i++)
                        {
                            yield return WaitUntilTime(start, fireStart + _fireInterval * i);
                            FireSpear(_heldSpears[i], damageMultiplier);
                            _heldSpears[i] = null;
                            OnStep?.Invoke(pattern, LusifPhase3Step.SpearFire, i);
                        }

                        _heldSpears.Clear();
                        yield return WaitUntilTime(start, fireStart + _fireInterval * (_spearCount - 1) + _rangedRecovery);
                        break;
                    }
            }
        }

        // 회피 예고에 첫 타격(원거리는 첫 창 발사)까지 남은 시간을 넘긴다. 근거리 1은 1타 기준이고, 1타가 곧 패링 내려치기(한 타짜리)면 띄우지 않는다
        private void ScheduleDodgeCue(LusifAttackPattern pattern)
        {
            if (_dodgeCue == null)
                return;

            switch (pattern)
            {
                case LusifAttackPattern.Phase3Melee1:
                    bool firstIsParry = _melee1HitTimes.Length == 1 && _melee1ParryWindow > 0f;

                    if (_melee1HitTimes.Length > 0 && !firstIsParry)
                        _dodgeCue.Schedule(_melee1HitTimes[0]);

                    break;
                case LusifAttackPattern.Phase3Melee2:
                    _dodgeCue.Schedule(_melee2HitTime);
                    break;
                case LusifAttackPattern.Phase3Ranged:
                    _dodgeCue.Schedule(_deployTime + _deployInterval * (_spearCount - 1) + _fireDelay);
                    break;
            }
        }

        // 공격이 꺼지거나 리셋되어 끊긴 경우. 이미 생성된 장판·참격·창은 그대로 둔다
        public void Cancel()
        {
            foreach (EnemyProjectile spear in _heldSpears)
            {
                if (spear != null)
                    Destroy(spear.gameObject);
            }

            _heldSpears.Clear();
            OnStep?.Invoke(default, LusifPhase3Step.Cancel, 0);
        }

        // 원의 index번째 자리에 시계 바늘처럼 바깥을 향하게 창을 만든다. 플레이어를 향하면 카메라 쪽에서 창끝만 보여 거의 보이지 않는다. 쏘기 전까지는 날지 않는다
        private EnemyProjectile DeploySpear(int index)
        {
            Vector3 position = GetHaloPoint(index);
            Vector3 outward = position - HaloCenter;
            Vector3 facing = Vector3.ProjectOnPlane(_attackDirection, outward.normalized);
            return Instantiate(_spearPrefab, position, Quaternion.LookRotation(outward.normalized, facing.sqrMagnitude > 0.0001f ? facing : Vector3.up));
        }

        // 원 위의 자리. 플레이어 쪽에서 보면 보스의 왼쪽이 오른쪽이므로, 그쪽으로 돌아가야 시계 방향이다
        private Vector3 GetHaloPoint(int index)
        {
            float angle = 2f * Mathf.PI * index / _spearCount;
            Vector3 viewerRight = -transform.right;
            Vector3 offset = (Vector3.up * Mathf.Cos(angle) + viewerRight * Mathf.Sin(angle)) * _haloRadius;
            return HaloCenter + offset;
        }

        // 원의 중심. 보스 루트에 크기 배율이 있으므로 회전만 적용해 미터 단위로 둔다
        private Vector3 HaloCenter => transform.position + transform.rotation * _haloCenter;

        // 펼친 창을 새로 만들지 않고 그대로 날린다. 목표는 쏘는 순간 플레이어의 발밑이고, 창이 바라보던 바깥 방향으로 나갔다가 휘어 들어가는 베지어 곡선으로 난다.
        // 장판 설정(_spearPillars)을 켜면 창이 바닥에 꽂히거나 플레이어에게 맞은 위치 아래 바닥에 장판이 깔린다
        private void FireSpear(EnemyProjectile spear, float damageMultiplier)
        {
            if (spear == null)
                return;

            Vector3 start = spear.transform.position;
            Transform target = _detector.CurrentTarget;
            Vector3 end = target != null ? target.position : transform.position + _attackDirection * 10f;
            Vector3 control = start + spear.transform.forward * _spearCurveOut + (end - start) * _spearCurveToward;
            control.y = Mathf.Max(control.y, transform.position.y + _spearCurveMinHeight);

            if (_spearPillars)
                spear.OnImpact += (point, _) => SpawnPillar(point, damageMultiplier);

            spear.LaunchBezier(control, end, gameObject, _spearDamage * damageMultiplier);
        }

        // OutCubic의 0~0.5 구간을 0~1로 늘린 이징. 빠르게 출발해 조금씩 느려지고, 끝에서도 완전히 멈추지 않는다
        private static float BackstepEase(float x)
        {
            return EnemyEasing.OutCubic(0.5f * x) / EnemyEasing.OutCubic(0.5f);
        }

        // 정한 시간 동안 이징으로 거리만큼 옮긴다. 막히면 그 자리에 머문다
        private IEnumerator Move(Vector3 direction, float distance, float duration, Func<float, float> ease)
        {
            float moveStart = Time.time;
            float travelled = 0f;

            while (true)
            {
                float progress = Mathf.Clamp01((Time.time - moveStart) / duration);
                float next = distance * ease(progress);
                _agent.Move(direction * (next - travelled));
                travelled = next;

                if (progress >= 1f)
                    yield break;

                yield return null;
            }
        }

        private void SpawnPillar(Vector3 point, float damageMultiplier)
        {
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                point = hit.position;

            LusifGroundStrike strike = Instantiate(_firePillarPrefab, point, Quaternion.identity);
            strike.Begin(_pillarDelay, gameObject, damageMultiplier);
        }

        // 신호를 보내는 순간 조작 중인 캐릭터에게 입력 판정 신호로 보낸다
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
            Gizmos.color = new Color(1f, 0.45f, 0.1f);
            Gizmos.DrawWireSphere(transform.position + transform.forward * _melee1SlamDistance, 0.5f);
            Gizmos.DrawWireSphere(transform.TransformPoint(_slashOrigin), 0.3f);

            for (int i = 0; i < _spearCount; i++)
                Gizmos.DrawWireSphere(GetHaloPoint(i), 0.2f);
        }
    }
}
