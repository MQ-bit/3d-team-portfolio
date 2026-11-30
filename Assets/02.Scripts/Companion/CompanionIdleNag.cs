using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 지시 없음 눈치 말풍선 (11/28 송재현). 마지막 핑 뒤 IdleSeconds초 동안 핑이 없으면
    /// 움직일 수 있는 동료 하나가 핑 조작 알림이나 가벼운 장난을 말한다. 그 뒤에도 핑이 없으면 RepeatSeconds초마다 한 번씩만.
    /// - 핑은 GameEvents.PingIssued를 구독해서 안다. 동료가 합류하거나 플레이어가 되살아나면 다시 센다.
    /// - 동료 목록은 Party.Members를 직접 돈다 (물리 쿼리 안 씀).
    /// - 게임 시간으로 센다 (일시 정지·스킬 트리 중에는 멈춘다).
    /// 수치·대사는 CompanionIdleNagData (06.ScriptableObjects/Companion/CompanionIdleNag.asset).
    /// </summary>
    public class CompanionIdleNag : MonoBehaviour
    {
        [SerializeField] private CompanionIdleNagData _data;

        private readonly List<CompanionBrain> _candidates = new List<CompanionBrain>();
        private float _nextAt;
        private int _lastTip = -1;
        private int _lastTease = -1;

        private void OnEnable()
        {
            GameEvents.PingIssued += OnPing;
            GameEvents.CompanionJoined += OnJoined;
            GameEvents.PlayerRespawned += ResetIdle;
            ResetIdle();
        }

        private void OnDisable()
        {
            GameEvents.PingIssued -= OnPing;
            GameEvents.CompanionJoined -= OnJoined;
            GameEvents.PlayerRespawned -= ResetIdle;
        }

        private void OnPing(PingInfo ping) => ResetIdle();
        private void OnJoined(ClassType classType) => ResetIdle();

        private void ResetIdle()
        {
            if (_data != null)
            {
                _nextAt = Time.time + _data.IdleSeconds;
            }
        }

        private void Update()
        {
            if (_data == null || Time.time < _nextAt)
            {
                return;
            }

            _nextAt = Time.time + (TryNag() ? _data.RepeatSeconds : _data.RetrySeconds);
        }

        private bool TryNag()
        {
            if (!Party.HasPlayer)
            {
                return false;
            }

            _candidates.Clear();
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMember member = members[i];
                if (!member.IsPlayer && member.Object != null && member.Object.TryGetComponent(out CompanionBrain brain) && brain.IsAvailable)
                {
                    _candidates.Add(brain);
                }
            }

            if (_candidates.Count == 0)
            {
                return false;
            }

            bool tip = _data.Tips.Length > 0 && (_data.Teases.Length == 0 || Random.value < _data.TipChance);
            string line = tip ? _data.Tips[PickIndex(_data.Tips.Length, ref _lastTip)]
                : _data.Teases.Length > 0 ? _data.Teases[PickIndex(_data.Teases.Length, ref _lastTease)] : null;
            if (line == null)
            {
                return false;
            }

            SpeechBubbles.Say(_candidates[Random.Range(0, _candidates.Count)].transform, line, SpeechKind.Accept);
            return true;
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
    }
}
