using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 지시 없음 눈치 대사 수치와 대사 (11/28 송재현). 플레이어가 한동안 동료에게 핑을 하나도 찍지 않으면
    /// 동료 하나가 말풍선으로 슬쩍 눈치를 준다. 핑 조작을 알려 주는 말과 가벼운 장난을 섞는다. 수치는 모두 가안이다.
    /// CompanionIdleNag가 읽는다. 에셋: 06.ScriptableObjects/Companion/CompanionIdleNag.asset
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionIdleNag", menuName = "BoneBreaker/Companion/Idle Nag")]
    public class CompanionIdleNagData : ScriptableObject
    {
        [Header("주기 (가안)")]
        [Tooltip("마지막 핑 뒤 이만큼 지나면 처음 눈치를 준다 (초, 게임 시간)")]
        [Min(1f)] public float IdleSeconds = 60f;
        [Tooltip("눈치를 준 뒤에도 계속 핑이 없으면 다음 눈치까지 (초)")]
        [Min(1f)] public float RepeatSeconds = 150f;
        [Tooltip("말할 동료가 없을 때 다시 찾기까지 (초)")]
        [Min(0.5f)] public float RetrySeconds = 5f;

        [Header("대사")]
        [Tooltip("핑 조작을 알려 주는 말. 왜 이런 말을 하는지 알 수 있게 Shift나 핑을 꼭 넣는다 (핑 키가 바뀌면 같이 고친다)")]
        public string[] Tips =
        {
            "Shift를 톡 누르면 공격 핑! 찍은 놈부터 같이 팰게.",
            "Shift를 꾹 누르면 핑 휠이 떠. 이동·회피·방어도 시킬 수 있어!",
            "위험한 데 보이면 Shift 꾹 눌러서 회피 핑 찍어 줘. 바로 빠질게.",
            "여기 지키라고 하고 싶으면 Shift 꾹, 휠 아래 방어 핑!",
            "가야 할 데 있으면 Shift 꾹, 휠 오른쪽 이동 핑 찍어 줘.",
        };

        [Tooltip("살짝 장난치는 말. 여기에도 Shift나 핑을 넣는다")]
        public string[] Teases =
        {
            "Shift 키 고장 났어? 핑 하나를 안 찍어 주네~",
            "혹시… 우리 있는 거 잊은 거 아니지? 핑 하나면 달려간다고.",
            "혼자서도 잘하네. 근데 핑 좀 찍어 주면 나도 활약할 수 있는데?",
            "핑 안 찍어 주면 그냥 내 맘대로 한다? 진짜로?",
            "요즘 핑이 없네. 혹시 삐졌어?",
            "우리 구경시키려고 데려온 거 아니지? Shift 한 번만 눌러 줘~",
        };

        [Tooltip("핑 조작 알림을 고를 확률 (나머지는 장난)")]
        [Range(0f, 1f)] public float TipChance = 0.5f;
    }
}
