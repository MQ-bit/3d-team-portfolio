using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

namespace BoneBreaker
{
    /// <summary>마우스가 들어오고 나갈 때 알린다 (직업 선택 설명 판·스킬 아이콘).</summary>
    public sealed class PointerRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action Entered;
        public Action Exited;

        public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke();

        public void OnPointerExit(PointerEventData eventData) => Exited?.Invoke();

        private void OnDisable() => Exited?.Invoke();
    }

    /// <summary>
    /// 직업 선택 설명 판의 스킬 아이콘 줄 (11/28 송재현). 그 직업의 일곱 칸(좌클릭·우클릭·Space·Q·E·R·패시브) 아이콘을 키 이름과 함께 늘어놓고,
    /// 아이콘에 마우스를 올리면 그 위에 미리보기 판을 띄운다: 짧은 시전 영상(SkillPreviewData, 반복·소리 없음) + 이름·키·한 줄 설명.
    /// 영상이 없는 칸은 이름·설명만 보인다. 아이콘·이름은 GameConfig의 직업 데이터, 설명은 캐릭터 책과 같은 문장(UI_CharacterBook.Summary)을 쓴다.
    /// 배치·크기는 연출 값이다 (기준 해상도 1920×1080).
    /// </summary>
    public sealed class ClassSkillPreview : MonoBehaviour
    {
        private const float IconSize = 72f;   // 설명 판을 낮춘 만큼 줄인다 (아래에 스킬 이름·키 두 줄)
        private const float IconGap = 22f;
        private const float KeyHeight = 44f;   // 아이콘 아래 글자 두 줄 자리 (스킬 이름 + 키)
        private const float PopupWidth = 520f;
        private const float PopupPad = 24f;       // 돌 테두리(약 14) 안쪽 여백까지
        private const float VideoHeight = (PopupWidth - PopupPad * 2f) * 9f / 16f;   // 16:9
        private const float PopupFrameMultiplier = 7f;   // 카드 돌 테두리(뼈 없는 HUD_KeyFrame, 9-slice 96) ÷ 7 ≈ 14px
        private const float VideoFrameMultiplier = 16f;  // 영상 둘레 얇은 돌 액자(HUD_PlateFrame) ÷ 16 = 6px
        private const float PopupGap = 16f;
        private static readonly Color PopupFill = new(0.06f, 0.05f, 0.05f, 0.95f);
        private static readonly Color PopupBorder = new(0.62f, 0.55f, 0.45f, 0.9f);

        private static readonly SkillSlot[] Slots =
        {
            SkillSlot.Basic, SkillSlot.Heavy, SkillSlot.Dodge, SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive,
        };

        private GameConfig _config;
        private SkillPreviewData _previews;
        private ClassType _class;
        private readonly RectTransform[] _cells = new RectTransform[Slots.Length];
        private readonly Image[] _icons = new Image[Slots.Length];
        private readonly Text[] _names = new Text[Slots.Length];
        private RectTransform _popup;
        private RawImage _video;
        private Text _popupText;
        private VideoPlayer _player;
        private RenderTexture _texture;
        private int _hovered = -1;
        // 미리보기를 보고 있는 칸 강조: 테두리가 금색으로 물들고 살짝 커지며 뒤에 옅은 빛이 퍼진다 (부드럽게 들어오고 빠진다)
        private const int NameMinFontSize = 12;      // 칸 아래 스킬 이름이 줄어들 수 있는 가장 작은 글자
        private const float HighlightSpeed = 8f;      // 초당 변화량 (0→1 약 0.12초)
        private const float HighlightScale = 1.08f;
        private const float HighlightGlowAlpha = 0.35f;
        private readonly float[] _highlight = new float[Slots.Length];
        private readonly Image[] _glows = new Image[Slots.Length];

        /// <summary>아이콘 줄 전체 폭.</summary>
        public static float RowWidth => Slots.Length * IconSize + (Slots.Length - 1) * IconGap;

        /// <summary>row 가운데에 아이콘 줄을, popupRoot(화면 캔버스) 아래에 미리보기 판을 만든다.</summary>
        public void Build(RectTransform row, RectTransform popupRoot, GameConfig config, SkillPreviewData previews)
        {
            _config = config;
            _previews = previews;
            UIThemeData theme = UIKit.Theme;
            float x = -RowWidth * 0.5f + IconSize * 0.5f;
            for (int i = 0; i < Slots.Length; i++)
            {
                Image frame = UIKit.CreateSlot("Skill_" + Slots[i], row, new Vector2(x + i * (IconSize + IconGap), KeyHeight * 0.5f), new Vector2(IconSize, IconSize));
                frame.raycastTarget = true;
                _cells[i] = frame.rectTransform;
                // 칸 뒤 빛 (칸보다 먼저 그려지게 칸 바로 앞 순서에 둔다)
                _glows[i] = UIKit.CreateImage("Glow", row, UIKit.SoftGlow, Color.clear);
                UIKit.Place(_glows[i].rectTransform, new Vector2(0.5f, 0.5f), frame.rectTransform.anchoredPosition, Vector2.one * IconSize * 1.9f);
                _glows[i].transform.SetSiblingIndex(frame.transform.GetSiblingIndex());
                _icons[i] = UIKit.CreateImage("Icon", frame.rectTransform, null, Color.white);
                _icons[i].preserveAspect = true;
                UIKit.Stretch(_icons[i].rectTransform, 8f);

                // 아이콘 아래: 스킬 이름(Show에서 채운다) → 키
                _names[i] = UIKit.CreateText("Name", frame.rectTransform, string.Empty, theme.SmallSize - 4, theme.Text, FontStyle.Bold);
                UIKit.Place(_names[i].rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -13f), new Vector2(IconSize + IconGap - 4f, 24f));
                // 긴 이름(복수의 화살비 등)은 옆 칸과 겹치지 않게 칸 폭에 맞춰 글자를 줄인다
                _names[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                _names[i].verticalOverflow = VerticalWrapMode.Truncate;
                _names[i].resizeTextForBestFit = true;
                _names[i].resizeTextMinSize = NameMinFontSize;
                _names[i].resizeTextMaxSize = theme.SmallSize - 4;
                Text key = UIKit.CreateText("Key", frame.rectTransform, UI_SkillSlot.KeyName(Slots[i]), theme.SmallSize - 7, theme.SubText);
                UIKit.Place(key.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -34f), new Vector2(IconSize + IconGap, 20f));

                int index = i;
                PointerRelay relay = frame.gameObject.AddComponent<PointerRelay>();
                relay.Entered = () => ShowPopup(index);
                relay.Exited = () => HidePopup(index);
            }

            BuildPopup(popupRoot);
        }

        /// <summary>그 직업의 아이콘으로 바꾼다. 떠 있던 미리보기는 닫는다.</summary>
        public void Show(ClassType classType)
        {
            _class = classType;
            HidePopup(_hovered);
            ClassStatsData stats = _config != null ? _config.GetClass(classType) : null;
            for (int i = 0; i < Slots.Length; i++)
            {
                Sprite icon = UI_SkillBar.GetIcon(stats, Slots[i], null);
                if (icon == null && Slots[i] == SkillSlot.Passive && classType == ClassType.Mage)
                {
                    icon = UI_SkillSlot.MagicSystemIcon;   // 메이지 패시브(마법 시스템)는 HUD·책과 같은 그림
                }

                _icons[i].sprite = icon;
                _icons[i].enabled = icon != null;
                _names[i].text = UI_SkillBar.GetName(stats, Slots[i], null) ?? string.Empty;
            }
        }

        /// <summary>칸 아래 스킬 이름을 바꾼다 (메이지 패시브처럼 직업 데이터에 이름이 없는 칸).</summary>
        public void SetName(SkillSlot slot, string name)
        {
            int index = System.Array.IndexOf(Slots, slot);
            if (index >= 0 && name != null)
            {
                _names[index].text = name;
            }
        }

        public void HidePopup() => HidePopup(_hovered);

        private void Update()
        {
            Color accent = UIKit.Theme.Accent;
            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i] == null)
                {
                    continue;
                }

                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _hovered ? 1f : 0f, HighlightSpeed * Time.unscaledDeltaTime);
                float h = Mathf.SmoothStep(0f, 1f, _highlight[i]);
                _cells[i].localScale = Vector3.one * Mathf.Lerp(1f, HighlightScale, h);
                if (_cells[i].TryGetComponent(out Image frame))
                {
                    frame.color = Color.Lerp(Color.white, accent, h);
                }

                _glows[i].color = new Color(accent.r, accent.g, accent.b, HighlightGlowAlpha * h);
            }
        }

        private void ShowPopup(int index)
        {
            if (_popup == null)
            {
                return;
            }

            _hovered = index;
            SkillSlot slot = Slots[index];
            ClassStatsData stats = _config != null ? _config.GetClass(_class) : null;
            string name = UI_SkillBar.GetName(stats, slot, null);
            string summary = UI_CharacterBook.Summary(_class, slot);
            string text = $"<b><size={UIKit.Theme.SmallSize}>{name ?? UI_SkillSlot.KeyName(slot)}</size></b>  <color=#B8AC98>{UI_SkillSlot.KeyName(slot)}</color>";
            if (!string.IsNullOrEmpty(summary))
            {
                text += "\n" + summary;
            }

            _popupText.text = text;

            // 영상이 있으면 위에 반복 재생한다
            VideoClip clip = _previews != null ? _previews.Get(_class, slot) : null;
            bool hasVideo = clip != null;
            _video.gameObject.SetActive(hasVideo);
            if (!hasVideo)
            {
                _player.Stop();
            }

            float textHeight = _popupText.preferredHeight + 24f;
            float videoBlock = hasVideo ? VideoHeight + PopupPad : 0f;
            _popup.sizeDelta = new Vector2(PopupWidth, videoBlock + textHeight + PopupPad + 6f);
            RectTransform textRect = _popupText.rectTransform;
            textRect.offsetMin = new Vector2(PopupPad, PopupPad);
            textRect.offsetMax = new Vector2(-PopupPad, -videoBlock - PopupPad + 8f);

            // 아이콘 위 가운데, 높이는 설명 판(아이콘 줄을 담은 판) 윗변보다 위로 띄워 판과 겹치지 않게. 화면 밖으로 나가지 않게 좌우를 자른다
            var parent = (RectTransform)_popup.parent;
            Vector3[] corners = new Vector3[4];
            _cells[index].GetWorldCorners(corners);
            Vector2 top = parent.InverseTransformPoint((corners[1] + corners[2]) * 0.5f);
            if (_cells[index].parent != null && _cells[index].parent.parent is RectTransform panel)
            {
                panel.GetWorldCorners(corners);
                top.y = Mathf.Max(top.y, parent.InverseTransformPoint(corners[1]).y);
            }
            Rect bounds = parent.rect;
            float half = PopupWidth * 0.5f + 12f;
            top.x = Mathf.Clamp(top.x, bounds.xMin + half, bounds.xMax - half);
            _popup.anchoredPosition = top + new Vector2(0f, PopupGap);
            _popup.SetAsLastSibling();
            _popup.gameObject.SetActive(true);

            // 판을 켠 뒤에 재생한다 (꺼진 오브젝트의 VideoPlayer는 재생 요청을 무시한다)
            if (hasVideo)
            {
                if (_player.clip != clip)
                {
                    ClearTexture();   // 앞 영상의 마지막 장면이 잠깐 보이지 않게
                    _player.clip = clip;
                }

                _player.Play();
            }
        }

        private void HidePopup(int index)
        {
            if (index < 0 || index != _hovered)
            {
                return;
            }

            _hovered = -1;
            if (_popup != null)
            {
                _popup.gameObject.SetActive(false);
            }

            if (_player != null)
            {
                _player.Stop();
            }
        }

        private void ClearTexture()
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _texture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previous;
        }

        // 어두운 판 + 얇은 테두리, 위에 영상, 아래에 글
        private void BuildPopup(RectTransform root)
        {
            // 테두리: 버튼·결과 칸과 같은 질감 있는 카드 돌 테두리 (뼈 없는 버전). 그림이 없으면 예전 얇은 선
            Sprite stone = Resources.Load<Sprite>("HUD_KeyFrame");
            Image border = UIKit.CreateImage("SkillPreview", root, stone, stone != null ? Color.white : PopupBorder);
            if (stone != null)
            {
                border.type = Image.Type.Sliced;
                border.pixelsPerUnitMultiplier = PopupFrameMultiplier;
            }

            border.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            _popup = border.rectTransform;
            _popup.anchorMin = _popup.anchorMax = new Vector2(0.5f, 0.5f);
            _popup.pivot = new Vector2(0.5f, 0f);
            _popup.sizeDelta = new Vector2(PopupWidth, 120f);   // 폭을 먼저 정해 글 높이를 바로 잴 수 있게
            Image fill = UIKit.CreateImage("Fill", _popup, null, PopupFill);
            UIKit.Stretch(fill.rectTransform, stone != null ? 12f : 2f);   // 돌 띠 안쪽부터

            _texture = new RenderTexture(640, 360, 0) { name = "SkillPreview" };
            var videoGo = new GameObject("Video", typeof(RectTransform), typeof(RawImage));
            videoGo.transform.SetParent(_popup, false);
            _video = videoGo.GetComponent<RawImage>();
            _video.texture = _texture;
            _video.raycastTarget = false;
            RectTransform videoRect = _video.rectTransform;
            videoRect.anchorMin = new Vector2(0f, 1f);
            videoRect.anchorMax = new Vector2(1f, 1f);
            videoRect.pivot = new Vector2(0.5f, 1f);
            videoRect.offsetMin = new Vector2(PopupPad, -PopupPad - VideoHeight);
            videoRect.offsetMax = new Vector2(-PopupPad, -PopupPad);
            // 영상 둘레: 스킬 칸과 같은 얇은 돌 액자 (화면 속 화면처럼)
            Sprite plate = Resources.Load<Sprite>("HUD_PlateFrame");
            if (plate != null)
            {
                Image videoFrame = UIKit.CreateImage("VideoFrame", videoRect, plate, Color.white);
                videoFrame.type = Image.Type.Sliced;
                videoFrame.fillCenter = false;
                videoFrame.pixelsPerUnitMultiplier = VideoFrameMultiplier;
                UIKit.Stretch(videoFrame.rectTransform, -4f);
            }

            _player = _popup.gameObject.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.isLooping = true;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.targetTexture = _texture;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;

            _popupText = UIKit.CreateText("Text", _popup, string.Empty, UIKit.Theme.SmallSize - 4, UIKit.Theme.Text);
            _popupText.alignment = TextAnchor.UpperLeft;
            _popupText.supportRichText = true;
            _popupText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _popupText.verticalOverflow = VerticalWrapMode.Overflow;
            _popupText.raycastTarget = false;
            RectTransform textRect = _popupText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            _popup.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
            }
        }
    }
}
