using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

internal sealed class UI_LevelUpReward : MonoBehaviour
{
    internal enum RewardKind
    {
        Stat,
        Skill,
        Trait
    }

    internal readonly struct Option
    {
        public readonly RewardKind Kind;
        public readonly Sprite Icon;
        public readonly string Title;
        public readonly string Change;
        public readonly string Description;

        public Option(RewardKind kind, Sprite icon, string title, string change, string description)
        {
            Kind = kind;
            Icon = icon;
            Title = title;
            Change = change;
            Description = description;
        }
    }

    private sealed class UI_Card
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public Image Trim;
        public UI_ClickTarget Click;
        public Vector2 Position;
        public Option Option;
    }

    private static readonly Vector2 Center = new(0.5f, 0.5f);
    private static readonly Vector2 CardSize = new(300f, 468f);
    private static readonly Color Paper = new(0.74f, 0.66f, 0.53f);
    private static readonly Color PaperInk = new(0.14f, 0.11f, 0.08f);
    private const float EnterSeconds = 0.24f;
    private const float StaggerSeconds = 0.045f;
    private const float ExitSeconds = 0.24f;

    private readonly List<UI_Card> _cards = new();
    private Canvas _canvas;
    private CanvasGroup _group;
    private Sprite _cardSprite;
    private GameObject _body;
    private bool _restoreInput;
    private float _openedAt;
    private float _pickedAt;
    private UI_Card _picked;
    private Color _accent;
    private Action<Option> _onSelected;

    internal bool IsOpen => _canvas != null;

    internal bool Show(string heroName, ClassType heroClass, IReadOnlyList<Option> options, Action<Option> onSelected)
    {
        if (IsOpen || options.Count == 0 || TimeControl.IsPaused || Time.timeScale <= 0f)
        {
            return false;
        }

        UIKit.EnsureEventSystem();
        _cardSprite ??= Resources.Load<Sprite>("UILevelUpCard");
        _accent = heroClass switch
        {
            ClassType.Berserker => new Color(0.88f, 0.51f, 0.40f),
            ClassType.Crossbow => new Color(0.52f, 0.79f, 0.69f),
            _ => new Color(0.74f, 0.62f, 0.89f),
        };

        _canvas = UIKit.CreateCanvas("LevelUpRewardCanvas", transform, 80, out _group);
        _group.alpha = 0f;
        _group.interactable = false;
        Image backdrop = UIKit.CreateImage("Backdrop", _canvas.transform, null, new Color(0.025f, 0.019f, 0.019f, 0.80f));
        UIKit.Stretch(backdrop.rectTransform);
        backdrop.raycastTarget = true;
        TextAt(_canvas.transform, "레벨업 보상", new Vector2(0f, 306f), new Vector2(650f, 68f), 45, UIKit.Theme.Text, FontStyle.Bold);
        TextAt(_canvas.transform, $"{heroName}  ·  보상 하나를 선택하세요", new Vector2(0f, 248f), new Vector2(650f, 38f), 22, _accent, FontStyle.Normal);

        int cardCount = Mathf.Min(3, options.Count);
        for (int index = 0; index < cardCount; index++)
        {
            BuildCard(options[index], new Vector2((index - (cardCount - 1) * 0.5f) * 332f, -34f));
        }

        _body = PartyControl.Controlled;
        _restoreInput = _body != null && _body.TryGetComponent(out PlayerMovement movement) && movement.enabled;
        if (_restoreInput)
        {
            CharacterInput.SetEnabled(_body, false);
        }

        _onSelected = onSelected;
        _openedAt = Time.unscaledTime;
        TimeControl.Set(this, 0f);
        return true;
    }

    private void BuildCard(Option option, Vector2 position)
    {
        Image background = UIKit.CreateImage("RewardCard", _canvas.transform, _cardSprite,
            _cardSprite != null ? Color.white : new Color(0.12f, 0.10f, 0.09f));
        RectTransform root = background.rectTransform;
        UIKit.Place(root, Center, position, CardSize);
        background.raycastTarget = true;
        CanvasGroup group = background.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        UI_ClickTarget click = background.gameObject.AddComponent<UI_ClickTarget>();
        Image trim = UIKit.CreateImage("AccentLine", root, null, _accent);
        UIKit.Place(trim.rectTransform, Center, new Vector2(0f, 167f), new Vector2(224f, 2f));
        string category = option.Kind switch
        {
            RewardKind.Stat => "능력치 증가",
            RewardKind.Skill => "스킬 레벨업",
            _ => "특성 획득",
        };
        TextAt(root, category, new Vector2(0f, 186f), new Vector2(248f, 30f), 19, _accent, FontStyle.Bold);

        if (option.Icon != null)
        {
            Image icon = UIKit.CreateImage("RewardIcon", root, option.Icon, Color.white);
            icon.preserveAspect = true;
            UIKit.Place(icon.rectTransform, Center, new Vector2(0f, 100f), new Vector2(88f, 88f));
        }
        else
        {
            TextAt(root, "+", new Vector2(0f, 100f), new Vector2(88f, 88f), 65, _accent, FontStyle.Bold);
        }

        TextAt(root, option.Title, new Vector2(0f, 25f), new Vector2(254f, 46f), 24, UIKit.Theme.Text, FontStyle.Bold);
        Image paper = UIKit.CreateImage("Paper", root, null, Paper);
        UIKit.Place(paper.rectTransform, Center, new Vector2(0f, -101f), new Vector2(248f, 168f));
        TextAt(root, option.Change, new Vector2(0f, -53f), new Vector2(224f, 44f), 22, PaperInk, FontStyle.Bold);
        TextAt(root, option.Description, new Vector2(0f, -125f), new Vector2(212f, 88f), 17, PaperInk, FontStyle.Normal);
        TextAt(root, "선택", new Vector2(0f, -204f), new Vector2(194f, 28f), 17, UIKit.Theme.Text, FontStyle.Bold);

        var card = new UI_Card { Root = root, Group = group, Click = click, Trim = trim, Position = position, Option = option };
        _cards.Add(card);
        click.Clicked += () =>
        {
            if (_picked == null && _group.interactable)
            {
                _picked = card;
                _pickedAt = Time.unscaledTime;
                _group.interactable = false;
            }
        };
    }

    private static void TextAt(Transform parent, string content, Vector2 position, Vector2 size, int fontSize, Color color, FontStyle style)
    {
        Text text = UIKit.CreateText("Label", parent, content, fontSize, color, style);
        UIKit.Place(text.rectTransform, Center, position, size);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = Mathf.Max(13, fontSize - 6);
        text.resizeTextMaxSize = fontSize;
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        float now = Time.unscaledTime;
        if (_picked != null)
        {
            float exit = Mathf.Clamp01((now - _pickedAt) / ExitSeconds);
            foreach (UI_Card card in _cards)
            {
                bool selected = card == _picked;
                card.Group.alpha = selected ? 1f : 1f - exit;
                card.Root.localScale = Vector3.one * (selected ? 1f + Mathf.Sin(exit * Mathf.PI) * 0.055f : 1f);
                card.Trim.color = selected ? UIKit.Theme.Accent : _accent;
            }

            if (exit >= 1f)
            {
                Option option = _picked.Option;
                Action<Option> onSelected = _onSelected;
                Close();
                onSelected?.Invoke(option);
            }

            return;
        }

        float age = now - _openedAt;
        _group.alpha = Mathf.Clamp01(age / EnterSeconds);
        _group.interactable = age >= EnterSeconds + (_cards.Count - 1) * StaggerSeconds;
        for (int i = 0; i < _cards.Count; i++)
        {
            UI_Card card = _cards[i];
            float t = Mathf.Clamp01((age - i * StaggerSeconds) / EnterSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            card.Group.alpha = eased;
            card.Root.anchoredPosition = card.Position + Vector2.down * (28f * (1f - eased));
            card.Root.localScale = Vector3.one * (_group.interactable && card.Click.IsHovered ? 1.025f : 1f);
            card.Trim.color = _group.interactable && card.Click.IsHovered ? UIKit.Theme.Accent : _accent;
        }
    }

    private void OnDisable() => Close();

    private void Close()
    {
        if (IsOpen)
        {
            _canvas.gameObject.SetActive(false);
            Destroy(_canvas.gameObject);
            _canvas = null;
        }

        TimeControl.Release(this);
        if (_restoreInput && _body != null)
        {
            CharacterInput.SetEnabled(_body, true);
        }

        _restoreInput = false;
        _body = null;
        _onSelected = null;
        _picked = null;
        _cards.Clear();
    }
}
