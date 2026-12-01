using UnityEngine;

// 이동 방향으로 몸을 돌린다
// 이동 입력이 없으면 마지막 방향을 유지한다
// 공격·스킬 중에는 입력이 잠겨 방향이 0이므로 돌지 않는다 (행동이 직접 방향을 정한다)
[DefaultExecutionOrder(PlayerBExecutionOrder.Rotation)]
public class PlayerBRotation : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerBMove _playerMove;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_playerMove == null) _playerMove = GetComponent<PlayerBMove>();

        if (_playerMove == null)
        {
            Debug.LogError("PlayerBRotation에 PlayerBMove를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        if (!_playerMove.HasMoveInput) return;

        // 이동 방향을 바라보는 회전 쪽으로, 이번 프레임 최대 회전량만큼만 돈다
        Quaternion targetRotation = Quaternion.LookRotation(_playerMove.InputDirection, Vector3.up);
        float maxDegrees = PlayerBStat.Locomotion.RotationSpeed * PlayerTime.DeltaTime;

        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, maxDegrees);
    }
}
