using UnityEngine;
using UnityEngine.InputSystem;

// 체크포인트 부활 테스트용. X를 누르면 이 캐릭터의 체력을 0으로 만들어 사망 처리를 일으킴
// 파티가 전멸하면 CheckpointManager가 마지막 체크포인트로 부활시킴
public class RestartTest : MonoBehaviour
{
    [SerializeField] private PlayerAHealth _health;

    private void Awake()
    {
        if (_health == null)
        {
            _health = GetComponentInChildren<PlayerAHealth>(true);
        }

        if (_health == null)
        {
            Debug.LogError("[RestartTest] PlayerAHealth를 찾지 못함", this);
            enabled = false;
        }
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.xKey.wasPressedThisFrame)
        {
            _health.Damage(_health.Current);
        }
    }
}
