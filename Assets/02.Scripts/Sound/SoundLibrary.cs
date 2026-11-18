using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 소리 목록. 이름표(SoundId)마다 큐 하나와, 필요하면 직업별 큐를 둔다. 매니저는 이 에셋 하나만 참조한다.
    /// 직업별 큐가 비어 있으면 공통 큐를 쓴다. 에디터 메뉴 BoneBreaker/Sound에서 빈 소리를 점검한다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Sound Library", fileName = "SoundLibrary")]
    public sealed class SoundLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public SoundId Id;
            public SoundCue Cue;

            [Tooltip("직업별 소리가 따로 있을 때만 (비우면 공통 큐)")]
            public SoundCue Berserker;
            public SoundCue Crossbow;
            public SoundCue Mage;
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        private Dictionary<SoundId, Entry> _lookup;

        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>이름표의 큐. classType이 있으면 직업별 큐를 먼저 본다. 없으면 null.</summary>
        public SoundCue Find(SoundId id, ClassType? classType)
        {
            if (_lookup == null)
            {
                BuildLookup();
            }

            if (!_lookup.TryGetValue(id, out Entry entry))
            {
                return null;
            }

            if (classType.HasValue)
            {
                SoundCue byClass = classType.Value switch
                {
                    ClassType.Berserker => entry.Berserker,
                    ClassType.Crossbow => entry.Crossbow,
                    ClassType.Mage => entry.Mage,
                    _ => null
                };

                if (byClass != null && byClass.HasClip)
                {
                    return byClass;
                }
            }

            return entry.Cue;
        }

        private void BuildLookup()
        {
            _lookup = new Dictionary<SoundId, Entry>();
            foreach (Entry entry in _entries)
            {
                if (entry != null && entry.Id != SoundId.None)
                {
                    _lookup[entry.Id] = entry;
                }
            }
        }

        private void OnValidate()
        {
            _lookup = null;
        }

#if UNITY_EDITOR
        /// <summary>에디터 생성기만 쓴다. 이미 있는 이름표는 건드리지 않는다.</summary>
        public Entry EditorGetOrAdd(SoundId id)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Id == id)
                {
                    return entry;
                }
            }

            var added = new Entry { Id = id };
            _entries.Add(added);
            _lookup = null;
            return added;
        }
#endif
    }
}
