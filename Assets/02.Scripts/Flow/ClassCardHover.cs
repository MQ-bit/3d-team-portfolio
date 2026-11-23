using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 카드 하나의 움직임 (11/23 다듬음). 모두 실제 시간으로 부드럽게 따라간다.
    /// - 처음: 순서대로 아래에서 떠오르며 나타난다 (delay).
    /// - 마우스를 올리면: 위로 살짝 뜨고 커지며 테두리가 강조색, 뒤 빛이 켜진다.
    /// - 고르면: 고른 카드는 더 커지고 빛나며, 나머지는 어두워진다.
    /// 값은 모두 연출 값이다.
    /// </summary>
    public class ClassCardHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const float EnterSeconds = 0.35f;
        private const float EnterRise = 60f;
        private const float HoverLift = 14f;
        private const float SelectedScale = 1.1f;
        private const float DimmedAlpha = 0.35f;
        private const float Follow = 14f;   // 목표값을 따라가는 빠르기

        private RectTransform _rect;
        private CanvasGroup _group;
        private Image _frame;
        private Image _glow;
        private Color _normal;
        private Color _hover;
        private float _hoverScale;
        private Vector2 _home;
        private float _appearAt;
        private bool _pointer;
        private float _hoverAmount;

        /// <summary>키보드로 고를 때도 같은 강조를 보이게 밖에서 켠다.</summary>
        public bool Highlight { get; set; }

        /// <summary>0 = 아직 아무것도 안 고름, 1 = 이 카드를 고름, -1 = 다른 카드를 고름.</summary>
        public int Choice { get; set; }

        public void Setup(Image frame, Image glow, Color normal, Color hover, float scale, float delay)
        {
            _rect = (RectTransform)transform;
            _group = gameObject.AddComponent<CanvasGroup>();
            _frame = frame;
            _glow = glow;
            _normal = normal;
            _hover = hover;
            _hoverScale = scale;
            _home = _rect.anchoredPosition;
            _appearAt = Time.unscaledTime + delay;
            _group.alpha = 0f;
        }

        public void OnPointerEnter(PointerEventData eventData) => _pointer = true;

        public void OnPointerExit(PointerEventData eventData) => _pointer = false;

        private void Update()
        {
            if (_rect == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            float enter = Mathf.Clamp01((Time.unscaledTime - _appearAt) / EnterSeconds);
            float ease = 1f - (1f - enter) * (1f - enter);

            bool lit = Choice == 0 ? _pointer || Highlight : Choice > 0;
            _hoverAmount = Mathf.MoveTowards(_hoverAmount, lit ? 1f : 0f, dt * Follow * 0.5f);

            float scale = Choice > 0 ? SelectedScale : Mathf.Lerp(1f, _hoverScale, _hoverAmount);
            _rect.localScale = Vector3.Lerp(_rect.localScale, Vector3.one * scale, dt * Follow);
            _rect.anchoredPosition = _home + Vector2.up * (HoverLift * _hoverAmount - EnterRise * (1f - ease));

            float alpha = Choice < 0 ? DimmedAlpha : 1f;
            _group.alpha = Mathf.Min(ease, Mathf.Lerp(_group.alpha, alpha, dt * Follow));

            if (_frame != null)
            {
                _frame.color = Color.Lerp(_normal, _hover, _hoverAmount);
            }

            if (_glow != null)
            {
                Color c = _glow.color;
                c.a = 0.7f * _hoverAmount;
                _glow.color = c;
            }
        }
    }
}
