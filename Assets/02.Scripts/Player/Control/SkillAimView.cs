using System.Collections.Generic;
using BoneBreaker.Enemy;
using BoneBreaker.Indicators;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 스킬 조준 (11/26 송재현). 조종 중인 영웅의 Q·E·R 중 자리·방향을 고르는 스킬은 키를 누르는 동안
    /// 바닥에 사거리·범위가 보이며, 키를 떼는 순간 그 커서 자리로 시전한다. 범위가 필요 없는 스킬(제자리·자기 강화)은 누르자마자 시전한다.
    /// 누르는 순간 쓸 수 없는 스킬(쿨타임·자원 부족·다른 스킬 시전 중)이면 조준하지 않고 예전처럼 바로 넘겨 거부 표시를 받는다.
    /// 조준 중에 쓸 수 없게 되거나(경직·붙잡힘 등) 조종 영웅이 바뀌면 시전하지 않고 취소한다. Ctrl(구매)을 누른 채면 조준하지 않는다.
    ///
    /// PlayerDeviceInput이 Q·E·R 키를 이 컴포넌트에 물어 "이번 프레임에 시전할지"를 정한다. 씬에 이 컴포넌트가 없으면(테스트 씬) 예전처럼 누르면 시전.
    /// 11/26: 조준 중 게임이 느려지던 연출(0.3배)은 뺐다. 바닥 표시는 키를 _showDelay(0.1초) 넘게 누르고 있을 때만 나타난다
    /// (짧게 누르면 표시 없이 떼는 순간 커서 자리로 시전). 쌍석궁 Q·메이지 R은 조준 없이 누르자마자 시전한다.
    /// 사거리·범위는 각 스킬의 SkillData(Range·Radius 등)에서 읽고, 모양은 아래 표(Shape)로 정한다. 색은 직업별 IndicatorStyle.
    /// 11/27: 바닥 표시가 떠 있는 동안 범위 안에 든 적 발밑에 같은 색 원을 깜빡여 "이 적들이 맞는다"를 보여 준다.
    /// 적은 물리 쿼리 없이 EnemyPool.Active를 돌고, 몸 반지름(콜라이더)까지 범위에 걸치면 넣는다. 죽는 중·은신 중인 적은 뺀다.
    /// 11/27: 우클릭(광전사 대지 베기·쌍석궁 다발 사격 = 부채꼴, 마법사 충격파 = 떨어질 자리 원)도 같은 방식으로 조준한다.
    /// 우클릭 수치는 직업 수치(ClassStatsData)의 Heavy 스킬에서 읽고, 판정 코드처럼 특성 보정(ITraitRunner)·광전사 투지 사거리 배율을 반영한다.
    /// </summary>
    public sealed class SkillAimView : MonoBehaviour
    {
        private enum Shape
        {
            None,          // 조준 없이 바로 시전
            TargetCircle,  // 커서 자리(최대 Range)에 Radius 원 + 사거리 원
            Line,          // 캐릭터에서 커서 방향으로 Range 길이의 좁은 띠
            Rect,          // 캐릭터 앞 Range 길이, 폭 Radius×2 직사각형
            Sector         // 캐릭터에서 커서 방향으로 Range 반지름, Angle 각도 부채꼴 (+ 바깥 부채꼴: 광전사 충격파)
        }

        // 연출 값: 직선 스킬 띠 폭(m), 사거리 원의 채움 정도
        private const float LineWidth = 0.9f;
        private const float RangeRingFill = 0.12f;

        // 범위 안 적 표시 연출 값: 발밑 원 = 몸 반지름 × 배율, 콜라이더를 못 찾았을 때 몸 반지름(m),
        // 다른 층 적을 빼는 높이 차(m, 층 높이 2m보다 작게)
        private const float MarkRadiusScale = 1.4f;
        private const float DefaultBodyRadius = 0.4f;
        private const float MarkMaxHeightGap = 1.5f;
        // shortcut: 표시할 적 상한. 넘는 적은 표시만 빠진다 (판정과 무관)
        private const int MaxMarks = 40;

        /// <summary>지금 씬의 조준기. 없으면 스킬 키는 누르는 순간 시전한다.</summary>
        public static SkillAimView Current { get; private set; }

        [Tooltip("직업별 바닥 표시 색 (06.ScriptableObjects/Indicator/ClassIndicatorStyles)")]
        [SerializeField] private ClassIndicatorStyles _styles;
        [Tooltip("키를 이만큼(초, 실제 시간) 넘게 누르고 있어야 바닥 표시가 나타난다 (조작감 연출 값)")]
        [SerializeField, Min(0f)] private float _showDelay = 0.1f;

        private SkillSlot _slot = SkillSlot.None;
        private PlayerSkill _skill;
        private Shape _shape;
        private float _range;
        private float _radius;
        private float _angle;
        private float _outerRange;   // 부채꼴 바깥 범위(광전사 충격파). 0이면 없음
        private float _outerAngle;
        private PlayerMovement _movement;
        private GroundIndicator _rangeRing;
        private GroundIndicator _area;
        private float _pressedAt;
        private bool _shown;
        private IndicatorStyle _style;

        // 이번 프레임 범위 (적 표시 판정용)
        private Vector3 _origin;
        private Vector3 _direction;
        private Vector3 _center;
        private float _halfWidth;

        private readonly List<GroundIndicator> _marks = new List<GroundIndicator>();
        private readonly Dictionary<EnemyController, (float radius, RogueStealthView stealth)> _bodies =
            new Dictionary<EnemyController, (float, RogueStealthView)>();
        private EnemyPool _enemyPool;

        /// <summary>조준 중인지.</summary>
        public bool IsAiming => _slot != SkillSlot.None;

        private void Awake()
        {
            Current = this;
        }

        private void OnDisable()
        {
            Cancel();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        /// <summary>
        /// PlayerDeviceInput이 Q·E·R마다 프레임에 한 번 부른다. 이번 프레임에 시전 입력(…Pressed)을 넣을지 돌려준다.
        /// </summary>
        public bool Resolve(SkillSlot slot, bool down, bool up, bool purchaseHeld)
        {
            if (_slot == SkillSlot.None)
            {
                if (!down)
                {
                    return false;
                }

                var skill = PlayerSkill.FindControlled();
                if (purchaseHeld || skill == null || !CanUse(skill, slot) || !TryGetShape(skill, slot))
                {
                    return true;   // 범위가 필요 없거나 지금 쓸 수 없다: 예전처럼 바로 넘긴다
                }

                Begin(skill, slot);
                return false;
            }

            // 조준 중에는 다른 스킬 키를 받지 않는다. 같은 키를 떼면 시전
            if (slot != _slot || !up)
            {
                return false;
            }

            End();
            return true;
        }

        private void Update()
        {
            if (_slot == SkillSlot.None)
            {
                return;
            }

            // 11/29 (송재현): 조준 중 게임이 멈추면(레벨업 증강 카드·캐릭터 책 등) 조준을 거둔다. 바닥 표시가 남지 않고, 키를 떼도 시전하지 않는다
            if (_skill == null || !_skill.IsControlled || !CanUse(_skill, _slot) || TimeControl.IsPaused)
            {
                Cancel();
                return;
            }

            // 충분히 오래 누르고 있을 때만 바닥 표시를 띄운다
            if (!_shown)
            {
                if (Time.unscaledTime - _pressedAt < _showDelay)
                {
                    return;
                }

                Show();
            }

            Draw();
        }

        // TryGetShape가 모양·수치(_shape·_range·_radius·_angle·_outer…)를 채운 뒤 부른다
        private void Begin(PlayerSkill skill, SkillSlot slot)
        {
            _skill = skill;
            _slot = slot;
            _pressedAt = Time.unscaledTime;
            _shown = false;
            if (_showDelay <= 0f)
            {
                Show();
                Draw();
            }
        }

        private void Show()
        {
            _shown = true;
            _style = _styles != null ? _styles.Get(_skill.ClassType) : null;
            if (_style != null)
            {
                _area = GroundIndicator.Get(_style, gameObject);
                // 11/29: 광전사 우클릭(베기 + 충격파)은 한 표시(SectorPair)로 그려 겹친 곳이 자연스럽게 이어진다
                if (_shape == Shape.TargetCircle)
                {
                    _rangeRing = GroundIndicator.Get(_style, gameObject);
                }
            }
        }

        private void End()
        {
            _slot = SkillSlot.None;
            _skill = null;
            _shown = false;
            _style = null;
            GroundIndicator.Release(ref _area);
            GroundIndicator.Release(ref _rangeRing);
            ReleaseMarks(0);
        }

        private void Cancel()
        {
            if (_slot != SkillSlot.None || _area != null || _rangeRing != null || _marks.Count > 0)
            {
                End();
            }
        }

        private void Draw()
        {
            Vector3 origin = _skill.transform.position;
            Vector3 aim = CursorOnGround(origin);
            Vector3 toAim = aim - origin;
            toAim.y = 0f;
            Vector3 direction = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : Flat(_skill.transform.forward);
            _origin = origin;
            _direction = direction;

            switch (_shape)
            {
                case Shape.TargetCircle:
                    _center = origin + direction * Mathf.Min(toAim.magnitude, _range);
                    _rangeRing?.Circle(origin, _range).SetFill(RangeRingFill);
                    _area?.Circle(_center, _radius).SetFill(1f);
                    break;
                case Shape.Line:
                    _halfWidth = LineWidth * 0.5f;
                    _area?.Rect(origin, direction, LineWidth, _range).SetFill(1f);
                    break;
                case Shape.Rect:
                    _halfWidth = _radius;
                    _area?.Rect(origin, direction, _radius * 2f, _range).SetFill(1f);
                    break;
                case Shape.Sector:
                    if (_outerRange > _range)
                    {
                        _area?.SectorPair(origin, direction, _range, _angle, _outerRange, _outerAngle).SetFill(1f);
                    }
                    else
                    {
                        _area?.Sector(origin, direction, _range, _angle).SetFill(1f);
                    }
                    break;
            }

            MarkTargets();
        }

        // 범위 안에 든 적 발밑에 스킬 색 원을 깜빡인다 (고정 표시 깜빡임)
        private void MarkTargets()
        {
            int used = 0;
            EnemyPool pool = FindPool();
            if (pool != null && _style != null)
            {
                IReadOnlyList<EnemyController> enemies = pool.Active;
                for (int i = 0; i < enemies.Count && used < MaxMarks; i++)
                {
                    EnemyController enemy = enemies[i];
                    if (enemy == null || enemy.Health == null || !enemy.Health.IsAlive)
                    {
                        continue;
                    }

                    (float radius, RogueStealthView stealth) = GetBody(enemy);
                    Vector3 position = enemy.transform.position;
                    if ((stealth != null && stealth.IsCloaked) || !InArea(position, radius))
                    {
                        continue;
                    }

                    if (used == _marks.Count)
                    {
                        _marks.Add(GroundIndicator.Get(_style, gameObject));
                    }

                    _marks[used].Circle(position, radius * MarkRadiusScale).SetFill(1f).SetLocked(true);
                    used++;
                }
            }

            ReleaseMarks(used);
        }

        private bool InArea(Vector3 position, float bodyRadius)
        {
            if (Mathf.Abs(position.y - _origin.y) > MarkMaxHeightGap)
            {
                return false;
            }

            if (_shape == Shape.TargetCircle)
            {
                Vector3 offset = position - _center;
                offset.y = 0f;
                float reach = _radius + bodyRadius;
                return offset.sqrMagnitude <= reach * reach;
            }

            Vector3 delta = position - _origin;
            delta.y = 0f;
            if (_shape == Shape.Sector)
            {
                return InSector(delta, _range, _angle, bodyRadius)
                    || (_outerRange > _range && InSector(delta, _outerRange, _outerAngle, bodyRadius));
            }

            float along = Vector3.Dot(delta, _direction);
            float side = Mathf.Abs(Vector3.Dot(delta, Vector3.Cross(Vector3.up, _direction)));
            return along >= -bodyRadius && along <= _range + bodyRadius && side <= _halfWidth + bodyRadius;
        }

        // 몸 반지름만큼 너그럽게: 거리는 반지름 + 몸, 각도는 몸이 부채꼴 가장자리에 걸치면 넣는다
        private bool InSector(Vector3 delta, float range, float angle, float bodyRadius)
        {
            float distance = delta.magnitude;
            if (distance > range + bodyRadius)
            {
                return false;
            }

            if (distance <= bodyRadius)
            {
                return true;
            }

            float slack = Mathf.Asin(Mathf.Clamp01(bodyRadius / distance)) * Mathf.Rad2Deg;
            return Vector3.Angle(_direction, delta) <= angle * 0.5f + slack;
        }

        // 적마다 한 번만 찾는다: 몸 반지름(콜라이더)과 은신 표시(도적)
        private (float radius, RogueStealthView stealth) GetBody(EnemyController enemy)
        {
            if (_bodies.TryGetValue(enemy, out (float radius, RogueStealthView stealth) body))
            {
                return body;
            }

            float radius = DefaultBodyRadius;
            Collider collider = enemy.GetComponentInChildren<Collider>();
            if (collider is CapsuleCollider capsule)
            {
                Vector3 scale = capsule.transform.lossyScale;
                radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            }
            else if (collider != null)
            {
                Vector3 extents = collider.bounds.extents;
                radius = Mathf.Max(extents.x, extents.z);
            }

            body = (radius, enemy.GetComponentInChildren<RogueStealthView>(true));
            _bodies[enemy] = body;
            return body;
        }

        // 적 풀은 Run 프리팹에 하나. 처음 조준할 때 한 번 찾아 둔다
        private EnemyPool FindPool()
        {
            if (_enemyPool == null)
            {
                _enemyPool = FindAnyObjectByType<EnemyPool>();
            }

            return _enemyPool;
        }

        private void ReleaseMarks(int keep)
        {
            for (int i = _marks.Count - 1; i >= keep; i--)
            {
                GroundIndicator mark = _marks[i];
                GroundIndicator.Release(ref mark);
                _marks.RemoveAt(i);
            }
        }

        /// <summary>직업별 바닥 표시 색. 핑 조준(PingInput)도 같은 색을 쓴다. 없으면 null.</summary>
        public IndicatorStyle GetStyle(ClassType classType)
        {
            return _styles != null ? _styles.Get(classType) : null;
        }

        /// <summary>마우스 커서가 가리키는 바닥 (캐릭터 발 높이 평면). 스킬 조준과 핑 조준(PingInput)이 같이 쓴다.</summary>
        public static Vector3 CursorOnGround(Vector3 origin)
        {
            ControlIntent intent = PlayerDeviceInput.Current;
            if (!intent.HasAimRay)
            {
                return origin;
            }

            var plane = new Plane(Vector3.up, origin);
            return plane.Raycast(intent.AimRay, out float enter) ? intent.AimRay.GetPoint(enter) : origin;
        }

        private static Vector3 Flat(Vector3 vector)
        {
            vector.y = 0f;
            return vector.sqrMagnitude > 0.0001f ? vector.normalized : Vector3.forward;
        }

        // 지금 쓸 수 있는지. 우클릭은 PlayerSkill이 다루지 않으니 행동 잠금(이동 꺼짐)과 충전만 본다.
        // 다른 스킬 시전 중 같은 세부 거부는 떼는 순간 공격 컴포넌트가 처리한다
        private bool CanUse(PlayerSkill skill, SkillSlot slot)
        {
            // 11/29 (송재현): 넘어짐·붙잡힘 중에는 스킬이 나가지 않으니 조준 표시도 띄우지 않는다
            if (skill.TryGetComponent(out IStatusReceiver status) &&
                (status.Has(StatusType.Knockdown) || status.Has(StatusType.Grabbed)))
            {
                return false;
            }

            if (slot != SkillSlot.Heavy)
            {
                return skill.CanCast(slot);
            }

            if (_movement == null || _movement.gameObject != skill.gameObject)
            {
                skill.TryGetComponent(out _movement);
            }

            return (_movement == null || _movement.isActiveAndEnabled)
                && (skill.Cooldowns == null || skill.Cooldowns.GetCharges(SkillSlot.Heavy) > 0);
        }

        // 직업·칸별 조준 모양과 수치 (11/26 확정 스킬 기준). 수치는 그 칸 스킬의 SkillData에서 읽는다
        private bool TryGetShape(PlayerSkill skill, SkillSlot slot)
        {
            _shape = Shape.None;
            _range = _radius = _angle = _outerRange = _outerAngle = 0f;
            if (slot == SkillSlot.Heavy)
            {
                return TryGetHeavyShape(skill);
            }

            SkillData data = skill.GetData(slot);
            if (data == null)
            {
                return false;
            }

            _shape = (skill.ClassType, slot) switch
            {
                (ClassType.Berserker, SkillSlot.Q) => Shape.TargetCircle,   // 도약 강타: 착지 원
                (ClassType.Crossbow, SkillSlot.E) => Shape.Rect,            // 복수의 화살비: 앞 직사각형
                (ClassType.Mage, SkillSlot.Q) => Shape.TargetCircle,        // 중독의 구슬: 떨어질 자리
                (ClassType.Mage, SkillSlot.E) => Shape.TargetCircle,        // 마력 폭풍: 터질 자리
                _ => Shape.None                                              // 소용돌이·광폭화·난사·굶주린 볼트·마력 구체: 바로 시전 (11/26)
            };

            if (_shape == Shape.None)
            {
                return false;
            }

            const int rank = 1;
            _range = data.Get(SkillKeys.Range, rank, 6f);
            _radius = data.Get(SkillKeys.Radius, rank, 0f);
            if (_radius <= 0f)
            {
                _radius = data.Get(SkillKeys.MaxRadius, rank, 1.5f);
            }

            return _range > 0f;
        }

        // 우클릭: 직업 수치의 Heavy 스킬. 판정 코드(…Attack.Heavy)와 같은 키·같은 보정을 쓴다
        private bool TryGetHeavyShape(PlayerSkill skill)
        {
            SkillData data = _movement != null && _movement.ClassStats != null ? _movement.ClassStats.GetSkill(SkillSlot.Heavy) : null;
            if (data == null)
            {
                return false;
            }

            skill.TryGetComponent(out ITraitRunner traits);
            float Traited(string key) => traits != null
                ? traits.Stats.Resolve(SkillSlot.Heavy, key, data.Get(key, 1))
                : data.Get(key, 1);

            switch (skill.ClassType)
            {
                case ClassType.Berserker:   // 대지 베기: 본 타격 부채꼴 + 내려친 곳에서 퍼지는 충격파(바깥 옅은 부채꼴)
                    _shape = Shape.Sector;
                    _range = Traited(Stat.Range) * (skill.TryGetComponent(out BerserkerFury fury) ? fury.HeavyRangeMultiplier : 1f);
                    _angle = Traited(Stat.Angle);
                    _outerRange = _range + Traited("ShockDistance");
                    _outerAngle = Traited("ShockAngle");
                    break;
                case ClassType.Crossbow:    // 다발 사격: 부채꼴 (RogueAttack.Heavy처럼 데이터 값 그대로)
                    _shape = Shape.Sector;
                    _range = data.Get(Stat.Range, 1);
                    _angle = data.Get(Stat.Angle, 1);
                    break;
                case ClassType.Mage:        // 충격파: 떨어질 자리 원 (반지름만 특성 보정, MageAttack.Heavy와 같게)
                    _shape = Shape.TargetCircle;
                    _range = data.Get(Stat.Range, 1);
                    _radius = Traited(Stat.Radius);
                    break;
                default:
                    return false;
            }

            return _range > 0f && (_shape != Shape.Sector || _angle > 0f);
        }
    }
}
