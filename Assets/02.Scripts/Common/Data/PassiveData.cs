using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 패시브(투지·증오·여세)의 수치. 이름 붙은 수치에 적중당 중첩, 최대 중첩, 중첩당 보너스, 초기화 시간, 발동 간격 등을 넣는다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Passive", fileName = "Passive_")]
    public class PassiveData : ScriptableObject
    {
        [SerializeField] private string _displayName;
        [SerializeField] private Sprite _icon;
        [SerializeField] private ClassType _classType;
        [SerializeField] private StatEntry[] _stats;

        public string DisplayName => _displayName;
        public Sprite Icon => _icon;
        public ClassType ClassType => _classType;

        /// <summary>key의 값(첫 번째 값)을 돌려준다. 없으면 fallback.</summary>
        public float Get(string key, float fallback = 0f)
        {
            if (_stats == null)
            {
                return fallback;
            }

            foreach (StatEntry entry in _stats)
            {
                if (entry.Key == key && entry.Values != null && entry.Values.Length > 0)
                {
                    return entry.Values[0];
                }
            }

            return fallback;
        }
    }
}
