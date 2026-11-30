using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 책 페이지 가장자리 버튼: 다른 눌릴 수 있는 UI가 같은 자리에 없을 때만 클릭을 받는다.
/// MQ-bit/2d-team-portfolio(PotionInformation)의 BookPageClickArea를 그대로 옮겼다.
/// </summary>
public sealed class BookPageClickArea : Button, ICanvasRaycastFilter
{
    [SerializeField, Tooltip("책장 전체 사각형 안의 클릭 범위 (왼쪽 아래 기준 0~1)")]
    private Rect _clickBounds = new(0f, 0f, 1f, 1f);
    [SerializeField, Tooltip("페이지 아래쪽의 추가 클릭 범위 (왼쪽 아래 기준 0~1)")]
    private Rect _bottomClickBounds;

    private readonly List<RaycastResult> _hits = new();

    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        var paper = (RectTransform)transform;
        if (!IsInteractable() ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(paper, screenPoint, eventCamera, out Vector2 point))
        {
            return false;
        }

        Rect rect = paper.rect;
        if (!rect.Contains(point))
        {
            return false;
        }

        Vector2 normalized = Rect.PointToNormalized(rect, point);
        return _clickBounds.Contains(normalized) || _bottomClickBounds.Contains(normalized);
    }

    public override void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left ||
            !IsActive() || !IsInteractable() || HasOtherClickTarget(eventData))
        {
            return;
        }

        base.OnPointerClick(eventData);
    }

    private bool HasOtherClickTarget(PointerEventData eventData)
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        _hits.Clear();
        EventSystem.current.RaycastAll(eventData, _hits);
        foreach (RaycastResult hit in _hits)
        {
            if (hit.module is not GraphicRaycaster)
            {
                continue;
            }

            GameObject target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject);
            if (target == null || target.GetComponent<BookPageClickArea>() != null)
            {
                continue;
            }

            // 이 프로젝트의 클릭 칸(UI_ClickTarget)은 Selectable이 아니라서 따로 확인한다.
            // 누를 수 없는 칸(이미 배운 카드 등) 위를 눌러도 책장이 넘어가지 않게, 있기만 하면 막는다
            if (target.GetComponent<UI_ClickTarget>() != null)
            {
                return true;
            }

            Selectable selectable = target.GetComponent<Selectable>();
            if (selectable != null && !selectable.IsInteractable())
            {
                continue;
            }

            return true;
        }

        return false;
    }
}
