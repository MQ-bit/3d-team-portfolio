using System;
using UnityEngine;

/// <summary>
/// 블랙홀 구체 연출. 검은 코어·렌즈 구체의 크기를 겹마다 다른 박자로 불규칙하게 출렁이고,
/// 강착 원반과 렌즈 소용돌이를 바닥과 나란히 눕혀 둔다 (경사면 위면 GroundNormal로 그 면과 나란히). 끌려가는 대상에게서 빨려 드는 돌조각도 띄운다.
/// 소용돌이·굴절·원반 무늬는 셰이더(BlackHoleLens, BlackHoleDisk)가 맡는다.
/// 루트 크기는 건드리지 않는다 (마력 구체는 날아가며 루트를 키운다).
/// </summary>
public class BlackHoleVfx : MonoBehaviour
{
    [Serializable]
    private struct Layer
    {
        public Transform Target;
        [Tooltip("크기가 출렁이는 정도 (기준 크기에 대한 비율)")]
        public float Jitter;
        [Tooltip("출렁이는 빠르기")]
        public float Frequency;
        [Tooltip("초당 회전 (도)")]
        public Vector3 Spin;
    }

    [SerializeField] private Layer[] _layers;
    [Tooltip("강착 원반 (메시 평면은 로컬 XY). 날아가는 방향과 상관없이 매 프레임 바닥과 나란히 눕힌다")]
    [SerializeField] private Transform _disk;
    [Tooltip("원반이 바닥에서 기울어진 각도(도). 0이면 바닥과 평행")]
    [SerializeField] private float _diskViewTilt;
    [Tooltip("겹쳐 둘 원반 (바깥쪽 옅은 원반 등). 첫 원반과 조금 다른 기울기·비틀림으로 눕혀 겹이 갈라져 보이게 한다")]
    [SerializeField] private Transform[] _extraDisks;
    [SerializeField] private float _extraTiltOffset = 6f;
    [SerializeField] private float _extraRoll = 25f;
    [Tooltip("중력 렌즈 구체 (BlackHoleLens). 소용돌이 축 +Z를 위로 세워, 바닥과 나란한 소용돌이로 보이게 한다")]
    [SerializeField] private Transform _lens;
    [Tooltip("끌려가는 대상의 발밑에서 구체로 빨려 드는 돌조각 (World 공간, 메시 입자, 방출 0)")]
    [SerializeField] private ParticleSystem _pullDust;
    [SerializeField] private int _dustPerPull = 3;
    [SerializeField] private float _dustSpeed = 4f;

    /// <summary>from(끌려가는 대상 위치)에서 구체 쪽으로 빨려 드는 먼지를 몇 알 띄운다 (GravityPull이 끌 때마다 부른다).</summary>
    public void EmitPull(Vector3 from)
    {
        if (_pullDust == null)
        {
            return;
        }

        Vector3 center = transform.position;
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < _dustPerPull; i++)
        {
            Vector3 start = from + new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(0.1f, 1.2f),
                                               UnityEngine.Random.Range(-0.35f, 0.35f));
            Vector3 toCenter = center - start;
            float distance = toCenter.magnitude;
            if (distance < 0.1f)
            {
                continue;
            }

            float speed = _dustSpeed * UnityEngine.Random.Range(0.8f, 1.2f);
            emit.position = start;
            emit.velocity = toCenter / distance * speed;
            emit.startLifetime = distance / speed;
            // 돌조각 메시 입자가 굴러가며 빨려 들게 무작위로 돌린다
            emit.rotation3D = UnityEngine.Random.rotation.eulerAngles;
            emit.angularVelocity3D = UnityEngine.Random.insideUnitSphere * 540f;
            _pullDust.Emit(emit, 1);
        }
    }

    // 바닥 법선이 갑자기 바뀌어도(경사로 시작·끝) 원반이 튀지 않고 따라가는 빠르기 (연출)
    private const float NormalFollowSpeed = 8f;

    /// <summary>원반과 렌즈를 나란히 눕힐 바닥의 법선. 경사면을 따라 나는 마력 구체가 매 프레임 넘겨준다 (기본은 위쪽).</summary>
    public Vector3 GroundNormal { get; set; } = Vector3.up;

    private Vector3[] _baseScales;
    private float _seed;
    private Vector3 _normal = Vector3.up;

    private void Awake()
    {
        _seed = UnityEngine.Random.Range(0f, 100f);
        _baseScales = new Vector3[_layers.Length];
        for (int i = 0; i < _layers.Length; i++)
        {
            _baseScales[i] = _layers[i].Target != null ? _layers[i].Target.localScale : Vector3.one;
        }
    }

    private void Update()
    {
        float time = Time.time;
        for (int i = 0; i < _layers.Length; i++)
        {
            Transform target = _layers[i].Target;
            if (target == null)
            {
                continue;
            }

            // 축마다 다른 노이즈로 늘였다 줄여 찌그러진 느낌을 준다
            float t = time * _layers[i].Frequency + _seed + i * 17.3f;
            float jitter = _layers[i].Jitter;
            var wobble = new Vector3(
                1f + (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f * jitter,
                1f + (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * jitter,
                1f + (Mathf.PerlinNoise(t, 3.3f) - 0.5f) * 2f * jitter);
            target.localScale = Vector3.Scale(_baseScales[i], wobble);
            target.Rotate(_layers[i].Spin * Time.deltaTime, Space.Self);
        }
    }

    // 구체 루트는 날아가는 방향을 보므로, 원반과 렌즈는 매 프레임 바닥(경사면이면 그 면)과 나란히 다시 눕힌다
    private void LateUpdate()
    {
        Vector3 target = GroundNormal.sqrMagnitude > 0.0001f ? GroundNormal.normalized : Vector3.up;
        _normal = Vector3.Slerp(_normal, target, 1f - Mathf.Exp(-NormalFollowSpeed * Time.deltaTime));
        var ground = Quaternion.FromToRotation(Vector3.up, _normal);

        if (_disk != null)
        {
            _disk.rotation = ground * FlatRotation(_diskViewTilt, 0f);
        }

        if (_extraDisks != null)
        {
            for (int i = 0; i < _extraDisks.Length; i++)
            {
                if (_extraDisks[i] != null)
                {
                    // 겹마다 기울기 방향을 조금씩 틀어 겹이 갈라져 보이게 한다
                    _extraDisks[i].rotation = ground * FlatRotation(_diskViewTilt + _extraTiltOffset * (i + 1), _extraRoll * (i + 1));
                }
            }
        }

        if (_lens != null)
        {
            // 소용돌이 축(+Z)을 위로 세운다: 위에서 내려다보면 바닥과 나란한 소용돌이가 구멍으로 감겨 든다
            _lens.rotation = ground * Quaternion.LookRotation(Vector3.up, Vector3.forward);
        }
    }

    // 로컬 Z(평면의 법선)를 위로 세운 회전. tilt만큼 기울이고, 그 기울기 방향을 yaw만큼 돌린다
    private static Quaternion FlatRotation(float tilt, float yaw)
    {
        Vector3 normal = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(tilt, Vector3.right) * Vector3.up;
        return Quaternion.LookRotation(normal, Vector3.forward);
    }
}
