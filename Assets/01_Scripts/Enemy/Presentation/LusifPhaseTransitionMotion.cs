using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 페이즈 전환 클립(Lusif_PhaseTransition)의 재생 구간을 공격 쪽 시간 흐름에 맞춘다.
    /// 충전 도중 넘김 알림을 받으면 클립을 알려 준 시각으로 넘기고(충전 자세가 거의 멈춰 있어 짧게 섞으면 튀지 않는다),
    /// 전환 공격이 끝나면 클립 끝(폭발 뒤 멈춘 자세와 일어서기)을 기다리지 않고 Idle로 섞어 넘긴다.
    /// </summary>
    public class LusifPhaseTransitionMotion : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private LusifAttack _attack;
        [SerializeField] private Animator _animator;

        [Header("States")]
        [SerializeField] private string _transitionStateName = "PhaseTransition";
        [SerializeField] private string _idleStateName = "Idle";

        [Header("Blend")]
        // 클립을 넘길 때 섞는 시간(초)
        [SerializeField, Min(0f)] private float _skipBlendTime = 0.3f;
        // 전환이 끝나 Idle로 넘어갈 때 섞는 시간(초)
        [SerializeField, Min(0f)] private float _exitBlendTime = 0.4f;

        private int _transitionState;
        private int _idleState;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<LusifAttack>();

            if (_animator == null)
                _animator = GetComponentInChildren<Animator>();

            _transitionState = Animator.StringToHash(_transitionStateName);
            _idleState = Animator.StringToHash(_idleStateName);
        }

        private void OnEnable()
        {
            _attack.OnTransitionClipSkip += OnClipSkip;
            _attack.OnFinished += OnFinished;
        }

        private void OnDisable()
        {
            _attack.OnTransitionClipSkip -= OnClipSkip;
            _attack.OnFinished -= OnFinished;
        }

        private void OnClipSkip(float clipTime)
        {
            if (!IsPlayingTransition())
                return;

            _animator.CrossFadeInFixedTime(_transitionState, _skipBlendTime, 0, clipTime);
        }

        private void OnFinished()
        {
            if (_attack.CurrentPattern != LusifAttackPattern.PhaseTransition || !IsPlayingTransition())
                return;

            _animator.CrossFadeInFixedTime(_idleState, _exitBlendTime, 0);
        }

        // 피격·경직 등으로 이미 다른 상태로 넘어갔으면 건드리지 않는다
        private bool IsPlayingTransition()
        {
            if (_animator.IsInTransition(0))
                return _animator.GetNextAnimatorStateInfo(0).shortNameHash == _transitionState;

            return _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == _transitionState;
        }
    }
}
