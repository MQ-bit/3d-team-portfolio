using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace BoneBreaker.Prototype
{
    /// <summary>
    /// 동료 AI·핑 프로토타입 씬 진행기. NavMesh를 굽고, 플레이어를 파티에 등록하고, 동료를 만들고, 시험용 적을 부른다.
    /// 조작: Shift 핑 휠 / Z 잡몹 5 / X Brute / C Rogue / F 넘어진 동료 일으키기 / K 적 모두 제거 / H 모두 회복 / M 판단 점수 표시
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class CompanionPingTestBootstrap : MonoBehaviour
    {
        [SerializeField] private NavMeshSurface _surface;
        [SerializeField] private GameObject _player;
        [SerializeField] private float _playerMaxHp = 250f;
        [SerializeField] private CompanionBrain _companionPrefab;
        [SerializeField] private ClassType[] _companionClasses = { ClassType.Crossbow, ClassType.Mage };
        [Tooltip("동료 판단을 지켜보기 쉽도록 플레이어가 죽지 않게 한다 (I로 켜고 끔)")]
        [SerializeField] private bool _playerInvulnerable = true;

        private readonly List<CompanionBrain> _companions = new List<CompanionBrain>();
        private bool _showScores = true;
        private GUIStyle _box;
        private GUIStyle _small;

        private void Awake()
        {
            Party.Clear();
            CompanionSession.Reset();

            if (_surface != null)
                _surface.BuildNavMesh();

            if (_player != null)
            {
                Health health = _player.GetComponent<Health>();
                if (health != null)
                    health.Init(_playerMaxHp);

                PlayerPingTarget.For(_player);
                Party.Register(new PartyMember(_player, ClassType.Berserker, true, health, _player.GetComponent<IStatusReceiver>()));
            }
        }

        private void Start()
        {
            Vector3 origin = _player != null ? _player.transform.position : transform.position;
            for (int i = 0; i < _companionClasses.Length; i++)
            {
                Vector3 position = origin + new Vector3(i == 0 ? -2f : 2f, 0f, -2f);
                if (NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                    position = hit.position;

                CompanionBrain companion = Instantiate(_companionPrefab, position, Quaternion.identity);
                companion.Setup(_companionClasses[i]);
                companion.GetComponent<NavMeshAgent>().Warp(position);
                // 정식 흐름에서는 PartyFactory가 하는 일 (체력은 이 시험 씬만 동료 성격 값으로)
                if (companion.TryGetComponent(out Health health))
                    health.Init(companion.Profile.MaxHp);

                PartyFactory.Join(companion.gameObject, _companionClasses[i], false);
                _companions.Add(companion);
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.zKey.wasPressedThisFrame)
            {
                Vector3 center = RandomSpawnPoint();
                for (int i = 0; i < 5; i++)
                    ProtoEnemy.Spawn(PingTargetKind.Minion, center + Random.insideUnitSphere.Flat() * 1.5f);
            }

            if (keyboard.xKey.wasPressedThisFrame)
                ProtoEnemy.Spawn(PingTargetKind.Brute, RandomSpawnPoint());

            if (keyboard.cKey.wasPressedThisFrame)
                ProtoEnemy.Spawn(PingTargetKind.Rogue, RandomSpawnPoint());

            if (keyboard.kKey.wasPressedThisFrame)
            {
                foreach (ICompanionThreat threat in new List<ICompanionThreat>(CombatRegistry.Threats))
                    (threat.Health as Health)?.Kill();
            }

            if (keyboard.hKey.wasPressedThisFrame)
                HealAll();

            if (keyboard.fKey.wasPressedThisFrame)
                LiftNearestKnockedDown();

            if (keyboard.mKey.wasPressedThisFrame)
                _showScores = !_showScores;

            if (keyboard.iKey.wasPressedThisFrame)
                _playerInvulnerable = !_playerInvulnerable;

            if (_playerInvulnerable && _player != null)
                _player.GetComponent<Health>()?.SetInvulnerable(1f);
        }

        private Vector3 RandomSpawnPoint()
        {
            Vector3 origin = _player != null ? _player.transform.position : Vector3.zero;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(9f, 13f);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                    return hit.position;
            }

            return origin + Vector3.forward * 8f;
        }

        private void HealAll()
        {
            foreach (PartyMember member in Party.Members)
            {
                if (member.Health is Health health)
                {
                    if (!health.IsAlive)
                        health.Revive(1f);
                    else
                        health.Heal(health.Max);
                }
            }
        }

        // 넘어진 동료는 플레이어가 다가가 F로 일으킨다 (메모 9장)
        private void LiftNearestKnockedDown()
        {
            if (_player == null)
                return;

            foreach (CompanionBrain companion in _companions)
            {
                if (companion == null)
                    continue;

                IStatusReceiver status = companion.GetComponent<IStatusReceiver>();
                if (status == null || !status.Has(StatusType.Knockdown))
                    continue;

                if (CombatRegistry.FlatSqr(companion.transform.position - _player.transform.position) <= 2.5f * 2.5f)
                {
                    status.Remove(StatusType.Knockdown);
                    SpeechBubbles.Say(companion.transform, "고마워!", SpeechKind.Accept);
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- 화면 표시

        private void OnGUI()
        {
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, wordWrap = true };
                _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                _small.normal.textColor = Color.white;
            }

            GUI.Box(new Rect(10, 10, 330, 150),
                "동료 AI · 핑 프로토타입\n"
                + "Shift 누른 채 마우스 방향 → 떼면 핑 (톡: 공격)\n"
                + "  왼쪽 공격 / 위 회피 / 오른쪽 이동 / 아래 방어 / 가운데 취소\n"
                + "Z 잡몹 5  X Brute  C Rogue  K 적 제거  H 회복\n"
                + "F 넘어진 동료 일으키기 (2.5m 안)  I 플레이어 무적 " + (_playerInvulnerable ? "끄기" : "켜기") + "\n"
                + "M 판단 점수 " + (_showScores ? "끄기" : "켜기"), _box);

            DrawPings();
            DrawLabels();
            if (_showScores)
                DrawScores();
        }

        private void DrawPings()
        {
            var sb = new StringBuilder($"찍힌 핑  (남은 핑 {Mathf.FloorToInt(PingBoard.Charges)}/{PingBoard.MaxCharges})\n");
            float now = Time.time;
            foreach (Ping ping in PingBoard.Active)
            {
                string target = ping.HasTarget ? ping.TargetName : "바닥";
                sb.AppendLine($"{PingNames.Of(ping.Type)} → {target}  힘 {ping.Strength(now):F2}  {ping.Age(now):F1}/{ping.Rule.Duration:F0}초");
            }

            if (PingBoard.Active.Count == 0)
                sb.Append("(없음)");

            GUI.Box(new Rect(10, 166, 330, 90), sb.ToString(), _box);
        }

        private void DrawScores()
        {
            float y = 262f;
            foreach (CompanionBrain companion in _companions)
            {
                if (companion == null)
                    continue;

                var sb = new StringBuilder();
                sb.AppendLine($"{companion.Profile.DisplayName}  [{companion.State}] {companion.Action}"
                    + (companion.AttackTarget != null ? " → " + companion.AttackTarget.PingName : ""));
                foreach (string line in companion.DebugScores)
                    sb.AppendLine("  " + line);

                GUI.Box(new Rect(10, y, 330, 112), sb.ToString(), _box);
                y += 118f;
            }
        }

        private void DrawLabels()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            foreach (CompanionBrain companion in _companions)
            {
                if (companion == null)
                    continue;

                string text = $"{companion.Profile.DisplayName} {companion.Health.Current:F0}/{companion.Health.Max:F0}"
                    + (companion.IsCautious ? " (조심 중)" : "");
                DrawWorldLabel(cam, companion.transform.position + Vector3.up * 2.6f, text);
            }

            foreach (ICompanionThreat threat in CombatRegistry.Threats)
            {
                if (!threat.IsSpecial || !CombatRegistry.IsAlive(threat))
                    continue;

                DrawWorldLabel(cam, threat.PingTransform.position + Vector3.up * 2.2f, $"{threat.PingName} {threat.Health.Current:F0}");
            }

            if (_player != null && _player.TryGetComponent(out Health playerHealth))
                DrawWorldLabel(cam, _player.transform.position + Vector3.up * 2f, $"나 {playerHealth.Current:F0}/{playerHealth.Max:F0}");
        }

        private void DrawWorldLabel(Camera cam, Vector3 world, string text)
        {
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z < 0f)
                return;

            GUI.Label(new Rect(screen.x - 80f, Screen.height - screen.y - 10f, 160f, 20f), text, _small);
        }
    }

    internal static class VectorExtensions
    {
        public static Vector3 Flat(this Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
