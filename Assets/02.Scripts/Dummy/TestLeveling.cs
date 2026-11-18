using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 테스트 전용 레벨 (ILeveling). 정식 레벨·경험치 시스템(JH23)이 생기기 전에 스킬 해금과 특성 구매를 시험하는 데 쓴다.
/// 시작 레벨까지의 특성 포인트를 LevelTable에서 합쳐 지급하고, SetLevel로 레벨을 올리면 지나간 레벨의 포인트를 모두 준다.
/// 정식 ILeveling이 붙는 캐릭터에는 넣지 않는다.
/// </summary>
public class TestLeveling : MonoBehaviour, ILeveling
{
    [Tooltip("특성 포인트 표(LevelTable)를 읽는다. 비어 있으면 포인트를 주지 않는다")]
    [SerializeField] private GameConfig _config;
    [Tooltip("시작 레벨")]
    [SerializeField, Min(1)] private int _level = 1;

    private int _traitPoints;
    private int _highestLevel;

    public event Action Changed;

    public int Level => _level;

    /// <summary>스킬 포인트는 폐지됐다 (11/13).</summary>
    public int SkillPoints => 0;

    public int TraitPoints => _traitPoints;

    private void Awake()
    {
        _highestLevel = _level;
        _traitPoints = PointsBetween(0, _level);
    }

    /// <summary>레벨을 바꾼다. 올리면 지나간 레벨의 특성 포인트를 모두 준다 (내려도 포인트는 줄지 않는다).</summary>
    public void SetLevel(int level)
    {
        level = Mathf.Max(level, 1);
        if (level == _level)
        {
            return;
        }

        // 한 번 지나간 레벨의 포인트는 다시 주지 않는다 (내렸다 올려도 두 번 받지 않게)
        if (level > _highestLevel)
        {
            _traitPoints += PointsBetween(_highestLevel, level);
            _highestLevel = level;
        }

        _level = level;
        Changed?.Invoke();
    }

    public bool TrySpendSkillPoint()
    {
        return false;
    }

    public bool TrySpendTraitPoints(int cost)
    {
        if (cost < 0 || cost > _traitPoints)
        {
            return false;
        }

        _traitPoints -= cost;
        Changed?.Invoke();
        return true;
    }

    // from 레벨 다음부터 to 레벨까지 받는 특성 포인트
    private int PointsBetween(int from, int to)
    {
        LevelTableData table = _config != null ? _config.LevelTable : null;
        if (table == null)
        {
            return 0;
        }

        int points = 0;
        for (int level = from + 1; level <= Mathf.Min(to, table.MaxLevel); level++)
        {
            points += table.GetEntry(level).TraitPoints;
        }

        return points;
    }
}
