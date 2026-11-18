using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 처음 플레이할 때 보여 주는 조작 키·화면 안내(UI_Tutorial)의 단계 목록.
/// 단계마다 제목, 설명, 키 모양으로 보여 줄 키, 밝게 남길 HUD 대상, 팝업 위치를 정한다.
/// 이미 본 사람인지는 PlayerPrefs의 SeenKey로 기억한다. 안내 내용을 크게 바꿔 다시 보여 주고 싶으면 키 이름을 바꾼다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Tutorial", fileName = "TutorialData")]
public class TutorialData : ScriptableObject
{
    [Serializable]
    public class Step
    {
        public string Title;
        [TextArea(2, 6)] public string Body;
        [Tooltip("키 모양으로 보여 줄 글자 (예: W, Space, 좌클릭). 없으면 비워 둔다")]
        public string[] Keys;
        [Tooltip("밝게 남기고 테두리를 두를 대상. None이면 화면 전체를 어둡게 하고 팝업만 띄운다")]
        public TutorialTarget Target;
        [Tooltip("대상 기준 팝업 위치. Auto: 대상이 화면 아래쪽이면 위에, 위쪽이면 아래에")]
        public TutorialPlacement Placement;
    }

    [Tooltip("본 적이 있는지 기억하는 PlayerPrefs 키")]
    [SerializeField] private string _seenKey = "Tutorial.Seen";
    [SerializeField] private Step[] _steps;

    public string SeenKey => _seenKey;
    public IReadOnlyList<Step> Steps => _steps;
}

/// <summary>안내 단계에서 밝게 남길 대상. UI_Tutorial이 HUD에서 찾아 화면 영역으로 바꾼다.</summary>
public enum TutorialTarget
{
    None,
    Player,
    Health,
    BoneCounter,
    ExpBar,
    MiniMap,
    Party,
    SkillQER,
    SkillDodge,
    SkillMouse,
}

public enum TutorialPlacement
{
    Auto,
    Center,
    Above,
    Below,
    Left,
    Right,
}
