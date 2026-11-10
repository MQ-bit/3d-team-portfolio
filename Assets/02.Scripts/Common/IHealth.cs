using System;

namespace BoneBreaker
{
    /// <summary>플레이어·동료·적이 모두 쓰는 체력. 다른 코드는 Health 클래스가 아니라 이 인터페이스에 의존한다 (HJ03).</summary>
    public interface IHealth : IDamageable
    {
        float Current { get; }
        float Max { get; }
        float Ratio { get; }
        /// <summary>실제 회복량을 돌려준다. 죽었으면 0.</summary>
        float Heal(float amount);
        /// <summary>레벨업: 현재 체력 비율을 유지한다.</summary>
        void SetMaxHp(float maxHp);

        /// <summary>피격 연출, UI, 사운드, 경직. 0 피해도 발생한다 (FinalAmount가 0이면 숫자·경직 생략).</summary>
        event Action<DamageInfo, DamageResult> Damaged;
        /// <summary>실제 회복량.</summary>
        event Action<float> Healed;
        /// <summary>(현재, 최대) → 체력바.</summary>
        event Action<float, float> Changed;
        event Action Died;
    }
}
