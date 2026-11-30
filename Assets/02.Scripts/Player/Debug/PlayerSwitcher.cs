using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: T 키로 씬에 있는 광전사·쌍석궁·메이지를 차례로 조작한다. 플레이 시작 때 스스로 붙으므로 씬에 넣지 않는다.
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
        // 빌드에서는 만들지 않는다 (T 키가 특성 구매 키와 겹치고, 던전에서 조종 캐릭터가 바뀔 수 있다)
        if (!Application.isEditor)
            return;

        PlayerSwitcher switcher = new GameObject(nameof(PlayerSwitcher)).AddComponent<PlayerSwitcher>();
        switcher.Control(BerserkerName);
    }

    private string _current;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.tKey.wasPressedThisFrame && !UI_TraitBar.IsShopHeld(keyboard)
            && !keyboard.leftShiftKey.isPressed && !keyboard.rightShiftKey.isPressed)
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
    }
}
