using UnityEngine;
using UnityEngine.InputSystem;

// 테스트 전용: 테스트 키(L)를 누르면 적이 보낸 것처럼 패링 신호가 들어온다. 적 공격과 같은 입구(IParryReceiver)로 넣으므로
// 신호가 열어 준 시간 안에 패링 입력(좌클릭)을 누르면 실제 전투와 똑같이 패링 모션이 나온다. 점검이 끝나면 이 컴포넌트를 떼면 된다.
// 같은 테스트 키를 쓰는 PlayerADamageTestKey와 동시에 켜 두면 키 하나에 둘 다 반응하므로 한쪽만 켠다.
public class PlayerAParryTestKey : MonoBehaviour
{
    [SerializeField] private InputActionReference _testKey;
    [SerializeField] private PlayerAParry _parry;

    [Tooltip("패링 입력을 받아 주는 시간(초). 적 공격이 신호에 담아 보내는 값에 해당한다")]
    [SerializeField, Min(0.05f)] private float _duration = 1f;

    [Tooltip("신호를 보낸 적 역할. 패링 흔들림 방향(적에게서 플레이어 쪽)에 쓰인다. 비워 두면 방향 없이 기본값을 쓴다")]
    [SerializeField] private Transform _signalSource;

    private void OnEnable()
    {
        if (_testKey == null || _parry == null)
        {
            Debug.LogWarning("PlayerAParryTestKey에 Test Key 또는 Parry가 연결되지 않았습니다.", this);

            return;
        }

        _testKey.action.performed += OnTestKey;
        _testKey.action.Enable();
        _parry.WindowOpened += OnWindowOpened;
        _parry.WindowClosed += OnWindowClosed;
        _parry.ParryStarted += OnParryStarted;
    }

    private void OnDisable()
    {
        if (_testKey != null)
        {
            _testKey.action.performed -= OnTestKey;
            _testKey.action.Disable();
        }

        if (_parry != null)
        {
            _parry.WindowOpened -= OnWindowOpened;
            _parry.WindowClosed -= OnWindowClosed;
            _parry.ParryStarted -= OnParryStarted;
        }
    }

    private void OnTestKey(InputAction.CallbackContext context)
    {
        GameObject source = _signalSource != null ? _signalSource.gameObject : null;

        _parry.ReceiveParrySignal(new ParrySignal(_duration, source));
    }

    private void OnWindowOpened(ParrySignal signal)
    {
        Debug.Log($"[테스트 키] 패링 신호 들어옴: {signal.Duration}초 안에 패링 입력을 누르세요", this);
    }

    private void OnWindowClosed()
    {
        Debug.Log("[테스트 키] 패링 구간 닫힘", this);
    }

    private void OnParryStarted(ParrySignal signal, ParryInput input)
    {
        Debug.Log($"[테스트 키] 패링 성공 (입력: {input})", this);
    }
}
