using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 노릴 대상을 고른다: Party.Members 중 살아 있는 가장 가까운 대상 (HJ08).
    /// 매 프레임 고르지 않고 EnemyData.RetargetInterval마다, 새 후보가 EnemyData.RetargetSwitchMargin 이상 더 가까울 때만 바꿔서 대상이 흔들리지 않게 한다.
    /// avoidIncapacitated(Brute, 기획 7.4)면 넘어짐·붙잡힘 상태가 아닌 대상을 먼저 고르고, 지금 대상이 무력화되면
    /// 거리 여유 없이 다른 대상으로 바꾼다. 무력화되지 않은 대상이 없으면 무력화된 대상을 그대로 노린다(공격 여부는 Behaviour가 정한다).
    /// preferIncapacitatedRange(11/26 송재현, 미니언·폭탄병)가 0보다 크면 그 거리 안의 넘어지거나 붙잡힌 대상을 거리 여유 없이 먼저 노린다
    /// (로그가 붙잡고 브루트가 넘어뜨린 대상에 잡몹이 몰려든다).
    /// EnemyController가 하나씩 갖는다.
    /// </summary>
    public sealed class TargetSelector
    {
        // 여러 적이 같은 프레임에 몰려 계산하지 않도록 간격을 조금씩 흩뜨린다
        private const float RetargetJitter = 0.1f;

        private float _timer;

        // PartyMember는 struct라 null 대신 HasCurrent로 있는지 나타낸다
        public PartyMember Current { get; private set; }
        public bool HasCurrent { get; private set; }

        /// <param name="retargetInterval">다시 고르는 간격(초). EnemyData.RetargetInterval</param>
        /// <param name="switchMargin">새 후보가 이만큼(m) 더 가까워야 바꾼다. EnemyData.RetargetSwitchMargin</param>
        /// <param name="preferIncapacitatedRange">이 거리(m) 안의 무력화된 대상을 먼저 노린다. 0이면 끔. EnemyData.PreferIncapacitatedRange</param>
        public void Tick(Vector3 self, float deltaTime, bool avoidIncapacitated, float retargetInterval, float switchMargin,
                         float preferIncapacitatedRange = 0f)
        {
            // 대상이 쓰러지거나 사라지면 기다리지 않고 바로 다시 고른다
            if (HasCurrent && !IsValid(Current))
            {
                Clear();
            }

            _timer -= deltaTime;
            if (_timer > 0f)
                return;
            _timer = retargetInterval + Random.Range(0f, RetargetJitter);

            if (!TryFindNearest(self, avoidIncapacitated, out PartyMember best, out float bestSqr))
            {
                Drop();     // Clear()를 쓰면 타이머가 0이 되어 대상이 없을 때 매 프레임 스캔한다
                return;
            }

            if (preferIncapacitatedRange > 0f && TryFindIncapacitated(self, preferIncapacitatedRange, out PartyMember downed))
            {
                Current = downed;
                HasCurrent = true;
                return;
            }

            if (!HasCurrent)
            {
                Current = best;
                HasCurrent = true;
                return;
            }

            // 지금 대상이 넘어지거나 붙잡혔고 멀쩡한 대상이 있으면 거리와 상관없이 바꾼다
            if (avoidIncapacitated && IsIncapacitated(Current) && !IsIncapacitated(best))
            {
                Current = best;
                return;
            }

            float currentDistance = HorizontalDistance(Current.Object.transform.position, self);
            if (Mathf.Sqrt(bestSqr) + switchMargin < currentDistance)
                Current = best;
        }

        /// <summary>풀 반환 때 부른다. 다음 Tick에서 바로 다시 고른다.</summary>
        public void Clear()
        {
            Drop();
            _timer = 0f;
        }

        // 타이머는 건드리지 않고 대상만 비운다
        private void Drop()
        {
            Current = default;
            HasCurrent = false;
        }

        /// <summary>
        /// 넘어짐·붙잡힘 상태인지. 상태 수신기가 없는 대상(JU12 전)은 무력화되지 않은 것으로 본다.
        /// </summary>
        public static bool IsIncapacitated(PartyMember member)
        {
            IStatusReceiver status = member.Status;
            return status != null && (status.Has(StatusType.Knockdown) || status.Has(StatusType.Grabbed));
        }

        private static bool TryFindNearest(Vector3 self, bool avoidIncapacitated, out PartyMember best, out float bestSqr)
        {
            best = default;
            bestSqr = float.MaxValue;
            bool found = false;
            bool bestIncapacitated = false;

            // foreach 대신 인덱스로 돌아 열거자 할당을 피한다
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMember member = members[i];
                if (!IsValid(member))
                    continue;

                Vector3 offset = member.Object.transform.position - self;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                // 무력화를 피하면: 멀쩡한 대상이 무력화된 대상보다 항상 앞선다. 같은 부류끼리는 가까운 쪽
                bool incapacitated = avoidIncapacitated && IsIncapacitated(member);
                bool better = !found
                    || (incapacitated == bestIncapacitated ? sqr < bestSqr : bestIncapacitated);
                if (better)
                {
                    best = member;
                    bestSqr = sqr;
                    bestIncapacitated = incapacitated;
                    found = true;
                }
            }

            return found;
        }

        // range 안에서 가장 가까운, 넘어지거나 붙잡힌 대상
        private static bool TryFindIncapacitated(Vector3 self, float range, out PartyMember found)
        {
            found = default;
            float bestSqr = range * range;
            bool any = false;
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMember member = members[i];
                if (!IsValid(member) || !IsIncapacitated(member))
                    continue;

                Vector3 offset = member.Object.transform.position - self;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    found = member;
                    bestSqr = sqr;
                    any = true;
                }
            }

            return any;
        }

        // 쓰러진 동료도 목록에 남아 있으므로 체력으로 거른다.
        // 살아 있어도 꺼졌거나 Party에서 빠졌으면(이탈·리스폰 중) 대상이 아니다. 안 거르면 2m 교체 조건 때문에 영영 못 놓는다
        private static bool IsValid(PartyMember member)
        {
            return member.Object != null && member.Object.activeInHierarchy
                && member.Health != null && member.Health.IsAlive
                && IsInParty(member.Object);
        }

        // Party는 최대 3명이라 매 프레임 돌아도 부담이 없다
        private static bool IsInParty(GameObject target)
        {
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].Object == target)
                    return true;
            }

            return false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}