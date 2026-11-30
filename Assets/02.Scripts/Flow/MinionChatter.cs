using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 잡몹(미니언) 불평 말풍선 (11/27 송재현). 플레이어가 악당이라는 걸 잊지 않게, 평균 MeanInterval초(가안 30초)에 한 번
    /// 플레이어 근처·화면 안의 미니언 하나가 투덜댄다. 옆에 다른 미니언이 있으면 가끔 둘이 주고받는다.
    /// - 적 목록은 EnemyPool.Active를 직접 돈다 (물리 쿼리 안 씀). 풀은 처음 한 번 찾는다.
    /// - 말풍선은 동료 말풍선과 같은 SpeechBubbles를 쓴다 (뼈 색 테두리, MinionChatterData.BubbleSeconds초).
    /// - 게임 시간으로 센다 (일시 정지·스킬 트리 중에는 멈춘다).
    /// 수치·대사는 MinionChatterData (06.ScriptableObjects/Flow/MinionChatter.asset).
    /// </summary>
    public class MinionChatter : MonoBehaviour
    {
        private const float ScreenMargin = 0.08f;   // 화면 가장자리에 걸친 미니언은 말하지 않는다 (판정 여유값)

        [SerializeField] private MinionChatterData _data;
        [Tooltip("비우면 시작할 때 한 번 찾는다")]
        [SerializeField] private EnemyPool _pool;

        private readonly List<EnemyController> _candidates = new List<EnemyController>();
        private readonly HashSet<Transform> _styled = new HashSet<Transform>();
        private float _nextAt;
        private EnemyController _replier;
        private string _replyLine;
        private float _replyAt = -1f;
        private int _lastSingle = -1;
        private int _lastExchange = -1;

        private void Start()
        {
            if (_pool == null)
            {
                _pool = FindFirstObjectByType<EnemyPool>();
            }

            ScheduleNext();
        }

        private void OnDestroy()
        {
            foreach (Transform speaker in _styled)
            {
                SpeechBubbles.ClearStyle(speaker);
            }
        }

        private void Update()
        {
            if (_data == null || _pool == null)
            {
                return;
            }

            if (_replyAt >= 0f && Time.time >= _replyAt)
            {
                _replyAt = -1f;
                if (CanSpeak(_replier))
                {
                    Speak(_replier, _replyLine);
                }
            }

            if (Time.time < _nextAt)
            {
                return;
            }

            if (!TryTalk())
            {
                _nextAt = Time.time + _data.RetrySeconds;
                return;
            }

            ScheduleNext();
        }

        // 평균 MeanInterval초 간격으로 무작위 (지수 분포). 너무 잦지 않게 MinInterval은 쉰다
        private void ScheduleNext()
        {
            if (_data == null)
            {
                return;
            }

            float wait = -Mathf.Log(Mathf.Max(0.0001f, Random.value)) * _data.MeanInterval;
            _nextAt = Time.time + Mathf.Max(_data.MinInterval, wait);
        }

        private bool TryTalk()
        {
            if (!Party.HasPlayer)
            {
                return false;
            }

            Vector3 player = Party.Player.Object.transform.position;
            float maxSqr = _data.MaxDistance * _data.MaxDistance;
            Camera view = Camera.main;
            _candidates.Clear();
            IReadOnlyList<EnemyController> active = _pool.Active;
            for (int i = 0; i < active.Count; i++)
            {
                EnemyController enemy = active[i];
                if (CanSpeak(enemy) && (enemy.transform.position - player).sqrMagnitude <= maxSqr && OnScreen(view, enemy.transform.position))
                {
                    _candidates.Add(enemy);
                }
            }

            if (_candidates.Count == 0)
            {
                return false;
            }

            EnemyController speaker = _candidates[Random.Range(0, _candidates.Count)];
            EnemyController partner = NearestOther(speaker);
            if (partner != null && _data.Exchanges.Length > 0 && Random.value < _data.ExchangeChance)
            {
                MinionChatterData.Exchange exchange = _data.Exchanges[PickIndex(_data.Exchanges.Length, ref _lastExchange)];
                Speak(speaker, exchange.First);
                _replier = partner;
                _replyLine = exchange.Reply;
                _replyAt = Time.time + _data.ReplyDelay;
                return true;
            }

            if (_data.Singles.Length == 0)
            {
                return false;
            }

            Speak(speaker, _data.Singles[PickIndex(_data.Singles.Length, ref _lastSingle)]);
            return true;
        }

        private EnemyController NearestOther(EnemyController speaker)
        {
            EnemyController nearest = null;
            float best = _data.ReplyRadius * _data.ReplyRadius;
            foreach (EnemyController other in _candidates)
            {
                if (other == speaker)
                {
                    continue;
                }

                float sqr = (other.transform.position - speaker.transform.position).sqrMagnitude;
                if (sqr <= best)
                {
                    best = sqr;
                    nearest = other;
                }
            }

            return nearest;
        }

        // 같은 대사가 연달아 나오지 않게 고른다
        private static int PickIndex(int count, ref int last)
        {
            int index = Random.Range(0, count);
            if (count > 1 && index == last)
            {
                index = (index + 1 + Random.Range(0, count - 1)) % count;
            }

            last = index;
            return index;
        }

        private static bool CanSpeak(EnemyController enemy)
        {
            return enemy != null && enemy.isActiveAndEnabled && enemy.Type == EnemyType.Minion && enemy.Health != null && enemy.Health.IsAlive &&
                   enemy.CurrentState != enemy.SpawnState;
        }

        private static bool OnScreen(Camera view, Vector3 position)
        {
            if (view == null)
            {
                return true;
            }

            Vector3 p = view.WorldToViewportPoint(position);
            return p.z > 0f && p.x > ScreenMargin && p.x < 1f - ScreenMargin && p.y > ScreenMargin && p.y < 1f - ScreenMargin;
        }

        private void Speak(EnemyController enemy, string line)
        {
            Transform anchor = enemy.transform;
            if (_styled.Add(anchor))
            {
                SpeechBubbles.SetStyle(anchor, new SpeechBubbles.SpeakerStyle { Tint = _data.Tint, Seconds = _data.BubbleSeconds });
            }

            SpeechBubbles.Say(anchor, line, SpeechKind.Accept);
        }
    }
}
