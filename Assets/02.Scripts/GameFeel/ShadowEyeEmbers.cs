using BoneBreaker;
using UnityEngine;

/// <summary>
/// 플레이어 캐릭터의 그림자 속 눈 자리에서 아주 약하게 피어오르는 불씨. 그림자 안에 눈이 빛나는 것처럼 보이게 한다.
/// 이스터 에그라 늘 켜 두지 않는다: 한참에 한 번(_intervalSeconds) 잠깐(_burstSeconds)만 피어오르고 다시 꺼진다.
/// 매 프레임 두 눈 위치에서 그림자를 만드는 빛의 방향으로 레이를 쏴, 머리 그림자가 바닥에 떨어진 자리에 불씨를 하나씩 놓는다.
/// 빛은 PointLightBudget이 그림자를 켠 가장 가까운 횃불, 없으면 Sun(방향광)을 쓴다.
/// 바닥을 못 찾으면(빛 방향으로 벽·허공) 불씨를 멈춘다. 주인이 죽으면 멈추고, 되살아나면 다시 피운다.
/// </summary>
public class ShadowEyeEmbers : MonoBehaviour
{
    [Tooltip("불씨 프리팹 (VFX_EyeEmber). 자식 Left·Right를 두 눈 그림자 자리에 놓는다")]
    [SerializeField] private ParticleSystem _prefab;
    [Tooltip("그림자를 만드는 빛을 고정할 때만 넣는다. 비우면 그림자를 켠 가장 가까운 횃불, 없으면 Lighting 설정의 Sun을 쓴다")]
    [SerializeField] private Light _light;
    [Tooltip("눈 위치를 잡을 머리 뼈 이름")]
    [SerializeField] private string _headBone = "head";
    [Tooltip("왼쪽·오른쪽 눈 (머리 뼈 로컬, m)")]
    [SerializeField] private Vector3 _eyeLeftInHead = new Vector3(-0.2f, 0.4f, 0.4f);
    [SerializeField] private Vector3 _eyeRightInHead = new Vector3(0.2f, 0.4f, 0.4f);
    [Tooltip("그림자가 떨어지는 바닥 마스크 (Ground·Environment). 레이어 배정 전에는 Everything으로 두고, 자기 콜라이더는 코드에서 거른다")]
    [SerializeField] private LayerMask _groundMask = ~0;
    [Tooltip("불씨가 다시 피어오르기까지 기다리는 시간 범위(초). 이 사이에서 매번 무작위로 고른다")]
    [SerializeField] private Vector2 _intervalSeconds = new Vector2(30f, 75f);
    [Tooltip("한 번 피어오를 때 켜져 있는 시간 범위(초)")]
    [SerializeField] private Vector2 _burstSeconds = new Vector2(2f, 3.5f);

    // 빛 방향으로 바닥을 찾는 최대 거리(m), 바닥 위로 띄우는 높이(m), 바닥으로 보는 면의 기울기 (판정 여유값)
    private const float MaxDistance = 20f;
    private const float Lift = 0.03f;
    private const float FloorNormalY = 0.5f;

    // shortcut: 자기 콜라이더(몸통·무기 등)를 건너뛰려고 최대 8개까지 받는다. 8개가 모두 자기 것이면 이번 프레임은 불씨를 멈춘다.
    private readonly RaycastHit[] _hits = new RaycastHit[8];

    private Health _health;
    private Transform _head;
    private ParticleSystem _fire;
    private Transform _left;
    private Transform _right;
    private bool _emitting;
    private float _burstEnd;
    private float _nextBurst;

    private void Awake()
    {
        _health = GetComponentInParent<Health>();
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name == _headBone)
            {
                _head = child;
                break;
            }
        }

        if (_prefab != null)
        {
            _fire = Instantiate(_prefab, transform);
            _left = _fire.transform.Find("Left");
            _right = _fire.transform.Find("Right");
            _fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void OnEnable()
    {
        _burstEnd = 0f;
        _nextBurst = Time.time + Random.Range(_intervalSeconds.x, _intervalSeconds.y);
    }

    private void OnDisable()
    {
        SetEmitting(false, true);
    }

    /// <summary>지금 바로 한 번 피어오르게 한다 (연출 확인용). 다음 차례는 이번이 끝난 뒤부터 다시 센다.</summary>
    public void Flare()
    {
        _nextBurst = Time.time;
        _burstEnd = 0f;
    }

    // 피어오르는 중이면 true. 차례가 되면 새로 피우고 다음 차례를 정한다
    private bool InBurst()
    {
        float now = Time.time;
        if (now < _burstEnd)
        {
            return true;
        }

        if (now < _nextBurst)
        {
            return false;
        }

        _burstEnd = now + Random.Range(_burstSeconds.x, _burstSeconds.y);
        _nextBurst = _burstEnd + Random.Range(_intervalSeconds.x, _intervalSeconds.y);
        return true;
    }

    private void LateUpdate()
    {
        // 살아 있는지는 매 프레임 체력을 직접 본다. 켜지는 순간에는 체력이 아직 초기화 전(0)일 수 있어 기억해 두지 않는다
        bool alive = _health == null || _health.IsAlive;
        // 피어오를 차례가 아니면 그림자 위치도 찾지 않는다
        if (_fire == null || _head == null || _left == null || _right == null || !alive || !InBurst())
        {
            SetEmitting(false, false);
            return;
        }

        // 그림자를 켠 가까운 포인트 라이트(횃불)가 있으면 그 빛을, 없으면 지정한 빛이나 Sun을 따른다
        Light light = _light;
        if (light == null)
        {
            light = PointLightBudget.NearestShadowLight(_head.position);
        }

        if (light == null)
        {
            light = RenderSettings.sun;
        }

        if (light == null)
        {
            SetEmitting(false, false);
            return;
        }

        Vector3 eyeLeft = _head.TransformPoint(_eyeLeftInHead);
        Vector3 eyeRight = _head.TransformPoint(_eyeRightInHead);
        if (!TryProject(eyeLeft, DirectionFrom(light, eyeLeft), out Vector3 left) ||
            !TryProject(eyeRight, DirectionFrom(light, eyeRight), out Vector3 right))
        {
            SetEmitting(false, false);
            return;
        }

        // 불꽃은 위로 피어오르고, 앞쪽은 빛이 비치는 수평 방향
        var forward = Vector3.ProjectOnPlane(DirectionFrom(light, _head.position), Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = transform.forward;
        }

        _fire.transform.SetPositionAndRotation((left + right) * 0.5f, Quaternion.LookRotation(forward, Vector3.up));
        _left.position = left;
        _right.position = right;
        SetEmitting(true, false);
    }

    // 빛이 point를 지나 나아가는 방향. 방향광은 빛의 앞쪽, 포인트 라이트는 라이트에서 point로 향하는 방향
    private static Vector3 DirectionFrom(Light light, Vector3 point)
    {
        if (light.type == LightType.Directional)
        {
            return light.transform.forward;
        }

        Vector3 direction = point - light.transform.position;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.down;
    }

    // 눈에서 빛 방향으로 쏴서 자기 콜라이더가 아닌 가장 가까운 바닥에 닿은 자리를 찾는다
    private bool TryProject(Vector3 eye, Vector3 direction, out Vector3 point)
    {
        int count = Physics.RaycastNonAlloc(eye, direction, _hits, MaxDistance, _groundMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool onFloor = false;
        point = default;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.distance >= nearest || hit.collider.transform.IsChildOf(transform))
            {
                continue;
            }

            // 가장 가까운 면이 벽이면 그림자가 벽에 떨어진 것이라 불씨를 두지 않는다
            nearest = hit.distance;
            onFloor = hit.normal.y >= FloorNormalY;
            point = hit.point + hit.normal * Lift;
        }

        return onFloor;
    }

    private void SetEmitting(bool emitting, bool clear)
    {
        if (_fire == null || (_emitting == emitting && !clear))
        {
            return;
        }

        _emitting = emitting;
        if (emitting)
        {
            _fire.Play(true);
        }
        else
        {
            _fire.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
