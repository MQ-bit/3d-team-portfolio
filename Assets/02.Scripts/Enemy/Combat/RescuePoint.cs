using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적에게 넘어지거나 붙잡힌 동료 위에 뜨는 F 상호작용 지점 (일으키기·구출, 11/16 기획).
    /// 기존 PlayerInteraction(F)이 Interactable 레이어 트리거로 찾아 Interact를 부르면, 동료의 넘어짐·붙잡힘을 지운다.
    /// 붙잡힘이 지워지면 붙잡고 있던 Rogue(GrabState)는 대상의 해제를 받아 떨어져 나간다.
    /// 동료가 다른 이유로 풀리거나(Rogue 사망 등) 죽으면 지점도 사라진다.
    /// 지점은 적 상태(돌진·덮치기)가 Watch로 요청하고 정적 목록에서 재사용한다. 플레이어는 대상이 아니다 (시간·연타로 풀린다).
    /// 동료·플레이어 프리팹을 건드리지 않으려고 동료에 붙이지 않고 따로 띄워 따라다니게 했다.
    /// </summary>
    public sealed class RescuePoint : MonoBehaviour, IInteractable
    {
        // 상호작용 트리거 크기와 높이 (물리 판정 여유값). 누운 동료 몸통을 덮을 만큼
        private const float TriggerRadius = 0.9f;
        private const float TriggerHeight = 0.4f;
        private const string LiftPrompt = "일으키기";
        private const string RescuePrompt = "구출";
        private const string InteractableLayerName = "Interactable";

        private static readonly List<RescuePoint> Points = new List<RescuePoint>();

        private PartyMember _victim;
        private bool _isWatching;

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

        /// <summary>동료가 적에게 넘어지거나 붙잡혔을 때 부른다. 플레이어·이미 지점이 있는 동료는 무시한다.</summary>
        public static void Watch(PartyMember victim)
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
            free.Begin(victim);
        }

        public bool CanInteract(GameObject user)
        {
            return _isWatching && Party.HasPlayer && user == Party.Player.Object
                && _victim.Health != null && _victim.Health.IsAlive && IsIncapacitated();
        }

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
                return;

            // 붙잡힘을 지우면 Rogue가 대상의 해제를 받아 떨어져 나간다. 지점은 해제 알림을 받아 스스로 사라진다.
            // 첫 Remove의 알림에서 End가 _victim을 비우므로 수신기를 먼저 잡아 둔다
            IStatusReceiver status = _victim.Status;
            status.Remove(StatusType.Grabbed);
            status.Remove(StatusType.Knockdown);
        }

        private static RescuePoint Create()
        {
            var go = new GameObject("RescuePoint");
            int layer = LayerMask.NameToLayer(InteractableLayerName);
            if (layer >= 0)
                go.layer = layer;
            else
                Debug.LogWarning($"[RescuePoint] '{InteractableLayerName}' 레이어가 없어 F 상호작용으로 찾을 수 없습니다.");

            SphereCollider trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = TriggerRadius;
            RescuePoint point = go.AddComponent<RescuePoint>();
            go.SetActive(false);
            Points.Add(point);
            return point;
        }

        private void Begin(PartyMember victim)
        {
            _victim = victim;
            _isWatching = true;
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

            if (_victim.Status != null)
                _victim.Status.StatusChanged -= OnVictimStatusChanged;
            if (_victim.Health != null)
                _victim.Health.Died -= OnVictimDied;
            _victim = default;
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
