using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 겹침 규칙: 같은 종류와 같은 출처(Source, SourceSkill)는 남은 시간이 긴 쪽으로 갱신한다.
    /// Slow는 출처와 상관없이 더 느린 배율 하나만, Marked는 출처 스킬이 다르면 따로 공존한다.
    /// </summary>
    public interface IStatusReceiver
    {
        bool Has(StatusType type);
        /// <summary>같은 종류가 여럿이면 남은 시간이 가장 긴 것.</summary>
        bool TryGet(StatusType type, out StatusEffect effect);
        void Apply(in StatusEffect effect);
        /// <summary>sourceSkill이 null이면 그 종류 전체.</summary>
        void Remove(StatusType type, SkillData sourceSkill = null);
        /// <summary>Slow 배율을 합친 값 (가장 느린 쪽 하나). 이동 코드는 이 값만 곱한다.</summary>
        float MoveSpeedMultiplier { get; }
        /// <summary>(종류, 걸렸는지) → 상태 아이콘, 연출.</summary>
        event Action<StatusType, bool> StatusChanged;
    }

    /// <summary>끌어당김(심판의 폭풍)과 밀어내기(충격파).</summary>
    public interface IDisplaceable
    {
        /// <summary>받는 쪽이 EnemyData.PullImmune·KnockbackImmune이면 무시하고, NavMesh와 벽 앞에서 멈춘다.</summary>
        void Displace(Vector3 direction, float distance, float duration);
    }
}
