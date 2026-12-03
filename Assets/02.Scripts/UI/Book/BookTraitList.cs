using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;
using static BookText;
using static BookWidgets;

/// <summary>
/// 책 오른쪽 페이지 아래쪽의 특성 목록: 고른 스킬 칸의 특성을 행마다 얇은 카드 틀 상자로 보여 준다.
/// 배운 특성은 이름·효과·변화 값을, 아직 안 배운 특성은 "? ? ?"로 가린 행을 그린다.
/// </summary>
internal sealed class BookTraitList
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    internal const float Top = 370f;              // 첫 특성 행의 위쪽 y (오른쪽 페이지 기준)
    private const float BoxHeight = 88f;          // 특성 행 상자 높이
    private const float BoxGap = 8f;
    private const float PlateSize = 52f;          // 특성 행 왼쪽 아이콘 판
    private const float PlateX = 16f;

    private readonly BookWidgets _ui;

    internal BookTraitList(BookWidgets ui)
    {
        _ui = ui;
    }

    // 이 칸의 특성 목록. 배운 특성(여러 개 가능, 모두 켜짐)은 이름·효과를 보여 주고,
    // 아직 안 배운 특성은 "? ? ?"로 가린다 (스킬이 잠겨 있어도 가려진 목록을 보여 준다)
    internal void Build(RectTransform root, BookPageData page, SkillSlot slot, bool locked, float width)
    {
        var traits = new List<TraitData>();
        if (page.Book != null)
        {
            foreach (TraitData candidate in page.Book.Traits)
            {
                if (candidate != null && candidate.Slot == slot)
                {
                    traits.Add(candidate);
                }
            }
        }

        if (traits.Count == 0)
        {
            Label(root, "이 스킬에는 배울 특성이 없다.", 14f, Top, width - 28f, 38f, 18, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            return;
        }

        // 특성마다 따로 배운다: 배운 특성은 보여 주고, 아직 안 배운 특성은 가린다
        Sprite slotIcon = UI_SkillBar.GetIcon(page.Stats, slot, page.OrbMana);
        for (int i = 0; i < traits.Count; i++)
        {
            float y = Top + i * (BoxHeight + BoxGap);
            if (page.Book.IsLearned(traits[i]))
            {
                BuildRow(root, page.Book, traits[i], slotIcon, y, width, page.Member.Class);
            }
            else
            {
                BuildHiddenRow(root, y, width, locked);
            }
        }
    }

    // 특성 행: 왼쪽 아이콘 판(스킬 칸 아이콘 + 마름모 배지) · 이름 · 상태 알약 · 설명 · 변화 값 칩
    private void BuildRow(RectTransform root, TraitBook book, TraitData trait, Sprite slotIcon, float y, float width, ClassType classType)
    {
        // 켜진 특성은 황금색 틀, 나머지는 중립 틀
        bool active = book.IsActive(trait);
        Color accent = SelectGold;
        _ui.FrameBox(root, "TraitBox", 0f, y, width, BoxHeight, active ? accent : null);

        float plateY = y + (BoxHeight - PlateSize) * 0.5f;
        Image plate = _ui.Panel(root, "TraitIconPlate", PlateX, plateY, PlateSize, PlateSize, DarkFill, active ? accent : Gunmetal, card: true);
        plate.raycastTarget = false;
        if (slotIcon != null)
        {
            Image icon = UIKit.CreateImage("TraitIcon", plate.transform, slotIcon, active ? Color.white : new Color(0.72f, 0.70f, 0.68f));
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            Anchor(icon.rectTransform, 4f, 4f, PlateSize - 8f, PlateSize - 8f);
            icon.transform.SetAsFirstSibling();
        }

        // 스킬 칸의 특성 표시(칸 안 오른쪽 위 직업색 마름모)와 같은 자리·모양으로, 칸 크기 비율(52/80)에 맞춘다
        if (active)
        {
            DiamondMark(root, "TraitMark", PlateX + PlateSize - 9f, plateY + 9f, 8f, accent);
        }

        float textX = PlateX + PlateSize + 14f;
        const float pillW = 78f;
        const float pillH = 22f;
        float pillX = width - 16f - pillW;
        Image pill = _ui.Panel(root, "TraitPill", pillX, y + 11f, pillW, pillH,
            active ? Color.Lerp(accent, PaperInk, 0.35f) : new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.10f), null);
        pill.raycastTarget = false;
        Label(root, active ? "적용 중" : "선택 가능", pillX, y + 11f, pillW, pillH, 13, active ? Color.white : PaperSubText,
            TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(root, trait.DisplayName, textX, y + 8f, pillX - textX - 8f, 28f, 20, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);

        // 변화 값(피해 +15% 등)은 설명 문장에서 빼 오른쪽 칩으로 보여 준다
        string change = TraitChange(trait);
        bool hasChip = !string.IsNullOrEmpty(change);
        const float chipW = 118f;
        float descriptionWidth = width - textX - 16f - (hasChip ? chipW + 10f : 0f);
        Description(root, UIKit.PlayerText(trait.Description), textX, y + 40f, descriptionWidth, BoxHeight - 46f, 12);
        if (hasChip)
        {
            float chipX = width - 16f - chipW;
            _ui.Panel(root, "TraitChip", chipX, y + 44f, chipW, 30f, new Color(accent.r, accent.g, accent.b, 0.16f), null).raycastTarget = false;
            Text chip = Label(root, change, chipX + 4f, y + 44f, chipW - 8f, 30f, 17, ClassInk(classType), TextAnchor.MiddleCenter, FontStyle.Bold);
            chip.resizeTextForBestFit = true;
            chip.resizeTextMinSize = 11;
            chip.resizeTextMaxSize = 17;
        }
    }

    private void BuildHiddenRow(RectTransform root, float y, float width, bool locked)
    {
        var hidden = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.62f);
        _ui.FrameBox(root, "TraitBox", 0f, y, width, BoxHeight, null);
        float plateY = y + (BoxHeight - PlateSize) * 0.5f;
        Image plate = _ui.Panel(root, "TraitIconPlate", PlateX, plateY, PlateSize, PlateSize, DarkFill, Gunmetal, card: true);
        plate.raycastTarget = false;
        Label(root, "?", PlateX, plateY, PlateSize, PlateSize, 28, new Color(0.62f, 0.58f, 0.52f), TextAnchor.MiddleCenter, FontStyle.Bold);

        float textX = PlateX + PlateSize + 14f;
        Label(root, "? ? ?", textX, y + 8f, width - textX - 16f, 28f, 20, hidden, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, locked ? "스킬을 해금하면 배울 수 있다." : "아직 해금하지 않은 특성이다.", textX, y + 40f, width - textX - 16f, 30f, 15, hidden,
            TextAnchor.MiddleLeft, FontStyle.Normal);
    }
}
