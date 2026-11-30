using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 스폰 템포 (공식 HJ23 리듬, 11/24). 한 주기(CycleSeconds) 동안 강도 0~1이 곡선(SpawnTableData.TensionCurve)을 따라
    /// 쉬는 전투 → 몰려오는 전투 → 쉬는 전투로 오르내리고, 주기가 끝나면 처음부터 되풀이한다.
    /// 곡선은 인스펙터의 그래프로 편집한다 (x = 주기 안 위치 0~1, y = 강도). 기본 곡선은 S자처럼 부드럽게 오르내린다.
    /// 몰려오기 끝(PeakEndPosition)에서는 SpawnDirector가 붙잡아 둘 수 있다(Hold): 이번 몰려오기의 특수 몬스터를 다 잡을 때까지
    /// 내려가지 않고 버틴다(최대 시간은 SpawnDirector가 센다). 다 잡으면 SkipTo로 곧장 내려가기부터 이어 간다.
    /// MonoBehaviour가 아니라서 SpawnDirector가 하나 만들어 쓴다.
    /// </summary>
    public sealed class TensionRhythm
    {
        private float _time;

        /// <summary>지금 강도 0~1 (마지막 Tick 기준).</summary>
        public float Intensity { get; private set; } = 1f;

        /// <summary>주기 안 위치 0~1.</summary>
        public float CyclePosition { get; private set; }

        /// <summary>이번 주기 번호 (0부터). 주기가 바뀌면 SpawnDirector가 새 몰려오기를 센다.</summary>
        public int Cycle { get; private set; }

        /// <summary>몰려오기 끝에 붙잡혀 멈춰 있는지 (마지막 Tick 기준).</summary>
        public bool IsHeld { get; private set; }

        /// <summary>판이 시작될 때 주기를 처음(쉬는 구간)부터 다시 센다.</summary>
        public void Reset()
        {
            _time = 0f;
            CyclePosition = 0f;
            Cycle = 0;
            IsHeld = false;
        }

        /// <param name="holdAt">hold가 true면 주기 안 위치가 이 값에 닿았을 때 더 나아가지 않는다</param>
        public void Tick(float deltaTime, AnimationCurve curve, float cycleSeconds, float holdAt, bool hold)
        {
            if (curve == null || curve.length == 0 || cycleSeconds <= 0f)
            {
                Intensity = 1f;
                IsHeld = false;
                return;
            }

            float cycleStart = Cycle * cycleSeconds;
            float holdTime = cycleStart + holdAt * cycleSeconds;
            float next = _time + deltaTime;
            // 붙잡기는 몰려오기 끝을 넘어가려는 순간에만 건다 (이미 넘어간 뒤면 그대로 흘러간다)
            IsHeld = hold && _time <= holdTime && next >= holdTime;
            _time = IsHeld ? holdTime : next;

            Cycle = Mathf.FloorToInt(_time / cycleSeconds);
            CyclePosition = Mathf.Repeat(_time / cycleSeconds, 1f);
            Intensity = Mathf.Clamp01(curve.Evaluate(CyclePosition));
        }

        /// <summary>다음 주기 처음(쉬는 구간)으로 곧장 옮긴다. 습격 방을 다 막았을 때 쉬는 구간을 보상으로 준다 (11/26).</summary>
        public void StartNextCycle(float cycleSeconds)
        {
            if (cycleSeconds <= 0f)
                return;

            Cycle++;
            _time = Cycle * cycleSeconds;
            CyclePosition = 0f;
            IsHeld = false;
        }

        /// <summary>이번 주기 안의 position으로 곧장 옮긴다 (이미 지났으면 그대로). 몰려오기를 일찍 끝낼 때 쓴다.</summary>
        public void SkipTo(float position, float cycleSeconds)
        {
            if (cycleSeconds <= 0f || CyclePosition >= position)
                return;

            _time = (Cycle + position) * cycleSeconds;
            CyclePosition = position;
        }
    }
}
