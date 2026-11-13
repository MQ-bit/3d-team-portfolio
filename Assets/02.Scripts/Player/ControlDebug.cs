using BoneBreaker;
using UnityEngine;

/// <summary>
/// 테스트 전용: 조종 전환과 핑을 눈으로 확인하게 한다. 테스트 씬에 이 컴포넌트(또는 ControlTestKit 프리팹)를 하나 둔다.
/// 핑 시스템(PingSystem: 마커·말풍선, PingInput: G 휠, SpeechBubbleView)은 RequireComponent로 같이 붙는다.
/// 캐릭터 머리 위에 PLAYER/AI를 띄우고, AI 모드 캐릭터가 조종 캐릭터를 따라다니며 그 입력(평타·강공격·회피·조준)을 따라 한다.
/// 핑이 찍히면 AI 캐릭터가 그 지점으로 가거나 공격하거나 피한다.
/// 이것은 동료 AI(CompanionBrain)가 아니라 핑과 Intent가 AIControl을 거쳐 실행 코드까지 가는지 보는 시연이다. 동료 AI가 붙으면 지운다.
/// </summary>
[RequireComponent(typeof(PingSystem), typeof(PingInput), typeof(SpeechBubbleView))]
public class ControlDebug : MonoBehaviour
{
    // shortcut: 시연용 값이라 에셋으로 빼지 않는다. 이 파일은 동료 AI가 붙으면 지운다.
    private const float FollowDistance = 3f;
    private const float ArriveDistance = 1.2f;
    private const float AttackDistance = 4f;

    private void Awake()
    {
        // 이전 플레이에서 남은 핑·말풍선을 지운다
        PingBoard.Clear();
        SpeechBubbles.Clear();
    }

    private void OnEnable()
    {
        PingBoard.Issued += OnPingIssued;
    }

    private void OnDisable()
    {
        PingBoard.Issued -= OnPingIssued;
    }

    // AI 캐릭터가 핑에 대답한다 (직업 순서: 광전사, 쌍석궁, 메이지)
    private static void OnPingIssued(BoneBreaker.Ping ping)
    {
        int order = 0;
        foreach (CharacterControl character in CharacterControl.All)
        {
            if (character.Mode != ControlMode.AI)
                continue;

            int classIndex = character.TryGetComponent(out PlayerMovement movement) ? (int)movement.ClassStats.ClassType : 0;
            string[] replies = ping.Rule.Replies;
            if (replies == null || replies.Length == 0)
                continue;

            SpeechBubbles.Say(character.transform, replies[Mathf.Clamp(classIndex, 0, replies.Length - 1)],
                BubbleKind.Accept, 0.3f + 0.25f * order);
            order++;
        }
    }

    private void Update()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled == null || !controlled.TryGetComponent(out CharacterControl lead))
            return;

        BoneBreaker.Ping action = null;
        BoneBreaker.Ping avoid = null;
        foreach (BoneBreaker.Ping ping in PingBoard.Active)
        {
            if (ping.Category == PingCategory.Action)
                action = ping;
            else
                avoid = ping;
        }

        foreach (CharacterControl follower in CharacterControl.All)
        {
            if (follower.Mode != ControlMode.AI || !follower.TryGetComponent(out AIControl ai))
                continue;

            // CompanionBody가 있으면 CompanionBrain이 판단하므로 이 시연은 끼어들지 않는다
            if (follower.GetComponent<CompanionBody>() != null)
                continue;

            Vector3 position = follower.transform.position;
            ControlIntent intent = default;
            bool mimic = true;
            intent.Move = PathToward(follower, controlled.transform.position, FollowDistance);

            // 이동·공격 핑: 그 지점으로 간다. 공격 핑은 가까워지면 그쪽을 겨누고 평타를 쏜다
            if (action != null && (action.Type == PingType.Move || action.Type == PingType.Attack))
            {
                Vector3 goal = action.Position;
                intent.Move = PathToward(follower, goal, ArriveDistance);
                mimic = false;
                if (action.Type == PingType.Attack && FlatDistance(position, goal) <= AttackDistance)
                {
                    intent.HasAim = true;
                    intent.AimPoint = goal;
                    intent.BasicHeld = true;
                }
            }

            // 회피 핑: 반경 안에 있으면 벗어난다
            if (avoid != null && avoid.Rule.AvoidRadius > 0f && FlatDistance(position, avoid.Position) < avoid.Rule.AvoidRadius)
                intent.Move = -Toward(position, avoid.Position, 0f);

            if (mimic)
            {
                intent.AimPoint = lead.Intent.AimPoint;
                intent.HasAim = lead.Intent.HasAim;
                intent.BasicHeld = lead.Intent.BasicHeld;
                intent.HeavyPressed = lead.Intent.HeavyPressed;
                intent.DodgePressed = lead.Intent.DodgePressed;
            }

            ai.SetIntent(intent);
        }
    }

    // NavSteering이 있으면 NavMesh 경로를 따라, 없으면 직선으로 간다.
    private static Vector3 PathToward(CharacterControl character, Vector3 goal, float stopDistance)
    {
        return character.TryGetComponent(out NavSteering steering)
            ? steering.Steer(goal, stopDistance)
            : Toward(character.transform.position, goal, stopDistance);
    }

    // from에서 to로 가는 수평 방향. stopDistance 안이면 멈춘다.
    private static Vector3 Toward(Vector3 from, Vector3 to, float stopDistance)
    {
        Vector3 delta = to - from;
        delta.y = 0f;
        return delta.magnitude > stopDistance ? delta.normalized : Vector3.zero;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void OnGUI()
    {
        // 기본 글씨가 작아서 키운다
        GUI.skin.label.fontSize = 18;
        GUI.skin.label.fontStyle = FontStyle.Bold;

        GameObject controlled = PartyControl.Controlled;
        GUI.Label(new Rect(10, 10, 1100, 26),
            $"조종 중: {(controlled != null ? controlled.name : "없음")}   (Tab: 캐릭터 전환 / G: 핑 — 톡 누르면 공격, 누르고 있으면 휠)");

        Camera cam = Camera.main;
        float y = 38f;
        foreach (CharacterControl character in CharacterControl.All)
        {
            bool isPlayer = character.Mode == ControlMode.Player;
            ControlIntent intent = character.Intent;
            GUI.Label(new Rect(10, y, 1100, 26),
                $"{character.name,-12} {(isPlayer ? "PLAYER" : "AI    ")}  move=({intent.Move.x:F1},{intent.Move.z:F1})  basic={intent.BasicHeld}  heavy={intent.HeavyPressed}  dodge={intent.DodgePressed}");
            y += 26f;

            if (cam == null)
                continue;
            Vector3 screen = cam.WorldToScreenPoint(character.transform.position + Vector3.up * 2.4f);
            if (screen.z > 0f)
                GUI.Label(new Rect(screen.x - 50f, Screen.height - screen.y, 140f, 26f), isPlayer ? "▶ PLAYER" : "AI");
        }

        GUI.Label(new Rect(10, y, 1100, 26), $"활성 핑: {PingBoard.Active.Count}  (남은 충전 {PingBoard.Charges:F1})");
    }
}
