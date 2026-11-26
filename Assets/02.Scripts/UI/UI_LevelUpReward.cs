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

    private const float EnterSeconds = 0.24f;
    private const float StaggerSeconds = 0.045f;
    private const float ExitSeconds = 0.24f;

    private readonly List<UI_Card> _cards = new();
    private Canvas _canvas;
    private CanvasGroup _group;
    private GameObject _panelPrefab;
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
        _panelPrefab ??= Resources.Load<GameObject>("LevelUpPanel");
        if (_panelPrefab == null)
        {
            Debug.LogError("LevelUpPanel prefab could not be loaded.", this);
            return false;
        }

        _accent = heroClass switch
        {
            ClassType.Berserker => new Color(0.88f, 0.51f, 0.40f),
            ClassType.Crossbow => new Color(0.52f, 0.79f, 0.69f),
            _ => new Color(0.74f, 0.62f, 0.89f),
        };

        _canvas = UIKit.CreateCanvas("LevelUpRewardCanvas", transform, 80, out _group);
        _group.alpha = 0f;
        _group.interactable = false;
        Transform panel = Instantiate(_panelPrefab, _canvas.transform, false).transform;
        Text subtitle = panel.Find("Subtitle").GetComponent<Text>();
        subtitle.text = $"{heroName}  ·  {subtitle.text}";
        subtitle.color = _accent;

        var template = (RectTransform)panel.Find("CardTemplate");
        template.gameObject.SetActive(false);
        Vector2 center = template.anchoredPosition;
        float step = template.rect.width + 32f;
        int cardCount = Mathf.Min(3, options.Count);
        for (int index = 0; index < cardCount; index++)
        {
            float offset = (index - (cardCount - 1) * 0.5f) * step;
            BuildCard(template, options[index], center + Vector2.right * offset);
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

    private void BuildCard(RectTransform template, Option option, Vector2 position)
    {
        RectTransform root = Instantiate(template, template.parent, false);
        root.anchoredPosition = position;
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        UI_ClickTarget click = root.GetComponent<UI_ClickTarget>();
        Image trim = root.Find("AccentLine").GetComponent<Image>();
        trim.color = _accent;

        Text category = root.Find("Category").GetComponent<Text>();
        category.text = option.Kind switch
        {
            RewardKind.Stat => "능력치 증가",
            RewardKind.Skill => "스킬 레벨업",
            _ => "특성 획득",
        };
        category.color = _accent;

        Image icon = root.Find("RewardIcon").GetComponent<Image>();
        icon.sprite = option.Icon;
        icon.gameObject.SetActive(option.Icon != null);
        Text fallback = root.Find("FallbackIcon").GetComponent<Text>();
        fallback.color = _accent;
        fallback.gameObject.SetActive(option.Icon == null);

        root.Find("RewardTitle").GetComponent<Text>().text = option.Title;
        root.Find("Change").GetComponent<Text>().text = option.Change;
        root.Find("Description").GetComponent<Text>().text = option.Description;
        root.gameObject.SetActive(true);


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
