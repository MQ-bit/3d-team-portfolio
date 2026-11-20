using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 아이콘 목록 (특성 구매 팝업 UI_TraitBar가 읽는다). 특성마다 아이콘 하나.
/// 목록에 없는 특성은 그 스킬의 아이콘에 단계 표시(기본·A·B·궁극기 별)를 얹어 보여 준다.
/// shortcut: 아이콘은 TraitData에 두는 것이 맞지만 공용 SO(Common/Data)라 팀 요청 전까지 여기에 둔다.
/// TraitData에 아이콘 칸이 생기면 이 목록을 옮기고 지운다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/UI/Trait Icon Set", fileName = "TraitIconSet")]
public class TraitIconSet : ScriptableObject
{
    [Serializable]
    private struct Entry
    {
        public TraitData Trait;
        public Sprite Icon;
    }

    [SerializeField] private Entry[] _entries;

    /// <summary>등록된 아이콘. 없으면 null.</summary>
    public Sprite Get(TraitData trait)
    {
        if (trait == null || _entries == null)
        {
            return null;
        }

        foreach (Entry entry in _entries)
        {
            if (entry.Trait == trait)
            {
                return entry.Icon;
            }
        }

        return null;
    }
}
