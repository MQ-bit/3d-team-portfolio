#if UNITY_EDITOR
using System.Collections.Generic;
using BoneBreaker;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 임시(테스트 전용): 특성 구매 화면이 생기기 전에 특성을 체크로 켜고 꺼 보며 효과를 확인하는 칸. 에디터에서만 동작한다.
/// 씬에 두지 않아도 플레이를 시작하면 자동으로 만들어진다. F6으로 접고 편다.
/// 조종 중인 캐릭터의 직업 특성만 보인다. 구매 규칙(기본 → 추가, 포인트)은 적용하지 않고 아무 특성이나 켠다.
/// 효과 확인용으로 체력과 Q 쿨타임 남은 시간을 같이 보여 준다. 정식 특성 화면이 생기면 지운다.
/// </summary>
public class TraitDebugPanel : MonoBehaviour
{
    private const float PanelWidth = 340f;

    private readonly List<TraitData> _traits = new List<TraitData>();
    private bool _open = false;   // 정식 특성 UI(UI_TraitBar)가 생겨 기본은 접어 둔다 (F6으로 편다)
    private Vector2 _scroll;
    private GUIStyle _label;
    private GUIStyle _toggle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<TraitDebugPanel>() != null)
        {
            return;
        }

        TraitDebugPanel panel = new GameObject(nameof(TraitDebugPanel)).AddComponent<TraitDebugPanel>();
        DontDestroyOnLoad(panel.gameObject);
    }

    private void Awake()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:TraitData"))
        {
            TraitData trait = AssetDatabase.LoadAssetAtPath<TraitData>(AssetDatabase.GUIDToAssetPath(guid));
            if (trait != null)
            {
                _traits.Add(trait);
            }
        }

        _traits.Sort((a, b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Tier.CompareTo(b.Tier));
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f6Key.wasPressedThisFrame)
        {
            _open = !_open;
        }
    }

    /// <summary>체크가 바뀔 때 부른다. 켜면 Activate, 끄면 Deactivate.</summary>
    public static void SetTrait(ITraitRunner runner, TraitData trait, bool on)
    {
        if (on)
        {
            runner.Activate(trait);
        }
        else
        {
            runner.Deactivate(trait);
        }
    }

    private static bool IsActive(ITraitRunner runner, TraitData trait)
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

    private void OnGUI()
    {
        if (UI_CharacterBook.IsVisible || UI_LevelUpReward.IsVisible)
        {
            return;
        }


        // 다른 OnGUI 도구와 글꼴 설정을 서로 덮어쓰지 않도록 자기 스타일을 쓴다
        _label ??= new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
        _toggle ??= new GUIStyle(GUI.skin.toggle) { fontSize = 15 };

        if (!_open)
        {
            // 접혀 있으면 아무것도 그리지 않는다 (게임 화면에 디버그 글자가 남지 않게, 11/23). F6으로 편다
            return;
        }

        GUILayout.BeginArea(new Rect(Screen.width - PanelWidth - 10f, 10f, PanelWidth, Screen.height - 20f), GUI.skin.box);

        GameObject controlled = PartyControl.Controlled;
        PlayerMovement movement = controlled != null ? controlled.GetComponent<PlayerMovement>() : null;
        ITraitRunner runner = controlled != null ? controlled.GetComponent<ITraitRunner>() : null;
        GUILayout.Label($"특성 확인 (F6로 접기) — {(controlled != null ? controlled.name : "조종 캐릭터 없음")}", _label);

        if (runner == null)
        {
            GUILayout.Label("이 캐릭터에는 TraitRunner가 없어 특성을 켤 수 없다", _label);
            GUILayout.EndArea();
            return;
        }

        ClassType classType = movement != null && movement.ClassStats != null ? movement.ClassStats.ClassType : ClassType.Berserker;
        int shown = 0;
        // 직업 특성이 늘어 목록이 길어졌으므로 체력·쿨타임 줄이 잘리지 않게 목록만 스크롤한다
        _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(Screen.height - 140f));
        foreach (TraitData trait in _traits)
        {
            if (trait.ClassType != classType)
            {
                continue;
            }

            shown++;
            bool active = IsActive(runner, trait);
            bool next = GUILayout.Toggle(active, $"{trait.DisplayName}   [{trait.Slot} · {(trait.Tier == TraitTier.Basic ? "기본" : "추가")} {trait.Cost}포인트]", _toggle);
            if (next != active)
            {
                SetTrait(runner, trait, next);
            }
        }

        if (shown == 0)
        {
            GUILayout.Label("이 직업의 특성 에셋이 아직 없다", _label);
        }

        GUILayout.EndScrollView();

        IHealth health = controlled.GetComponent<IHealth>();
        ISkillCooldowns cooldowns = controlled.GetComponent<ISkillCooldowns>();
        if (health != null)
        {
            GUILayout.Label($"체력 {health.Current:F2} / {health.Max:F0}", _label);
        }

        if (cooldowns != null)
        {
            string q = $"Q 쿨타임 남은 {cooldowns.GetRemaining(SkillSlot.Q):F2}초";
            GUILayout.Label(DebugManager.ApplyCooldown ? q : q + " (쿨타임 꺼짐: DebugManager에서 켜야 확인된다)", _label);
        }

        GUILayout.EndArea();
    }
}
#endif
