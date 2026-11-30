using System;
using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 이미 있는 이벤트를 받아 소리를 낸다 (「사운드 연결 위치」 A). 팀원 코드는 건드리지 않는다.
    /// 적중(CombatEvents.AnyHitLanded), 파티원별 시전·피격·붙잡힘·순간이동·쿨타임, 게임 이벤트(사망·레벨업·합류·쓰러짐·지시·핑·탈출),
    /// 그리고 배경음악(탐색·전투·탈출 버티기)을 맡는다. SoundManager와 같은 오브젝트에 둔다.
    /// </summary>
    public sealed class SoundEventBridge : MonoBehaviour
    {
        // 파티원 목록을 다시 훑는 간격 (초). 등록 이벤트가 없어 수가 바뀔 때도 바로 훑는다
        private const float MemberScanInterval = 0.5f;

        // 전투 상태를 다시 보는 간격 (초)
        private const float CombatScanInterval = 0.25f;
        // 광폭화 곡으로 들어갈 때·원래 곡으로 돌아올 때의 교차 시간 (연출 파라미터, 11/29)
        private const float BerserkFadeInSeconds = 1.2f;
        private const float BerserkFadeOutSeconds = 2.5f;

        private sealed class MemberHooks
        {
            public GameObject Object;
            public CombatEvents Combat;
            public IHealth Health;
            public PlayerGrabEscape Grab;
            public PlayerDodge Dodge;
            public SkillCooldowns Cooldowns;
            public Action<SkillCastContext> OnCastStarted;
            public Action<SkillCastContext> OnCastEnded;
            public Action<DamageInfo, DamageResult> OnDamaged;
            public Action<bool> OnGrabChanged;
            public Action<Vector3, Vector3> OnTeleported;
            public Action<SkillSlot> OnCooldownChanged;
            public SoundHandle GrabLoop;
            public readonly Dictionary<SkillSlot, int> Charges = new Dictionary<SkillSlot, int>();
        }

        [SerializeField] private SkillSoundMap _skillMap;

        private readonly Dictionary<GameObject, MemberHooks> _members = new Dictionary<GameObject, MemberHooks>();
        private readonly Dictionary<(GameObject, int), SoundHandle> _castLoops = new Dictionary<(GameObject, int), SoundHandle>();
        private readonly List<GameObject> _removeBuffer = new List<GameObject>();

        private int _knownMemberCount = -1;
        private float _nextMemberScan;
        private float _nextCombatScan;
        private float _lastCombatTime = float.NegativeInfinity;
        private bool _holdout;
        private bool _berserkMusic;
        private GameObject _berserkOwner;
        private BerserkSkill _berserkSkill;

        // 11/30: 타이틀·직업 선택·엔딩처럼 화면마다 정해진 곡. 비어 있으면 탐색·전투 곡을 고른다
        private static string _sceneMusic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sceneMusic = null;
            PendingSpeech.Clear();
        }

        /// <summary>이 화면이 떠 있는 동안 틀 곡을 정한다. 화면이 사라질 때 ClearSceneMusic으로 푼다.</summary>
        public static void SetSceneMusic(string id)
        {
            _sceneMusic = id;
        }

        /// <summary>SetSceneMusic으로 정한 곡을 푼다. 다른 화면이 그새 다른 곡을 정했으면 그대로 둔다.</summary>
        public static void ClearSceneMusic(string id)
        {
            if (_sceneMusic == id)
            {
                _sceneMusic = null;
            }
        }

        private void OnEnable()
        {
            CombatEvents.AnyHitLanded += OnAnyHit;
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.LevelChanged += OnLevelChanged;
            GameEvents.CompanionJoined += OnCompanionJoined;
            GameEvents.CompanionDowned += OnCompanionDowned;
            GameEvents.CommandIssued += OnCommandIssued;
            GameEvents.GimmickStarted += OnGimmickStarted;
            GameEvents.GimmickEnded += OnGimmickEnded;
            GameEvents.Escaped += OnEscaped;
            GameEvents.Spoke += OnSpoke;
            PingBoard.Issued += OnPingIssued;
        }

        private void OnDisable()
        {
            CombatEvents.AnyHitLanded -= OnAnyHit;
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.LevelChanged -= OnLevelChanged;
            GameEvents.CompanionJoined -= OnCompanionJoined;
            GameEvents.CompanionDowned -= OnCompanionDowned;
            GameEvents.CommandIssued -= OnCommandIssued;
            GameEvents.GimmickStarted -= OnGimmickStarted;
            GameEvents.GimmickEnded -= OnGimmickEnded;
            GameEvents.Escaped -= OnEscaped;
            GameEvents.Spoke -= OnSpoke;
            PingBoard.Issued -= OnPingIssued;

            foreach (MemberHooks hooks in _members.Values)
            {
                Unhook(hooks);
            }

            _members.Clear();
            _knownMemberCount = -1;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (Party.Members.Count != _knownMemberCount || now >= _nextMemberScan)
            {
                _nextMemberScan = now + MemberScanInterval;
                RefreshMembers();
            }

            if (now >= _nextCombatScan)
            {
                _nextCombatScan = now + CombatScanInterval;
                UpdateMusic(now);
            }

            UpdateButtonClick();
        }

        // ── 버튼 클릭 (11/24) ──

        private static readonly List<RaycastResult> UiHits = new List<RaycastResult>();
        private PointerEventData _pointer;

        // 마우스로 누른 곳에 누를 수 있는 UI(버튼·토글 등)가 있으면 클릭음을 낸다. 각 화면 코드를 고치지 않고 여기서 한 번에 처리한다.
        // 누르자마자 씬이 바뀌어도 끝까지 들리게 씬과 상관없는 스피커로 낸다 (SoundManager.PlayPersistentUI)
        private void UpdateButtonClick()
        {
            Mouse mouse = Mouse.current;
            EventSystem events = EventSystem.current;
            if (mouse == null || events == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            _pointer ??= new PointerEventData(events);
            _pointer.Reset();
            _pointer.position = mouse.position.ReadValue();
            UiHits.Clear();
            events.RaycastAll(_pointer, UiHits);
            if (UiHits.Count == 0)
            {
                return;
            }

            // 가장 위에 닿은 UI만 본다 (뒤에 가려진 버튼은 눌리지 않는다)
            Selectable selectable = UiHits[0].gameObject.GetComponentInParent<Selectable>();
            if (selectable != null && selectable.IsInteractable())
            {
                SoundManager.PlayPersistentUI(SoundId.UI_Click);
            }
        }

        // ── 파티원 구독 ──

        private void RefreshMembers()
        {
            _knownMemberCount = Party.Members.Count;
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object != null && !_members.ContainsKey(member.Object))
                {
                    _members.Add(member.Object, Hook(member));
                }
            }

            _removeBuffer.Clear();
            foreach (KeyValuePair<GameObject, MemberHooks> pair in _members)
            {
                if (pair.Key == null || !IsPartyObject(pair.Key))
                {
                    _removeBuffer.Add(pair.Key);
                }
            }

            foreach (GameObject key in _removeBuffer)
            {
                Unhook(_members[key]);
                _members.Remove(key);
            }
        }

        private MemberHooks Hook(PartyMember member)
        {
            GameObject obj = member.Object;
            var hooks = new MemberHooks { Object = obj, Health = member.Health };

            // 소리 쪽 예외가 팀원 코드(시전·피격 처리)까지 멈추지 않게 모두 Guard로 감싼다
            hooks.OnCastStarted = context => Guard(() => OnCastStarted(obj, context));
            hooks.OnCastEnded = context => Guard(() => StopCastLoop(obj, context.CastId));
            hooks.OnDamaged = (info, result) => Guard(() => OnMemberDamaged(obj, result));
            hooks.OnGrabChanged = active => Guard(() => OnGrabChanged(hooks, active));
            hooks.OnTeleported = (from, to) => Guard(() => SoundManager.Play(SoundId.Player_Dodge, to, obj));
            hooks.OnCooldownChanged = slot => Guard(() => OnCooldownChanged(hooks, slot));

            if (obj.TryGetComponent(out hooks.Combat))
            {
                hooks.Combat.CastStarted += hooks.OnCastStarted;
                hooks.Combat.CastEnded += hooks.OnCastEnded;
            }

            if (hooks.Health != null)
            {
                hooks.Health.Damaged += hooks.OnDamaged;
            }

            if (obj.TryGetComponent(out hooks.Grab))
            {
                hooks.Grab.ActiveChanged += hooks.OnGrabChanged;
            }

            if (obj.TryGetComponent(out hooks.Dodge))
            {
                hooks.Dodge.Teleported += hooks.OnTeleported;
            }

            if (obj.TryGetComponent(out hooks.Cooldowns))
            {
                hooks.Cooldowns.CooldownChanged += hooks.OnCooldownChanged;
            }

            return hooks;
        }

        private static void Unhook(MemberHooks hooks)
        {
            if (hooks.Combat != null)
            {
                hooks.Combat.CastStarted -= hooks.OnCastStarted;
                hooks.Combat.CastEnded -= hooks.OnCastEnded;
            }

            if (hooks.Health != null)
            {
                hooks.Health.Damaged -= hooks.OnDamaged;
            }

            if (hooks.Grab != null)
            {
                hooks.Grab.ActiveChanged -= hooks.OnGrabChanged;
            }

            if (hooks.Dodge != null)
            {
                hooks.Dodge.Teleported -= hooks.OnTeleported;
            }

            if (hooks.Cooldowns != null)
            {
                hooks.Cooldowns.CooldownChanged -= hooks.OnCooldownChanged;
            }

            hooks.GrabLoop.Stop();
        }

        private static bool IsPartyObject(GameObject obj)
        {
            return SoundManager.TryGetClass(obj, out _);
        }

        // ── 적중 ──

        private void OnAnyHit(HitReport report)
        {
            Guard(() => PlayHit(report));
        }

        private static void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void PlayHit(HitReport report)
        {
            var targetComponent = report.Target as Component;
            Vector3 position = report.Info.HitPoint;
            if (position == Vector3.zero && targetComponent != null)
            {
                position = targetComponent.transform.position;
            }

            PlayAttackerHit(report, position);
            PlayTargetReaction(report, targetComponent, position);
        }

        // 때린 쪽 소리. 2명 이상이 함께 때렸으면 일반 적중음 대신 연계 타격음만 낸다
        private void PlayAttackerHit(HitReport report, Vector3 position)
        {
            GameObject attacker = report.Info.Attacker;
            if (attacker == null || report.Info.AttackerTeam != Team.Player)
            {
                return;
            }

            int step = Mathf.Clamp(report.Result.ComboCount - 1, 0, 2);
            SoundSettings settings = SoundManager.Settings;
            if (step >= 1 && settings != null)
            {
                settings.GetCombo(step, out float volume, out float pitch);
                SoundManager.PlayTuned(SoundId.Combo_Hit, position, attacker, pitch, volume);
                if (step == 2)
                {
                    SoundManager.Duck(DuckPreset.Impact);
                }

                return;
            }

            string id = report.Info.Kind switch
            {
                DamageKind.Basic => SoundId.Player_BasicHit,
                DamageKind.Heavy => SoundId.Player_HeavyHit,
                _ => FindSkillHit(attacker, report.Info.Slot)
            };

            SoundManager.Play(id, position, attacker);
        }

        private string FindSkillHit(GameObject attacker, SkillSlot slot)
        {
            if (_skillMap == null || !SoundManager.TryGetClass(attacker, out ClassType classType))
            {
                return SoundId.None;
            }

            SkillSoundMap.Entry entry = _skillMap.Find(classType, slot);
            return entry != null ? entry.Hit : SoundId.None;
        }

        // 맞은 쪽 소리: 적 피격·사망. 파티원 피격은 Health.Damaged에서 낸다 (적의 공격은 이 이벤트를 거치지 않는다)
        // 통·상자 부서짐은 BreakableProp이 직접 낸다 (적·폭발에 부서질 때도 나야 해서)
        private static void PlayTargetReaction(HitReport report, Component targetComponent, Vector3 position)
        {
            if (report.Target.Kind == TargetKind.Prop)
            {
                return;
            }

            if (report.Target.Team != Team.Enemy)
            {
                return;
            }

            float pitch = 1f;
            EnemyController enemy = targetComponent != null ? targetComponent.GetComponentInParent<EnemyController>() : null;
            SoundSettings settings = SoundManager.Settings;
            if (enemy != null && settings != null)
            {
                pitch = settings.GetEnemyPitch(enemy.Type);
            }

            string id = report.Result.IsKilled ? SoundId.Enemy_Death : SoundId.Enemy_Hurt;
            SoundManager.PlayTuned(id, position, null, pitch, 1f);
        }

        private static void OnMemberDamaged(GameObject member, DamageResult result)
        {
            if (member == null || !result.Accepted || result.AppliedAmount <= 0f)
            {
                return;
            }

            SoundManager.Play(SoundId.Player_Hurt, member.transform.position, member);
        }

        // ── 시전 ──

        private void OnCastStarted(GameObject caster, SkillCastContext context)
        {
            if (_skillMap == null || caster == null || !SoundManager.TryGetClass(caster, out ClassType classType))
            {
                return;
            }

            SkillSoundMap.Entry entry = _skillMap.Find(classType, context.Slot);
            if (entry == null)
            {
                return;
            }

            SoundManager.Play(entry.Cast, caster.transform.position, caster);
            if (string.IsNullOrEmpty(entry.Loop))
            {
                return;
            }

            StopCastLoop(caster, context.CastId);
            SoundHandle handle = SoundManager.PlayLoop(entry.Loop, caster, caster);
            if (!handle.IsValid)
            {
                return;
            }

            _castLoops[(caster, context.CastId)] = handle;

            // shortcut: 지금은 스킬 끝 알림(CastEnded)을 올리는 코드가 없다. 알림이 올 때까지 스킬 지속 시간으로 끈다
            // 먼저 최대 길이를 걸어 두고, 지속 시간을 읽을 수 있으면 그 값으로 바꾼다 (읽다 실패해도 소리가 계속 남지 않게)
            SoundSettings settings = SoundManager.Settings;
            if (settings != null)
            {
                SoundManager.StopAfter(handle, settings.LoopFallbackSeconds);
            }

            if (settings != null && context.Skill != null)
            {
                float duration = context.Value(SkillKeys.Duration);
                if (duration <= 0f)
                {
                    duration = context.Value(SkillKeys.MaxTicks) * context.Value(SkillKeys.TickInterval);
                }

                float seconds = duration > 0f ? duration + settings.LoopGraceSeconds : settings.LoopFallbackSeconds;
                SoundManager.StopAfter(handle, seconds);
            }
        }

        private void StopCastLoop(GameObject caster, int castId)
        {
            if (_castLoops.TryGetValue((caster, castId), out SoundHandle handle))
            {
                handle.Stop();
                _castLoops.Remove((caster, castId));
            }
        }

        // ── 붙잡힘·쿨타임 (조작 캐릭터만) ──

        private static void OnGrabChanged(MemberHooks hooks, bool active)
        {
            hooks.GrabLoop.Stop();
            hooks.GrabLoop = default;
            if (!active || !SoundManager.IsControlled(hooks.Object))
            {
                return;
            }

            Vector3 position = hooks.Object.transform.position;
            SoundManager.Play(SoundId.Player_GrabStart, position);
            hooks.GrabLoop = SoundManager.PlayLoop(SoundId.Player_GrabLoop, hooks.Object);
        }

        private static void OnCooldownChanged(MemberHooks hooks, SkillSlot slot)
        {
            if (hooks.Cooldowns == null || slot < SkillSlot.Q || slot > SkillSlot.R)
            {
                return;
            }

            int charges = hooks.Cooldowns.GetCharges(slot);
            bool known = hooks.Charges.TryGetValue(slot, out int previous);
            hooks.Charges[slot] = charges;

            // 처음 등록(시작할 때 가득 채움)은 완료음이 아니다
            if (known && previous == 0 && charges > 0 && SoundManager.IsControlled(hooks.Object))
            {
                SoundManager.Play(SoundId.UI_SkillReady);
            }
        }

        // ── 게임 이벤트 ──

        private static void OnPlayerDied()
        {
            SoundManager.Play(SoundId.Player_Death);
        }

        // 말풍선이 뜰 때 (11/30). 동료 대사·눈치·궁극기 요청 말은 웅얼, 급한 "도와줘!"(Alert)는 다급한 웅얼, 잡몹 불평은 해골 투덜.
        // 플레이어가 핑으로 내린 지시(Player)는 핑 소리가 이미 맡는다
        private static void OnSpoke(GameObject speaker, SpeechKind kind, string text)
        {
            if (speaker == null || kind == SpeechKind.Player)
            {
                return;
            }

            // 플레이어 머리 위 말풍선(핑 대기·잘못된 핑 되묻기)은 플레이어 자신의 말이라 동료 목소리를 내지 않는다
            if (Party.HasPlayer && speaker == Party.Player.Object)
            {
                return;
            }

            Vector3 position = speaker.transform.position;
            // 해골의 말(잡몹 불평, 엔딩 컷신 해골 대사)은 해골 투덜.
            // 말이 늦게 떠서(지연 말풍선) 그새 죽어 꺼진 잡몹이어도 잡몹으로 본다
            if (speaker.GetComponentInParent<EnemyController>(true) != null || speaker.GetComponentInParent<EndingSkeletons>(true) != null)
            {
                SoundManager.Play(SoundId.Enemy_MinionChatter, position);
                return;
            }

            // 동료 말은 이 프레임 끝(LateUpdate)에 낸다: 궁극기 요청은 말풍선 직후 같은 프레임에 안내가 떠서, 그 경우 안내 종만 내려고
            PendingSpeech.Add(new PendingLine { Speaker = speaker.transform, Position = position, Alert = kind == SpeechKind.Alert });
        }

        private struct PendingLine
        {
            public Transform Speaker;
            public Vector3 Position;
            public bool Alert;
        }

        private static readonly List<PendingLine> PendingSpeech = new List<PendingLine>();

        // 말풍선 소리는 화면 글자와 함께 또렷하게 들리도록 2D로 내되, 멀리 있는 동료(갇힌 동료가 멀리서 부르는 말 등)는 작게 (연출 값)
        private const float FarSpeechStart = 24f;     // 이 거리까지는 제 크기 (구출 요청 거리와 같게)
        private const float FarSpeechEnd = 60f;       // 이 거리부터는 가장 작게
        private const float FarSpeechMinVolume = 0.3f;

        private void LateUpdate()
        {
            if (PendingSpeech.Count == 0)
            {
                return;
            }

            Vector3? listener = Party.HasPlayer && Party.Player.Object != null ? Party.Player.Object.transform.position : (Vector3?)null;
            foreach (PendingLine line in PendingSpeech)
            {
                // 궁극기 요청: 숫자 키 안내의 종(UI_UltRequest)이 맡으므로 급한 웅얼은 내지 않는다
                if (line.Alert && UltimateRequestPrompt.WasShownThisFrame(line.Speaker))
                {
                    continue;
                }

                float volume = 1f;
                if (listener.HasValue)
                {
                    float distance = Vector3.Distance(listener.Value, line.Position);
                    volume = Mathf.Lerp(1f, FarSpeechMinVolume, Mathf.InverseLerp(FarSpeechStart, FarSpeechEnd, distance));
                }

                SoundManager.PlayTuned(line.Alert ? SoundId.UI_SpeechAlert : SoundId.UI_Speech, line.Position, null, 1f, volume);
            }

            PendingSpeech.Clear();
        }

        // 탈출 성공 순간 (11/30). 곧바로 엔딩 씬으로 넘어가므로 씬이 바뀌어도 끝까지 나는 스피커로 낸다
        private static void OnEscaped()
        {
            SoundManager.PlayPersistentUI(SoundId.Gimmick_Escape);
        }

        private static void OnLevelChanged(int level)
        {
            SoundManager.Play(SoundId.UI_LevelUp);
        }

        private static void OnCompanionJoined(ClassType classType)
        {
            SoundManager.Play(SoundId.Gimmick_CompanionJoin);
        }

        private static void OnCompanionDowned(ClassType classType)
        {
            foreach (PartyMember member in Party.Members)
            {
                if (!member.IsPlayer && member.Class == classType && member.Object != null)
                {
                    SoundManager.Play(SoundId.Companion_Downed, member.Object.transform.position);
                    return;
                }
            }
        }

        private static void OnCommandIssued(ClassType classType)
        {
            SoundManager.Play(SoundId.UI_Command);
        }

        // 핑 종류마다 다른 소리 (11/24). 종류별 소리가 비어 있으면 기본 핑 소리를 낸다
        private static void OnPingIssued(Ping ping)
        {
            string id = ping.Type switch
            {
                PingType.Attack => SoundId.UI_Ping_Attack,
                PingType.Move => SoundId.UI_Ping_Move,
                PingType.Defend => SoundId.UI_Ping_Defend,
                PingType.Avoid => SoundId.UI_Ping_Avoid,
                _ => SoundId.UI_Ping
            };

            SoundManager.Play(SoundManager.HasSound(id) ? id : SoundId.UI_Ping);
        }

        private void OnGimmickStarted(GimmickKind kind)
        {
            if (kind != GimmickKind.EscapeHold)
            {
                return;
            }

            _holdout = true;
            SoundManager.Play(SoundId.Gimmick_HoldoutStart);
            UpdateMusic(Time.unscaledTime);
        }

        private void OnGimmickEnded(GimmickKind kind, bool success)
        {
            if (kind != GimmickKind.EscapeHold)
            {
                return;
            }

            // 11/29 (송재현): 탈출구가 열려도(버티기 성공) 탈출할 때까지 버티기 곡을 그대로 둔다. 실패했을 때만 원래 곡으로
            if (success)
            {
                SoundManager.Play(SoundId.Gimmick_ExitOpen);
            }
            else
            {
                _holdout = false;
            }

            UpdateMusic(Time.unscaledTime);
        }

        // ── 배경음악 ──

        // 탐색 곡 = 메뉴·연출 음악 (직업 선택·오프닝·엔딩처럼 적이 없는 씬).
        // 살아 있는 적 하나라도 파티원을 노리면 그 씬은 끝까지 전투 곡을 튼다. 적이 계속 몰려오는 게임이라
        // 잠깐 끊길 때마다 곡을 바꾸면 거슬리기 때문이다 (11/24 결정, CombatExitDelay는 쓰지 않음)
        private void UpdateMusic(float now)
        {
            SoundSettings settings = SoundManager.Settings;
            if (settings == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(_sceneMusic) && SoundManager.HasSound(_sceneMusic))
            {
                SoundManager.PlayMusic(_sceneMusic, settings.CombatCrossfadeSeconds);
                return;
            }

            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (threat != null && threat.Health != null && threat.Health.IsAlive &&
                    threat.CurrentTarget != null && IsPartyObject(threat.CurrentTarget))
                {
                    _lastCombatTime = now;
                    break;
                }
            }

            // 11/29 (송재현): 내가 조종하는 광전사가 광폭화한 동안은 전용 곡. 동료가 쓴 광폭화는 곡을 바꾸지 않는다
            if (IsControlledBerserk() && SoundManager.HasSound(SoundId.BGM_Berserk))
            {
                SoundManager.PlayMusic(SoundId.BGM_Berserk, BerserkFadeInSeconds);
                _berserkMusic = true;
                return;
            }

            if (_berserkMusic)
            {
                _berserkMusic = false;
                // 원래 곡(탈출 버티기 중이면 버티기 곡)을 떠났던 자리부터 이어서 튼다
                SoundManager.PlayMusic(PickMusic(settings, out float resumeBoost), BerserkFadeOutSeconds, resumeBoost, true);
                return;
            }

            if (_holdout && SoundManager.HasSound(SoundId.BGM_Holdout))
            {
                SoundManager.PlayMusic(SoundId.BGM_Holdout, settings.HoldoutCrossfadeSeconds);
                return;
            }

            bool inCombat = !float.IsNegativeInfinity(_lastCombatTime);
            if (inCombat && SoundManager.HasSound(SoundId.BGM_Combat))
            {
                SoundManager.PlayMusic(SoundId.BGM_Combat, settings.CombatCrossfadeSeconds);
            }
            else
            {
                float boost = inCombat ? settings.CombatBoostDecibels : 0f;
                SoundManager.PlayMusic(SoundId.BGM_Explore, settings.CombatCrossfadeSeconds, boost);
            }
        }

        // 광폭화가 끝나 돌아갈 곡 (UpdateMusic과 같은 우선순위)
        private string PickMusic(SoundSettings settings, out float boost)
        {
            boost = 0f;
            if (_holdout && SoundManager.HasSound(SoundId.BGM_Holdout))
            {
                return SoundId.BGM_Holdout;
            }

            bool inCombat = !float.IsNegativeInfinity(_lastCombatTime);
            if (inCombat && SoundManager.HasSound(SoundId.BGM_Combat))
            {
                return SoundId.BGM_Combat;
            }

            boost = inCombat ? settings.CombatBoostDecibels : 0f;
            return SoundId.BGM_Explore;
        }

        private bool IsControlledBerserk()
        {
            GameObject controlled = PartyControl.Controlled;
            if (controlled != _berserkOwner)
            {
                _berserkOwner = controlled;
                _berserkSkill = controlled != null ? controlled.GetComponent<BerserkSkill>() : null;
            }

            return _berserkSkill != null && _berserkSkill.IsBerserk;
        }
    }
}
