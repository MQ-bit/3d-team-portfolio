using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 주기 함정 (가시). 쉬기 → 경고 → 작동을 반복하고, 작동하는 동안 판정 상자 안의 대상에게 한 번씩 피해를 준다.
    /// 플레이어·동료·적 모두 맞는다 (대상 팀의 반대 팀 공격으로 넣는다). 적을 함정으로 유인하는 플레이가 된다.
    /// 경고부터 작동이 끝날 때까지 CombatRegistry에 위험 구역을 올린다. 동료는 원래 늦게 알아채고, 회피 핑을 찍으면 바로 피한다.
    /// </summary>
    public sealed class PeriodicTrap : MonoBehaviour
    {
        [Tooltip("수치를 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("맞을 후보 레이어 (Player·Companion·Enemy)")]
        [SerializeField] private LayerMask _targetMask;
        [Tooltip("판정 상자 크기 (로컬, m). 바닥 기준으로 위로 쌓는다")]
        [SerializeField] private Vector3 _hitSize = new Vector3(2.2f, 1.5f, 2.2f);

        [Header("연출")]
        [Tooltip("위아래로 움직일 부분 (가시)")]
        [SerializeField] private Transform _rising;
        [Tooltip("쉬는 동안 / 경고 동안 / 작동 동안 높이 (로컬 Y)")]
        [SerializeField] private Vector3 _risingHeights = new Vector3(-2.1f, -1.7f, 0f);
        [Tooltip("올라가는 데 걸리는 시간 (초)")]
        [SerializeField] private float _riseSeconds = 0.08f;

        private enum Phase
        {
            Cooldown,
            Warn,
            Active
        }

        private readonly HashSet<IDamageable> _hitThisCycle = new HashSet<IDamageable>();
        private Collider[] _overlaps = new Collider[16];
        private DangerZone _zone;
        private Phase _phase = Phase.Cooldown;
        private float _phaseEnd;
        private int _attackId;

        private TrapTiming Timing => _data.Spike;

        private void Awake()
        {
            if (_data == null)
            {
                Debug.LogError($"[PeriodicTrap] {name}: GimmickData가 연결되지 않아 작동하지 않습니다.", this);
                enabled = false;
                return;
            }

            _zone = new DangerZone { Source = gameObject };
        }

        private void OnEnable()
        {
            if (_data == null)
            {
                return;
            }

            // 함정끼리 박자가 겹치지 않게 첫 쉬기 시간을 흩뿌린다
            _phase = Phase.Cooldown;
            _phaseEnd = Time.time + UnityEngine.Random.Range(0f, Timing.CycleSeconds);
        }

        private void OnDisable()
        {
            if (_zone != null)
            {
                CombatRegistry.RemoveZone(_zone);
            }
        }

        private void Update()
        {
            if (Time.time >= _phaseEnd)
            {
                Advance();
            }

            if (_phase == Phase.Active)
            {
                HitInside();
            }

            UpdateRising();
        }

        private void Advance()
        {
            TrapTiming timing = Timing;
            switch (_phase)
            {
                case Phase.Cooldown:
                    _phase = Phase.Warn;
                    _phaseEnd = Time.time + timing.WarnSeconds;
                    ShowZone(_phaseEnd + timing.ActiveSeconds);
                    SoundManager.Play(SoundId.Gimmick_TrapWarn, transform.position);
                    break;
                case Phase.Warn:
                    _phase = Phase.Active;
                    _phaseEnd = Time.time + timing.ActiveSeconds;
                    _hitThisCycle.Clear();
                    _attackId = AttackIds.Next();
                    SoundManager.Play(SoundId.Gimmick_TrapSpike, transform.position);
                    break;
                default:
                    _phase = Phase.Cooldown;
                    _phaseEnd = Time.time + timing.CooldownSeconds;
                    CombatRegistry.RemoveZone(_zone);
                    break;
            }
        }

        // 위험 구역은 작동이 끝나는 시각까지. 판정 상자를 로컬 +Z 방향 직사각형으로 옮긴다
        private void ShowZone(float hitEnd)
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 scale = transform.lossyScale;
            float length = _hitSize.z * scale.z;
            _zone.Origin = transform.position - forward * (length * 0.5f);
            _zone.Direction = forward;
            _zone.Length = length;
            _zone.HalfWidth = _hitSize.x * scale.x * 0.5f;
            _zone.HitTime = hitEnd;
            CombatRegistry.RemoveZone(_zone);
            CombatRegistry.AddZone(_zone);
        }

        private void HitInside()
        {
            Vector3 halfExtents = Vector3.Scale(_hitSize, transform.lossyScale) * 0.5f;
            Vector3 center = transform.position + transform.up * halfExtents.y;
            int count;
            // 작동 중에만 돈다. 버퍼가 차면 늘려서 다시 찾는다 (매 프레임 늘지 않도록 한 번 늘면 유지)
            while ((count = Physics.OverlapBoxNonAlloc(center, halfExtents, _overlaps, transform.rotation, _targetMask,
                       QueryTriggerInteraction.Ignore)) == _overlaps.Length)
            {
                Array.Resize(ref _overlaps, _overlaps.Length * 2);
            }

            for (int i = 0; i < count; i++)
            {
                IDamageable target = _overlaps[i].GetComponentInParent<IDamageable>();
                if (target == null || !target.IsAlive || !_hitThisCycle.Add(target))
                {
                    continue;
                }

                Team attackerTeam = target.Team == Team.Player ? Team.Enemy : Team.Player;
                var info = new DamageInfo(Timing.Damage, gameObject, attackerTeam, _overlaps[i].ClosestPoint(center),
                    DamageKind.Skill, SkillSlot.None, _attackId, _attackId);
                target.TakeDamage(info);
            }
        }

        private void UpdateRising()
        {
            if (_rising == null)
            {
                return;
            }

            float target = _phase == Phase.Active ? _risingHeights.z : _phase == Phase.Warn ? _risingHeights.y : _risingHeights.x;
            Vector3 position = _rising.localPosition;
            float speed = _riseSeconds > 0f ? Mathf.Abs(_risingHeights.z - _risingHeights.x) / _riseSeconds : float.MaxValue;
            // 내려갈 때는 천천히 (올라갈 때의 1/4 속도)
            float step = (target > position.y ? speed : speed * 0.25f) * Time.deltaTime;
            position.y = Mathf.MoveTowards(position.y, target, step);
            _rising.localPosition = position;
        }
    }
}
