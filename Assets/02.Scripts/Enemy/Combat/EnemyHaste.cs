using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적 전용 가속 버프 (마법사가 건다). 공용 StatusType에 가속이 없어 적 쪽에서만 다룬다.
    /// 이동 배율은 EnemyMotor가, 공격 배율은 AttackState가 읽는다. 다시 받으면 겹치지 않고 큰 배율·긴 시간으로 갱신한다.
    /// 보이는 것은 빙의 연출(PossessionVfx): 혼령이 도착하면 유령이 내려앉고 눈에 불이 붙는다. 유령·눈 불은 버프가 끝날 때까지 따라다닌다.
    /// 연출은 적마다 처음 받을 때 하나 만들어 다시 쓴다. 버프 수치는 Apply가 바로 적용하고, 연출은 혼령이 도착할 때 ShowPossession으로 켠다.
    /// </summary>
    public sealed class EnemyHaste
    {
        private readonly Transform _owner;
        private readonly Transform _modelRoot;
        private PossessionVfx _vfx;
        private float _remaining;

        public EnemyHaste(Transform owner, Transform modelRoot)
        {
            _owner = owner;
            _modelRoot = modelRoot;
        }

        public bool IsActive => _remaining > 0f;
        /// <summary>1 = 버프 없음. 1.3 = 30% 빠르게.</summary>
        public float AttackSpeedMultiplier { get; private set; } = 1f;
        /// <summary>1 = 버프 없음. 1.3 = 30% 빠르게.</summary>
        public float MoveSpeedMultiplier { get; private set; } = 1f;

        /// <summary>버프를 건다. 이미 걸려 있으면 배율은 큰 쪽, 남은 시간은 긴 쪽으로 (겹치지 않음).</summary>
        public void Apply(float attackSpeedBonus, float moveSpeedBonus, float seconds)
        {
            if (seconds <= 0f)
                return;

            float attack = 1f + Mathf.Max(0f, attackSpeedBonus);
            float move = 1f + Mathf.Max(0f, moveSpeedBonus);
            if (IsActive)
            {
                attack = Mathf.Max(attack, AttackSpeedMultiplier);
                move = Mathf.Max(move, MoveSpeedMultiplier);
            }

            AttackSpeedMultiplier = attack;
            MoveSpeedMultiplier = move;
            _remaining = Mathf.Max(_remaining, seconds);
        }

        /// <summary>혼령이 도착했을 때 빙의 연출을 켠다. 버프가 이미 끝났으면 켜지 않는다. prefab이 없으면 연출 없음.</summary>
        public void ShowPossession(PossessionVfx prefab)
        {
            if (!IsActive || prefab == null || _owner == null || _modelRoot == null)
                return;

            if (_vfx == null)
            {
                // 적의 자식으로 두지 않는다 (PossessionVfx 설명 참고). 적이 파괴되면 스스로 지워진다
                _vfx = Object.Instantiate(prefab);
                _vfx.name = $"{prefab.name} ({_owner.name})";
                _vfx.Bind(_owner, _modelRoot);
            }

            _vfx.Play();
        }

        public void Tick(float deltaTime)
        {
            if (!IsActive)
                return;

            _remaining -= deltaTime;
            if (_remaining > 0f)
                return;

            // 시간이 다 되면 유령이 안개로 흩어지고 눈 불이 서서히 꺼진다
            ResetValues();
            if (_vfx != null)
                _vfx.End();
        }

        /// <summary>버프와 연출을 바로 지운다. 스폰·반환·사망 때 EnemyController가 부른다.</summary>
        public void Clear()
        {
            ResetValues();
            if (_vfx != null)
                _vfx.HideImmediate();
        }

        private void ResetValues()
        {
            _remaining = 0f;
            AttackSpeedMultiplier = 1f;
            MoveSpeedMultiplier = 1f;
        }
    }
}
