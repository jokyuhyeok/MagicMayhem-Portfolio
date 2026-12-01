using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 버튼·토글·슬라이더 등에 클릭/마우스 올림 소리를 낸다.
// AudioEventHooks가 씬의 모든 Selectable에 자동으로 붙인다. 직접 붙여서 소리를 바꾸거나 끌 수도 있다
public class UiSoundHook : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler, ISubmitHandler
{
    [SerializeField]
    private bool _mute;

    [SerializeField]
    private SoundKey _click = SoundKey.UiClick;

    [SerializeField]
    private SoundKey _hover = SoundKey.UiHover;

    private Selectable _selectable;

    private void Awake() => TryGetComponent(out _selectable);

    private bool Usable => !_mute && (_selectable == null || _selectable.IsInteractable());

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Usable) AudioManager.Play(_hover);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && Usable) AudioManager.Play(_click);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (Usable) AudioManager.Play(_click);
    }
}
