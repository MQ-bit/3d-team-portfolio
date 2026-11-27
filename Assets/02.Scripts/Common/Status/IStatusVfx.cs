using UnityEngine;

namespace BoneBreaker
{
    /// <summary>유지 연출을 켤 때 넘기는 정보.</summary>
    public readonly struct StatusVfxContext
    {
        /// <summary>효과가 걸린 캐릭터 (StatusReceiver가 붙은 오브젝트).</summary>
        public readonly Transform Target;
        /// <summary>StatusDef.TintWithOwnerColor가 켜져 있으면 대상의 직업 색, 아니면 흰색.</summary>
        public readonly Color Tint;
        /// <summary>처음 세기 0~1.</summary>
        public readonly float Intensity;

        public StatusVfxContext(Transform target, Color tint, float intensity)
        {
            Target = target;
            Tint = tint;
            Intensity = intensity;
        }
    }

    /// <summary>
    /// 상태 효과의 유지 연출 (StatusDef.LoopVfx 프리팹 루트에 붙인다). StatusVfxPresenter가 만들고 켜고 끈다.
    /// 자리 잡기(부모로 붙일지, 따라다닐지, 몸 크기에 맞출지)는 연출이 Begin에서 스스로 정한다.
    /// 이 인터페이스가 없는 프리팹은 일반 파티클로 보고 Presenter가 StatusDef.Anchor 자리에 붙인다.
    /// </summary>
    public interface IStatusVfx
    {
        void Begin(in StatusVfxContext context);

        /// <summary>같은 효과가 여러 출처에서 걸려 있으면 가장 센 값. 세기를 쓰지 않는 연출은 무시한다.</summary>
        void SetIntensity(float intensity);

        /// <summary>
        /// immediate = false: 서서히 사그라든 뒤 스스로 지운다 (효과가 풀림).
        /// immediate = true: 바로 지운다 (대상이 꺼지거나 풀로 돌아감).
        /// </summary>
        void End(bool immediate);
    }

    /// <summary>캐릭터의 연출 색 (직업 색). StatusDef.TintWithOwnerColor인 연출에 곱한다.</summary>
    public interface IStatusVfxTint
    {
        Color Color { get; }
    }
}
