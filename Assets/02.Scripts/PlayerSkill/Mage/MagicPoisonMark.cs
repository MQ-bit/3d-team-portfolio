using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법 중독에 걸린 적 몸에 붙는 보라 기운 연출 (프리팹 루트에 둔다). 적의 자식으로 붙어 함께 움직인다.
/// 적 쪽 코드는 건드리지 않는다: 매 프레임 적의 상태 수신기를 보고, 중독이 풀리면(시간 만료·폭발·사망) 방출을 멈추고 사그라든 뒤 스스로 지운다.
/// 적이 풀로 돌아갔다가 다시 나와도 중독은 풀려 있으므로 켜지는 즉시 사라진다.
/// </summary>
public class MagicPoisonMark : MonoBehaviour
{
    [Tooltip("중독이 풀린 뒤 기운이 사그라들어 지워지기까지 (연출)")]
    [SerializeField] private float _fadeSeconds = 0.6f;

    private IStatusReceiver _receiver;
    private SkillData _skill;
    private ParticleSystem[] _particles;
    private bool _ending;

    /// <summary>target 몸통 중심에 기운을 붙인다. 이미 붙어 있으면 그대로 쓴다 (상태 시간은 수신기가 새로 고친다).</summary>
    public static void Attach(Component owner, IDamageable target, IStatusReceiver receiver, SkillData skill, MagicPoisonMark prefab)
    {
        if (prefab == null)
        {
            return;
        }

        foreach (MagicPoisonMark existing in owner.GetComponentsInChildren<MagicPoisonMark>())
        {
            if (existing._skill == skill && !existing._ending)
            {
                return;
            }
        }

        Transform root = owner.transform;
        MagicPoisonMark mark = Instantiate(prefab, SkillTargeting.GetCenter(target), Quaternion.identity, root);
        mark._receiver = receiver;
        mark._skill = skill;
    }

    private void Awake()
    {
        _particles = GetComponentsInChildren<ParticleSystem>();
    }

    private void OnEnable()
    {
        // 풀에서 다시 나온 적: 중독은 이미 풀려 있다
        if (_receiver != null && !MagicPoison.Has(_receiver, _skill))
        {
            Destroy(gameObject);
        }
    }

    private void Update()
    {
        if (_ending || (_receiver != null && MagicPoison.Has(_receiver, _skill)))
        {
            return;
        }

        _ending = true;
        foreach (ParticleSystem particles in _particles)
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(gameObject, _fadeSeconds);
    }
}
