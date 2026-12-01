using UnityEngine;

// 시작해 둔 월드 슬로우를 푼다. 느려져 있던 총알 등이 정상 속도로 돌아온다.
[CreateAssetMenu(fileName = "SlowEnd", menuName = "PlayerA/Skill Effect/Slow End")]
public class SlowEndEffect : SkillEffect
{
    [Label("복귀 시간(초)", "0이면 바로 정상 속도, 크면 서서히 돌아온다 (실제 시간 기준)")]
    [SerializeField] private float _blendOut = 0.1f;

    private void OnValidate()
    {
        _blendOut = Mathf.Max(0f, _blendOut);
    }

    public override void Execute(SkillContext context)
    {
        context.EndSlow(_blendOut);
    }
}
