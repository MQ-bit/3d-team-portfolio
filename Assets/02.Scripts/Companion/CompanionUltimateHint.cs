using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료가 궁극기 지시 타이밍을 말풍선으로 요청한다 (UltimateHintData). 합류한 동료에게만 동작한다.
    /// 판정은 실제 궁극기와 같은 기준을 쓴다 (CompanionSkillUser.TryGetUltimateChance): 쿨타임이 끝났고, 넘어짐·자리 잡기 중이 아니며,
    /// 지금 지시하면 걸어가지 않고 바로 쓸 수 있고, 원거리라면 안전하다. 그때 범위 안 적 점수가 기준 이상이 잠깐 이어지면 말한다.
    /// 같은 동료는 CooldownSeconds, 파티 전체는 PartyGapSeconds 동안 다시 말하지 않는다.
    /// CompanionSpawner가 동료를 만들 때 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CompanionUltimateHint : MonoBehaviour
    {
        private static float _partyNextHint;

        private UltimateHintData _data;
        private Companion _companion;
        private CompanionSkillUser _skillUser;
        private float _nextCheck;
        private float _goodSince = -1f;
        private float _nextHint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _partyNextHint = 0f;
        }

        public void Init(UltimateHintData data, Companion companion)
        {
            _data = data;
            _companion = companion;
            if (_data == null || _companion == null)
            {
                enabled = false;
            }
        }

        private void Update()
        {
            float now = Time.time;
            if (_data == null || now < _nextCheck)
            {
                return;
            }

            _nextCheck = now + _data.CheckInterval;
            if (!IsGoodMoment())
            {
                _goodSince = -1f;
                return;
            }

            if (_goodSince < 0f)
            {
                _goodSince = now;
            }

            if (now - _goodSince < _data.HoldSeconds || now < _nextHint || now < _partyNextHint)
            {
                return;
            }

            string line = _data.PickLine(_companion.Class);
            if (line == null)
            {
                return;
            }

            // 말풍선만으로는 어떤 키를 눌러야 하는지 몰라서, 머리 위에 숫자 키와 "궁극기"를 함께 띄운다 (11/23)
            int key = CompanionCommands.KeyOf(gameObject);
            SpeechBubbles.Say(transform, key > 0 ? $"{line} [{key}]" : line, SpeechKind.Alert);
            if (key > 0)
            {
                UltimateRequestPrompt.Show(transform, _companion.Class, key, _data.CooldownSeconds);
            }
            _nextHint = now + _data.CooldownSeconds;
            _partyNextHint = now + _data.PartyGapSeconds;
            _goodSince = -1f;
        }

        private bool IsGoodMoment()
        {
            if (_companion.State != RescueState.Joined)
            {
                return false;
            }

            // 뇌는 합류할 때 CompanionSkillUser를 붙이므로 처음 필요할 때 찾는다
            if (_skillUser == null && !TryGetComponent(out _skillUser))
            {
                return false;
            }

            return _skillUser.TryGetUltimateChance(_data.SpecialScore, out float score) && score >= _data.MinScore;
        }
    }
}
