using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 잡몹(미니언) 불평 대사 수치와 대사 (11/27 송재현). 플레이어가 악당이라는 걸 잊지 않게, 가끔 미니언이 말풍선으로 투덜댄다.
    /// 컨셉 기획서 2장·3장: 봉인에서 풀려난 악당이 던전을 난장판으로 만드는 가벼운 톤. 수치는 모두 가안이다.
    /// MinionChatter가 읽는다. 에셋: 06.ScriptableObjects/Flow/MinionChatter.asset
    /// </summary>
    [CreateAssetMenu(fileName = "MinionChatter", menuName = "BoneBreaker/Flow/Minion Chatter")]
    public class MinionChatterData : ScriptableObject
    {
        [Serializable]
        public struct Exchange
        {
            [Tooltip("먼저 말하는 미니언")]
            public string First;
            [Tooltip("옆 미니언의 대꾸")]
            public string Reply;
        }

        [Header("주기 (가안)")]
        [Tooltip("평균 몇 초에 한 번 말하는지 (가안 30초). 매번 무작위로 정해 고르게 흩어진다")]
        [Min(1f)] public float MeanInterval = 30f;
        [Tooltip("한 번 말한 뒤 적어도 이만큼은 쉰다 (가안)")]
        [Min(0f)] public float MinInterval = 12f;
        [Tooltip("말할 미니언이 없을 때 다시 찾기까지 (가안)")]
        [Min(0.5f)] public float RetrySeconds = 3f;

        [Header("누가 말하나 (가안)")]
        [Tooltip("플레이어에게서 이 거리 안의 미니언만 말한다 (m)")]
        [Min(1f)] public float MaxDistance = 12f;
        [Tooltip("두 미니언이 주고받는 대화를 고를 확률 (옆에 대꾸할 미니언이 있을 때만)")]
        [Range(0f, 1f)] public float ExchangeChance = 0.45f;
        [Tooltip("대꾸할 미니언을 찾는 거리 (먼저 말한 미니언 기준, m)")]
        [Min(0.5f)] public float ReplyRadius = 6f;
        [Tooltip("대꾸가 나오기까지 (초)")]
        [Min(0f)] public float ReplyDelay = 1.6f;
        [Tooltip("말풍선이 떠 있는 시간 (초)")]
        [Min(0.5f)] public float BubbleSeconds = 3f;
        [Tooltip("말풍선 테두리 색 (뼈 색)")]
        public Color Tint = new Color(0.85f, 0.81f, 0.7f);

        [Header("대사")]
        [Tooltip("혼자 하는 불평")]
        public string[] Singles =
        {
            "우리가 뭘 잘못했다고 이래…",
            "제발, 오늘만 좀 봐주면 안 되냐?",
            "집에 애들이 기다린다고!",
            "어제 겨우 붙인 갈비뼈인데…",
            "이 월급 받고 이 꼴을 당해야 해?",
            "난 그냥 문지기였다고!",
            "봉인 청소 당번 누구였어? 누구냐고!",
            "저 눈빛 봤어? 진짜 악당이야…",
            "다음 생엔 슬라임으로 태어날 거야.",
            "뼈 맞추는 데만 사흘 걸린다고…",
        };

        [Tooltip("둘이 주고받는 대화")]
        public Exchange[] Exchanges =
        {
            new Exchange { First = "우리가 뭘 했다고 이렇게 패는 거야?", Reply = "던전 지킨 죄지, 뭐…" },
            new Exchange { First = "집에 토끼 같은 새끼 뼈다귀들이 있다고!", Reply = "나도야. 살아서… 아니, 부서지지 말고 돌아가자." },
            new Exchange { First = "봉인 누가 깨뜨렸대?", Reply = "…청소 당번이래." },
            new Exchange { First = "저것 좀 말려 봐!", Reply = "네가 말려. 난 부러지기 싫어." },
            new Exchange { First = "이번 달 연금 나오긴 하냐?", Reply = "해골한테 연금이 어딨어." },
            new Exchange { First = "또 온다! 또 온다고!", Reply = "난 휴가 낸다고 했잖아…" },
        };
    }
}
