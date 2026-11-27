using BoneBreaker;
using UnityEngine;

/// <summary>
/// 이동 속도 버프 오라 (발밑 반딧불이, IStatusVfx): 켜져 있는 동안 발 주변에 작은 빛이 반딧불이처럼 은은하게 깜빡이며 천천히 떠다닌다.
/// 이동 속도 버프 효과(StatusDef)의 유지 연출로 연결해 두면 StatusVfxPresenter가 켜고 끈다. 색은 직업 색(StatusDef.TintWithOwnerColor)이다.
/// 빛은 캐릭터를 따라 움직인다 (꼬리는 남기지 않는다). 세기(0~1)에 따라 알갱이 수가 바뀌고,
/// 끝나면 더 만들지 않아 남은 알갱이가 사라진 뒤 스스로 지운다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class TraitSpeedAura : MonoBehaviour, IStatusVfx
{
    // 세기 1일 때 초당 만드는 정령 수, 달릴 때 더 만드는 배율 (연출 파라미터)
    private const float SpiritsPerSecond = 9f;
    private const float RunBoost = 1.3f;
    private const float RunSpeed = 1.2f;
    private const float FadeSeconds = 0.25f;

    [Tooltip("발 주변 반딧불이 (Local 공간, 반복 재생, 발밑 둘레에서 생긴다)")]
    [SerializeField] private ParticleSystem _spirits;

    private Transform _owner;
    private float _target;
    private float _shown;
    private bool _ending;
    private Vector3 _lastPos;

    public void Begin(in StatusVfxContext context)
    {
        _owner = context.Target;
        if (_owner == null)
        {
            Destroy(gameObject);
            return;
        }

        _lastPos = _owner.position;
        transform.position = _owner.position;
        _target = Mathf.Clamp01(context.Intensity);
        if (_spirits != null)
        {
            ParticleSystem.MainModule main = _spirits.main;
            main.startColor = context.Tint;
            SetRate(0f);
            _spirits.Play(true);
        }
    }

    /// <summary>세기 0~1.</summary>
    public void SetIntensity(float intensity)
    {
        if (!_ending)
        {
            _target = Mathf.Clamp01(intensity);
        }
    }

    public void End(bool immediate)
    {
        if (immediate)
        {
            Destroy(gameObject);
            return;
        }

        _ending = true;
        _target = 0f;
    }

    private void LateUpdate()
    {
        if (_owner == null)
        {
            Destroy(gameObject);
            return;
        }

        _shown = Mathf.MoveTowards(_shown, _target, Time.deltaTime / FadeSeconds);
        Vector3 pos = _owner.position;
        Vector3 moved = pos - _lastPos;
        moved.y = 0f;
        float speed = Time.deltaTime > 0f ? moved.magnitude / Time.deltaTime : 0f;
        _lastPos = pos;
        transform.position = pos;
        SetRate(SpiritsPerSecond * _shown * (speed > RunSpeed ? RunBoost : 1f));

        // 끝난 뒤 남은 알갱이가 다 사라지면 지운다
        if (_ending && _shown <= 0f && (_spirits == null || _spirits.particleCount == 0))
        {
            Destroy(gameObject);
        }
    }

    private void SetRate(float rate)
    {
        if (_spirits == null)
        {
            return;
        }

        ParticleSystem.EmissionModule emission = _spirits.emission;
        emission.rateOverTime = rate;
    }
}
