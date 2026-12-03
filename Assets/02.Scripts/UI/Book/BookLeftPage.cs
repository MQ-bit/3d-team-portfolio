using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;
using static BookText;
using static BookWidgets;

/// <summary>
/// 책 왼쪽 페이지: 이름·직업, 전신 초상 카드, 체력·자원·레벨, 패시브, 능력치.
/// 무엇을 쓸지는 BookText가, 판·글자를 어떻게 그릴지는 BookWidgets가 정하고 여기서는 배치만 한다.
/// </summary>
internal sealed class BookLeftPage
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float PortraitCardFrame = 18f; // 초상화 카드(가죽 바탕) 테두리 두께 배율 (카드 그림 테두리 180 ÷ 18 = 약 10픽셀)
    private const float PortraitMetalFrame = 8f; // 그 위에 두르는 밝은 금속 틀 두께 배율 (틀 그림 테두리 80 ÷ 8 = 약 10픽셀)
    private const float StatButtonWidth = 27f;
    private const float StatButtonGap = 5f;
    private const float StatButtonInset = 8f;
    private const float StatControlsWidth = StatButtonWidth * 2f + StatButtonGap;
    private const float StatValueRightInset = StatControlsWidth + StatButtonInset + 14f;

    private static Sprite _cardFrame;

    private readonly BookWidgets _ui;
    private readonly Dictionary<ClassType, Texture2D> _previews = new();

    internal BookLeftPage(BookWidgets ui)
    {
        _ui = ui;
    }

    // 직업별 전신 미리보기를 한 번 찍어 둔다. 실패한 직업은 경고만 남기고 초상 카드를 빈 채로 둔다
    internal void CapturePreview(ClassType classType, GameObject model, Object context)
    {
        if (model == null)
        {
            return;
        }

        try
        {
            _previews[classType] = BookCharacterPreview.Capture(model, DarkFill);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"책 전신 미리보기 생성 실패 ({classType}): {exception.Message}", context);
        }
    }

    internal void DestroyPreviews()
    {
        foreach (Texture2D preview in _previews.Values)
        {
            Object.Destroy(preview);
        }

        _previews.Clear();
    }

    internal void Build(RectTransform root, BookPageData page, float width)
    {
        Clear(root);
        ClassType classType = page.Member.Class;
        Color accent = ClassColor(classType);

        Label(root, ClassName(classType), 0f, 0f, width, 64f, 50, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, ClassSubtitle(classType), 0f, 62f, width, 28f, 19, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Bold);

        // 초상화는 레벨업 카드처럼 둔다: 카드 그림 전체(가죽 바탕 + 장식 테두리)를 직업색으로 살짝 물들이고,
        // 위쪽에 분류 글자와 직업색 선, 그 아래에 3D 모델을 놓는다 (그림이 없으면 예전 틀로 둔다)
        const float portraitW = 300f;
        const float portraitTop = 104f;
        const float portraitHeight = 398f;
        _cardFrame ??= Resources.Load<Sprite>("UILevelUpCard");
        bool cardPortrait = _cardFrame != null;
        string portraitLabel = page.Member.IsPlayer ? "플레이어" : "동료";
        if (cardPortrait)
        {
            // 1) 가죽 바탕 카드 (직업색을 입힌다)
            Image portraitCard = UIKit.CreateImage("CharacterCard", root, _cardFrame, Color.white);   // 왼쪽 페이지 테두리는 직업색 없이 오른쪽 칸과 같은 황금빛 청동
            portraitCard.raycastTarget = false;
            portraitCard.type = Image.Type.Sliced;
            portraitCard.fillCenter = true;
            portraitCard.pixelsPerUnitMultiplier = PortraitCardFrame;
            Anchor(portraitCard.rectTransform, 0f, portraitTop, portraitW, portraitHeight);

            // 2) 모델 뒤 직업색 빛과 발밑 받침: 어두운 카드에서 캐릭터가 도드라지게 한다
            // 가운데가 밝고 가장자리로 부드럽게 사라지는 방사형 그림 (한 장을 빛과 발밑 받침에 같이 쓴다)
            Image glow = UIKit.CreateImage("CharacterGlow", root, GlowSprite(), new Color(accent.r, accent.g, accent.b, 0.42f));
            glow.raycastTarget = false;
            Anchor(glow.rectTransform, (portraitW - 250f) * 0.5f, portraitTop + 80f, 250f, 250f);
            Image ground = UIKit.CreateImage("CharacterGround", root, GlowSprite(), new Color(accent.r, accent.g, accent.b, 0.65f));
            ground.raycastTarget = false;
            Anchor(ground.rectTransform, (portraitW - 190f) * 0.5f, portraitTop + 288f, 190f, 40f);

            // 3) 밝은 금속 틀 (책 전용 틀)을 카드 바깥에 두르고 어두운 윤곽을 얹는다
            _ui.Panel(root, "CharacterMetalFrame", 0f, portraitTop, portraitW, portraitHeight, new Color(0f, 0f, 0f, 0f), Gunmetal, card: true,
                cardMultiplier: PortraitMetalFrame);

            // 4) 위 분류 글자와 선(양 끝에 마름모), 아래 직업 이름 판
            var headline = Color.Lerp(accent, Color.white, 0.3f);
            Label(root, portraitLabel, 30f, portraitTop + 16f, portraitW - 60f, 30f, 21, headline, TextAnchor.MiddleCenter, FontStyle.Bold);
            _ui.Panel(root, "CharacterCardLine", 46f, portraitTop + 52f, portraitW - 92f, 3f, headline, null);
            DiamondMark(root, "CharacterCardMarkL", 38f, portraitTop + 53.5f, 9f, accent);
            DiamondMark(root, "CharacterCardMarkR", portraitW - 38f, portraitTop + 53.5f, 9f, accent);
            _ui.Panel(root, "CharacterPlateLine", 46f, portraitTop + 346f, portraitW - 92f, 2f, headline, null);
            Label(root, ClassName(classType), 30f, portraitTop + 352f, portraitW - 60f, 30f, 21, Color.Lerp(_ui.Theme.Text, Color.white, 0.4f),
                TextAnchor.MiddleCenter, FontStyle.Bold);
        }
        else
        {
            _ui.Panel(root, "CharacterFrame", 0f, portraitTop, portraitW, portraitHeight, DarkFill, Gunmetal, card: true);
        }

        if (_previews.TryGetValue(classType, out Texture2D characterPreview) && characterPreview != null)
        {
            RawImage preview = new GameObject("FullBodyPreview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(root, false);
            preview.texture = characterPreview;
            preview.raycastTarget = false;
            if (cardPortrait)
            {
                Anchor(preview.rectTransform, 38f, portraitTop + 62f, 224f, 280f);
            }
            else
            {
                Anchor(preview.rectTransform, 8f, 112f, 284f, 355f);
            }
        }

        if (!cardPortrait)
        {
            Label(root, portraitLabel, 12f, 472f, portraitW - 24f, 24f, 17, _ui.Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        GameObject hero = page.Member.Object;
        MageOrbMana mana = page.OrbMana;
        IClassResource resource = hero != null ? hero.GetComponent<IClassResource>() : null;
        string resourceName = resource != null ? resource.DisplayName : "자원";
        bool hasResource = resource != null;
        float bonesRowTop = hasResource ? 638f : 584f;   // 레벨·특성 포인트 줄

        const float panelBottom = 680f;
        const float vitalsTop = 518f;
        _ui.PaperPanel(root, "Vitals", 0f, vitalsTop, portraitW, panelBottom - vitalsTop);
        float hp = page.Member.Health != null ? page.Member.Health.Current : 0f;
        float maxHp = page.Member.Health != null ? page.Member.Health.Max : (page.Stats != null ? page.Stats.MaxHp : 0f);
        VitalBar(root, "체력", hp, maxHp, 526f, portraitW, new Color(0.72f, 0.20f, 0.18f));
        if (hasResource)
        {
            VitalBar(root, resourceName, resource.Current, resource.Max, 580f, portraitW, UI_ResourceOrb.GetRingColor(classType));
        }

        // 11/26: 보유 뼈 대신 파티 레벨과 특성 포인트
        ILeveling partyLevel = Party.HasPlayer ? Party.Player.Leveling : page.Member.Leveling;
        Label(root, "레벨", 12f, bonesRowTop, 160f, 30f, 19, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, partyLevel != null ? $"Lv. {partyLevel.Level}" : "-", portraitW - 172f, bonesRowTop, 160f, 30f, 21,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);

        // 가운데 열: 패시브와 능력치.
        float colX = portraitW + 20f;
        float colW = width - colX;
        BuildPassive(root, page, classType, colX, colW);

        const float statRowStep = 50f;
        const float statFirstRow = 424f;
        _ui.Title(root, "능력치", colX, statFirstRow - 48f, colW);
        ClassType heroClass = page.Member.Class;
        // 11/26: 레벨 자동 피해 성장은 뺐다. 배율은 능력치 강화(HeroUpgrades)에서만 온다
        HeroUpgrades upgrades = HeroUpgrades.Current;
        // 11/28: 배율(×1.04) 대신 늘어난 비율(+4%)로 보여 준다
        float basicBonus = HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.BasicDamage);
        float recoveryReduction = HeroUpgrades.CurrentBonus(heroClass, HeroUpgrade.SkillRecovery);

        const float statsTop = statFirstRow - 6f;
        _ui.PaperPanel(root, "StatsPanel", colX, statsTop, colW, panelBottom - statsTop);
        // 단계 글자를 옆에 둘 자리는 이 영웅이 강화를 하나라도 했을 때만 비운다 (안 했으면 값을 오른쪽 끝까지 쓴다)
        bool reserveRank = false;
        if (upgrades != null && upgrades.Data != null)
        {
            foreach (HeroUpgrade upgrade in System.Enum.GetValues(typeof(HeroUpgrade)))
            {
                reserveRank |= upgrades.Rank(heroClass, upgrade) > 0;
            }
        }

        StatRow(root, upgrades, heroClass, HeroUpgrade.MaxHealth, "최대 체력", maxHp, "0.##", colX, statFirstRow, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.BasicDamage, "기본 피해", basicBonus, "+0.#%",
            colX, statFirstRow + statRowStep, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.SkillRecovery, mana != null ? "구체 충전 가속" : "스킬 가속",
            recoveryReduction, "0.##%", colX, statFirstRow + statRowStep * 2f, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceRecovery, $"{resourceName} 회복",
            resource != null ? resource.RegenPerSecond : null,
            "0.##'/초'", colX, statFirstRow + statRowStep * 3f, colW, reserveRank);
        StatRow(root, upgrades, heroClass, HeroUpgrade.ResourceCapacity, $"최대 {resourceName}",
            resource != null ? resource.Max : null, "0.##", colX, statFirstRow + statRowStep * 4f, colW, reserveRank);
    }

    // 가운데 열 위쪽: 패시브 아이콘·이름과 "항목 · 값" 줄
    private void BuildPassive(RectTransform root, BookPageData page, ClassType classType, float colX, float colW)
    {
        _ui.Title(root, "패시브", colX, 104f, colW);
        // 패시브 칸 틀은 다른 칸과 같은 황금빛 청동 (바탕은 옅은 잉크색)
        _ui.Panel(root, "PassiveBox", colX, 146f, colW, 214f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.055f), Gunmetal, card: true,
            cardMultiplier: BoxFrame).raycastTarget = false;
        const float passiveInset = 16f;
        const float iconSize = 64f;
        float passiveX = colX + passiveInset;
        float nameX = passiveX;
        Sprite passiveIcon = UI_SkillBar.GetIcon(page.Stats, SkillSlot.Passive, page.OrbMana);
        if (passiveIcon != null)
        {
            Image plate = _ui.Panel(root, "PassiveIconFrame", passiveX, 160f, iconSize, iconSize, DarkFill, Gunmetal, card: true);
            Image icon = UIKit.CreateImage("PassiveIcon", plate.transform, passiveIcon, Color.white);
            icon.preserveAspect = true;
            Anchor(icon.rectTransform, 3f, 3f, iconSize - 6f, iconSize - 6f);
            icon.transform.SetAsFirstSibling();
            nameX += iconSize + 14f;
        }

        Label(root, UI_SkillBar.GetName(page.Stats, SkillSlot.Passive, page.OrbMana) ?? "—", nameX, 160f, colX + colW - passiveInset - nameX,
            iconSize, 26, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        // 설명 문단은 칸 폭에서 줄이 어색하게 꺾이고 잘려서, "항목 · 값" 줄로 나눠 세 직업을 같은 틀에 맞춘다
        (string Label, string Value)[] passiveRows = PassiveRows(page);
        const float rowStep = 30f;
        float rowY = 234f + (4 - passiveRows.Length) * rowStep * 0.5f;
        float rowW = colW - passiveInset * 2f;
        for (int i = 0; i < passiveRows.Length; i++)
        {
            float y = rowY + i * rowStep;
            _ui.Panel(root, "PassiveRowLine", passiveX, y - 1f, rowW, 1f, new Color(PaperInk.r, PaperInk.g, PaperInk.b, 0.2f), null).raycastTarget = false;
            Label(root, passiveRows[i].Label, passiveX + 2f, y, rowW * 0.62f, rowStep - 2f, 15, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
            Text value = Label(root, passiveRows[i].Value, passiveX + rowW * 0.55f, y, rowW * 0.45f - 2f, rowStep - 2f, 17, ClassInk(classType),
                TextAnchor.MiddleRight, FontStyle.Bold);
            value.resizeTextForBestFit = true;
            value.resizeTextMinSize = 12;
            value.resizeTextMaxSize = 17;
        }
    }

    private void VitalBar(RectTransform root, string label, float current, float maximum, float y, float width, Color fill)
    {
        float ratio = maximum > 0f ? Mathf.Clamp01(current / maximum) : 0f;
        Label(root, label, 12f, y, 100f, 28f, 18, PaperInk, TextAnchor.MiddleLeft, FontStyle.Bold);
        Label(root, $"{current:0} / {maximum:0}", width - 150f, y, 138f, 28f, 18, PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        // 바 테두리는 스킬 칸과 같은 책 금속 틀을 아주 얇게 두른다 (예전 회색 틀은 책 틀과 색이 달랐다)
        _ui.Panel(root, label + "Track", 12f, y + 30f, width - 24f, 18f, DarkFill, Gunmetal, card: true, cardMultiplier: 26f);
        _ui.Panel(root, label + "Fill", 15f, y + 33f, (width - 30f) * ratio, 12f, fill, null);
    }

    // 능력치 한 줄: 이름 · 지금 값 · 강화 단계 (보기 전용)
    private void StatRow(RectTransform root, HeroUpgrades upgrades, ClassType heroClass, HeroUpgrade upgrade,
        string label, float? value, string format, float x, float y, float width, bool reserveRank)
    {
        int rank = upgrades != null ? upgrades.Rank(heroClass, upgrade) : 0;
        float contentWidth = reserveRank ? width - StatValueRightInset + 10f : width;
        float labelWidth = contentWidth * 0.58f;
        float amountWidth = contentWidth - labelWidth - 10f;
        // 레벨업 카드와 같은 능력치 아이콘을 줄 앞에 둔다 (그림이 없으면 글자만)
        float labelX = x + 12f;
        Sprite statIcon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        if (statIcon != null)
        {
            // 밝은 아이콘이 양피지에 묻히지 않게 패시브·스킬 칸처럼 어두운 판 위에 얹는다
            const float iconSize = 38f;
            Image plate = _ui.Panel(root, "StatIconPlate_" + upgrade, x + 8f, y - 2f, iconSize, iconSize, DarkFill, Gunmetal, card: true);   // 왼쪽 페이지 테두리는 직업색 없이 청동
            plate.raycastTarget = false;
            // 방패 그림 전체를 넣으면 이 크기에서는 다섯 개가 똑같아 보인다: 가운데 문양(하트·칼·모래시계…)만 보이게 키워서 자른다
            const float iconZoom = 1.7f;
            RectTransform clip = new GameObject("StatIconClip_" + upgrade, typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            clip.SetParent(plate.transform, false);
            Anchor(clip, 4f, 4f, iconSize - 8f, iconSize - 8f);
            Image statImage = UIKit.CreateImage("StatIcon_" + upgrade, clip, statIcon, Color.white);
            statImage.raycastTarget = false;
            statImage.preserveAspect = true;
            UIKit.Place(statImage.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (iconSize - 8f) * iconZoom);
            labelX += iconSize + 6f;
        }

        Label(root, label, labelX, y, x + labelWidth - labelX, 34f, 18, PaperSubText, TextAnchor.MiddleLeft, FontStyle.Normal);
        Text amount = Label(root, value?.ToString(format) ?? "—", x + labelWidth, y + 3f, amountWidth, 28f, 22,
            PaperInk, TextAnchor.MiddleRight, FontStyle.Bold);
        amount.resizeTextForBestFit = true;
        amount.resizeTextMinSize = 12;
        amount.resizeTextMaxSize = 22;

        if (rank > 0)
        {
            float rankX = x + width - StatControlsWidth - StatButtonInset;
            Label(root, $"{rank}단계", rankX, y, StatControlsWidth, 34f, 14, PaperSubText,
                TextAnchor.MiddleCenter, FontStyle.Bold);
        }
    }
}
