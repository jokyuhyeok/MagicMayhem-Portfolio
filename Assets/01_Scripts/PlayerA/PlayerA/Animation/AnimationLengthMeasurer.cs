using System.Collections.Generic;
using UnityEngine;

// 방금 재생을 요청한 Animator 상태의 실제 재생 시간(초)을 잰다.
// MonoBehaviour가 아니다: Animator를 쓰는 컴포넌트가 각자 하나씩 만들어 쓴다.
//
// Animator를 MeasureStep만큼 진행시켜 트리거/CrossFade/Play를 이번 프레임에 반영시킨 뒤,
// 전환 중이면 도착 상태를, 아니면 현재 상태를 읽는다. 블렌드 트리는 클립 가중 평균을 쓴다.
public class AnimationLengthMeasurer
{
    // 0초면 전환 직후 도착 상태의 클립 가중치가 전부 0이라 어떤 클립인지 알 수 없다
    private const float MeasureStep = 0.001f;

    private readonly Animator _animator;
    private readonly Object _logContext;
    private readonly List<AnimatorClipInfo> _clipBuffer = new List<AnimatorClipInfo>(4);

    public AnimationLengthMeasurer(Animator animator, Object logContext)
    {
        _animator = animator;
        _logContext = logContext;
    }

    // 못 구하면 0을 돌려주고 이유를 경고로 남긴다.
    // expectedStateHash가 있으면 그 상태가 맞는지 확인하고, 없으면 상태가 바뀌었는지만 확인한다.
    public float Measure(int expectedStateHash = 0, int layer = 0)
    {
        AnimatorStateInfo before = _animator.GetCurrentAnimatorStateInfo(layer);

        _animator.Update(MeasureStep);

        bool inTransition = _animator.IsInTransition(layer);
        AnimatorStateInfo info = inTransition
            ? _animator.GetNextAnimatorStateInfo(layer)
            : _animator.GetCurrentAnimatorStateInfo(layer);

        bool reached = expectedStateHash != 0
            ? info.shortNameHash == expectedStateHash
            : info.shortNameHash != before.shortNameHash;

        _clipBuffer.Clear();

        if (inTransition)
            _animator.GetNextAnimatorClipInfo(layer, _clipBuffer);
        else
            _animator.GetCurrentAnimatorClipInfo(layer, _clipBuffer);

        float weightSum = 0f;
        float weightedLengthSum = 0f;
        float lengthSum = 0f;
        int clipCount = 0;

        foreach (AnimatorClipInfo clipInfo in _clipBuffer)
        {
            if (clipInfo.clip == null)
                continue;

            clipCount++;
            lengthSum += clipInfo.clip.length;
            weightSum += clipInfo.weight;
            weightedLengthSum += clipInfo.weight * clipInfo.clip.length;
        }

        float speed = info.speed * info.speedMultiplier;

        if (!reached || clipCount == 0 || speed < 0.0001f)
        {
            Debug.LogWarning(
                $"애니메이션 길이 측정 실패: 레이어={layer}, 도착 상태 확인={reached}, 전환 중={inTransition}, " +
                $"이전 상태 해시={before.shortNameHash}, 읽은 상태 해시={info.shortNameHash}, 기대 해시={expectedStateHash}, " +
                $"클립 수={clipCount}, 가중치 합={weightSum}, 속도={speed}",
                _logContext);

            return 0f;
        }

        // 전환이 막 시작된 직후에는 도착 상태 클립의 가중치가 0으로 나온다.
        // 목록에는 실제로 재생되는 클립만 들어오므로(블렌드 트리의 비활성 클립은 빠진다) 이때는 단순 평균을 쓴다
        float length = weightSum > 0.00001f
            ? weightedLengthSum / weightSum
            : lengthSum / clipCount;

        return length / speed;
    }
}
