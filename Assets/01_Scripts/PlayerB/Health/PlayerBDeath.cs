using System;
using UnityEngine;

// 체력이 0이 되면 B를 멈춘다 (A의 PlayerADeath와 같은 모양)
// 멈추는 곳은 두 군데 한 곳씩이다
//   행동(공격, 회피, 스킬, 피격): PlayerBActionOwner.Die가 진행 중인 행동을 끊고 이후 시작을 막는다
//   입력: PlayerBInputHandler를 꺼서 이동, 점프, 시점, 버튼 입력을 막는다
// 이동·중력(PlayerBMotor)은 그대로 둬서 공중에서 죽으면 떨어진다
// 사망 모션: 쓰러지는 클립을 한 번 재생하고 마지막 자세로 남는다. 되살아나면 이동 모션으로 돌아간다
// 자동 교체·재시작은 파티 쪽이 Died를 구독해서 한다. 다시 살릴 때는 Revive를 부른다
public class PlayerBDeath : MonoBehaviour
{
    private const float ReviveBlendTime = 0.2f; // 되살아날 때 이동 모션으로 섞는 시간(초)

    [SerializeField] private PlayerBHealth _health;
    [SerializeField] private PlayerBActionOwner _actionOwner;
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [SerializeField] private PlayerBAnimator _animator; // 비어 있으면 같은 오브젝트에서 찾는다

    [Header("Death Motion")]
    [Tooltip("쓰러지는 모션 (반복하지 않는 클립. 끝 자세로 남는다). 비우면 모션 없이 멈춘다")]
    [SerializeField] private AnimationClip _deathClip;
    [Tooltip("하던 모션에서 쓰러지는 모션으로 섞는 시간(초)")]
    [SerializeField, Min(0f)] private float _deathBlendTime = 0.1f;

    public bool IsDead => _actionOwner != null && _actionOwner.IsDead;

    // 멈추는 처리가 끝난 뒤 한 번 (사망 모션, 자동 교체, 게임 오버 화면 등이 구독한다)
    public event Action Died;

    // 되살아난 뒤 한 번
    public event Action Revived;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_health == null) _health = GetComponent<PlayerBHealth>();
        if (_actionOwner == null) _actionOwner = GetComponent<PlayerBActionOwner>();
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();

        if (_health == null || _actionOwner == null || _inputHandler == null)
        {
            Debug.LogError("PlayerBDeath에 PlayerBHealth, PlayerBActionOwner, PlayerBInputHandler를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_health != null) _health.Died += HandleDied;
    }

    private void OnDisable()
    {
        if (_health != null) _health.Died -= HandleDied;
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // 체력을 가득 채워 되살린다 (재시작, 부활)
    public void Revive()
    {
        if (!IsDead) return;

        _health.RestoreFull();
        _actionOwner.Revive();
        _inputHandler.enabled = true;

        if (_animator != null) _animator.PlayLocomotion(ReviveBlendTime);

        Revived?.Invoke();
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void HandleDied()
    {
        _actionOwner.Die();
        _inputHandler.enabled = false;

        // 하던 행동이 끊긴 뒤에 쓰러지는 모션 (행동 상태가 없으니 끝 자세로 남는다)
        if (_animator != null && _deathClip != null) _animator.PlayClip(_deathClip, PlayerBStat.Health.HitStateName, _deathBlendTime, 0f, 1f);

        Died?.Invoke();
    }
}
