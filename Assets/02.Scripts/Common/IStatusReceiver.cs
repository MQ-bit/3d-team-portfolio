using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 겹침 규칙: 같은 효과(종류 또는 StatusDef)와 같은 출처(Source, SourceSkill)는 남은 시간이 긴 쪽으로 갱신한다
    /// (StatusDef.Stacking이 Overwrite이면 나중 것으로 덮어쓴다).
    /// Slow는 출처와 상관없이 더 느린 배율 하나만, Marked는 출처 스킬이 다르면 따로 공존한다.
    /// 버프·디버프·CC 모두 이 수신기로 건다. 효과별 연출은 StatusDef에 연결하고 StatusVfxPresenter가 띄운다.
    /// </summary>
    public interface IStatusReceiver
    {
        /// <summary>그 종류로 동작하는 효과가 있는지 (종류 없는 버프는 보지 않는다).</summary>
        bool Has(StatusType type);
        /// <summary>같은 종류가 여럿이면 남은 시간이 가장 긴 것.</summary>
        bool TryGet(StatusType type, out StatusEffect effect);
        void Apply(in StatusEffect effect);
        /// <summary>sourceSkill이 null이면 그 종류 전체.</summary>
        void Remove(StatusType type, SkillData sourceSkill = null);
        /// <summary>Slow 배율을 합친 값 (가장 느린 쪽 하나). 이동 코드는 이 값만 곱한다.</summary>
        float MoveSpeedMultiplier { get; }
        /// <summary>(종류, 걸렸는지) → 상태 아이콘, 연출. 종류 없는 버프는 알리지 않는다 (EffectsChanged를 쓴다).</summary>
        event Action<StatusType, bool> StatusChanged;

        /// <summary>그 StatusDef로 건 효과가 있는지. 기본 구현은 StatusDef를 모르는 수신기(테스트 더미 등)용이다.</summary>
        bool Has(StatusDef def) => false;

        /// <summary>그 StatusDef로 건 효과를 푼다. source가 null이면 출처와 상관없이 전부.</summary>
        void Remove(StatusDef def, GameObject source = null)
        {
        }
    }

    /// <summary>강제 이동의 종류. 받는 쪽이 면역·모션을 고르는 데 쓴다. Unknown이면 받는 쪽이 방향으로 짐작한다.</summary>
    public enum DisplaceKind
    {
        Unknown,
        /// <summary>한 점 쪽으로 끌어당김 (블랙홀, 심판의 폭풍).</summary>
        Pull,
        /// <summary>바깥쪽으로 밀어냄 (충격파, 돌진).</summary>
        Push,
        /// <summary>끌림 면역(PullImmune)까지 무시하는 끌어당김 (메이지 궁극기 블랙홀, 11/30 핫픽스).</summary>
        ForcedPull,
    }

    /// <summary>끌어당김(심판의 폭풍)과 밀어내기(충격파).</summary>
    public interface IDisplaceable
    {
        /// <summary>받는 쪽이 EnemyData.PullImmune·KnockbackImmune이면 무시하고, NavMesh와 벽 앞에서 멈춘다.</summary>
        void Displace(Vector3 direction, float distance, float duration);

        /// <summary>
        /// 끌기·밀기 종류를 함께 넘긴다. 종류를 쓰지 않는 구현체는 따로 구현하지 않아도 기존 Displace로 넘어간다.
        /// 기본 구현은 인터페이스 타입으로 부를 때만 쓰이므로 IDisplaceable 변수로 부른다.
        /// </summary>
        void Displace(Vector3 direction, float distance, float duration, DisplaceKind kind)
            => Displace(direction, distance, duration);
    }
}
