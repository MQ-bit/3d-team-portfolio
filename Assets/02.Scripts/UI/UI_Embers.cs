using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 화면 바닥에서 천천히 올라가는 불티 (작은 둥근 빛). 타이틀·직업 선택처럼 코드로 만드는 화면의 배경 연출.
    /// Create로 부모 영역을 꽉 채우는 층을 만들고, 그 안에서 불티가 위로 올라가다 바닥에서 다시 나온다. 실제 시간으로 돈다.
    /// 수치는 모두 연출 값이다.
    /// </summary>
    public class UI_Embers : MonoBehaviour
    {
        private static readonly Vector2 SizeRange = new Vector2(8f, 18f);    // px (최소, 최대)
        private static readonly Vector2 SpeedRange = new Vector2(18f, 46f);  // px/초 (최소, 최대)
        private const float SwayWidth = 6f;
        private const float SwaySpeed = 0.8f;

        private readonly List<(RectTransform rect, float speed, float sway)> _embers = new List<(RectTransform, float, float)>();
        private RectTransform _area;

        /// <summary>parent를 꽉 채우는 불티 층. 만든 순서대로 그려지니 배경 다음, 글자 전에 부른다.</summary>
        public static UI_Embers Create(Transform parent, int count)
        {
            var go = new GameObject("Embers", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var area = (RectTransform)go.transform;
            UIKit.Stretch(area);
            UI_Embers embers = go.AddComponent<UI_Embers>();
            embers._area = area;
            for (int i = 0; i < count; i++)
            {
                float size = Random.Range(SizeRange.x, SizeRange.y);
                Image ember = UIKit.CreateImage("Ember", area, UIKit.SoftGlow, new Color(1f, Random.Range(0.45f, 0.7f), 0.2f, Random.Range(0.25f, 0.6f)));
                UIKit.Place(ember.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(Random.Range(-960f, 960f), Random.Range(-560f, 560f)), new Vector2(size, size));
                embers._embers.Add((ember.rectTransform, Random.Range(SpeedRange.x, SpeedRange.y), Random.Range(0f, 10f)));
            }

            return embers;
        }

        private void Update()
        {
            Rect area = _area.rect;
            float dt = Time.unscaledDeltaTime;
            foreach ((RectTransform rect, float speed, float sway) in _embers)
            {
                Vector2 p = rect.anchoredPosition;
                p.y += speed * dt;
                p.x += Mathf.Sin(Time.unscaledTime * SwaySpeed + sway) * SwayWidth * dt;
                if (p.y > area.height * 0.5f + 20f)
                {
                    p = new Vector2(Random.Range(-area.width * 0.5f, area.width * 0.5f), -area.height * 0.5f - 20f);
                }

                rect.anchoredPosition = p;
            }
        }
    }
}
