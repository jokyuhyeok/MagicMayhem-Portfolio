using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 카드에 마우스를 올리면 테두리 빛(UI/AugmentBorderSweep)을 켜고 빛 줄기를 시계방향으로 돌림. 마우스를 내리면 바로 끔.
// 증강 선택 중에는 게임이 멈춰 있으므로 unscaled 시간을 씀
public class AugmentCardBorderGlow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private static readonly int s_phaseId = Shader.PropertyToID("_Phase");

    [SerializeField] private Graphic _glow; // 테두리 빛 이미지. 머티리얼은 카드마다 복사해서 따로 돌림
    [SerializeField][Min(0)] private float _lapsPerSecond = 0.35f; // 초당 바퀴 수. 플레이 중에도 바로 반영됨
    [SerializeField][Range(0, 1)] private float _startPhase = 0.083f; // 빛 머리 시작 위치(0 = 위쪽, 0.083 ≈ 1시 방향)

    private Material _material;
    private float _phase;
    private bool _hovered;

    private void Awake()
    {
        _material = new Material(_glow.material);
        _glow.material = _material;
        SetHovered(false);
    }

    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);

    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    private void OnDisable()
    {
        if (_material != null) SetHovered(false);
    }

    private void OnDestroy()
    {
        if (_material != null) Destroy(_material);
    }

    private void SetHovered(bool hovered)
    {
        _hovered = hovered;
        _phase = _startPhase;
        _material.SetFloat(s_phaseId, _phase);
        _glow.gameObject.SetActive(hovered);
    }

    private void Update()
    {
        if (!_hovered) return;

        _phase = Mathf.Repeat(_phase + _lapsPerSecond * Time.unscaledDeltaTime, 1f);
        _material.SetFloat(s_phaseId, _phase);
    }
}
