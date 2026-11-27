using BoneBreaker;
using UnityEngine;

/// <summary>
/// 테스트 전용: 조종 전환과 핑을 눈으로 확인하게 하는 화면 표시. 테스트 씬에 이 컴포넌트(또는 ControlTestKit 프리팹)를 하나 둔다.
/// 핑 시스템(PingSystem: 마커·말풍선, PingInput: G 휠, SpeechBubbleView)은 RequireComponent로 같이 붙는다.
/// 조종 중인 캐릭터, 캐릭터별 모드(PLAYER/AI)와 Intent, 활성 핑을 보여 준다. AI의 판단은 CompanionBrain이 한다.
/// 동료 AI와 핑이 정식 씬에 붙으면 지운다.
/// </summary>
[RequireComponent(typeof(PingSystem), typeof(PingInput), typeof(SpeechBubbleView))]
public class ControlTestOverlay : MonoBehaviour
{
    private void Awake()
    {
        // 이전 플레이에서 남은 핑·말풍선을 지운다
        PingBoard.Clear();
        SpeechBubbles.Clear();
    }

    private void OnGUI()
    {
        if (UI_CharacterBook.IsVisible || UI_LevelUpReward.IsVisible)
        {
            return;
        }


        // 기본 글씨가 작아서 키운다
        GUI.skin.label.fontSize = 18;
        GUI.skin.label.fontStyle = FontStyle.Bold;

        GameObject controlled = PartyControl.Controlled;
        GUI.Label(new Rect(10, 10, 1100, 26),
            $"조종 중: {(controlled != null ? controlled.name : "없음")}   (T: 캐릭터 전환 / G: 핑 — 톡 누르면 공격, 누르고 있으면 휠)");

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
