using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 중독에 걸린 적 몸에 붙는 보라 기운 연출 (IStatusVfx, 프리팹 루트에 둔다). 적의 자식으로 붙어 함께 움직인다.
/// 마법 중독 효과(StatusDef)의 유지 연출로 연결해 두면 대상의 StatusVfxPresenter가 켜고, 중독이 풀리면(시간 만료·폭발·사망) 방출을 멈추고 사그라든 뒤 지운다.
/// </summary>
public class MagicPoisonMark : MonoBehaviour, IStatusVfx
{
    [Tooltip("중독이 풀린 뒤 기운이 사그라들어 지워지기까지 (연출)")]
    [SerializeField] private float _fadeSeconds = 0.6f;

    private bool _ending;

    public void Begin(in StatusVfxContext context)
    {
        if (context.Target == null)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 center = context.Target.TryGetComponent(out IDamageable target)
            ? SkillTargeting.GetCenter(target)
            : context.Target.position;
        transform.SetPositionAndRotation(center, Quaternion.identity);
        transform.SetParent(context.Target, true);
    }

    public void SetIntensity(float intensity)
    {
    }

    public void End(bool immediate)
    {
        if (immediate)
        {
            Destroy(gameObject);
            return;
        }

        if (_ending)
        {
            return;
        }

        _ending = true;
        foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>())
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, _fadeSeconds);
    }
}
