using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 게임 시간 배율을 한 곳에서 정한다. 여러 곳이 Time.timeScale을 직접 쓰면 서로 덮어쓴다
    /// (예: 결과 화면이 0으로 멈췄는데 핑 휠을 닫으면서 1로 되돌림).
    /// 요청한 쪽마다 배율을 따로 받고, 적용 값은 그중 가장 작은 값이다. 요청이 없으면 1.
    /// 물리 간격(fixedDeltaTime)도 같은 비율로 맞춘다 (멈춤일 때는 원래 값 유지).
    /// 사용: 핑 휠 슬로우(PingInput), 결과 화면 정지(GameFlow), 스킬 트리 정지(예정).
    /// </summary>
    public static class TimeControl
    {
        private static readonly Dictionary<object, float> Requests = new Dictionary<object, float>();
        private static float _defaultFixedDelta = 0.02f;

        /// <summary>지금 적용 중인 배율.</summary>
        public static float Scale { get; private set; } = 1f;

        /// <summary>누군가 시간을 완전히 멈췄는가 (결과 화면 등).</summary>
        public static bool IsPaused => Scale <= 0f;

        /// <summary>requester의 배율을 정하거나 바꾼다 (0 = 멈춤).</summary>
        public static void Set(object requester, float scale)
        {
            Requests[requester] = Mathf.Max(0f, scale);
            Apply();
        }

        /// <summary>requester의 요청을 거둔다. 요청이 없던 쪽이 불러도 된다.</summary>
        public static void Release(object requester)
        {
            if (Requests.Remove(requester))
            {
                Apply();
            }
        }

        /// <summary>모든 요청을 지우고 원래 속도로 (판 재시작, 플레이 시작).</summary>
        public static void Clear()
        {
            Requests.Clear();
            Apply();
        }

        private static void Apply()
        {
            float scale = 1f;
            foreach (float requested in Requests.Values)
            {
                scale = Mathf.Min(scale, requested);
            }

            Scale = scale;
            Time.timeScale = scale;
            Time.fixedDeltaTime = scale > 0f ? _defaultFixedDelta * scale : _defaultFixedDelta;
        }

        // 프로젝트 설정의 물리 간격을 기억하고 지난 플레이에서 남은 요청을 지운다 (도메인 리로드를 꺼도 안전하게)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart()
        {
            Requests.Clear();
            Scale = 1f;
            _defaultFixedDelta = Time.fixedDeltaTime;
            Time.timeScale = 1f;
        }
    }
}
