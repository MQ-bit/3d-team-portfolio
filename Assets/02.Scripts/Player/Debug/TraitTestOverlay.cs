#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using BoneBreaker;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용(에디터에서만 동작): Test_PlayerReaction·Test_PlayerCombined에서 직업 특성을 실제 입력으로 확인하게 한다.
/// ReactionTestOverlay가 붙여 준다. 정식 씬에는 두지 않는다. 조종 캐릭터(T)의 직업에 맞춰 다루는 특성·화면이 바뀐다.
/// Y: 훈련용 표적 3개를 조종 캐릭터 앞에 세우거나 치운다 (마우스 좌·우클릭이 실제로 맞는다).
/// U: 그 직업의 특성을 한 번에 켜고 끈다. 구매 규칙은 무시한다.
///   쌍석궁 회피 특성은 오버레이에서 개별 적용과 최근 발동도 확인할 수 있다.
/// F8: 자동 점검. 표적과 특성을 직접 켜고 그 직업의 특성을 차례로 시험해 PASS/FAIL을 화면에 적는다 (끝나면 켜 둔 특성을 원래대로 돌린다).
/// 화면 왼쪽 아래에 그 직업의 상태(광전사: 투지·구르기 충전·우클릭 카운터와 충격파 거리, 쌍석궁: 증오 중첩·이동 배율), 이동 속도,
/// 최근 타격(추가 타격은 따로 표시)과 받은 피해(원래 → 실제), Space를 눌렀을 때의 성공/막힘(이유)이 나온다.
/// 광전사는 우클릭을 하면 사거리(주황)와 충격파 끝(빨강)을 바닥에 선으로 잠깐 그린다.
/// </summary>
public partial class TraitTestOverlay : MonoBehaviour
{
    // 확인용 값 (테스트 도구 값이라 게임 수치가 아니다)
    private const int DummyCount = 3;
    private const float DummyDistance = 2.4f;
    private const float DummyGap = 1.0f;
    private const float DummyHp = 100000f;
    private const int LogLines = 10;
    private const float PanelWidth = 560f;
    private const float CheckWidth = 800f;   // 점검 결과는 줄이 길어 더 넓게 둔다 (아래 칸과 달리 스킬 바와 겹치지 않는다)
    private const float PanelPadding = 20f;
    private const float CrossbowTraitRowHeight = 24f;
    private static readonly string[] MageTraitNames =
    {
        "Trait_MG_Basic_FastBolts", "Trait_MG_Basic_FocusedFire",
        "Trait_MG_Passive_RecoveryAfterKill", "Trait_MG_Passive_RelentlessSpells",
        "Trait_MG_Heavy_WideShockwave", "Trait_MG_Heavy_CounterShot",
        "Trait_MG_Dodge_AmbushShot", "Trait_MG_Dodge_EmergencyEscape"
    };
    private static readonly (string Asset, string Detail)[] CrossbowAttackTraits =
    {
        ("Trait_CB_Basic_LongRangeVolley", "사거리 +15% · 증오 최대 +25%"),
        ("Trait_CB_Basic_HuntersVolley", "평타 발사 간격 12% 감소"),
        ("Trait_CB_Heavy_FreeShot", "적당 증오 +1 · 시전당 최대 +3"),
        ("Trait_CB_Heavy_PunishmentShot", "증오 최대 · 우클릭 쿨타임 가속")
    };
    private const float PeakHoldSeconds = 2f;

    // 직업마다 확인하는 특성. 쌍석궁·메이지 특성을 확인하려면 여기에 직업을 더하고 자동 점검(TraitAutoCheck)에 그 직업의 시험을 붙인다
    private static readonly Dictionary<ClassType, string[]> TraitAssetNames = new Dictionary<ClassType, string[]>
    {
        {
            ClassType.Berserker, new[]
            {
                "Trait_BZ_Passive_NoEscape", "Trait_BZ_Passive_ShotOfFury", "Trait_BZ_Heavy_ShatteredGround",
                "Trait_BZ_Heavy_FuriousBlow", "Trait_BZ_Dodge_ToughAsNails", "Trait_BZ_Dodge_Acrobat"
            }
        },
        {
            ClassType.Crossbow, new[]
            {
                "Trait_CB_Passive_Pursuit", "Trait_CB_Passive_Boiling", "Trait_CB_Dodge_RapidBolt",
                "Trait_CB_Dodge_FinishingShot", "Trait_CB_Basic_LongRangeVolley", "Trait_CB_Basic_HuntersVolley",
                "Trait_CB_Heavy_FreeShot", "Trait_CB_Heavy_PunishmentShot"
            }
        },
        { ClassType.Mage, MageTraitNames }
    };

    // 에셋 검색은 한 번에 수십 ms가 걸려 OnGUI(프레임마다 여러 번)에서 부르면 끊긴다: 직업마다 처음 한 번만 찾아 둔다
    private readonly Dictionary<ClassType, List<TraitData>> _traitsByClass = new Dictionary<ClassType, List<TraitData>>();
    private ClassType _classType = ClassType.Berserker;
    private readonly List<GameObject> _dummies = new List<GameObject>();
    private readonly Dictionary<string, string> _dummyText = new Dictionary<string, string>();
    private readonly List<string> _log = new List<string>();
    private readonly List<string> _checkLines = new List<string>();
    private readonly StringBuilder _text = new StringBuilder();
    private GameObject _bound;
    private ICombatEvents _combat;
    private Health _health;
    private PlayerDodge _dodge;
    private PlayerMovement _movement;
    private Rigidbody _body;
    private string _hudText = "";
    private string _checkText = "";
    private float _hudHeight = PanelPadding;
    private float _checkHeight;
    private bool _checking;
    private bool _spacePending;
    private int _beforeCharges;
    private int _beforeCount;
    private int _lastCharges;
    private int _lastCount;
    private float _peakSpeed;
    private float _peakAt;
    private GUIStyle _style;

    // 자동 점검(TraitTestOverlay 쪽 도구)이 쓰는 것: 조종 캐릭터 직업의 특성
    internal IReadOnlyList<TraitData> AllTraits => TraitsOf(_classType);

    internal IReadOnlyList<GameObject> Dummies => _dummies;

    private void Update()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled != _bound)
        {
            Rebind(controlled);
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.yKey.wasPressedThisFrame)
        {
            ToggleDummies(controlled);
        }

        if (keyboard.uKey.wasPressedThisFrame)
        {
            ToggleTraits(controlled);
        }

        if (keyboard.f8Key.wasPressedThisFrame && !_checking && controlled != null && _classType != ClassType.Mage)
        {
            StartCoroutine(RunCheck(controlled));
        }

        // Space 입력은 여기서 알아 두고, 결과(회피가 나갔는지)는 모든 Update가 끝난 LateUpdate에서 본다
        if (keyboard.spaceKey.wasPressedThisFrame && _dodge != null)
        {
            _spacePending = true;
            _beforeCharges = _lastCharges;
            _beforeCount = _lastCount;
        }
    }

    private void LateUpdate()
    {
        if (_dodge != null)
        {
            if (_spacePending)
            {
                ReportSpace();
            }

            _lastCharges = _dodge.Charges;
            _lastCount = _dodge.DodgeCount;
        }

        _spacePending = false;
        BuildHud();
    }

    private void OnDestroy()
    {
        Rebind(null);
        ClearDummies();
    }

    private System.Collections.IEnumerator RunCheck(GameObject controlled)
    {
        _checking = true;
        yield return TraitAutoCheck.Run(this, controlled, _checkLines);
        _checking = false;
    }

    // 조종 캐릭터가 바뀌면(T) 그 캐릭터의 이벤트로 옮겨 건다
    private void Rebind(GameObject controlled)
    {
        if (_combat != null)
        {
            _combat.HitLanded -= OnHitLanded;
        }

        if (_health != null)
        {
            _health.Damaged -= OnDamaged;
        }

        UnbindBerserker();

        _bound = controlled;
        _combat = controlled != null ? controlled.GetComponent<ICombatEvents>() : null;
        _health = controlled != null ? controlled.GetComponent<Health>() : null;
        _dodge = controlled != null ? controlled.GetComponent<PlayerDodge>() : null;
        _movement = controlled != null ? controlled.GetComponent<PlayerMovement>() : null;
        _body = controlled != null ? controlled.GetComponent<Rigidbody>() : null;
        _classType = _movement != null && _movement.ClassStats != null ? _movement.ClassStats.ClassType : ClassType.Berserker;
        _lastCharges = _dodge != null ? _dodge.Charges : 0;
        _lastCount = _dodge != null ? _dodge.DodgeCount : 0;
        if (_combat != null)
        {
            _combat.HitLanded += OnHitLanded;
        }

        if (_health != null)
        {
            _health.Damaged += OnDamaged;
        }

        BindBerserker(controlled);
    }

    private void OnHitLanded(HitReport report)
    {
        string slot = report.Info.Slot == SkillSlot.Basic ? "평타" : report.Info.Slot == SkillSlot.Heavy ? "우클릭" : report.Info.Slot.ToString();
        bool bonus = SkillDamage.IsDealingBonus;
        string target = report.Target is Component component ? component.name : "?";
        string amount = report.Result.FinalAmount.ToString("F1");
        AddLog($"{Time.time:F1}s  {slot}{(bonus ? " 추가 타격" : "")}  {amount}  → {target}");
        _dummyText.TryGetValue(target, out string previous);
        _dummyText[target] = bonus && previous != null ? previous + $" (+{amount})" : amount;
    }

    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        bool reduced = result.FinalAmount < info.Amount - 0.01f;
        AddLog($"{Time.time:F1}s  받은 피해 {info.Amount:F1} → {result.FinalAmount:F1}{(reduced ? "  (감소)" : "")}");
    }

    // Space를 눌렀을 때 회피가 나갔는지, 안 나갔다면 왜인지 적는다
    private void ReportSpace()
    {
        if (_dodge.DodgeCount > _beforeCount)
        {
            AddLog($"{Time.time:F1}s  Space → 회피 성공 (충전 {_beforeCharges}→{_dodge.Charges})");
            return;
        }

        string reason;
        if (_dodge.Charges <= 0)
        {
            reason = $"충전 없음 (다음 충전 {_dodge.NextChargeIn:F1}초)";
        }
        else if (_dodge.IntervalRemaining > 0f)
        {
            reason = $"연속 간격 {_dodge.IntervalRemaining:F1}초 남음";
        }
        else
        {
            reason = "조건 불충족 (회피 모션 중·넘어짐·붙잡힘·사망 등)";
        }

        AddLog($"{Time.time:F1}s  Space → 막힘: {reason}");
    }

    private void AddLog(string line)
    {
        _log.Add(line);
        if (_log.Count > LogLines)
        {
            _log.RemoveAt(0);
        }
    }

    private void ToggleDummies(GameObject controlled)
    {
        if (_dummies.Count > 0)
        {
            ClearDummies();
            return;
        }

        SpawnDummies(controlled);
    }

    /// <summary>표적을 지우고 조준 방향 앞에 다시 세운다. 자동 점검이 시작할 때 쓴다.</summary>
    internal void RespawnDummies(GameObject controlled)
    {
        ClearDummies();
        SpawnDummies(controlled);
    }

    internal void SetDummiesActive(bool active)
    {
        foreach (GameObject dummy in _dummies)
        {
            if (dummy != null)
            {
                dummy.SetActive(active);
            }
        }
    }

    private void SpawnDummies(GameObject controlled)
    {
        if (controlled == null)
        {
            return;
        }

        // 평타·우클릭은 조준 방향(마우스) 기준 부채꼴로 판정하므로 몸 정면이 아니라 조준 방향 앞에 세운다
        Vector3 forward = controlled.TryGetComponent(out PlayerAim aim) ? aim.AttackDirection : controlled.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : controlled.transform.forward;
        var right = Vector3.Cross(Vector3.up, forward);
        for (int i = 0; i < DummyCount; i++)
        {
            Vector3 position = controlled.transform.position + forward * DummyDistance + right * ((i - (DummyCount - 1) * 0.5f) * DummyGap);
            _dummies.Add(CreateDummy($"표적{i + 1}", position));
        }

        ResetBerserkerCounts();
    }

    // 맞으면 Health가 피해를 받는 캡슐. Enemy 레이어라 평타·우클릭 판정에 걸린다
    private static GameObject CreateDummy(string name, Vector3 position)
    {
        var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummy.name = name;
        dummy.layer = GameLayers.Enemy;
        dummy.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
        float groundY = Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore)
            ? hit.point.y
            : position.y;
        dummy.transform.position = new Vector3(position.x, groundY + 1f, position.z);
        dummy.GetComponent<Renderer>().material.color = new Color(0.8f, 0.2f, 0.2f);
        dummy.AddComponent<Health>().Init(DummyHp);
        return dummy;
    }

    private void ClearDummies()
    {
        foreach (GameObject dummy in _dummies)
        {
            if (dummy != null)
            {
                Destroy(dummy);
            }
        }

        _dummies.Clear();
        _dummyText.Clear();
    }

    private List<TraitData> TraitsOf(ClassType classType)
    {
        if (!_traitsByClass.TryGetValue(classType, out List<TraitData> traits))
        {
            traits = FindTraits(classType);
            _traitsByClass[classType] = traits;
        }

        return traits;
    }

    private static List<TraitData> FindTraits(ClassType classType)
    {
        var traits = new List<TraitData>();
        if (!TraitAssetNames.TryGetValue(classType, out string[] names))
        {
            return traits;
        }

        foreach (string assetName in names)
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:TraitData {assetName}"))
            {
                TraitData trait = AssetDatabase.LoadAssetAtPath<TraitData>(AssetDatabase.GUIDToAssetPath(guid));
                if (trait != null && trait.name == assetName)
                {
                    traits.Add(trait);
                }
            }
        }

        return traits;
    }

    internal TraitData Find(string assetName)
    {
        foreach (TraitData trait in AllTraits)
        {
            if (trait.name == assetName)
            {
                return trait;
            }
        }

        return null;
    }

    internal static bool IsActive(ITraitRunner runner, TraitData trait)
    {
        IReadOnlyList<TraitData> active = runner.GetActiveTraits(trait.Slot);
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i] == trait)
            {
                return true;
            }
        }

        return false;
    }

    private int CountActive(ITraitRunner runner)
    {
        int count = 0;
        foreach (TraitData trait in AllTraits)
        {
            count += IsActive(runner, trait) ? 1 : 0;
        }

        return count;
    }

    private void ToggleTraits(GameObject controlled)
    {
        ITraitRunner runner = controlled != null ? controlled.GetComponent<ITraitRunner>() : null;
        if (runner == null)
        {
            return;
        }

        bool turnOn = CountActive(runner) < AllTraits.Count;
        foreach (TraitData trait in AllTraits)
        {
            TraitDebugPanel.SetTrait(runner, trait, turnOn);
        }
    }

    // 화면 글을 프레임당 한 번만 만든다 (OnGUI는 프레임마다 여러 번 불려서 거기서 만들면 느려진다)
    private void BuildHud()
    {
        GameObject controlled = _bound;
        ITraitRunner runner = controlled != null ? controlled.GetComponent<ITraitRunner>() : null;
        _text.Clear();
        _text.Append($"[특성 확인 · {ClassLabel(_classType)}]  Y 표적 ").Append(_dummies.Count > 0 ? "치우기" : "세우기");
        if (runner != null && AllTraits.Count > 0)
        {
            _text.Append($"  ·  U 특성 {AllTraits.Count}개 켜고 끄기 (켜짐 {CountActive(runner)}/{AllTraits.Count})");
            if (_classType != ClassType.Mage)
                _text.Append("  ·  F8 자동 점검");
            _text.Append(_checking ? " (진행 중...)" : "");
        }
        else if (runner != null)
        {
            _text.Append("  ·  이 직업은 확인할 특성이 아직 없다");
        }

        _text.AppendLine();
        AppendBerserkerStatus(controlled);

        if (controlled != null && controlled.TryGetComponent(out RogueHatred hatred))
        {
            _text.AppendLine($"증오 {hatred.Stacks}/{hatred.MaxStacks}{(hatred.IsMaxed ? " (최대)" : "")}  ·  평타 피해 x{hatred.DamageMultiplier:F2}  ·  이동 중첩당 +{hatred.MoveBonusPerStack * 100f:F1}% (지금 x{hatred.MoveMultiplier:F2})");
            if (controlled.GetComponent<ISkillCooldowns>() is { } heavyCooldowns)
            {
                TraitData punishment = Find("Trait_CB_Heavy_PunishmentShot");
                float rate = hatred.IsMaxed && runner != null && punishment != null && IsActive(runner, punishment)
                    && punishment.Behaviour is PunishmentShotTrait effect ? effect.CooldownRate : 1f;
                _text.AppendLine($"다발 사격 쿨타임 {heavyCooldowns.GetRemaining(SkillSlot.Heavy):F2}초  ·  회복 배속 x{rate:F1}");
            }
        }

        if (_classType == ClassType.Crossbow && controlled != null && controlled.TryGetComponent(out RogueAttack attack))
            _text.AppendLine($"평타 사거리 {attack.BasicRange:F2}m  ·  발사 간격 {attack.BasicInterval:F3}초");

        if (_classType == ClassType.Mage && controlled != null && controlled.TryGetComponent(out MageAttack mage))
        {
            _text.AppendLine($"마력탄 {mage.BasicProjectileSpeed:F1}m/s  ·  중력장 반경 {mage.ShockwaveRadius:F2}m");
            if (controlled.TryGetComponent(out MageMomentum momentum) && controlled.GetComponent<ISkillCooldowns>() is { } manaCooldowns)
                _text.AppendLine($"쿨타임 적용 {(DebugManager.ApplyCooldown ? "켜짐" : "꺼짐")}  ·  중력장 {manaCooldowns.GetRemaining(SkillSlot.Heavy):F2}초  ·  R {manaCooldowns.GetRemaining(SkillSlot.R):F2}초  ·  여세 최대 {momentum.MaxReduction:F1}초");
        }

        if (_movement != null && _body != null)
        {
            _text.AppendLine(SpeedLine());
        }

        if (_dodge != null)
        {
            int charges = _dodge.Charges;
            int max = _dodge.MaxCharges;
            string bar = new string('#', charges) + new string('-', Mathf.Max(max - charges, 0));
            _text.AppendLine($"회피 충전 {charges}/{max} [{bar}]  ·  다음 충전 {_dodge.NextChargeIn:F1}초  ·  연속 간격 {_dodge.IntervalRemaining:F1}초 남음");
            if (_classType == ClassType.Crossbow && controlled.GetComponent<ISkillCooldowns>() is { } cooldowns)
                _text.AppendLine($"쿨타임 적용 {(DebugManager.ApplyCooldown ? "켜짐" : "꺼짐")}  ·  Q 남은 쿨타임 {cooldowns.GetRemaining(SkillSlot.Q):F1}초");
        }

        AppendBerserkerHeavy(runner);

        if (_log.Count == 0)
        {
            _text.AppendLine("(좌·우클릭으로 표적을 치거나 Space·H를 눌러 보면 여기에 기록된다)");
        }

        foreach (string line in _log)
        {
            _text.AppendLine(line);
        }

        _hudText = _text.ToString();
    }

    private static string ClassLabel(ClassType classType)
    {
        return classType == ClassType.Berserker ? "광전사" : classType == ClassType.Crossbow ? "쌍석궁" : "메이지";
    }

    private string SpeedLine()
    {
        Vector3 velocity = _body.linearVelocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        // 회피·밀림 같은 도약 중의 속도(수십 m/s)는 걷는 속도 확인(추격 본능)에 방해가 되어 최고 속도에 넣지 않는다
        bool leaping = _movement.IsLeaping;
        if (!leaping && (speed >= _peakSpeed || Time.time - _peakAt > PeakHoldSeconds))
        {
            _peakSpeed = speed;
            _peakAt = Time.time;
        }

        float baseSpeed = _movement.ClassStats != null ? _movement.ClassStats.MoveSpeed : 0f;
        float scale = _movement.SpeedScale;
        return $"이동 {speed:F2} m/s  ·  최근 최고 {_peakSpeed:F2}  ·  기준 {baseSpeed * scale:F2} (기본 {baseSpeed:F2} x 배율 {scale:F2})";
    }

    private void OnGUI()
    {
        if (UI_CharacterBook.IsVisible || UI_LevelUpReward.IsVisible)
        {
            return;
        }


        _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, richText = false, wordWrap = true };
        TraitRunner crossbowRunner = _classType == ClassType.Crossbow && _bound != null ? _bound.GetComponent<TraitRunner>() : null;
        TraitRunner mageRunner = _classType == ClassType.Mage && _bound != null ? _bound.GetComponent<TraitRunner>() : null;
        TraitData rapidBolt = crossbowRunner != null ? Find("Trait_CB_Dodge_RapidBolt") : null;
        TraitData finishingShot = crossbowRunner != null ? Find("Trait_CB_Dodge_FinishingShot") : null;

        // 줄이 길어 줄바꿈되면 칸이 모자라 아래가 잘리므로, 글이 실제로 차지하는 높이를 재서 칸을 잡는다 (프레임당 한 번만)
        if (Event.current.type == EventType.Layout)
        {
            _checkText = string.Join("\n", _checkLines);
            _hudHeight = _style.CalcHeight(new GUIContent(_hudText), PanelWidth - PanelPadding) + PanelPadding;
            if (rapidBolt != null)
                _hudHeight += CrossbowTraitRowHeight;
            if (finishingShot != null)
                _hudHeight += CrossbowTraitRowHeight;
            if (crossbowRunner != null)
            {
                foreach ((string Asset, string Detail) trait in CrossbowAttackTraits)
                {
                    if (Find(trait.Asset) != null)
                        _hudHeight += CrossbowTraitRowHeight;
                }
            }
            if (mageRunner != null)
                _hudHeight += AllTraits.Count * CrossbowTraitRowHeight;
            _checkHeight = _checkLines.Count > 0 ? _style.CalcHeight(new GUIContent(_checkText), CheckWidth - PanelPadding) + PanelPadding : 0f;
        }

        // 기존 오버레이 글자(왼쪽 위)와 겹치지 않게 왼쪽 아래에 둔다
        float top = Screen.height - _hudHeight - 10f;
        GUILayout.BeginArea(new Rect(10f, top, PanelWidth, _hudHeight), GUI.skin.box);
        DrawCrossbowDodgeTrait(crossbowRunner, rapidBolt, "도약 완료 → Q 감소");
        DrawCrossbowDodgeTrait(crossbowRunner, finishingShot, "Q 직접 처치 → 도약 초기화");
        if (crossbowRunner != null)
        {
            foreach ((string Asset, string Detail) trait in CrossbowAttackTraits)
                DrawTraitToggle(crossbowRunner, Find(trait.Asset), trait.Detail);
        }
        if (mageRunner != null)
        {
            foreach (TraitData trait in AllTraits)
            {
                string lastProc = mageRunner.TryGetLastProcTime(trait, out float time)
                    ? $"최근 발동 {Time.time - time:F1}초 전"
                    : "";
                DrawTraitToggle(mageRunner, trait, lastProc);
            }
        }
        GUILayout.Label(_hudText, _style);
        GUILayout.EndArea();

        if (_checkHeight > 0f)
        {
            GUILayout.BeginArea(new Rect(10f, top - _checkHeight - 6f, CheckWidth, _checkHeight), GUI.skin.box);
            GUILayout.Label(_checkText, _style);
            GUILayout.EndArea();
        }

        DrawDummyLabels();
    }

    private void DrawCrossbowDodgeTrait(TraitRunner runner, TraitData trait, string trigger)
    {
        if (trait == null)
            return;

        string lastProc = runner.TryGetLastProcTime(trait, out float time)
            ? $"최근 발동 {Time.time - time:F1}초 전"
            : "발동 기록 없음";
        DrawTraitToggle(runner, trait, $"{trigger}  ·  {lastProc}");
    }

    private void DrawTraitToggle(TraitRunner runner, TraitData trait, string detail)
    {
        if (trait == null)
            return;

        GUILayout.BeginHorizontal(GUILayout.Height(CrossbowTraitRowHeight));
        bool active = IsActive(runner, trait);
        bool requested = GUILayout.Toggle(active, trait.DisplayName, GUILayout.Width(125f));
        if (requested != active && !_checking)
            TraitDebugPanel.SetTrait(runner, trait, requested);

        GUILayout.Label(detail, _style);
        GUILayout.EndHorizontal();
    }

    // 표적 머리 위에 마지막으로 들어간 피해를 띄운다 (추가 타격은 괄호로 붙는다)
    private void DrawDummyLabels()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        foreach (GameObject dummy in _dummies)
        {
            if (dummy == null || !dummy.activeInHierarchy)
            {
                continue;
            }

            Vector3 screen = camera.WorldToScreenPoint(dummy.transform.position + Vector3.up * 1.4f);
            if (screen.z <= 0f)
            {
                continue;
            }

            _dummyText.TryGetValue(dummy.name, out string text);
            GUI.Label(new Rect(screen.x - 60f, Screen.height - screen.y - 12f, 160f, 24f), $"{dummy.name}  {text ?? "-"}", _style);
        }
    }
}
#endif
