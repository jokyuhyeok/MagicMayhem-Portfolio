using UnityEngine;

// 스킬을 시전하던 순간의 자리(시전 위치)로 달려 돌아온다. 스킬 끝에서 몸을 처음 자리로 되돌릴 때 쓴다.
// 이동은 CharacterController로 하므로 벽에는 막힌다. 이동하는 동안 몸은 계속 기준점(타겟)을 본다.
[CreateAssetMenu(fileName = "ReturnToStart", menuName = "PlayerA/Skill Effect/Return To Start")]
public class ReturnToStartEffect : SkillEffect
{
    // 이미 이만큼 가까우면 움직이지 않는다
    private const float MinDistance = 0.05f;

    [Label("걸리는 시간(초)", "실제 시간 기준. 짧을수록 빠르다")]
    [SerializeField] private float _duration = 0.5f;

    [Tooltip("이동 진행 곡선 (가로 = 시간, 세로 = 진행)")]
    [SerializeField] private AnimationCurve _ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private void OnValidate()
    {
        _duration = Mathf.Max(0.02f, _duration);
    }

    public override void Execute(SkillContext context)
    {
        // 스킬이 중간에 끊기면 달리던 이동도 같이 멈춘다
        context.OnEnd(this, interrupted =>
        {
            if (interrupted)
                context.Motor.CancelPathMove();
        });

        Vector3 start = context.Motor.transform.position;
        Vector3 end = context.StartPosition;

        if ((end - start).sqrMagnitude < MinDistance * MinDistance)
            return;

        AnimationCurve ease = _ease;

        PlayerAMotor.PathProvider path = (float t, out Vector3 position) =>
        {
            position = Vector3.Lerp(start, end, ease.Evaluate(t));

            context.SetFacing(context.AnchorPosition - position);
            return true;
        };

        context.Motor.BeginPathMove(path, _duration / Mathf.Max(0.1f, context.StepSpeed));
    }
}
