using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 하나의 수치. 체력·이동속도·스킬 6개(평타·강공격·회피·Q·E·R)·패시브·특성 16개를 묶는다.
    /// 동료는 같은 에셋을 쓰고 피해에 CompanionDamageRatio를 곱한다.
    /// 기본값은 광전사 기준이고, 쌍석궁 160 / 5.5, 메이지 140 / 5.0은 에셋에서 바꾼다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Class Stats", fileName = "ClassStats_")]
    public class ClassStatsData : ScriptableObject
    {
        [SerializeField] private ClassType _classType;
        [SerializeField] private float _maxHp = 250f;
        [SerializeField] private float _moveSpeed = 5f;
        [Tooltip("공격·스킬 방향을 맞출 때의 회전 속도 (도/초)")]
        [SerializeField, Min(90f)] private float _turnSpeed = 1440f;
        [Tooltip("걸으며 방향을 바꿀 때의 회전 속도 (도/초). 낮을수록 몸이 천천히 돈다")]
        [SerializeField, Min(90f)] private float _moveTurnSpeed = 900f;
        [Tooltip("이동 입력을 시작하거나 방향을 바꿀 때 속도가 따라가는 가속도 (m/s²). 클수록 반응이 빠르다 (가안)")]
        [SerializeField, Min(1f)] private float _acceleration = 45f;
        [Tooltip("이동 입력을 뗐을 때 멈추는 감속도 (m/s²). 클수록 빨리 멈춘다 (가안)")]
        [SerializeField, Min(1f)] private float _deceleration = 60f;
        [SerializeField] private SkillData _basic;
        [SerializeField] private SkillData _heavy;
        [SerializeField] private SkillData _dodge;
        [SerializeField] private SkillData _q;
        [SerializeField] private SkillData _e;
        [SerializeField] private SkillData _r;
        [SerializeField] private PassiveData _passive;
        [Tooltip("동료가 쓰는 스킬 슬롯 (가안: 광전사 R, 쌍석궁 E, 메이지 Q)")]
        [SerializeField] private SkillSlot _companionSkillSlot = SkillSlot.R;
        [SerializeField, Range(0f, 1f)] private float _companionDamageRatio = 0.8f;
        [Tooltip("직업당 16개")]
        [SerializeField] private TraitData[] _traits;

        public ClassType ClassType => _classType;
        public float MaxHp => _maxHp;
        public float MoveSpeed => _moveSpeed;
        public float TurnSpeed => _turnSpeed;
        public float MoveTurnSpeed => _moveTurnSpeed;
        public float Acceleration => _acceleration;
        public float Deceleration => _deceleration;
        public PassiveData Passive => _passive;
        public SkillSlot CompanionSkillSlot => _companionSkillSlot;
        public float CompanionDamageRatio => _companionDamageRatio;
        public IReadOnlyList<TraitData> Traits => _traits ?? System.Array.Empty<TraitData>();

        /// <summary>슬롯에 해당하는 스킬. 패시브·None은 null.</summary>
        public SkillData GetSkill(SkillSlot slot)
        {
            switch (slot)
            {
                case SkillSlot.Basic: return _basic;
                case SkillSlot.Heavy: return _heavy;
                case SkillSlot.Dodge: return _dodge;
                case SkillSlot.Q: return _q;
                case SkillSlot.E: return _e;
                case SkillSlot.R: return _r;
                default: return null;
            }
        }
    }
}
