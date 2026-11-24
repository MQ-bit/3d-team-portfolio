using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 스폰 템포 (공식 HJ23 리듬, 11/24). 한 주기(CycleSeconds) 동안 강도 0~1이 곡선(SpawnTableData.TensionCurve)을 따라
    /// 쉬는 전투 → 몰려오는 전투 → 쉬는 전투로 오르내리고, 주기가 끝나면 처음부터 되풀이한다.
    /// 곡선은 인스펙터의 그래프로 편집한다 (x = 주기 안 위치 0~1, y = 강도). 기본 곡선은 S자처럼 부드럽게 오르내린다.
    /// SpawnDirector가 강도로 Minion 목표 수를 줄이고 늘리며, 특수 몬스터·폭탄병은 강도가 기준 이상일 때만 새로 낸다.
    /// MonoBehaviour가 아니라서 SpawnDirector가 하나 만들어 쓴다.
    /// </summary>
    public sealed class TensionRhythm
    {
        private float _time;

        /// <summary>지금 강도 0~1 (마지막 Tick 기준).</summary>
        public float Intensity { get; private set; } = 1f;

        /// <summary>주기 안 위치 0~1.</summary>
        public float CyclePosition { get; private set; }

        /// <summary>판이 시작될 때 주기를 처음(쉬는 구간)부터 다시 센다.</summary>
        public void Reset()
        {
            _time = 0f;
            CyclePosition = 0f;
        }

        public void Tick(float deltaTime, AnimationCurve curve, float cycleSeconds)
        {
            if (curve == null || curve.length == 0 || cycleSeconds <= 0f)
            {
                Intensity = 1f;
                return;
            }

            _time += deltaTime;
            CyclePosition = Mathf.Repeat(_time / cycleSeconds, 1f);
            Intensity = Mathf.Clamp01(curve.Evaluate(CyclePosition));
        }
    }
}
