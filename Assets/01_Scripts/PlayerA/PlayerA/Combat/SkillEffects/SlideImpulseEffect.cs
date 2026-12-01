using UnityEngine;

// 시전할 때 정한 축(타겟 방향) 쪽으로 한 번 밀어 주고 감속하며 미끄러지게 한다.
// 돌진이 끝난 뒤 제자리에 툭 서지 않고 날아온 방향으로 미끄러지며 구르는 모션을 이어 붙일 때 쓴다.
// 이 효과가 있는 단계는 이동 방식을 Stationary로 둔다 (제자리 클립 + 이 힘으로 움직인다).
[CreateAssetMenu(fileName = "SlideImpulse", menuName = "PlayerA/Skill Effect/Slide Impulse")]
public class SlideImpulseEffect : SkillEffect
{
    [Label("밀리는 거리(m)", "감속하며 미끄러져 멈출 때까지 가는 거리 (속도 / 감속값)")]
    [SerializeField] private float _distance = 2f;

    [Label("감속(1/초)", "클수록 빨리 멈춘다. 작을수록 오래 미끄러진다. 처음 속도는 거리 x 감속으로 정해진다")]
    [SerializeField] private float _drag = 4f;

    private void OnValidate()
    {
        _distance = Mathf.Max(0f, _distance);
        _drag = Mathf.Max(0.1f, _drag);
    }

    public override void Execute(SkillContext context)
    {
        if (_distance <= 0f)
            return;

        // 스킬이 중간에 끊기면 밀던 힘도 같이 지운다
        context.OnEnd(this, interrupted =>
        {
            if (interrupted)
                context.Motor.ClearImpulse();
        });

        // 돌진 효과가 남긴 이동 방향이 있으면 그쪽(날아온 방향), 없으면 몸이 향한 방향
        Vector3 dir = context.TravelDirection ?? context.Facing;

        context.Motor.AddImpulse(dir * (_distance * _drag), 0f, _drag);
    }
}
