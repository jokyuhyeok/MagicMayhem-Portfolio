using UnityEngine;

// 스킬 한 번의 "어느 단계를 어떤 속도로 재생할지"를 정한다. 반복 구간(몇 단계를 몇 번 돌리는지)과 가속이 여기에 있다.
// 시전이 시작될 때 Begin으로 스킬 데이터를 받고, 단계가 끝날 때마다 Advance로 다음 단계를 물어본다.
// 시간 흐름이나 애니메이션은 모른다 (PlayerASkill이 단계를 재생하고, 이 클래스는 순서와 속도만 답한다).
public class SkillStepSequencer
{
    private PlayerASkillData _skill;
    private int _loopCount;   // 이번 시전의 반복 횟수 (증강이 늘릴 수 있어서 스킬 에셋 값과 따로 둔다)
    private int _pass;   // 반복 구간을 몇 번째 돌고 있는지 (0부터)

    // loopCount가 0 이하면 스킬 에셋의 반복 횟수를 쓴다
    public void Begin(PlayerASkillData skill, int loopCount = 0)
    {
        _skill = skill;
        _loopCount = Mathf.Max(1, loopCount > 0 ? loopCount : skill.LoopCount);
        _pass = 0;
    }

    // 방금 끝난 단계 다음에 재생할 단계 번호. 더 재생할 단계가 없으면 -1.
    // 반복 구간의 끝 단계가 끝났고 돌 횟수가 남았으면 구간 처음으로 돌아간다
    public int Advance(int finishedStep)
    {
        int next = finishedStep + 1;

        if (_loopCount > 1 && finishedStep == _skill.LoopEnd && _pass < _loopCount - 1)
        {
            _pass++;
            next = _skill.LoopStart;
        }

        return next < _skill.Steps.Length ? next : -1;
    }

    // 지금 단계의 재생 속도 배율. 반복 구간 안이면 지금까지 몇 번째 동작인지로 정하고, 구간 밖이면 1
    public float GetSpeed(int stepIndex)
    {
        float stepSpeed = Mathf.Max(0.1f, _skill.Steps[stepIndex].Speed);

        if (_loopCount <= 1 || stepIndex < _skill.LoopStart || stepIndex > _skill.LoopEnd)
            return stepSpeed;

        int length = _skill.LoopEnd - _skill.LoopStart + 1;
        int position = _pass * length + (stepIndex - _skill.LoopStart);

        return stepSpeed * _skill.GetLoopSpeed(position, _loopCount * length);
    }

    // 지금 단계의 연출 세기 배율. 반복 구간 안이면 지금까지 몇 번째 동작인지로 정하고, 구간 밖이면 1
    public float GetFeelScale(int stepIndex)
    {
        if (_loopCount <= 1 || stepIndex < _skill.LoopStart || stepIndex > _skill.LoopEnd)
            return 1f;

        int length = _skill.LoopEnd - _skill.LoopStart + 1;
        int position = _pass * length + (stepIndex - _skill.LoopStart);

        return _skill.GetLoopFeelScale(position, _loopCount * length);
    }
}
