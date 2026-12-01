using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 평소에는 별빛이 그려진 패널 그림을 보여 주고, 마우스를 올리면 별빛 없는 그림으로 바꾼 뒤
// 같은 자리에서 별빛 오브젝트가 육각 테두리를 따라 시계방향으로 돎. 마우스를 내리면 바로 멈추고 원래 그림으로 돌아감.
// 증강 선택 중에는 게임이 멈춰 있으므로 unscaled 시간을 씀
public class AugmentCardStarOrbit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private RectTransform[] _stars; // 테두리 위에 놓인 별빛. 놓인 자리가 출발점이자 멈출 자리
    [SerializeField] private Vector2[] _path; // 테두리 꼭짓점. 별빛 부모 기준 좌표, 시계방향
    [SerializeField][Min(0)] private float _speed = 150f; // 초당 이동 거리. 플레이 중에도 바로 반영됨
    [SerializeField] private Image _panel; // 별빛이 그려진 결정 패널
    [SerializeField] private Sprite _hoverSprite; // 호버 중에 쓸 별빛 없는 패널 그림

    private Sprite _idleSprite;

    private float[] _segmentStart; // 꼭짓점마다 출발점에서 그 꼭짓점까지의 거리
    private float[] _startDistance; // 별빛마다 출발 위치의 거리
    private float _perimeter;
    private float _moved; // 출발점에서 움직인 거리
    private bool _hovered;

    private void Awake()
    {
        _segmentStart = new float[_path.Length];
        for (int i = 0; i < _path.Length; i++)
        {
            _segmentStart[i] = _perimeter;
            _perimeter += Vector2.Distance(_path[i], _path[(i + 1) % _path.Length]);
        }

        _startDistance = new float[_stars.Length];
        for (int i = 0; i < _stars.Length; i++)
        {
            _startDistance[i] = Project(_stars[i].anchoredPosition);
        }
        _idleSprite = _panel.sprite;
        SetHovered(false);
    }

    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);

    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    private void OnDisable()
    {
        if (_startDistance != null) SetHovered(false);
    }

    // 호버가 바뀔 때마다 별빛을 출발 위치로 되돌리고, 그림 속 별빛과 움직이는 별빛 중 하나만 보이게 함
    private void SetHovered(bool hovered)
    {
        _hovered = hovered;
        _moved = 0f;
        Place();
        _panel.sprite = hovered ? _hoverSprite : _idleSprite;
        foreach (RectTransform star in _stars)
        {
            star.gameObject.SetActive(hovered);
        }
    }

    private void Update()
    {
        if (!_hovered) return;

        _moved = Mathf.Repeat(_moved + _speed * Time.unscaledDeltaTime, _perimeter);
        Place();
    }

    private void Place()
    {
        for (int i = 0; i < _stars.Length; i++)
        {
            _stars[i].anchoredPosition = PointAt(_startDistance[i] + _moved);
        }
    }

    // 테두리를 따라 distance만큼 간 위치
    private Vector2 PointAt(float distance)
    {
        distance = Mathf.Repeat(distance, _perimeter);
        for (int i = _path.Length - 1; i >= 0; i--)
        {
            if (distance < _segmentStart[i]) continue;
            Vector2 from = _path[i];
            Vector2 to = _path[(i + 1) % _path.Length];
            return Vector2.MoveTowards(from, to, distance - _segmentStart[i]);
        }
        return _path[0];
    }

    // 테두리에서 point와 가장 가까운 위치의 거리
    private float Project(Vector2 point)
    {
        float best = 0f;
        float bestGap = float.MaxValue;
        for (int i = 0; i < _path.Length; i++)
        {
            Vector2 from = _path[i];
            Vector2 edge = _path[(i + 1) % _path.Length] - from;
            float t = Mathf.Clamp01(Vector2.Dot(point - from, edge) / edge.sqrMagnitude);
            float gap = Vector2.Distance(point, from + edge * t);
            if (gap < bestGap)
            {
                bestGap = gap;
                best = _segmentStart[i] + edge.magnitude * t;
            }
        }
        return best;
    }
}
