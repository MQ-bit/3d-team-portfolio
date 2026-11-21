using BoneBreaker;
using UnityEngine;

/// <summary>
/// 동료 스킬 지시 타이밍 힌트. 파티 칸의 동료에게 지금 지시하면 좋을 때 초상화 뒤에 빛이 번지고 둘레에 별빛이 반짝인다.
/// 조건: 동료 스킬(ClassStatsData.CompanionSkillSlot)의 쿨타임이 끝났고, 스킬 범위 안에 적이 GameFeelData.CommandHintEnemyCount 이상 모였다.
/// 조건이 사라지거나, 지시를 받아 동료가 자리를 잡기 시작하면(CompanionSkillUser.IsSettingUp) 멈춘다.
/// UI_Party가 칸마다 붙이고 Bind로 그 칸의 동료를 넘긴다. 빛·별 연출은 UI_StarShine이 그린다 (특성 구매 표시와 같은 연출).
/// </summary>
public class UI_CommandHint : MonoBehaviour
{
    // 범위 반경을 SkillData에서 찾을 때 보는 이름. CompanionSkillUser.AreaKeys와 같게 둔다 (재설계로 스킬마다 이름이 다르다)
    private static readonly string[] AreaKeys = { Stat.Radius, "SplitRadius", "PullRadius", "MaxRadius" };

    // ---- 연출 파라미터
    private const float CheckInterval = 0.25f;

    private GameConfig _config;
    private UI_StarShine _shine;

    private GameObject _companion;
    private ClassStatsData _stats;
    private ISkillCaster _caster;
    private ICommandable _commandable;
    private CompanionSkillUser _skillUser;

    private bool _shouldShine;
    private float _nextCheckTime;

    /// <summary>area: 빛과 별을 두를 영역(체력 링이나 초상화).</summary>
    public void Init(GameConfig config, RectTransform area)
    {
        _config = config;
        _shine = new UI_StarShine(transform, area, UI_StarShine.DefaultGlowColor);
    }

    /// <summary>이 칸에 보여 주는 동료. 없으면 null.</summary>
    public void Bind(GameObject companion, ClassType classType)
    {
        if (_companion == companion)
        {
            return;
        }

        _companion = companion;
        _stats = companion != null && _config != null ? _config.GetClass(classType) : null;
        _caster = null;
        _commandable = null;
        _skillUser = null;
        if (companion != null)
        {
            companion.TryGetComponent(out _caster);
            companion.TryGetComponent(out _commandable);
            companion.TryGetComponent(out _skillUser);
        }

        _shouldShine = false;
        _nextCheckTime = 0f;
    }

    private void OnDisable()
    {
        _shouldShine = false;
        _shine?.Hide();
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now >= _nextCheckTime)
        {
            _nextCheckTime = now + CheckInterval;
            _shouldShine = ShouldShine();
        }

        _shine?.Tick(_shouldShine);
    }

    // ---------------------------------------------------------------- 조건

    private bool ShouldShine()
    {
        if (_companion == null || _stats == null || _caster == null || _config == null || _config.GameFeel == null)
        {
            return false;
        }

        if (_commandable != null && !_commandable.IsAvailable)
        {
            return false;
        }

        // 지시를 받아 자리를 잡는 중이면 이미 지시한 것이다
        if (_skillUser != null && _skillUser.IsSettingUp)
        {
            return false;
        }

        SkillSlot slot = _stats.CompanionSkillSlot;
        if (!_caster.CanCast(slot))
        {
            return false;
        }

        SkillData skill = _stats.GetSkill(slot);
        return CountBestCrowd(skill) >= _config.GameFeel.CommandHintEnemyCount;
    }

    // 동료 사거리 안의 적을 중심 후보로, 스킬 반경 안에 적이 가장 많이 모인 수. 사거리가 없는 스킬(광폭화)은 자기 둘레만 센다.
    // shortcut: 직사각형·직선 범위도 원으로 어림한다 (CompanionSkillUser.FindCrowd와 같은 방식). 적은 동시 25마리 안팎이다.
    private int CountBestCrowd(SkillData skill)
    {
        float range = skill != null ? skill.Get(Stat.Range, 1) : 0f;
        float radius = AreaRadius(skill);
        Vector3 from = _companion.transform.position;
        if (range <= 0f)
        {
            return CombatRegistry.CountNear(from, radius);
        }

        int best = 0;
        float rangeSqr = range * range;
        foreach (ICompanionThreat threat in CombatRegistry.Threats)
        {
            if (!CombatRegistry.IsAlive(threat))
            {
                continue;
            }

            Vector3 position = threat.PingTransform.position;
            if (CombatRegistry.FlatSqr(position - from) > rangeSqr)
            {
                continue;
            }

            best = Mathf.Max(best, CombatRegistry.CountNear(position, radius));
        }

        return best;
    }

    private float AreaRadius(SkillData skill)
    {
        if (skill != null)
        {
            foreach (string key in AreaKeys)
            {
                float value = skill.Get(key, 1);
                if (value > 0f)
                {
                    return value;
                }
            }
        }

        return _config.Companion != null ? _config.Companion.CrowdRadius : 0f;
    }
}
