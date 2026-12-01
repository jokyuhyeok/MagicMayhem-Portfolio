using System.Collections;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 페이즈 전환 공격의 보스 쪽 연출. LusifPhaseTransition의 단계 알림만 읽어 재생하며 판정 코드는 건드리지 않는다.
    /// 시작 순간 한 번(포효 충격파), 시작부터 끝까지 유지(바닥 마법진), 충전부터 폭발까지 유지(구체·불기둥), 폭발 순간 한 번(필드 대폭발)으로 나눈다.
    /// 충전을 마친 구체는 낙하 알림에 맞춰 떨어져 폭발 순간 땅에 닿는다(낙하 시간은 알림이 준 폭발까지 남은 시간). 닿는 순간 착지 이펙트와 대폭발이 함께 나고,
    /// 구체는 반쯤 땅에 묻힌 채 폭발 속에서 사라진다.
    /// 폭발 순간에는 켜진 양초의 막아 내기 연출도 함께 재생한다. 중간에 끊기면 모두 멈춘다.
    /// 바닥 마법진·구체·착지·폭발은 전환을 시작한 자리(양초 링 중앙)에 떼어 두어, 뒤로 물러난 보스 앞 중앙에서 구체가 수직으로 떨어지게 한다.
    /// 구체는 땅에 닿는 순간 폭발과 함께 지운다.
    /// 닿는 순간 착지 지점을 중심으로 화면 전체 임팩트(ImpactBurstEffect)를 약 3초 재생한다(깜빡이는 빗살 → 흑백 위 붉은 빗살 → 하얗게 날아감).
    /// 같은 순간 카메라가 폭발에 튕긴 뒤, 효과가 이어지는 동안 점점 밀려나며 거세게 떨린다(게임필의 튕김·FOV·이어지는 떨림).
    /// </summary>
    public class LusifPhaseTransitionVfx : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private LusifPhaseTransition _transition;

        [Header("Effects")]
        [SerializeField] private ParticleSystem[] _onBegin;
        [SerializeField] private ParticleSystem[] _sustain;
        [SerializeField] private ParticleSystem[] _charge;
        [SerializeField] private ParticleSystem[] _onBlast;

        [Header("Center")]
        // 전환을 시작한 자리(양초 링 중앙)에 남겨 두는 이펙트 묶음(바닥 마법진, 구체, 착지·폭발). 보스는 시작하자마자 뒤로 물러나므로
        // 시작 순간 보스 기준 원래 자리에 놓고 보스에게서 떼어 내, 구체가 중앙에서 수직으로 떨어지게 한다
        [SerializeField] private Transform _centerAnchor;

        [Header("Orb Drop")]
        // 충전 구체. 낙하 알림을 받으면 착지 지점까지 점점 빨라지며 떨어진다 (입자가 로컬 공간이라 함께 움직인다)
        [SerializeField] private Transform _orb;
        // 구체 트랜스폼이 내려갈 위치. 구체 중심이 바닥에 오도록 두어 아래 절반이 땅에 묻혀 반구로 보이게 한다
        [SerializeField] private Transform _orbLandPoint;
        // 폭발 순간 착지 지점에서 함께 재생한다 (착지 충격, 바닥 충격파)
        [SerializeField] private ParticleSystem[] _onOrbLand;

        [Header("Impact Burst")]
        // 구체가 땅에 닿는 순간의 화면 전체 임팩트와 폭발에 버티는 카메라 (붉은색)
        [SerializeField]
        private ImpactBurstSequence _impactBurst = new ImpactBurstSequence(new Color(1f, 0.04f, 0.03f), new Color(1f, 0.25f, 0.06f));

        private Vector3 _orbRestPosition;
        private readonly Vector4[] _shields = new Vector4[ImpactBurstEffect.MaxShields];
        private Coroutine _dropRoutine;
        private Transform _centerHomeParent;
        private Vector3 _centerHomePosition;
        private Quaternion _centerHomeRotation;

        private void Awake()
        {
            if (_transition == null)
                _transition = GetComponentInParent<LusifPhaseTransition>();

            if (_orb != null)
                _orbRestPosition = _orb.localPosition;

            if (_centerAnchor != null)
            {
                _centerHomeParent = _centerAnchor.parent;
                _centerHomePosition = _centerAnchor.localPosition;
                _centerHomeRotation = _centerAnchor.localRotation;
            }
        }

        private void OnDestroy()
        {
            _impactBurst.Dispose();

            // 떼어 낸 묶음은 보스와 함께 사라지지 않으므로 여기서 지운다
            if (_centerAnchor != null && _centerAnchor.parent != _centerHomeParent)
                Destroy(_centerAnchor.gameObject);
        }

        private void OnEnable()
        {
            _transition.OnStep += OnStep;
            StopAll();
        }

        private void OnDisable()
        {
            _transition.OnStep -= OnStep;
            StopAll();
        }

        private void Update()
        {
            if (_impactBurst.IsPlaying)
                _impactBurst.Tick(_shields, CollectShields());
        }

        private void OnStep(LusifPhaseTransitionStep step, bool blocked)
        {
            switch (step)
            {
                case LusifPhaseTransitionStep.Begin:
                    PlaceCenter();
                    ResetOrb();
                    Play(_onBegin);
                    Play(_sustain);
                    break;
                case LusifPhaseTransitionStep.Charge:
                    ResetOrb();
                    Play(_charge);
                    break;
                case LusifPhaseTransitionStep.Drop:
                    if (_orb != null && _orbLandPoint != null)
                        _dropRoutine = StartCoroutine(DropRoutine());
                    break;
                case LusifPhaseTransitionStep.Blast:
                    // 구체가 땅에 닿는 순간이다. 구체는 폭발과 함께 바로 지우고, 나머지 충전 이펙트는 내보내기만 멈춰 자연스럽게 사라지게 한다
                    StopDrop();
                    ClearOrb();
                    Stop(_charge, false);
                    Play(_onOrbLand);
                    Play(_onBlast);
                    PlayCandleBlocks();
                    StartBurst();
                    break;
                case LusifPhaseTransitionStep.End:
                    Stop(_sustain, false);
                    ResetOrb();
                    break;
                case LusifPhaseTransitionStep.Cancel:
                    StopAll();
                    break;
            }
        }

        // 중앙 묶음을 지금 보스 자리(원래 상대 위치)에 놓고 보스에게서 떼어 낸다
        private void PlaceCenter()
        {
            if (_centerAnchor == null)
                return;

            _centerAnchor.SetParent(_centerHomeParent, false);
            _centerAnchor.SetLocalPositionAndRotation(_centerHomePosition, _centerHomeRotation);
            _centerAnchor.SetParent(null, true);
        }

        // 모이는 불꽃은 멈추고 구체만 남긴 채, 폭발까지 남은 시간 동안 점점 빨라지며 착지 지점으로 떨어뜨린다
        private IEnumerator DropRoutine()
        {
            Stop(_charge, false);
            Vector3 from = _orb.position;
            Vector3 to = _orbLandPoint.position;
            float duration = Mathf.Max(0.01f, _transition.DropDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _orb.position = Vector3.LerpUnclamped(from, to, t * t);
                yield return null;
            }

            _dropRoutine = null;
        }

        // 폭발 알림이 낙하 마지막 프레임보다 먼저 오면 그 자리에서 착지시킨다
        private void StopDrop()
        {
            if (_dropRoutine == null)
                return;

            StopCoroutine(_dropRoutine);
            _dropRoutine = null;

            if (_orb != null && _orbLandPoint != null)
                _orb.position = _orbLandPoint.position;
        }

        // 구체의 입자를 모두 지운다 (수명이 긴 핵·외곽선이 착지 뒤에 남지 않게 한다)
        private void ClearOrb()
        {
            if (_orb == null)
                return;

            foreach (ParticleSystem system in _orb.GetComponentsInChildren<ParticleSystem>(true))
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void ResetOrb()
        {
            if (_dropRoutine != null)
            {
                StopCoroutine(_dropRoutine);
                _dropRoutine = null;
            }

            if (_orb != null)
                _orb.localPosition = _orbRestPosition;
        }

        private void PlayCandleBlocks()
        {
            foreach (LusifCandle candle in _transition.Candles)
            {
                if (candle != null && candle.IsLit && candle.TryGetComponent(out LusifCandleVfx candleVfx))
                    candleVfx.PlayBlock();
            }
        }

        // 착지 지점 위 폭발면에서 화면 임팩트를 시작한다. 착지 지점은 반구가 묻히도록 바닥 아래에 있으므로, 바닥 높이는 보스가 선 높이로 잡는다
        private void StartBurst()
        {
            Transform point = _orbLandPoint != null ? _orbLandPoint : transform;
            _impactBurst.Play(point.position, _transition.transform.position.y);
        }

        // 켜진 양초의 보호막을 빛을 가리는 구로 모은다
        private int CollectShields()
        {
            int count = 0;

            foreach (LusifCandle candle in _transition.Candles)
            {
                if (count >= _shields.Length)
                    break;

                if (candle != null && candle.IsLit)
                {
                    Vector3 position = candle.transform.position;
                    _shields[count++] = new Vector4(position.x, position.y, position.z, candle.ShieldRadius);
                }
            }

            return count;
        }

        private void StopAll()
        {
            _impactBurst.Stop();
            ResetOrb();
            Stop(_onOrbLand, true);
            Stop(_onBegin, true);
            Stop(_sustain, true);
            Stop(_charge, true);
            Stop(_onBlast, true);
        }

        private static void Play(ParticleSystem[] systems)
        {
            if (systems == null)
                return;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Play(true);
            }
        }

        // 정상 진행 중에는 내보내기만 멈춰 남은 입자가 자연스럽게 사라지게 하고, 끊겼을 때는 바로 지운다
        private static void Stop(ParticleSystem[] systems, bool clear)
        {
            if (systems == null)
                return;

            ParticleSystemStopBehavior behavior = clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Stop(true, behavior);
            }
        }
    }
}
