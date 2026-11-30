using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 코드로 만든 UI 조각의 클릭·마우스 올림을 받는다 (Button 없이 상태 표시를 직접 그릴 때).
/// 클릭을 받으려면 같은 오브젝트나 자식에 raycastTarget이 켜진 Graphic이 있어야 한다.
/// Interactable이 false면 클릭을 무시하고 올림 표시도 하지 않는다.
/// </summary>
public class UI_ClickTarget : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public bool Interactable { get; set; } = true;
    public bool IsHovered { get; private set; }

    public event Action Clicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (Interactable && eventData.button == PointerEventData.InputButton.Left)
        {
            Clicked?.Invoke();
        }
    }

    public void OnPointerEnter(PointerEventData eventData) => IsHovered = true;

    public void OnPointerExit(PointerEventData eventData) => IsHovered = false;

    private void OnDisable() => IsHovered = false;
}
