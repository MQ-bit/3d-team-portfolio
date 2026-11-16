using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>직업 카드에 마우스를 올리면 테두리를 밝히고 살짝 키운다.</summary>
    public class ClassCardHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Image _frame;
        private Color _normal;
        private Color _hover;
        private float _scale;

        public void Setup(Image frame, Color normal, Color hover, float scale)
        {
            _frame = frame;
            _normal = normal;
            _hover = hover;
            _scale = scale;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _frame.color = _hover;
            transform.localScale = Vector3.one * _scale;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _frame.color = _normal;
            transform.localScale = Vector3.one;
        }
    }
}
