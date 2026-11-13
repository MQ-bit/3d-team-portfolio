using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: Tab 키로 씬에 있는 광전사·쌍석궁·메이지를 차례로 조작한다. 플레이 시작 때 스스로 붙으므로 씬에 넣지 않는다.
/// 전환은 PartyControl.SwitchTo가 한다. 조작하지 않는 캐릭터는 AI 모드라 입력이 비어 그 자리에 서 있고, 컴포넌트는 켜 둔다.
/// 직업 선택(정식 기능)이 생기면 지운다.
/// </summary>
public class PlayerSwitcher : MonoBehaviour
{
    private const string BerserkerName = "Berserker";
    private const string RogueName = "Rogue";
    private const string MageName = "Mage";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        PlayerSwitcher switcher = new GameObject(nameof(PlayerSwitcher)).AddComponent<PlayerSwitcher>();
        switcher.Control(BerserkerName);
    }

    private string _current;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.tabKey.wasPressedThisFrame)
        {
            string[] names = { BerserkerName, RogueName, MageName };
            int current = System.Array.IndexOf(names, _current);
            for (int step = 1; step <= names.Length; step++)
            {
                string candidate = names[(current + step + names.Length) % names.Length];
                Control(candidate);
                if (_current == candidate)
                    break;
            }
        }
    }

    // name으로 시작하는 캐릭터를 조종한다. 씬에 그 이름이 없으면 아무것도 하지 않는다.
    private void Control(string name)
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        PlayerMovement chosen = null;
        foreach (PlayerMovement player in players)
        {
            if (player.name.StartsWith(name))
                chosen = player;
        }

        if (chosen == null)
            return;

        _current = name;

        // 조종 전환(모드, 파티 등록, 카메라)은 PartyControl이 한다
        BoneBreaker.PartyControl.SwitchTo(chosen.gameObject);
        foreach (PlayerMovement player in players)
            SetSkillInput(player.gameObject, player == chosen);
    }

    // PlayerSkill(Q·E·R)은 키보드를 직접 읽고 IsControlled를 컴포넌트가 켜져 있는지로 판단한다 (다른 팀원 코드).
    // 조종하지 않는 캐릭터는 이것만 꺼서 Q·E·R과 HUD가 조종 캐릭터만 따르게 한다. PlayerSkill이 Intent를 읽게 되면 지운다.
    private static void SetSkillInput(GameObject player, bool enabled)
    {
        if (player.TryGetComponent(out PlayerSkill skill))
            skill.enabled = enabled;
    }
}
