using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 주기 함정 (가시). 쉬기 → 경고 → 작동을 반복하고, 작동하는 동안 판정 상자 안의 대상에게 한 번씩 피해를 준다.
    /// 플레이어·동료·적 모두 맞는다 (대상 팀의 반대 팀 공격으로 넣는다). 적을 함정으로 유인하는 플레이가 된다.
    /// 경고부터 작동이 끝날 때까지 CombatRegistry에 위험 구역을 올린다. 동료는 원래 늦게 알아채고, 회피 핑을 찍으면 바로 피한다.
    /// 11/26 연출 (송재현): 바닥의 빨간 사각형 대신 가시 자체가 경고한다. 경고가 시작되면 가시 끝이 철컥 솟아 덜덜 떨리고(끝으로 갈수록 세게)
    /// 구멍에서 먼지가 피어오른다. 작동하면 가시가 튀어나오며 먼지가 크게 터진다. 연출 값은 코드에 둔다.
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
        [Tooltip("경고·작동 때 구멍에서 피어오르는 먼지 재질 (예: 04.Art/VFX/Materials/M_VFX_Dust). 비우면 먼지 없이 떨림만")]
        [SerializeField] private Material _dustMaterial;

        // 연출 값: 경고 중 가시 떨림 (처음 → 끝 세기, m), 떨림 빠르기
        private const float ShakeStart = 0.015f;
        private const float ShakeEnd = 0.05f;
        private const float ShakeSpeed = 55f;
        // 연출 값: 먼지 (경고 시작 / 작동 시작 개수, 퍼지는 반경 m)
        private const int WarnDust = 14;
        private const int StrikeDust = 30;
        private const float DustRadius = 1f;
        private static readonly Color DustColor = new Color(0.55f, 0.5f, 0.45f, 0.75f);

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
        private float _warnStart;
        // 가시의 기준 높이 (떨림 제외). 떨림이 섞인 localPosition을 다시 읽으면 오프셋이 쌓여서
        // 일시정지(deltaTime 0) 동안 가시가 공중으로 계속 솟거나 가라앉았다
        private float _risingY;
        private ParticleSystem _dust;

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
            _dust = CreateDust();
            if (_rising != null)
            {
                _risingY = _rising.localPosition.y;
            }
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
                    _warnStart = Time.time;
                    EmitDust(WarnDust, 0.6f, 1.2f);
                    break;
                case Phase.Warn:
                    _phase = Phase.Active;
                    _phaseEnd = Time.time + timing.ActiveSeconds;
                    _hitThisCycle.Clear();
                    _attackId = AttackIds.Next();
                    SoundManager.Play(SoundId.Gimmick_TrapSpike, transform.position);
                    EmitDust(StrikeDust, 2f, 4f);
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
            float speed = _riseSeconds > 0f ? Mathf.Abs(_risingHeights.z - _risingHeights.x) / _riseSeconds : float.MaxValue;
            // 내려갈 때는 천천히 (올라갈 때의 1/4 속도)
            float step = (target > _risingY ? speed : speed * 0.25f) * Time.deltaTime;
            _risingY = Mathf.MoveTowards(_risingY, target, step);
            // 경고 중에는 가시가 덜덜 떨린다 (끝으로 갈수록 세게). 떨림은 매 프레임 기준 높이(_risingY)에서 새로 더한다
            var position = new Vector3(0f, _risingY, 0f);
            if (_phase == Phase.Warn)
            {
                float warn = Timing.WarnSeconds;
                float t = warn > 0f ? Mathf.Clamp01((Time.time - _warnStart) / warn) : 1f;
                float amount = Mathf.Lerp(ShakeStart, ShakeEnd, t * t);
                float time = Time.time * ShakeSpeed;
                position.x = Mathf.Sin(time) * amount;
                position.z = Mathf.Cos(time * 1.37f) * amount;
                _rising.localPosition = position + Vector3.up * (Mathf.Sin(time * 0.7f) * amount);
                return;
            }

            _rising.localPosition = position;
        }

        // 바닥 구멍(판정 상자 바닥)에서 위로 피어오르는 먼지. 재질이 없으면 만들지 않는다
        private ParticleSystem CreateDust()
        {
            if (_dustMaterial == null)
            {
                return null;
            }

            var go = new GameObject("TrapDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.15f;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.startColor = DustColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            main.gravityModifier = -0.05f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = DustRadius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _dustMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        private void EmitDust(int count, float minSpeed, float maxSpeed)
        {
            if (_dust == null)
            {
                return;
            }

            ParticleSystem.MainModule main = _dust.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            _dust.Emit(count);
        }
    }
}
