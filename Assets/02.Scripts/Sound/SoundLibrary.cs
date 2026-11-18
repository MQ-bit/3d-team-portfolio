using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 소리 목록. 06.ScriptableObjects/Sound 아래의 큐 에셋을 에디터가 자동으로 모아 둔다 (SoundLibraryBuilder). 사람이 고치지 않는다.
    /// 머지 충돌이 나면 아무 쪽이나 받고 메뉴 BoneBreaker/Sound/소리 목록 다시 만들기를 누르면 된다.
    /// 이름표 = 큐 이름에서 SFX_를 뗀 것. 이름 끝이 _Berserker·_Crossbow·_Mage면 그 직업용 큐다 (없으면 공통 큐를 쓴다).
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Sound Library", fileName = "SoundLibrary")]
    public sealed class SoundLibrary : ScriptableObject
    {
        private const string SfxPrefix = "SFX_";

        private sealed class Entry
        {
            public SoundCue Cue;
            public SoundCue Berserker;
            public SoundCue Crossbow;
            public SoundCue Mage;
        }

        [SerializeField] private List<SoundCue> _cues = new List<SoundCue>();

        private Dictionary<string, Entry> _lookup;

        public IReadOnlyList<SoundCue> Cues => _cues;

        /// <summary>이름표의 큐. classType이 있으면 직업별 큐를 먼저 본다. 없으면 null.</summary>
        public SoundCue Find(string id, ClassType? classType)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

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

        /// <summary>큐 이름 → 이름표와 직업. 직업별 큐가 아니면 classType은 null.</summary>
        public static string ParseKey(string cueName, out ClassType? classType)
        {
            string key = cueName.StartsWith(SfxPrefix) ? cueName.Substring(SfxPrefix.Length) : cueName;
            classType = null;
            foreach (ClassType type in new[] { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage })
            {
                string suffix = "_" + type;
                if (key.EndsWith(suffix))
                {
                    classType = type;
                    return key.Substring(0, key.Length - suffix.Length);
                }
            }

            return key;
        }

        private void BuildLookup()
        {
            _lookup = new Dictionary<string, Entry>();
            foreach (SoundCue cue in _cues)
            {
                if (cue == null)
                {
                    continue;
                }

                string key = ParseKey(cue.name, out ClassType? classType);
                if (!_lookup.TryGetValue(key, out Entry entry))
                {
                    entry = new Entry();
                    _lookup.Add(key, entry);
                }

                switch (classType)
                {
                    case ClassType.Berserker:
                        entry.Berserker = cue;
                        break;
                    case ClassType.Crossbow:
                        entry.Crossbow = cue;
                        break;
                    case ClassType.Mage:
                        entry.Mage = cue;
                        break;
                    default:
                        entry.Cue = cue;
                        break;
                }
            }
        }

        private void OnValidate()
        {
            _lookup = null;
        }

#if UNITY_EDITOR
        /// <summary>SoundLibraryBuilder만 쓴다.</summary>
        public void EditorSetCues(List<SoundCue> cues)
        {
            _cues = cues;
            _lookup = null;
        }
#endif
    }
}
