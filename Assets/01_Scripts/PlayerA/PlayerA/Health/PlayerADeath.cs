using System;
using UnityEngine;

// 체력이 0이 되면 플레이어를 멈춘다. 멈추는 방법은 두 군데 한 곳씩이다:
//   행동(공격, 대시, 스킬, 피격): PlayerAState.Die가 진행 중인 행동을 끊고 이후 시작을 막는다 (행동을 새로 만들어도 자동으로 막힌다)
//   입력: PlayerInputHandler를 꺼서 이동, 점프, 시점, 공격 입력을 막는다
// 이동/중력(PlayerAMotor)은 그대로 둬서 공중에서 죽으면 떨어진다.
// 사망 모션은 PlayerAAnimController가 Died를 받아 Dead 상태로 재생한다. 화면 연출, 재시작은 아직 없다. 다시 살릴 때는 Revive를 부른다.
public class PlayerADeath : MonoBehaviour
{
    [SerializeField] private PlayerAHealth _health;
    [SerializeField] private PlayerAState _playerState;
    [SerializeField] private PlayerAMove _playerMove;
    [SerializeField] private PlayerInputHandler _inputHandler;
    [Tooltip("부활할 때 쿨타임을 모두 초기화한다. 비워 두면 자식에서 찾는다")]
    [SerializeField] private PlayerASkill _skill;

    public bool IsDead => _playerState != null && _playerState.IsDead;

    // 정지 처리가 끝난 뒤 한 번 (사망 모션, 게임 오버 화면 등이 구독한다)
    public event Action Died;
    // 되살아난 뒤 한 번
    public event Action Revived;

    private void Awake()
    {
        if (_skill == null)
            _skill = GetComponentInChildren<PlayerASkill>(true);

        if (_health == null || _playerState == null || _playerMove == null || _inputHandler == null)
        {
            Debug.LogError("PlayerADeath에 PlayerAHealth, PlayerAState, PlayerAMove, PlayerInputHandler가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_health != null)
            _health.Died += OnDied;
    }

    private void OnDisable()
    {
        if (_health != null)
            _health.Died -= OnDied;
    }

    private void OnDied()
    {
        _playerState.Die();
        _playerMove.EndControl();
        _inputHandler.enabled = false;

        Died?.Invoke();
    }

    // 체력을 가득 채우고 스킬 쿨타임을 모두 초기화해 되살린다 (재시작, 부활)
    public void Revive()
    {
        if (!IsDead)
            return;

        _health.RestoreFull();
        _playerState.Revive();

        if (_skill != null)
            _skill.ResetCooldowns();

        _inputHandler.enabled = true;

        Revived?.Invoke();
    }
}
