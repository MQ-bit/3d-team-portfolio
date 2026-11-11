using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: Tab 키로 씬에 있는 광전사·쌍석궁·메이지를 차례로 조작한다. 플레이 시작 때 스스로 붙으므로 씬에 넣지 않는다.
/// 조작하지 않는 쪽은 입력을 읽는 컴포넌트만 꺼서 그 자리에 세워 둔다. 직업 선택(정식 기능)이 생기면 지운다.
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

    // name으로 시작하는 플레이어만 입력을 켜고 나머지는 끈다. 씬에 그 이름이 없으면 아무것도 하지 않는다.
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
        foreach (PlayerMovement player in players)
            SetInput(player.gameObject, player == chosen);

        QuarterViewCamera cameraRig = FindFirstObjectByType<QuarterViewCamera>();
        if (cameraRig != null)
            cameraRig.SetTarget(chosen.transform);
    }

    private static void SetInput(GameObject player, bool enabled)
    {
        // 공격 스크립트는 직업마다 하나씩만 있다
        player.GetComponent<PlayerMovement>().enabled = enabled;
        player.GetComponent<PlayerAnimator>().enabled = enabled;
        player.GetComponent<PlayerAim>().enabled = enabled;
        if (player.TryGetComponent(out BerserkerAttack berserker))
            berserker.enabled = enabled;
        if (player.TryGetComponent(out RogueAttack rogue))
            rogue.enabled = enabled;
        if (player.TryGetComponent(out BoneBreaker.MageAttack mage))
            mage.enabled = enabled;
        if (player.TryGetComponent(out BoneBreaker.MageTeleport teleport))
            teleport.enabled = enabled;

        if (enabled)
            return;

        // 입력이 끊긴 순간의 속도와 달리기 모션이 남지 않게 멈춘다
        if (player.TryGetComponent(out Rigidbody body))
            body.linearVelocity = Vector3.zero;
        Animator animator = player.GetComponentInChildren<Animator>();
        if (animator != null)
            animator.SetBool("IsMoving", false);
    }
}
