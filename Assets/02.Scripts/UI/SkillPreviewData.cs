using BoneBreaker;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// 스킬 시전 미리보기 영상 (11/28 송재현). 직업 선택 설명 판에서 스킬 아이콘에 마우스를 올리면 그 칸의 짧은 영상을 반복 재생한다.
/// 직업·칸마다 영상 하나. 비워 두면 영상 없이 이름·설명만 보인다. 영상은 소리 없이 재생한다 (짧게, 16:9 권장).
/// </summary>
[CreateAssetMenu(fileName = "SkillPreviews", menuName = "BoneBreaker/UI/Skill Previews")]
public class SkillPreviewData : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        public ClassType Class;
        public SkillSlot Slot;
        [Tooltip("짧은 시전 영상 (반복 재생, 소리 없음)")]
        public VideoClip Clip;
    }

    [SerializeField] private Entry[] _entries = System.Array.Empty<Entry>();

    /// <summary>그 직업·칸의 영상. 없으면 null.</summary>
    public VideoClip Get(ClassType classType, SkillSlot slot)
    {
        foreach (Entry entry in _entries)
        {
            if (entry.Class == classType && entry.Slot == slot)
            {
                return entry.Clip;
            }
        }

        return null;
    }
}
