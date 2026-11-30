using System;
using UnityEngine;

namespace BoneBreaker
{
    /// 가까운 IInteractable 탐지와 F 입력 전달. UI는 공개 상태를 읽어 별도로 표시한다
    [RequireComponent(typeof(PlayerMovement))]
    public sealed class PlayerInteraction : MonoBehaviour, IInterruptible
    {
        [SerializeField] private CombatRulesData _rules;

        private Collider[] _overlaps = new Collider[32];
        private PlayerMovement _movement;
        private PlayerAim _aim;
        private CharacterControl _control;
        private IHealth _health;
        private IStatusReceiver _status;
        private Component _targetComponent;
        private IInteractable _target;
        private bool _holding;
        private float _holdElapsed;

        public IInteractable CurrentTarget => _targetComponent != null ? _target : null;
        /// <summary>지금 대상의 위치. 안내를 대상 머리 위에 띄울 때 쓴다 (IInteractable에는 위치가 없다). 대상이 없으면 null.</summary>
        public Transform TargetTransform => _targetComponent != null ? _targetComponent.transform : null;
        public string Prompt => CurrentTarget != null ? _target.Prompt ?? string.Empty : string.Empty;
        public float HoldSeconds => CurrentTarget != null ? Mathf.Max(0f, _target.HoldSeconds) : 0f;
        public float HoldProgress => HoldSeconds > 0f ? Mathf.Clamp01(_holdElapsed / HoldSeconds) : 0f;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _aim = GetComponent<PlayerAim>();
            _control = GetComponent<CharacterControl>();
            _health = GetComponent<IHealth>();
            _status = GetComponent<IStatusReceiver>();
        }

        private bool Blocked => _rules == null || !_movement.isActiveAndEnabled ||
            (_control != null && _control.Mode != ControlMode.Player) ||
            (_aim != null && _aim.IsStopped) || (_health != null && !_health.IsAlive) ||
            (_status != null && (_status.Has(StatusType.Grabbed) || _status.Has(StatusType.Knockdown)));

        private void Update()
        {
            if (Blocked)
            {
                CancelActions();
                return;
            }

            FindTarget();
            if (CurrentTarget == null)
            {
                ResetHold();
                return;
            }

            // 조종 구조가 없는 테스트 더미는 키보드·마우스 의도를 바로 쓴다
            ControlIntent intent = _control != null ? _control.Intent : PlayerDeviceInput.Current;
            if (intent.InteractPressed)
            {
                _holding = true;
                _holdElapsed = 0f;
                if (HoldSeconds <= 0f)
                {
                    Interact();
                    return;
                }
            }
            if (!intent.InteractHeld)
                ResetHold();
            if (!_holding) return;

            _holdElapsed += Time.deltaTime;
            if (_holdElapsed >= HoldSeconds)
                Interact();
        }

        private void FindTarget()
        {
            Vector3 origin = transform.position;
            float range = Mathf.Max(0f, _rules.InteractRange);
            int count;
            // 대상이 많은 곳에서도 잘린 버퍼 때문에 가장 가까운 대상을 놓치지 않는다.
            while ((count = Physics.OverlapSphereNonAlloc(origin, range, _overlaps, GameLayers.InteractableMask,
                       QueryTriggerInteraction.Collide)) == _overlaps.Length)
            {
                Array.Resize(ref _overlaps, _overlaps.Length * 2);
            }

            Component nearestComponent = null;
            IInteractable nearest = null;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider overlap = _overlaps[i];
                if (overlap.transform.IsChildOf(transform)) continue;
                IInteractable candidate = overlap.GetComponentInParent<IInteractable>();
                var component = candidate as Component;
                if (component == null || (component is Behaviour behaviour && !behaviour.isActiveAndEnabled) ||
                    !candidate.CanInteract(gameObject))
                {
                    continue;
                }
                float distance = (overlap.ClosestPoint(origin) - origin).sqrMagnitude;
                if (distance > nearestDistance ||
                    (Mathf.Approximately(distance, nearestDistance) && nearestComponent == _targetComponent))
                {
                    continue;
                }
                nearestDistance = distance;
                nearestComponent = component;
                nearest = candidate;
            }
            if (nearestComponent != _targetComponent)
                ResetHold(); // 대상이 바뀌어도 F를 누른 채 새 대상의 상호작용을 이어가지 않는다.
            _targetComponent = nearestComponent;
            _target = nearest;
        }

        private void Interact()
        {
            IInteractable target = CurrentTarget;
            ResetHold(); // 실행 중 대상이 사라지거나 컴포넌트가 꺼져도 한 번만 실행한다.
            if (target != null && target.CanInteract(gameObject))
                target.Interact(gameObject);
        }

        private void ResetHold()
        {
            _holding = false;
            _holdElapsed = 0f;
        }

        public void CancelActions()
        {
            ResetHold();
            _targetComponent = null;
            _target = null;
        }

        private void OnDisable() => CancelActions();
    }
}
