using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료의 스킬 사용 (JH19-1~4, 동료 AI·핑 구현 명세 10장, 11/13 확정·11/16 결정).
    /// - Q·E (JH19-4): 스킬 범위 안에 적이 기준 수 이상 모이면 스스로 쓴다. 한 동료는 Q·E 사이, 동료끼리는 스킬 사이에 간격을 둔다.
    /// - 궁극기: 11/26 회의로 동료 궁극기 지시를 뺐다 (숫자 키·요청 말풍선·지시 힌트 없음). 아래 지시 코드는 불리지 않는다.
    ///   (예전) 궁극기 (JH19-1~3): 숫자 키 지시(CompanionBrain.TryUseCompanionSkill)를 받으면 '간다!'로 대답하고,
    ///   쓰기 좋은 자리로 간 뒤 쓴다. 자리 잡는 중 같은 키를 다시 누르면 바로 쓰고, 칠 적이 없으면 취소한다.
    ///   지시 예약 (11/23): 다른 스킬 시전·회피 중이라 지금 못 쓰지만 쿨타임은 찼으면 거절하지 않고 예약해 두었다가,
    ///   끝나는 대로 자리를 잡고 쓴다. 예약은 자리 잡는 시간(UltSetupSeconds) 안에 못 쓰면 취소한다.
    /// - 메이지 연계 (11/26): 내가 연 중독의 구슬(Q) 마나 증폭 공간 안에 적이 있으면 마력 폭풍(E)을 그 안에 터뜨린다 (피해·범위 ZoneAmplify배).
    ///   공간이 열려 있는 짧은 동안 놓치지 않게 이때는 혼자 쓰는 간격(SkillSelfGap)과 최소 적 수를 따지지 않는다.
    /// 자리를 잡는 동안(IsSettingUp)은 뇌가 이동을 이 컴포넌트에 넘긴다. 시전·쿨타임·해금 확인은 몸의 ISkillCaster(PlayerSkill)가 한다.
    /// 수치는 CompanionData(가안)와 SkillData(사거리·반경)에서 읽는다. 스킬이 있는 몸이면 뇌가 Awake에서 붙인다.
    /// </summary>
    [RequireComponent(typeof(CompanionBrain))]
    public class CompanionSkillUser : MonoBehaviour
    {
        // 범위 반경을 SkillData에서 찾을 때 보는 이름 (재설계로 스킬마다 이름이 다르다)
        private static readonly string[] AreaKeys = { Stat.Radius, "SplitRadius", "PullRadius", "MaxRadius" };

        // 연출: 지시하는 플레이어 말풍선을 먼저 읽게 동료 대답을 조금 늦춘다 (핑 대답과 같은 값)
        private const float CommandReplyDelay = 0.3f;

        // 동료끼리 스킬 간격: 마지막으로 어느 동료든 스킬을 쓴 시각
        private static float _partyLastCast = float.NegativeInfinity;

        private CompanionBrain _brain;
        private ISkillCaster _caster;
        private ICompanionMotor _motor;
        private SkillCooldowns _cooldowns;

        private float _thinkTimer;
        private float _selfNextCast;
        private bool _settingUp;
        private float _setupDeadline;
        private bool _reserved;          // 다른 행동이 끝나면 궁극기를 쓰도록 예약됨
        private float _reserveDeadline;
        private bool _castAsap;          // 자리 잡는 중 다시 눌렀다: 쓸 수 있게 되는 즉시 그 자리에서 쓴다

        /// <summary>궁극기를 쓰려고 자리를 잡는 중. 이 동안 뇌는 이동하지 않고 Q·E도 쓰지 않는다.</summary>
        public bool IsSettingUp => _settingUp;

        private CompanionData Data => _brain.Config.Companion;
        private ClassStatsData Stats => _brain.Config.GetClass(_brain.Class);
        private SkillSlot UltimateSlot => Stats != null ? Stats.CompanionSkillSlot : SkillSlot.R;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _partyLastCast = float.NegativeInfinity;
        }

        private void Awake()
        {
            _brain = GetComponent<CompanionBrain>();
            _caster = GetComponent<ISkillCaster>();
            TryGetComponent(out _motor);
            TryGetComponent(out _cooldowns);
        }

        private void OnDisable()
        {
            CancelUltimate();
        }

        private void CancelUltimate()
        {
            _settingUp = false;
            _reserved = false;
            _castAsap = false;
        }

        // 쿨타임·충전은 찼는지 (CanCast가 false여도 다른 스킬·회피가 끝나면 쓸 수 있는 상태인지 가린다)
        private bool IsSkillReady(SkillSlot slot)
        {
            return _cooldowns != null && _cooldowns.GetCharges(slot) > 0 && _cooldowns.HasEnoughClassResource(slot);
        }

        /// <summary>
        /// 숫자 키 궁극기 지시. 받아들였으면 true. 쿨타임·해금 전·넘어짐·붙잡힘이면 회색 말풍선으로 거절하고 쿨타임을 쓰지 않는다.
        /// </summary>
        /// <summary>궁극기 지시를 받아 아직 쓰기 전 (자리 잡는 중이거나 하던 행동 뒤로 예약됨).</summary>
        public bool IsUltimatePending => _settingUp || _reserved;

        public bool TryCommandUltimate()
        {
            // 플레이어가 조종 중인 몸(뇌가 꺼져 있다)이나 쓰러진 동료는 대답하지 않는다
            if (!_brain.enabled || _caster == null || Stats == null || _brain.Health == null || !_brain.Health.IsAlive)
                return false;

            if (!_brain.IsAvailable)
            {
                Say("지금은 못 써!", SpeechKind.Unable, CommandReplyDelay);
                return false;
            }

            // 자리 잡는 중 다시 누르면 바로 쓴다. 지금 다른 행동 중이면 끝나는 즉시 쓴다
            if (_settingUp)
            {
                if (_caster.CanCast(UltimateSlot))
                    return CastUltimate();

                _castAsap = true;
                return true;
            }

            if (_reserved)
                return true;

            SkillSlot slot = UltimateSlot;
            // 뼈로 아직 궁극기를 열지 않았다 (동료는 플레이어가 연 스킬만 쓴다, 11/23 성장 개편)
            if (BoneWallet.Current != null && !BoneWallet.Current.IsUnlocked(slot))
            {
                Say("궁극기를 아직 못 배웠어!", SpeechKind.Unable, CommandReplyDelay);
                return false;
            }

            if (!FindUltimateCenter(out _))
            {
                Say("칠 게 없어!", SpeechKind.Unable, CommandReplyDelay);
                return false;
            }

            if (!_caster.CanCast(slot))
            {
                // 다른 스킬·회피 중이지만 쿨타임은 찼다 → 지시를 씹지 않고 예약한다
                if (IsSkillReady(slot))
                {
                    _reserved = true;
                    _reserveDeadline = Time.time + Data.UltSetupSeconds;
                    Say("이것만 끝내고!", SpeechKind.Accept, CommandReplyDelay);
                    return true;
                }

                Say("아직 못 써!", SpeechKind.Unable, CommandReplyDelay);
                return false;
            }

            _settingUp = true;
            _setupDeadline = Time.time + Data.UltSetupSeconds;
            Say("간다!", SpeechKind.Accept, CommandReplyDelay);
            return true;
        }

        private void Update()
        {
            if (!_brain.enabled || _caster == null || _motor == null || Stats == null)
            {
                CancelUltimate();
                return;
            }

            if (!_brain.IsAvailable)
            {
                CancelUltimate();
                return;
            }

            if (_reserved)
            {
                UpdateReserved();
                return;
            }

            if (_settingUp)
            {
                UpdateSetup();
                return;
            }

            _thinkTimer -= Time.deltaTime;
            if (_thinkTimer > 0f)
                return;

            // 판단 주기는 뇌와 같다
            _thinkTimer = Data.ThinkInterval;
            TryAutoCast();
        }

        // ---------------------------------------------------------------- 궁극기 (JH19-1~3)

        // 예약: 지금 하던 행동이 끝나 쓸 수 있게 되면 평소처럼 자리를 잡고 쓴다. 이 동안 Q·E는 새로 쓰지 않는다
        private void UpdateReserved()
        {
            if (Time.time >= _reserveDeadline)
            {
                Say("놓쳤어!", SpeechKind.Unable);
                CancelUltimate();
                return;
            }

            if (!_caster.CanCast(UltimateSlot))
                return;

            _reserved = false;
            if (!FindUltimateCenter(out _))
            {
                Say("칠 게 없어!", SpeechKind.Unable);
                return;
            }

            _settingUp = true;
            _setupDeadline = Time.time + Data.UltSetupSeconds;
        }

        private void UpdateSetup()
        {
            if (!FindUltimateCenter(out Vector3 center))
            {
                Say("칠 게 없어!", SpeechKind.Unable);
                _settingUp = false;
                return;
            }

            SkillData skill = Stats.GetSkill(UltimateSlot);
            bool safe = IsSafeToCast();
            // 회피 등으로 잠깐 못 쓰는 동안은 지시를 버리지 않고 기다린다
            bool canCastNow = _caster.CanCast(UltimateSlot);
            if (canCastNow && (_castAsap || (InCastPosition(skill, center) && safe)))
            {
                CastUltimate();
                return;
            }

            // 시간이 다 되면 그 자리에서 쓴다. 단, 지금 쓰면 위험하면(붙은 적, 낮은 체력) 쿨타임을 쓰지 않고 취소한다
            if (Time.time >= _setupDeadline)
            {
                if (safe && canCastNow)
                {
                    CastUltimate();
                }
                else
                {
                    Say(safe ? "놓쳤어!" : "지금은 위험해!", SpeechKind.Unable);
                    CancelUltimate();
                }

                return;
            }

            // 위험 경고를 피하는 중이면 뇌가 움직인다 (CompanionBrain.Execute)
            if (_brain.Action == CompanionAction.Dodge)
                return;

            _motor.MoveTo(ApproachPoint(skill, center), true);
        }

        private bool CastUltimate()
        {
            CancelUltimate();
            SkillSlot slot = UltimateSlot;
            if (!FindUltimateCenter(out Vector3 center))
            {
                Say("칠 게 없어!", SpeechKind.Unable);
                return false;
            }

            if (!_caster.CanCast(slot) || !_caster.TryCast(slot, center))
            {
                Say("아직 못 써!", SpeechKind.Unable);
                return false;
            }

            _motor.Stop();
            MarkCast();
            return true;
        }

        /// <summary>
        /// 궁극기 지시 힌트용 (CompanionUltimateHint). 지금 지시하면 자리 잡으러 가지 않고 바로 쓸 수 있으면 true이고,
        /// 노릴 무리의 점수(범위 안 적 수, 특수 몬스터는 specialScore점)를 돌려준다.
        /// 지시를 받아들이는 조건(TryCommandUltimate)과 시전 조건(InCastPosition·IsSafeToCast)을 그대로 쓴다.
        /// </summary>
        public bool TryGetUltimateChance(float specialScore, out float score)
        {
            score = 0f;
            if (!_brain.enabled || _caster == null || Stats == null || _brain.Health == null || !_brain.Health.IsAlive
                || !_brain.IsAvailable || _settingUp || _reserved || !_caster.CanCast(UltimateSlot))
            {
                return false;
            }

            SkillData skill = Stats.GetSkill(UltimateSlot);
            if (!FindUltimateCenter(out Vector3 center) || !InCastPosition(skill, center) || !IsSafeToCast())
                return false;

            float radiusSqr = AreaRadius(skill) * AreaRadius(skill);
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (CombatRegistry.IsAlive(threat) && CombatRegistry.FlatSqr(threat.PingTransform.position - center) <= radiusSqr)
                    score += threat.IsSpecial ? specialScore : 1f;
            }

            return true;
        }

        // 궁극기를 노릴 무리: 탐지 거리 안의 적 중 범위 안에 가장 많이 모인 곳 (자리를 잡으러 갈 수 있으므로 사거리 밖도 본다)
        private bool FindUltimateCenter(out Vector3 center)
        {
            SkillData skill = Stats.GetSkill(UltimateSlot);
            float reach = Mathf.Max(Data.DetectRange, Range(skill));
            return FindCrowd(transform.position, reach, AreaRadius(skill), out center, out int count) && count > 0;
        }

        private bool InCastPosition(SkillData skill, Vector3 center)
        {
            float range = Range(skill);
            // 사거리 끝까지 붙지 않고 이 비율 안쪽에서 쓴다 (조준점이 조금 움직여도 닿게)
            float limit = range > 0f ? range * Data.SkillRangeSlack : AreaRadius(skill);
            return CombatRegistry.FlatSqr(center - transform.position) <= limit * limit;
        }

        // 사거리가 있으면 무리에서 사거리의 SkillApproachRatio(70%) 떨어진 지점(지금 있는 쪽), 없으면(광폭화) 무리 안으로
        private Vector3 ApproachPoint(SkillData skill, Vector3 center)
        {
            float range = Range(skill);
            if (range <= 0f)
                return center;

            Vector3 away = transform.position - center;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                return transform.position;

            return center + away.normalized * (range * Data.SkillApproachRatio);
        }

        // ---------------------------------------------------------------- Q·E 스스로 쓰기 (JH19-4)

        // Q·E 중 지금 쓸 수 있는 것을 둘 다 따져, 더 많은 적을 맞히는 쪽을 쓴다.
        // 같으면 쿨타임이 긴(무거운) 스킬을 먼저 써서, 짧은 스킬만 계속 쓰고 긴 스킬은 묵히는 일을 막는다
        private void TryAutoCast()
        {
            float now = Time.time;
            if (now - _partyLastCast < Data.SkillPartyGap || !IsSafeToCast())
                return;

            // 메이지 연계: 내 중독의 구슬 공간에 적이 있으면 마력 폭풍을 그 안에 (혼자 쓰는 간격 무시)
            if (TryVenomCombo(out Vector3 comboCenter) && _caster.TryCast(SkillSlot.E, comboCenter))
            {
                _selfNextCast = now + Data.SkillSelfGap;
                MarkCast();
                return;
            }

            if (now < _selfNextCast)
                return;

            bool hasQ = EvaluateAutoCast(SkillSlot.Q, out Vector3 qCenter, out int qCount, out float qCooldown);
            bool hasE = EvaluateAutoCast(SkillSlot.E, out Vector3 eCenter, out int eCount, out float eCooldown);
            if (!hasQ && !hasE)
                return;

            bool useE = hasE && (!hasQ || eCount > qCount || (eCount == qCount && eCooldown > qCooldown));
            SkillSlot slot = useE ? SkillSlot.E : SkillSlot.Q;
            if (!_caster.TryCast(slot, useE ? eCenter : qCenter))
                return;

            _selfNextCast = now + Data.SkillSelfGap;
            MarkCast();
        }

        /// <summary>그 슬롯을 지금 쓸 수 있고 범위 안에 적이 기준 수 이상이면 true. 조준점·맞힐 적 수·쿨타임을 돌려준다.</summary>
        private bool EvaluateAutoCast(SkillSlot slot, out Vector3 center, out int count, out float cooldown)
        {
            center = transform.position;
            count = 0;
            cooldown = 0f;
            if (slot == UltimateSlot)
                return false;

            SkillData skill = Stats.GetSkill(slot);
            if (skill == null || !_caster.CanCast(slot))
                return false;

            cooldown = skill.Get(Stat.Cooldown, 1);
            float range = Range(skill);
            float radius = AreaRadius(skill);
            Vector3 me = transform.position;

            // 뇌가 치고 있는 적(공격 핑 대상 포함)이 범위 안이고 무리가 충분하면 그쪽을 노린다
            ICompanionThreat focus = _brain.AttackTarget;
            if (range > 0f && CombatRegistry.IsAlive(focus)
                && CombatRegistry.FlatSqr(focus.PingTransform.position - me) <= range * range)
            {
                int focusCount = CombatRegistry.CountNear(focus.PingTransform.position, radius);
                if (focusCount >= Data.SkillMinTargets)
                {
                    center = focus.PingTransform.position;
                    count = focusCount;
                    return true;
                }
            }

            return FindCrowd(me, range, radius, out center, out count) && count >= Data.SkillMinTargets;
        }

        // 내가 연 마나 증폭 공간 안에 살아 있는 적이 있고, 그 공간이 마력 폭풍 사거리 안이면 조준점(공간 안 적이 가장 많은 곳)
        private bool TryVenomCombo(out Vector3 center)
        {
            center = transform.position;
            if (_brain.Class != ClassType.Mage || !VenomOrbSkill.TryGetZone(gameObject, out Vector3 zone, out float zoneRadius))
                return false;

            SkillData storm = Stats.GetSkill(SkillSlot.E);
            if (storm == null || SkillSlot.E == UltimateSlot || !_caster.CanCast(SkillSlot.E))
                return false;

            float range = Range(storm);
            if (range > 0f && CombatRegistry.FlatSqr(zone - transform.position) > (range + zoneRadius) * (range + zoneRadius))
                return false;

            if (!FindCrowd(zone, zoneRadius, AreaRadius(storm), out center, out int count) || count == 0)
                return false;

            // 사거리 밖이면 사거리 끝까지만 (마력 폭풍은 조준 지점이 메이지 기준 최대 Range)
            Vector3 offset = center - transform.position;
            offset.y = 0f;
            if (range > 0f && offset.magnitude > range)
                center = transform.position + offset.normalized * range;
            return true;
        }

        // ---------------------------------------------------------------- 공용

        private void MarkCast()
        {
            _partyLastCast = Time.time;
        }

        // 살아남는 게 먼저다: 물러나거나 경고를 피하는 중, 또는 체력이 물러날 기준 아래면 스킬을 미룬다 (원거리 직업).
        // 마법 준비 중 피격되면 시전이 취소되고 관통 광선·마력 구체는 쓰는 동안 제자리에 묶이므로,
        // 메이지는 가까이 붙은 적이 없을 때만 쓴다 (11/16 결정: 피격 취소 유지)
        private bool IsSafeToCast()
        {
            CompanionProfile profile = _brain.Profile;
            if (profile == null || !profile.IsRanged)
                return true;

            if (_brain.Action == CompanionAction.Retreat || _brain.Action == CompanionAction.Dodge)
                return false;

            if (_brain.Health != null && _brain.Health.Ratio < profile.RetreatHpRatio)
                return false;

            // 적의 공격 경고 범위 안이면 시전하지 않는다. 시전 중에 경고를 피하려고 회피하면 시전이 끊긴다 (11/24)
            float now = Time.time;
            foreach (DangerZone zone in CombatRegistry.Zones)
            {
                if (zone != null && now <= zone.HitTime && zone.Contains(transform.position, 0.6f))
                    return false;
            }

            return _brain.Class != ClassType.Mage
                   || CombatRegistry.CountNear(transform.position, Data.CasterSafeDistance) == 0;
        }

        /// <summary>
        /// from에서 reach 안의 적을 중심 후보로, 반경 radius 안에 적이 가장 많은 곳을 고른다 (같으면 가까운 쪽).
        /// reach가 0이면(사거리 없는 스킬: 소용돌이) 자기 위치가 중심이다.
        /// shortcut: 직사각형(화살비)·직선 범위도 원으로 어림한다. 적은 동시 25마리 안팎이라 이중 반복으로 충분하다.
        /// </summary>
        private static bool FindCrowd(Vector3 from, float reach, float radius, out Vector3 center, out int count)
        {
            if (reach <= 0f)
            {
                center = from;
                count = CombatRegistry.CountNear(from, radius);
                return count > 0;
            }

            center = from;
            count = 0;
            float bestDistance = float.MaxValue;
            float reachSqr = reach * reach;
            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!CombatRegistry.IsAlive(threat))
                    continue;

                Vector3 position = threat.PingTransform.position;
                float distance = CombatRegistry.FlatSqr(position - from);
                if (distance > reachSqr)
                    continue;

                int near = CombatRegistry.CountNear(position, radius);
                if (near > count || (near == count && distance < bestDistance))
                {
                    count = near;
                    center = position;
                    bestDistance = distance;
                }
            }

            return count > 0;
        }

        private static float Range(SkillData skill)
        {
            return skill != null ? skill.Get(Stat.Range, 1) : 0f;
        }

        private float AreaRadius(SkillData skill)
        {
            if (skill != null)
            {
                foreach (string key in AreaKeys)
                {
                    float value = skill.Get(key, 1);
                    if (value > 0f)
                        return value;
                }
            }

            return Data.CrowdRadius;
        }

        private void Say(string line, SpeechKind kind, float delay = 0f)
        {
            SpeechBubbles.Say(transform, line, kind, delay);
        }
    }
}
