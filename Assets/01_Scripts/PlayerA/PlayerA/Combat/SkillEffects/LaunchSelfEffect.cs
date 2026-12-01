using UnityEngine;

// 자기 몸 기준의 방향으로 솟구치거나 튀어 나간다 (뒤로 도약, 옆으로 점프, 앞으로 돌진 등).
//
// 방향(direction)은 시전 중인 몸의 방향(SkillContext.Facing) 기준이다.
//   X = 몸의 오른쪽(+) / 왼쪽(-)   Y = 위(+) / 아래(-)   Z = 몸이 보는 앞(+) / 뒤(-)
//   예) (0, 1, -1) = 뒤로 비스듬히 위로 도약.   (1, 0, 0) = 오른쪽으로 대시.   (0, 1, 0) = 제자리 솟구침 (LaunchUp과 같다)
//
// 수평 성분은 밀려난 뒤 PlayerAStat의 "공격 추가 이동 감속"으로 줄어들며 멈춘다 (이동 거리 = 대략 수평 속도 / 감속값).
// 수직 성분은 수직 속도를 이 값으로 덮어쓴다 (이후 중력이 끌어내린다). 그래서 수직 성분이 있으면
// 이 효과가 있는 단계는 "중력 적용"이 켜져 있어야 한다. 방향의 Y가 0이면 수직 속도는 건드리지 않는다.
// 타겟 쪽을 기준으로 하고 싶으면 앞에 FaceTarget 효과를 넣어 몸 방향을 먼저 돌린다.
[CreateAssetMenu(fileName = "LaunchSelf", menuName = "PlayerA/Skill Effect/Launch Self")]
public class LaunchSelfEffect : SkillEffect
{
    [Label("방향(X 좌우, Y 위아래, Z 앞뒤)", "몸 기준. X +오른쪽 / -왼쪽, Y +위, Z +앞 / -뒤. 길이는 상관없고 방향만 쓴다")]
    [SerializeField] private Vector3 _direction = new Vector3(0f, 1f, -1f);

    [Label("속도(m/s)", "클수록 멀리, 높이 간다. 수평 거리는 대략 수평 속도 / 추가 이동 감속값, 높이는 수직 속도² / (2 x 중력)")]
    [SerializeField] private float _speed = 10f;

    private void OnValidate()
    {
        _speed = Mathf.Max(0f, _speed);
    }

    public override void Execute(SkillContext context)
    {
        if (_speed <= 0f || _direction.sqrMagnitude < 0.0001f)
            return;

        Vector3 forward = context.Facing;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 local = _direction.normalized * _speed;
        Vector3 horizontal = right * local.x + forward * local.z;

        if (horizontal.sqrMagnitude > 0.0001f)
            context.Motor.AddImpulse(horizontal);

        if (!Mathf.Approximately(local.y, 0f))
            context.Motor.SetVerticalVelocity(local.y);
    }
}
