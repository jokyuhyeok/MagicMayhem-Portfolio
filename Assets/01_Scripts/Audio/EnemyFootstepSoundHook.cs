using Enemy;
using UnityEngine;
using UnityEngine.AI;

// 다람쥐 몬스터의 발소리를 낸다. 몬스터 애니메이션에 이벤트가 없어 매 프레임 이동 속도를 보고 판단한다.
// AudioEventHooks가 다람쥐 몬스터(NavMeshAgent가 있는 Squif)에 자동으로 붙인다
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyFootstepSoundHook : MonoBehaviour
{
    [SerializeField, Min(0.1f)]
    [Tooltip("이 거리(m)를 걸을 때마다 발소리를 한 번 낸다")]
    private float _stepDistance = 1.4f;

    [SerializeField, Min(0f)]
    [Tooltip("이 속도(m/s)보다 느리면 걷는 것으로 보지 않는다")]
    private float _minSpeed = 0.5f;

    private NavMeshAgent _agent;
    private EnemyStateMachine _state;
    private float _stepProgress;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        TryGetComponent(out _state);
    }

    private void OnEnable() => _stepProgress = 0f;

    private void Update()
    {
        bool moving = _agent.enabled && _agent.isOnNavMesh && !_agent.isStopped && IsWalkingState();
        float speed = moving ? _agent.velocity.magnitude : 0f;

        if (speed < _minSpeed)
        {
            _stepProgress = 0f;
            return;
        }

        _stepProgress += speed * Time.deltaTime;

        if (_stepProgress < _stepDistance)
            return;

        _stepProgress -= _stepDistance;
        AudioManager.Play(SoundKey.SquirrelFootstep, transform.position);
    }

    // 공격·경직·그로기·사망 중에는 걸음으로 치지 않는다
    private bool IsWalkingState()
    {
        if (_state == null)
            return true;

        return _state.State is EnemyState.Alert or EnemyState.Chase or EnemyState.Returning;
    }
}
