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
    /// </summary>
    public sealed class SkillAimView : MonoBehaviour
    {
        private enum Shape
        {
            None,          // 조준 없이 바로 시전
            TargetCircle,  // 커서 자리(최대 Range)에 Radius 원 + 사거리 원
            Line,          // 캐릭터에서 커서 방향으로 Range 길이의 좁은 띠
            Rect           // 캐릭터 앞 Range 길이, 폭 Radius×2 직사각형
        }

        // 연출 값: 직선 스킬 띠 폭(m), 사거리 원의 채움 정도
        private const float LineWidth = 0.9f;
        private const float RangeRingFill = 0.12f;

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
        private GroundIndicator _rangeRing;
        private GroundIndicator _area;
        private float _pressedAt;
        private bool _shown;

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
                if (purchaseHeld || skill == null || !skill.CanCast(slot) || !TryGetShape(skill, slot, out Shape shape, out float range, out float radius))
                {
                    return true;   // 범위가 필요 없거나 지금 쓸 수 없다: 예전처럼 바로 넘긴다
                }

                Begin(skill, slot, shape, range, radius);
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

            if (_skill == null || !_skill.IsControlled || !_skill.CanCast(_slot))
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

        private void Begin(PlayerSkill skill, SkillSlot slot, Shape shape, float range, float radius)
        {
            _skill = skill;
            _slot = slot;
            _shape = shape;
            _range = range;
            _radius = radius;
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
            IndicatorStyle style = _styles != null ? _styles.Get(_skill.ClassType) : null;
            if (style != null)
            {
                _area = GroundIndicator.Get(style, gameObject);
                if (_shape == Shape.TargetCircle)
                {
                    _rangeRing = GroundIndicator.Get(style, gameObject);
                }
            }
        }

        private void End()
        {
            _slot = SkillSlot.None;
            _skill = null;
            _shown = false;
            GroundIndicator.Release(ref _area);
            GroundIndicator.Release(ref _rangeRing);
        }

        private void Cancel()
        {
            if (_slot != SkillSlot.None || _area != null || _rangeRing != null)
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

            switch (_shape)
            {
                case Shape.TargetCircle:
                    Vector3 center = origin + direction * Mathf.Min(toAim.magnitude, _range);
                    _rangeRing?.Circle(origin, _range).SetFill(RangeRingFill);
                    _area?.Circle(center, _radius).SetFill(1f);
                    break;
                case Shape.Line:
                    _area?.Rect(origin, direction, LineWidth, _range).SetFill(1f);
                    break;
                case Shape.Rect:
                    _area?.Rect(origin, direction, _radius * 2f, _range).SetFill(1f);
                    break;
            }
        }

        // 마우스 커서가 가리키는 바닥 (캐릭터 발 높이 평면)
        private static Vector3 CursorOnGround(Vector3 origin)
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

        // 직업·칸별 조준 모양과 수치 (11/26 확정 스킬 기준). 수치는 그 칸 스킬의 SkillData에서 읽는다
        private static bool TryGetShape(PlayerSkill skill, SkillSlot slot, out Shape shape, out float range, out float radius)
        {
            shape = Shape.None;
            range = radius = 0f;
            SkillData data = skill.GetData(slot);
            if (data == null)
            {
                return false;
            }

            shape = (skill.ClassType, slot) switch
            {
                (ClassType.Berserker, SkillSlot.Q) => Shape.TargetCircle,   // 도약 강타: 착지 원
                (ClassType.Crossbow, SkillSlot.E) => Shape.Rect,            // 복수의 화살비: 앞 직사각형
                (ClassType.Mage, SkillSlot.Q) => Shape.TargetCircle,        // 중독의 구슬: 떨어질 자리
                (ClassType.Mage, SkillSlot.E) => Shape.TargetCircle,        // 마력 폭풍: 터질 자리
                _ => Shape.None                                              // 소용돌이·광폭화·난사·굶주린 볼트·마력 구체: 바로 시전 (11/26)
            };

            if (shape == Shape.None)
            {
                return false;
            }

            const int rank = 1;
            range = data.Get(SkillKeys.Range, rank, 6f);
            radius = data.Get(SkillKeys.Radius, rank, 0f);
            if (radius <= 0f)
            {
                radius = data.Get(SkillKeys.MaxRadius, rank, 1.5f);
            }

            return range > 0f;
        }
    }
}
