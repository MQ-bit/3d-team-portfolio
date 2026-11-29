using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 쓰러짐과 부활 (JH33). CompanionSpawner가 동료를 만들 때 붙이고, 구출(합류)된 뒤부터 동작한다.
    /// - 쓰러지면: GameEvents.CompanionDowned를 올리고 쓰러짐 이펙트를 띄운다. 몸은 고정되고 충돌체가 꺼져 적에게 밀리지 않는다.
    ///   쓰러지고 HideBodySeconds(2초) 뒤 몸을 숨긴다. 남은 부활 시간은 HUD 동료 초상화(UI_Party)가 IsDowned·RemainingSeconds를 읽어 보여 준다.
    ///   쓰러진 모션은 몸의 PlayerReaction이 Health.Died를 받아 재생하고, 뇌(CompanionBrain)는 체력 0을 보고 멈춘다.
    /// - 대기(CompanionReviveData.GetWaitSeconds)가 끝나기 조금 전 플레이어 뒤쪽에 포탈 이펙트를 열고,
    ///   끝나면 몸을 그 자리로 옮겨 Health.Revive로 되살린다. 되살아난 직후 잠깐 무적.
    /// - 부활 모션은 직업 컨트롤러의 Revive 상태를 쓰되, 동료만 AnimatorOverrideController로 포탈에서 나오는 모션(Spawn_Air)으로 바꾼다
    ///   (플레이어 애니메이터 에셋은 고치지 않는다).
    /// 플레이어가 쓰러져 있으면 부활을 미룬다 (판이 끝나는 중).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CompanionRevival : MonoBehaviour
    {
        // 연출 값
        private const float NavMeshSampleRadius = 1f;
        // 부활 자리 후보 방향 (뒤쪽 기준 도). 뒤 → 대각선 뒤 → 옆 → 대각선 앞 → 앞
        private static readonly float[] SearchAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };

        private CompanionReviveData _data;
        private Companion _companion;
        private Health _health;
        private Animator _animator;
        private int _downCount;
        private float _reviveAt = -1f;
        private bool _portalOpened;
        private Vector3 _revivePoint;
        private readonly List<Collider> _corpseColliders = new List<Collider>();
        private bool _wasKinematic;
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private float _hideBodyAt = -1f;

        /// <summary>쓰러져서 부활을 기다리는 중인지.</summary>
        public bool IsDowned => _reviveAt >= 0f;

        /// <summary>부활까지 남은 시간 (초). 쓰러져 있지 않으면 0.</summary>
        public float RemainingSeconds => IsDowned ? Mathf.Max(0f, _reviveAt - Time.time) : 0f;

        public void Init(CompanionReviveData data, Companion companion)
        {
            _data = data;
            _companion = companion;
            _health = GetComponent<Health>();
            _animator = GetComponentInChildren<Animator>();
            if (_data == null || _health == null)
            {
                Debug.LogError($"[CompanionRevival] {name}: CompanionReviveData·Health가 있어야 부활합니다.", this);
                enabled = false;
                return;
            }

            _health.Died += OnDied;
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.Died -= OnDied;
            }
        }

        private void OnDied()
        {
            // 갇혀 있는 동안(합류 전)은 쓰러짐으로 치지 않는다
            if (_companion == null || _companion.State != RescueState.Joined || IsDowned)
            {
                return;
            }

            _downCount++;
            _reviveAt = Time.time + _data.GetWaitSeconds(_downCount);
            _portalOpened = false;
            _hideBodyAt = Time.time + _data.HideBodySeconds;
            SetCorpse(true);
            SpawnVfx(_data.DownVfx, transform.position);
            // 11/29: 쓰러지며 한마디 한다 (쓰러진 뒤에 시작한 말이라 끝까지 보인다. 미뤄 말하면 쓰러짐 때문에 버려지므로 바로 말한다)
            SpeechBubbles.Say(transform, _data.PickDownLine(_companion.Class), SpeechKind.Alert);
            GameEvents.RaiseCompanionDowned(_companion.Class);
            Debug.Log($"[CompanionRevival] {_companion.Class} 쓰러짐 ({_downCount}번째, {_data.GetWaitSeconds(_downCount):F0}초 뒤 부활)", this);
        }

        private void Update()
        {
            if (!IsDowned)
            {
                return;
            }

            if (_hideBodyAt >= 0f && Time.time >= _hideBodyAt)
            {
                _hideBodyAt = -1f;
                SetBodyVisible(false);
            }

            if (!PlayerAlive())
            {
                // 플레이어가 쓰러져 있으면 부활을 미룬다
                _reviveAt = Mathf.Max(_reviveAt, Time.time + _data.PortalLeadSeconds);
                return;
            }

            if (!_portalOpened && Time.time >= _reviveAt - _data.PortalLeadSeconds)
            {
                _portalOpened = true;
                _revivePoint = PickRevivePoint();
                SpawnVfx(_data.PortalVfx, _revivePoint);
            }

            if (Time.time >= _reviveAt)
            {
                Revive();
            }
        }

        private void Revive()
        {
            _reviveAt = -1f;
            if (!_portalOpened)
            {
                _revivePoint = PickRevivePoint();
            }

            MoveTo(_revivePoint);
            SetCorpse(false);
            SoundManager.Play(SoundId.Companion_Revive, _revivePoint);
            _hideBodyAt = -1f;
            SetBodyVisible(true);
            if (Party.HasPlayer && Party.Player.Object != null)
            {
                var look = Vector3.ProjectOnPlane(Party.Player.Object.transform.position - _revivePoint, Vector3.up);
                if (look.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(look);
                }
            }

            UseReviveClip();
            _health.Revive(_data.ReviveHpRatio);
            _health.SetInvulnerable(_data.InvulnerableSeconds);
            Debug.Log($"[CompanionRevival] {_companion.Class} 부활", this);
        }

        // 쓰러진 몸은 아무것과도 부딪히지 않는다: 몸을 고정(kinematic)하고 막는 충돌체를 끈다 (적에게 밀리지 않게).
        // 부활할 때 원래대로 되돌린다. 트리거(상호작용 범위 등)는 건드리지 않는다
        private void SetCorpse(bool corpse)
        {
            if (corpse)
            {
                _corpseColliders.Clear();
                foreach (Collider body in GetComponentsInChildren<Collider>())
                {
                    if (body.enabled && !body.isTrigger)
                    {
                        body.enabled = false;
                        _corpseColliders.Add(body);
                    }
                }

                if (TryGetComponent(out Rigidbody rigid))
                {
                    _wasKinematic = rigid.isKinematic;
                    if (!rigid.isKinematic)
                    {
                        rigid.linearVelocity = Vector3.zero;
                    }

                    rigid.isKinematic = true;
                }

                return;
            }

            foreach (Collider body in _corpseColliders)
            {
                if (body != null)
                {
                    body.enabled = true;
                }
            }

            _corpseColliders.Clear();
            if (TryGetComponent(out Rigidbody restored))
            {
                restored.isKinematic = _wasKinematic;
            }
        }

        // 쓰러진 뒤 몸을 숨긴다 (켜져 있던 렌더러만 끄고, 부활할 때 그것만 다시 켠다)
        private void SetBodyVisible(bool visible)
        {
            if (!visible)
            {
                _hiddenRenderers.Clear();
                foreach (Renderer part in GetComponentsInChildren<Renderer>())
                {
                    if (part.enabled)
                    {
                        part.enabled = false;
                        _hiddenRenderers.Add(part);
                    }
                }

                return;
            }

            foreach (Renderer part in _hiddenRenderers)
            {
                if (part != null)
                {
                    part.enabled = true;
                }
            }

            _hiddenRenderers.Clear();
        }

        // 플레이어에게서 ReviveDistance 떨어진 이동 가능 지점. 뒤쪽부터 옆·앞 순서로 돌려 보고, 벽 너머는 피한다
        // (플레이어에서 그 지점까지 NavMesh로 막힘 없이 이어져야 한다). 다 막히면 플레이어 근처
        private Vector3 PickRevivePoint()
        {
            Transform player = Party.Player.Object.transform;
            Vector3 back = -Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
            foreach (float angle in SearchAngles)
            {
                Vector3 wanted = player.position + Quaternion.Euler(0f, angle, 0f) * back * _data.ReviveDistance;
                if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, NavMeshSampleRadius, NavMesh.AllAreas) &&
                    !NavMesh.Raycast(player.position, hit.position, out _, NavMesh.AllAreas))
                {
                    return hit.position;
                }
            }

            return NavMesh.SamplePosition(player.position, out NavMeshHit near, NavMeshSampleRadius, NavMesh.AllAreas) ? near.position : player.position;
        }

        private void MoveTo(Vector3 point)
        {
            if (TryGetComponent(out NavMeshAgent agent) && agent.enabled)
            {
                agent.Warp(point);
            }

            if (TryGetComponent(out Rigidbody body))
            {
                body.position = point;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                }
            }

            transform.position = point;
        }

        // 지금 컨트롤러의 Revive 모션만 포탈 등장 모션으로 바꾼다. 광폭화처럼 컨트롤러가 바뀌었을 수 있어 부활할 때마다 확인한다
        private void UseReviveClip()
        {
            if (_animator == null || _data.ReviveClip == null || _data.OriginalReviveClip == null)
            {
                return;
            }

            RuntimeAnimatorController current = _animator.runtimeAnimatorController;
            if (current == null || (current is AnimatorOverrideController existing && existing[_data.OriginalReviveClip] == _data.ReviveClip))
            {
                return;
            }

            var overrideController = new AnimatorOverrideController(current) { name = current.name + " (동료 부활)" };
            overrideController[_data.OriginalReviveClip] = _data.ReviveClip;
            _animator.runtimeAnimatorController = overrideController;
        }

        private void SpawnVfx(GameObject prefab, Vector3 position)
        {
            if (prefab != null)
            {
                Destroy(Instantiate(prefab, position, Quaternion.identity), _data.VfxLifetime);
            }
        }

        private static bool PlayerAlive() =>
            Party.HasPlayer && Party.Player.Object != null && (Party.Player.Health == null || Party.Player.Health.IsAlive);
    }
}
