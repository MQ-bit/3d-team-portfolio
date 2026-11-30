using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 켜진 특성의 효과를 적용한다. 캐릭터마다 하나.
    /// 특성 구매 화면(ITraitBook)이 없어도 인스펙터의 _debugTraits에 에셋을 넣으면 시작할 때 켜진다.
    /// </summary>
    public class TraitRunner : MonoBehaviour, ITraitRunner, IProcTimers
    {
        private static readonly TraitData[] NoTraits = new TraitData[0];

        [Tooltip("디버그용: 시작할 때 켜 둘 특성. 특성 구매 화면이 생기기 전에 효과를 확인하는 데 쓴다.")]
        [SerializeField] private TraitData[] _debugTraits;

        private readonly List<TraitData> _active = new List<TraitData>();
        private readonly Dictionary<TraitData, IDisposable> _bindings = new Dictionary<TraitData, IDisposable>();
        private readonly Dictionary<SkillSlot, TraitData[]> _bySlot = new Dictionary<SkillSlot, TraitData[]>();
        private readonly Dictionary<TraitData, float> _lastProc = new Dictionary<TraitData, float>();
        private StatSnapshot _stats = StatSnapshot.Empty;

        public StatSnapshot Stats => _stats;

        public event Action Changed;

        private void Start()
        {
            if (_debugTraits == null)
            {
                return;
            }

            foreach (TraitData trait in _debugTraits)
            {
                Activate(trait);
            }
        }

        private void OnDestroy()
        {
            foreach (IDisposable binding in _bindings.Values)
            {
                binding.Dispose();
            }

            _bindings.Clear();
        }

        public IReadOnlyList<TraitData> GetActiveTraits(SkillSlot slot)
        {
            return _bySlot.TryGetValue(slot, out TraitData[] traits) ? traits : NoTraits;
        }

        public void Activate(TraitData trait)
        {
            if (trait == null || _active.Contains(trait))
            {
                return;
            }

            _active.Add(trait);
            Bind(trait);
            Rebuild();
        }

        public void Deactivate(TraitData trait)
        {
            if (trait == null || !_active.Remove(trait))
            {
                return;
            }

            if (_bindings.TryGetValue(trait, out IDisposable binding))
            {
                binding.Dispose();
                _bindings.Remove(trait);
            }

            Rebuild();
        }

        /// <summary>간격이 지났으면 true를 돌려주고 타이머를 다시 시작한다. 선택지를 바꿔도 타이머는 유지된다.</summary>
        public bool TryProc(TraitData trait, float interval)
        {
            if (_lastProc.TryGetValue(trait, out float last) && Time.time - last < interval)
            {
                return false;
            }

            _lastProc[trait] = Time.time;
            return true;
        }

#if UNITY_EDITOR
        public bool TryGetLastProcTime(TraitData trait, out float time)
        {
            return _lastProc.TryGetValue(trait, out time);
        }
#endif

        private void Bind(TraitData trait)
        {
            if (trait.Behaviour == null)
            {
                return;
            }

            var host = new TraitHost(gameObject, trait, GetComponent<ICombatEvents>(), GetComponent<IHealth>(),
                                     GetComponent<ISkillCooldowns>(), GetComponent<IStatusReceiver>(), this);
            IDisposable binding = trait.Behaviour.Bind(host);
            if (binding != null)
            {
                _bindings[trait] = binding;
            }
        }

        private void Rebuild()
        {
            _stats = new StatSnapshot(_active);

            _bySlot.Clear();
            var grouped = new Dictionary<SkillSlot, List<TraitData>>();
            foreach (TraitData trait in _active)
            {
                if (!grouped.TryGetValue(trait.Slot, out List<TraitData> list))
                {
                    list = new List<TraitData>();
                    grouped.Add(trait.Slot, list);
                }

                list.Add(trait);
            }

            foreach (KeyValuePair<SkillSlot, List<TraitData>> pair in grouped)
            {
                _bySlot[pair.Key] = pair.Value.ToArray();
            }

            Changed?.Invoke();
        }
    }
}
