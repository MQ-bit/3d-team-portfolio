using UnityEngine;

namespace BoneBreaker
{
    /// <summary>효과 분류. 버프는 상태 이상 면역(IStatusFilter)에 막히지 않는다.</summary>
    public enum StatusCategory
    {
        Buff = 0,
        Debuff = 1,
        CC = 2
    }

    /// <summary>같은 효과·같은 출처로 다시 걸 때의 규칙.</summary>
    public enum StatusStacking
    {
        /// <summary>남은 시간이 긴 쪽을 남긴다 (기존 상태 이상 규칙).</summary>
        KeepLongest = 0,
        /// <summary>나중에 건 것으로 덮어쓴다 (시간을 줄일 수도 있다. 회피 중 → 회피 뒤 보호 시간처럼 단계가 바뀌는 효과).</summary>
        Overwrite = 1
    }

    /// <summary>
    /// 연출을 붙이는 자리. IStatusVfx를 구현한 유지 연출은 스스로 자리를 잡고, 이 값은 일반 파티클 프리팹과 한 번 띄우는 연출에 쓴다.
    /// 프리팹 루트의 위치(localPosition)를 이 자리에서 띄우는 높이로 더한다 (예: 발밑 기준으로 머리 위 2.1m에 만든 프리팹).
    /// </summary>
    public enum StatusVfxAnchor
    {
        Feet = 0,
        Center = 1,
        Head = 2
    }

    /// <summary>
    /// 효과 하나(버프·디버프·CC)의 정의. 효과를 구분하는 열쇠이자 연출 연결점이다.
    /// 거는 쪽은 new StatusEffect(def, 시간, 출처, ...)로 걸고, 연출은 대상의 StatusVfxPresenter가 이 에셋을 보고 붙이고 뗀다.
    /// 수치(시간·배율·세기)는 넣지 않는다. 수치는 거는 쪽이 자기 SO(SkillData, EnemyData 등)에서 읽어 StatusEffect에 담는다.
    /// 에셋은 06.ScriptableObjects/Status에 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Status Def", fileName = "Status_")]
    public sealed class StatusDef : ScriptableObject
    {
        [Tooltip("버프는 상태 이상 면역(광폭화·난사 등)에 막히지 않는다")]
        [SerializeField] private StatusCategory _category = StatusCategory.Buff;
        [Tooltip("기존 상태 종류로도 동작하게 할지. 켜면 Has(StatusType)·이동 둔화·StatusChanged가 이 효과를 그 종류로 본다")]
        [SerializeField] private bool _hasType;
        [Tooltip("_hasType이 켜져 있을 때의 상태 종류")]
        [SerializeField] private StatusType _type;
        [SerializeField] private StatusStacking _stacking = StatusStacking.KeepLongest;

        [Header("연출")]
        [Tooltip("걸려 있는 동안 유지하는 연출. IStatusVfx가 있으면 그쪽이 붙고 떼는 것을 맡고, 없으면 일반 파티클로 _anchor에 붙인다")]
        [SerializeField] private GameObject _loopVfx;
        [Tooltip("일반 파티클 유지 연출을 붙이는 자리")]
        [SerializeField] private StatusVfxAnchor _anchor = StatusVfxAnchor.Center;
        [Tooltip("처음 걸리는 순간 한 번 띄우는 연출 (비우면 없음)")]
        [SerializeField] private GameObject _applyVfx;
        [Tooltip("풀리는 순간 한 번 띄우는 연출. 사망·비활성화로 풀릴 때는 띄우지 않는다 (비우면 없음)")]
        [SerializeField] private GameObject _removeVfx;
        [Tooltip("파티클 시작 색에 대상의 직업 색(IStatusVfxTint)을 곱할지")]
        [SerializeField] private bool _tintWithOwnerColor;

        public StatusCategory Category => _category;
        public bool HasType => _hasType;
        public StatusType Type => _type;
        public StatusStacking Stacking => _stacking;
        public GameObject LoopVfx => _loopVfx;
        public StatusVfxAnchor Anchor => _anchor;
        public GameObject ApplyVfx => _applyVfx;
        public GameObject RemoveVfx => _removeVfx;
        public bool TintWithOwnerColor => _tintWithOwnerColor;
    }
}
