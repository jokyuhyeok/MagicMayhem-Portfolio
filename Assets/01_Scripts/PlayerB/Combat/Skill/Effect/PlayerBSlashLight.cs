using UnityEngine;

// 베기 빛줄기 (극한 회피 강화 공격이 맞는 순간 대상을 가로지르는 빛. 범위 타격의 Effect로 대상 위치에 생긴다)
// 생기는 순간 앞(+Z) 방향으로 대상을 관통하는 직선 빛이 그어지고, Lifetime 동안 가늘어지며 사라진 뒤 지워진다
// 실제 시간으로 사라진다 → 월드 슬로우가 걸려 있어도 "번쩍" 하고 사라진다
// 그리기: 같은 오브젝트의 LineRenderer (점 2개). 색은 처음 → 끝으로 바뀐다 (흰색 → 주황)
[RequireComponent(typeof(LineRenderer))]
public class PlayerBSlashLight : MonoBehaviour
{
    [Tooltip("빛줄기 길이(m). 가운데가 이 오브젝트 위치(타겟)")]
    [SerializeField, Min(0.1f)] private float _length = 6f;

    [Tooltip("처음 굵기(m)")]
    [SerializeField, Min(0.001f)] private float _width = 0.12f;

    [Tooltip("다 사라지는 시간(초, 실제 시간)")]
    [SerializeField, Min(0.05f)] private float _lifetime = 0.4f;

    [Tooltip("처음 색 (밝은 섬광)")]
    [SerializeField] private Color _startColor = new Color(1f, 0.95f, 0.8f, 1f);

    [Tooltip("사라질 때 색")]
    [SerializeField] private Color _endColor = new Color(1f, 0.35f, 0.05f, 0f);

    [Tooltip("빛줄기를 위아래로 기울이기(도). 0 = 가로, -35 = 한쪽이 올라간 대각선 (극한 회피 반격)")]
    [SerializeField, Range(-89f, 89f)] private float _tilt = 0f;

    private LineRenderer _line;
    private float _age;

    private void Awake()
    {
        _line = GetComponent<LineRenderer>();
        _line.useWorldSpace = false;
        _line.positionCount = 2;
        SetLength(_length);
        Apply(0f);
    }

    // 길이를 바꾼다 (Q 돌진: 지나간 길 길이에 맞춘다). 가운데는 그대로
    public void SetLength(float length)
    {
        _length = Mathf.Max(0.1f, length);

        if (_line == null) _line = GetComponent<LineRenderer>();

        Vector3 half = Quaternion.Euler(_tilt, 0f, 0f) * Vector3.forward * (_length * 0.5f);
        _line.SetPosition(0, -half);
        _line.SetPosition(1, half);
    }

    private void Update()
    {
        _age += Time.unscaledDeltaTime;

        float t = Mathf.Clamp01(_age / _lifetime);
        Apply(t);

        if (t >= 1f) Destroy(gameObject);
    }

    // t = 0(막 생김) ~ 1(다 사라짐). 크기 배율(localScale.x)만큼 굵기도 커진다
    private void Apply(float t)
    {
        float width = _width * transform.lossyScale.x * (1f - t);
        Color color = Color.Lerp(_startColor, _endColor, t);

        _line.startWidth = width;
        _line.endWidth = width;
        _line.startColor = color;
        _line.endColor = color;
    }
}
