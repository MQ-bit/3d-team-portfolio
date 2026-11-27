using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue에게 붙잡힌 동료 위에 뜨는 F 상호작용 지점 (구출, 11/16 기획). 넘어짐(Brute)은 2초 뒤 저절로 풀려 지점을 띄우지 않는다.
    /// 기존 PlayerInteraction(F)이 Interactable 레이어 트리거로 찾아 Interact를 부르면, 플레이어가 동료 쪽으로 발차기를 하고
    /// 발이 닿는 순간 동료의 붙잡힘(·넘어짐)을 지운다 (RescueKickPose). 발차기 클립이 없으면 바로 지운다.
    /// 붙잡힘이 지워지면 붙잡고 있던 Rogue(GrabState)는 대상의 해제를 받아 떨어져 나간다.
    /// 동료가 다른 이유로 풀리거나(Rogue 사망 등) 죽으면 지점도 사라진다.
    /// 지점은 적 상태(돌진·덮치기)가 Watch로 요청하고 정적 목록에서 재사용한다. 플레이어는 대상이 아니다 (시간·연타로 풀린다).
    /// 발이 닿는 순간 동료 주변(EnemyData.RescuePushRadius)의 적을 밀쳐내고 넘어뜨린다 (11/27, 구출 직후 둘러싸이지 않게). 적은 활성 적 목록(CombatRegistry)을 직접 돈다.
    /// 동료·플레이어 프리팹을 건드리지 않으려고 동료에 붙이지 않고 따로 띄워 따라다니게 했다.
    /// </summary>
    public sealed class RescuePoint : MonoBehaviour, IInteractable
    {
        // 상호작용 트리거 크기와 높이 (물리 판정 여유값). 누운 동료 몸통을 덮을 만큼
        private const float TriggerRadius = 0.9f;
        private const float TriggerHeight = 0.4f;
        private const string LiftPrompt = "일으키기";
        private const string RescuePrompt = "구출";
        // 바람 프리팹(VFX_RescueGust)이 크기 1일 때 퍼지는 반지름(m)과 지우기까지 기다리는 시간(초). 연출 값
        private const float DustBaseRadius = 4f;
        private const float DustLifetime = 1.5f;

        private static readonly List<RescuePoint> Points = new List<RescuePoint>();

        private PartyMember _victim;
        private bool _isWatching;
        private AnimationClip _kickClip;
        private float _kickImpact;
        // 밀쳐내기 수치를 읽을 붙잡은 적의 데이터. 없으면 밀치지 않는다
        private EnemyData _pushData;
        private GameObject _dustVfx;
        // 발차기가 진행 중인지 (발이 닿기 전 다시 누르지 못하게)
        private bool _isKicking;

        public string Prompt => _isWatching && _victim.Status != null && _victim.Status.Has(StatusType.Grabbed)
            ? RescuePrompt
            : LiftPrompt;

        public float HoldSeconds => 0f;

        // Enter Play Mode Options로 도메인 리로드를 끄면 이전 플레이의 목록이 남는다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Points.Clear();
        }

        /// <summary>
        /// 동료가 적에게 붙잡혔을 때 부른다. 플레이어·이미 지점이 있는 동료는 무시한다.
        /// kickClip = 구출할 때 플레이어가 트는 발차기, kickImpact = 발이 닿는 지점(0~1), pushData = 구출 밀쳐내기 수치(없으면 밀치지 않는다),
        /// dustVfx = 밀쳐낼 때 바닥을 쓸고 나가는 바람 프리팹.
        /// </summary>
        public static void Watch(PartyMember victim, AnimationClip kickClip, float kickImpact, EnemyData pushData = null, GameObject dustVfx = null)
        {
            if (victim.Object == null || victim.IsPlayer || victim.Status == null || victim.Health == null)
                return;

            RescuePoint free = null;
            for (int i = Points.Count - 1; i >= 0; i--)
            {
                RescuePoint point = Points[i];
                if (point == null)
                {
                    // 씬이 바뀌어 파괴됐다
                    Points.RemoveAt(i);
                    continue;
                }

                if (point._isWatching && point._victim.Object == victim.Object)
                    return;
                if (!point._isWatching)
                    free = point;
            }

            if (free == null)
                free = Create();
            free.Begin(victim, kickClip, kickImpact, pushData, dustVfx);
        }

        public bool CanInteract(GameObject user)
        {
            // 발차기가 발 닿기 전에 끊겼으면(차는 쪽이 꺼짐) _isKicking이 남아 있어도 다시 찰 수 있게 한다
            bool kicking = _isKicking && user != null && user.TryGetComponent(out RescueKickPose pose) && pose.IsPlaying;
            return _isWatching && !kicking && Party.HasPlayer && user == Party.Player.Object
                && _victim.Health != null && _victim.Health.IsAlive && IsIncapacitated();
        }

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
                return;

            // 발이 닿는 순간 푼다. 클립이 없거나 발차기를 틀 수 없으면 바로 푼다
            PartyMember victim = _victim;
            EnemyData pushData = _pushData;
            GameObject dustVfx = _dustVfx;
            _isKicking = RescueKickPose.TryPlay(user, victim.Object.transform, _kickClip, _kickImpact, () => Free(victim, pushData, dustVfx));
            if (!_isKicking)
                Free(victim, pushData, dustVfx);
        }

        // 붙잡힘을 지우면 Rogue가 대상의 해제를 받아 떨어져 나간다. 지점은 해제 알림을 받아 스스로 사라진다.
        // 발차기 도중 대상이 이미 풀렸거나 죽었으면 아무 일도 하지 않는다
        private static void Free(PartyMember victim, EnemyData pushData, GameObject dustVfx)
        {
            IStatusReceiver status = victim.Status;
            if (status == null || victim.Health == null || !victim.Health.IsAlive)
                return;

            status.Remove(StatusType.Grabbed);
            status.Remove(StatusType.Knockdown);
            if (pushData != null && victim.Object != null)
                PushAway(victim.Object.transform.position, pushData, dustVfx);
        }

        // 동료 주변 적을 바깥으로 밀고 넘어뜨린다. 넘어짐 면역(Brute)·밀림 면역은 EnemyController가 거른다.
        // 붙잡던 Rogue는 이미 풀려 튕겨 나가는 중(밀림을 받지 않는 상태)이라 따로 빼지 않는다
        private static void PushAway(Vector3 center, EnemyData data, GameObject dustVfx)
        {
            float radius = data.RescuePushRadius;
            if (radius <= 0f)
                return;

            // 밀쳐내기 범위만큼 바닥을 쓸고 나가는 바람을 일으키고 화면을 짧게 흔든다
            SpawnDust(dustVfx, center, radius);
            CameraShake.Play(ShakeKind.LeapSlam, Party.HasPlayer ? Party.Player.Object : null, center, Vector3.zero);

            float sqrRadius = radius * radius;
            IReadOnlyList<ICompanionThreat> threats = CombatRegistry.Threats;
            for (int i = threats.Count - 1; i >= 0; i--)
            {
                if (!CombatRegistry.IsAlive(threats[i]) || !(threats[i] is Component threat)
                    || !threat.TryGetComponent(out EnemyController enemy))
                {
                    continue;
                }

                Vector3 offset = enemy.transform.position - center;
                offset.y = 0f;
                if (offset.sqrMagnitude > sqrRadius)
                    continue;

                // 바로 위에 겹쳐 있으면 아무 쪽으로나 민다
                Vector3 direction = offset.sqrMagnitude > 0.0001f ? offset : enemy.transform.forward;
                enemy.Displace(direction, data.RescuePushDistance, data.RescuePushSeconds, DisplaceKind.Push);
                if (data.RescueKnockdownSeconds > 0f)
                    enemy.Knockdown(data.RescueKnockdownSeconds, center);
            }
        }

        /// <summary>center 바닥에서 radius(m)까지 바깥으로 쓸려 나가는 바람을 일으킨다 (구출 밀쳐내기·맞아서 떼어 내기 공용). prefab이 없으면 아무것도 하지 않는다.</summary>
        public static void SpawnDust(GameObject prefab, Vector3 center, float radius)
        {
            if (prefab == null || radius <= 0f)
                return;

            GameObject dust = Instantiate(prefab, center, Quaternion.identity);
            dust.transform.localScale *= radius / DustBaseRadius;
            Destroy(dust, DustLifetime);
        }

        private static RescuePoint Create()
        {
            var go = new GameObject("RescuePoint");
            go.layer = GameLayers.Interactable;

            SphereCollider trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = TriggerRadius;
            RescuePoint point = go.AddComponent<RescuePoint>();
            go.SetActive(false);
            Points.Add(point);
            return point;
        }

        private void Begin(PartyMember victim, AnimationClip kickClip, float kickImpact, EnemyData pushData, GameObject dustVfx)
        {
            _pushData = pushData;
            _dustVfx = dustVfx;
            _victim = victim;
            _isWatching = true;
            _isKicking = false;
            _kickClip = kickClip;
            _kickImpact = kickImpact;
            _victim.Status.StatusChanged += OnVictimStatusChanged;
            _victim.Health.Died += OnVictimDied;
            FollowVictim();
            gameObject.SetActive(true);
        }

        private void End()
        {
            if (!_isWatching)
                return;
            _isWatching = false;
            _isKicking = false;

            if (_victim.Status != null)
                _victim.Status.StatusChanged -= OnVictimStatusChanged;
            if (_victim.Health != null)
                _victim.Health.Died -= OnVictimDied;
            _victim = default;
            _pushData = null;
            _dustVfx = null;
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!_isWatching)
                return;

            // 알림 없이 대상이 사라졌으면 정리한다
            if (_victim.Object == null || !_victim.Object.activeInHierarchy || !IsIncapacitated())
            {
                End();
                return;
            }

            FollowVictim();
        }

        private void OnDestroy()
        {
            End();
        }

        private void FollowVictim()
        {
            transform.position = _victim.Object.transform.position + Vector3.up * TriggerHeight;
        }

        private bool IsIncapacitated()
        {
            return _victim.Status != null
                && (_victim.Status.Has(StatusType.Knockdown) || _victim.Status.Has(StatusType.Grabbed));
        }

        private void OnVictimStatusChanged(StatusType type, bool isOn)
        {
            if (!isOn && !IsIncapacitated())
                End();
        }

        private void OnVictimDied()
        {
            End();
        }
    }
}
