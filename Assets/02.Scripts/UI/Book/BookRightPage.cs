using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;
using static BookText;
using static BookWidgets;

/// <summary>
/// 책 오른쪽 페이지: 스킬 7칸, 고른 칸의 설명, 그 칸의 특성 목록(BookTraitList).
/// 칸을 누르면 책에 알리고(select), 책이 고른 칸으로 이 페이지를 다시 그린다. 칸의 마우스 올림 색도 여기서 바꾼다.
/// </summary>
internal sealed class BookRightPage
{
    internal static readonly SkillSlot[] SlotOrder =
    {
        SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive, SkillSlot.Dodge, SkillSlot.Basic, SkillSlot.Heavy,
    };

    private const float CardsTop = BookTraitList.Top;

    private sealed class ClickItem
    {
        public UI_ClickTarget Click;
        public Image Image;
        public Color BaseColor;
        public Color HoverColor;
    }

    private readonly BookWidgets _ui;
    private readonly BookTraitList _traits;
    private readonly Action<SkillSlot> _select;
    private readonly List<ClickItem> _items = new();

    internal BookRightPage(BookWidgets ui, Action<SkillSlot> select)
    {
        _ui = ui;
        _traits = new BookTraitList(ui);
        _select = select;
    }

    /// <summary>처음 펼칠 때 고를 칸: 해금됐고 특성이 켜진 첫 칸, 없으면 좌클릭.</summary>
    internal static SkillSlot DefaultSlot(BookPageData page)
    {
        foreach (SkillSlot slot in SlotOrder)
        {
            if ((page.Skills == null || page.Skills.IsUnlocked(slot)) && ActiveTrait(page, slot) != null)
            {
                return slot;
            }
        }

        return SkillSlot.Basic;
    }

    internal void Build(RectTransform root, BookPageData page, SkillSlot selected, float width)
    {
        Clear(root);
        _items.Clear();
        _ui.Title(root, "전투 스킬", 0f, 16f, width);

        // 스킬 7칸
        const float slotSize = 80f;
        float step = (width - slotSize) / (SlotOrder.Length - 1);
        Color slotAccent = ClassColor(page.Member.Class);
        for (int i = 0; i < SlotOrder.Length; i++)
        {
            if (SlotOrder[i] == selected)
            {
                Image halo = UIKit.CreateImage("SlotHalo", root, GlowSprite(), new Color(slotAccent.r, slotAccent.g, slotAccent.b, 0.9f));
                halo.raycastTarget = false;
                Anchor(halo.rectTransform, i * step - slotSize * 0.6f, 70f - slotSize * 0.6f, slotSize * 2.2f, slotSize * 2.2f);
            }
        }

        for (int i = 0; i < SlotOrder.Length; i++)
        {
            BuildSlot(root, page, SlotOrder[i], SlotOrder[i] == selected, i * step, 70f, slotSize);
        }

        bool locked = page.Skills != null && !page.Skills.IsUnlocked(selected);
        BuildSkillInfo(root, page, selected, locked, width);

        _ui.Title(root, "특성", 0f, CardsTop - 44f, width);
        _traits.Build(root, page, selected, locked, width);
        // 왼쪽 페이지 패널과 같은 y=680 하단 선을 긋고, 안내 글자는 그 선 아래 가운데에 둔다
        _ui.PaperPanel(root, "TraitsPanel", 0f, CardsTop - 6f, width, 680f - (CardsTop - 6f));
        Label(root, "빈 곳 클릭 / ← →  책장 넘기기     Esc / Tab  닫기", 0f, 692f, width, 26f, 15, PaperSubText, TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    /// <summary>칸에 마우스를 올리면 바탕색을 밝힌다. 책이 열려 있는 동안 매 프레임 부른다.</summary>
    internal void AnimateHover()
    {
        foreach (ClickItem item in _items)
        {
            if (item.Image == null)
            {
                continue;
            }

            bool hovered = item.Click != null && item.Click.Interactable && item.Click.IsHovered;
            item.Image.color = hovered ? item.HoverColor : item.BaseColor;
        }
    }

    // 스킬 설명 칸: 이름 · 하는 일 · 수치를 얇은 카드 틀 하나로 묶는다 (안쪽 여백 18)
    private void BuildSkillInfo(RectTransform root, BookPageData page, SkillSlot slot, bool locked, float width)
    {
        const float infoTop = 188f;
        const float infoHeight = 132f;
        const float inset = 18f;
        _ui.FrameBox(root, "SkillInfo", 0f, infoTop, width, infoHeight, null);
        // 이름 · (구분선) · 하는 일 · (구분선) · 수치 순으로 세 칸을 같은 간격으로 나눈다
        float innerWidth = width - inset * 2f;
        var ruleColor = new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.38f);
        Label(root, SkillName(page, slot), inset, infoTop + 9f, innerWidth, 34f, 23, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        _ui.Panel(root, "SkillInfoRule1", inset, infoTop + 46f, innerWidth, 1f, ruleColor, null).raycastTarget = false;
        string details = locked ? $"Lv. {page.Skills.GetUnlockLevel(slot)}에 해금" : SkillDetails(page, slot);
        // 수치는 직업색 굵은 글씨로 눈에 띄게 한다
        string ink = ColorUtility.ToHtmlStringRGB(ClassInk(page.Member.Class));
        details = System.Text.RegularExpressions.Regex.Replace(details, @"(\d[\d.,]*(?:%|m|초)?)", $"<b><color=#{ink}>$1</color></b>");
        // 수치 줄 위에 스킬이 무엇을 하는지 한두 줄로 먼저 설명한다 (패시브는 수치 줄 자체가 설명이라 따로 쓰지 않는다)
        string summary = SkillSummary(page.Member.Class, slot);
        if (slot == SkillSlot.Passive)
        {
            // 패시브는 문장 대신 왼쪽 페이지와 같은 "항목 · 값"을 2열 격자로 보여 준다 (최대 4칸 = 2줄)
            (string Label, string Value)[] rows = PassiveRows(page);
            const float gridTop = infoTop + 52f;
            const float cellH = 34f;
            const float colGap = 20f;
            float cellW = (innerWidth - colGap) * 0.5f;
            int gridRows = (rows.Length + 1) / 2;
            for (int i = 0; i < rows.Length; i++)
            {
                float cx = inset + (i % 2) * (cellW + colGap);
                float cy = gridTop + (i / 2) * cellH;
                if (i % 2 == 0 && i > 0)
                {
                    _ui.Panel(root, "PassiveGridRule", inset, cy, innerWidth, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
                }

                Label(root, rows[i].Label, cx, cy, cellW * 0.68f, cellH, 15, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
                Text value = Label(root, rows[i].Value, cx + cellW * 0.45f, cy, cellW * 0.55f, cellH, 17, ClassInk(page.Member.Class),
                    TextAnchor.MiddleRight, FontStyle.Bold);
                value.resizeTextForBestFit = true;
                value.resizeTextMinSize = 12;
                value.resizeTextMaxSize = 17;
            }

            _ui.Panel(root, "PassiveGridDivider", inset + cellW + colGap * 0.5f, gridTop + 5f, 1f, gridRows * cellH - 10f,
                new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
        }
        else if (summary != null)
        {
            // 각 구간(선 사이) 안에서 글자를 세로 가운데에 둔다: 설명 47~91, 수치 92~127
            Description(root, summary, inset, infoTop + 49f, innerWidth, 40f, 14, TextAnchor.MiddleLeft);
            _ui.Panel(root, "SkillInfoRule2", inset, infoTop + 91f, innerWidth, 1f, ruleColor, null).raycastTarget = false;
            Description(root, details, inset, infoTop + 94f, innerWidth, 31f, 14, TextAnchor.MiddleLeft);
        }
        else
        {
            Description(root, details, inset, infoTop + 50f, innerWidth, 75f, 14, TextAnchor.MiddleLeft);
        }
    }

    private void BuildSlot(RectTransform root, BookPageData page, SkillSlot slot, bool selected, float x, float y, float size)
    {
        bool locked = page.Skills != null && !page.Skills.IsUnlocked(slot);
        Color accent = ClassColor(page.Member.Class);
        Color fill = locked ? DarkFill : CardFill;
        if (selected)
        {
            // 선택 표시: 칸 뒤 직업색 빛 + 직업색을 섞은 바탕 + 두꺼운 틀 (아래에서 설명 칸으로 이어지는 마름모는 뒤에서 그린다)
            // (뒤 빛은 옆 칸을 덮지 않도록 Build에서 모든 칸보다 먼저 깐다)
            Image outline = _ui.Panel(root, "SlotOutline_" + slot, x - 4f, y - 4f, size + 8f, size + 8f, Color.Lerp(accent, Color.white, 0.15f), null);
            outline.raycastTarget = false;
            fill = Color.Lerp(fill, accent, locked ? 0.15f : 0.38f);
        }

        Image image = _ui.Panel(root, "Slot_" + slot, x, y, size, size, fill,
            selected ? accent : Gunmetal, card: true, cardMultiplier: selected ? ThinCardFrame * 0.62f : 0f);
        image.raycastTarget = true;
        Sprite icon = UI_SkillBar.GetIcon(page.Stats, slot, page.OrbMana);
        if (icon != null)
        {
            Image skillIcon = UIKit.CreateImage("SkillIcon", image.transform, icon,
                locked ? new Color(0.45f, 0.44f, 0.43f) : selected ? Color.white : new Color(0.72f, 0.70f, 0.68f));
            skillIcon.preserveAspect = true;
            Anchor(skillIcon.rectTransform, 8f, 8f, size - 16f, size - 16f);
            skillIcon.transform.SetAsFirstSibling();
        }
        else
        {
            Label(root, SkillName(page, slot), x + 4f, y + 4f, size - 8f, size - 8f, 16, _ui.Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
        }
        string key = SlotKey(slot);
        if (locked)
        {
            key += $" · Lv.{page.Skills.GetUnlockLevel(slot)}";
        }

        Label(root, key, x - 3f, y + size + 4f, size + 6f, 22f, selected ? 16 : 14, selected ? Color.Lerp(ClassColor(page.Member.Class), PaperInk, 0.65f) : PaperInk,
            TextAnchor.MiddleCenter, FontStyle.Bold);
        if (ActiveTrait(page, slot) != null)
        {
            // 특성이 켜진 칸: 칸 오른쪽 위에 직업색 마름모 보석 (HUD의 충전 점과 같은 말씨)
            DiamondMark(root, "Pip", x + size - 13f, y + 13f, 11f, ClassColor(page.Member.Class));
        }
        UI_ClickTarget click = image.gameObject.AddComponent<UI_ClickTarget>();
        click.Clicked += () => _select(slot);
        _items.Add(new ClickItem { Click = click, Image = image, BaseColor = fill, HoverColor = CardHover });
    }

    private static TraitData ActiveTrait(BookPageData page, SkillSlot slot)
    {
        if (page.Book != null)
        {
            foreach (TraitData trait in page.Book.Traits)
            {
                if (trait != null && trait.Slot == slot && page.Book.IsActive(trait))
                {
                    return trait;
                }
            }
        }

        return null;
    }
}
