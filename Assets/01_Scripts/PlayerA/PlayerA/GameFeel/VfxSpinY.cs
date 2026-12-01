using UnityEngine;
using UnityEngine.Serialization;

// 생성된 뒤 계속 Y축(위쪽 축)으로 돌린다. 시작 속도에서 끝 속도까지 점점 빨라지고, 그 뒤로는 끝 속도로 계속 돈다.
// 기준점을 중심으로 빙글 도는 이펙트(차징 번개 등)에 붙인다. 월드 슬로우(Time.timeScale)를 따라가고, 이펙트가 지워질 때까지 돈다.
public class VfxSpinY : MonoBehaviour
{
    [Tooltip("처음 초당 회전 각도(도). 음수면 반대 방향으로 돈다.")]
    [FormerlySerializedAs("_degreesPerSecond")]
    [SerializeField] private float _startDegreesPerSecond = 30f;

    [Tooltip("가속이 끝난 뒤의 초당 회전 각도(도). 시작 속도와 같으면 일정한 속도로 돈다.")]
    [SerializeField] private float _endDegreesPerSecond = 540f;

    [Tooltip("시작 속도에서 끝 속도까지 가는 시간(초). 0이면 처음부터 끝 속도.")]
    [SerializeField] private float _rampSeconds = 5f;

    [Tooltip("가속 곡선. 가로는 가속 시간의 진행도(0~1), 세로는 시작 속도에서 끝 속도로 가는 비율(0~1). 위로 휘면 먼저 빨라지고, 아래로 휘면 끝에 몰아서 빨라진다.")]
    [SerializeField] private AnimationCurve _rampCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private float _elapsed;

    private void Update()
    {
        _elapsed += Time.deltaTime;

        float progress = _rampSeconds > 0f ? Mathf.Clamp01(_elapsed / _rampSeconds) : 1f;
        float speed = Mathf.Lerp(_startDegreesPerSecond, _endDegreesPerSecond, _rampCurve.Evaluate(progress));

        transform.Rotate(0f, speed * Time.deltaTime, 0f, Space.Self);
    }
}
