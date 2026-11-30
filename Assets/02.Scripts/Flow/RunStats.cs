using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 한 판의 기록 (JH40): 플레이 시간과 연계 공격 횟수. 처치 수는 BoneCounter(JH24)가 센다.
    /// 플레이 시간은 GameFlow가 Playing인 동안의 게임 시간이다. 결과 화면·스킬 트리로 멈춘 시간은 빠지고,
    /// 핑 휠 슬로우(최대 2초) 동안은 느리게 흐른다.
    /// 연계 횟수는 GameEvents.ComboHit(두 명 이상이 같은 적을 친 적중) 수다.
    /// 씬이나 Run 프리팹에 붙이고 GameFlow만 연결하면 된다. 씬을 다시 불러오면 0부터 센다.
    /// </summary>
    public class RunStats : MonoBehaviour
    {
        [Tooltip("이 판의 진행 상태. Playing인 동안만 시간을 잰다. 비우면 시작부터 계속 잰다")]
        [SerializeField] private GameFlow _flow;

        /// <summary>플레이 시간 (초).</summary>
        public float PlaySeconds { get; private set; }

        /// <summary>연계 공격 적중 수.</summary>
        public int ComboHits { get; private set; }

        /// <summary>플레이 시간을 "분:초"로 (예: 4:07).</summary>
        public string PlayTimeText
        {
            get
            {
                int total = Mathf.FloorToInt(PlaySeconds);
                return $"{total / 60}:{total % 60:00}";
            }
        }

        private void OnEnable()
        {
            GameEvents.ComboHit += OnComboHit;
        }

        private void OnDisable()
        {
            GameEvents.ComboHit -= OnComboHit;
        }

        private void Update()
        {
            if (_flow == null || _flow.State == RunState.Playing)
            {
                PlaySeconds += Time.deltaTime;
            }
        }

        private void OnComboHit(int attackers)
        {
            if (_flow == null || _flow.State == RunState.Playing)
            {
                ComboHits++;
            }
        }
    }
}
