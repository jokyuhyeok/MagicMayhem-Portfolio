using UnityEngine;

// TiltBody로 기울인 몸을 원래 자세로 되돌린다. 안 써도 스킬이 끝나면 자동으로 돌아오지만,
// 스킬 도중에 먼저 일어서게 하고 싶을 때 쓴다.
[CreateAssetMenu(fileName = "ResetBodyTilt", menuName = "PlayerA/Skill Effect/Reset Body Tilt")]
public class ResetBodyTiltEffect : SkillEffect
{
    [Label("걸리는 시간(초)", "0이면 바로 원래 자세로 돌아온다")]
    [SerializeField] private float _duration = 0.15f;

    [Tooltip("돌아오는 진행 곡선 (가로 = 시간, 세로 = 진행)")]
    [SerializeField] private AnimationCurve _ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private void OnValidate()
    {
        _duration = Mathf.Max(0f, _duration);
    }

    public override void Execute(SkillContext context)
    {
        PlayerABodyTilt tilt = context.Caster.root.GetComponentInChildren<PlayerABodyTilt>(true);

        if (tilt != null)
            tilt.Release(_duration / Mathf.Max(0.1f, context.StepSpeed), _ease);
    }
}
