using UnityEngine;

/// <summary>
/// 화살비 연출. 화살은 오브젝트가 아니라 파티클 한 시스템의 메시 입자다 (화살 수십 발을 한 번에 그려 비용을 줄인다).
/// Play를 부르면: 발사 순간 시전자 위치에서 화살 몇 발이 하늘로 솟고, 잠시 뒤 직사각형 구역에 가까운 줄부터 먼 줄까지
/// 차례로 화살이 화면 밖 하늘에서 떨어져 바닥에 꽂힌다. 떨어지는 화살은 앞머리(촉)에만 불꽃이 붙는다(_heads).
/// 입자 위치·방향·시점은 여기서 Emit으로 직접 정한다 (줄 순서와 착탄 시각을 스킬 판정과 맞추기 위해).
/// 판정은 하지 않는다: 피해는 스킬이 같은 시각표로 따로 준다. 다 끝나면 스스로 사라진다.
/// 프리팹 조건: _arrows는 World 공간·Mesh 렌더·방출 0, 바닥 평면(Planes 충돌)에 닿으면 멈춰 꽂힌다.
/// </summary>
public class ArrowRainVfx : MonoBehaviour
{
    [SerializeField] private ParticleSystem _arrows;
    [Tooltip("발사 순간 하늘로 솟는 화살 전용 파티클 (비우면 _arrows로 쏜다). 떨어지는 화살의 불꽃 꼬리가 카메라 가까이 솟아 화면을 가리지 않게 따로 둔다")]
    [SerializeField] private ParticleSystem _launchArrowSystem;
    [Tooltip("줄 하나에 떨어지는 화살 수 (줄 수 × 이 값 = 전체 화살 수)")]
    [SerializeField, Min(1)] private int _arrowsPerRow = 12;
    [Tooltip("발사 순간 하늘로 솟는 화살 수")]
    [SerializeField, Min(0)] private int _launchArrows = 10;
    [Tooltip("화살이 나타나는 높이(m). 카메라에 안 보일 만큼 높게")]
    [SerializeField] private float _spawnHeight = 16f;
    [SerializeField] private float _fallSpeed = 42f;
    [Tooltip("떨어지는 방향이 수직에서 진행 방향으로 기운 각도(도)")]
    [SerializeField] private float _tiltDegrees = 14f;
    [Tooltip("바닥에 꽂힌 뒤 남아 있는 시간(초)")]
    [SerializeField] private float _stickSeconds = 0.7f;
    [SerializeField] private float _launchSpeed = 38f;
    [Tooltip("착탄 순간 줄마다 한 번 터뜨리는 먼지·불꽃 (없으면 비워 둠)")]
    [SerializeField] private ParticleSystem _impact;
    [Tooltip("떨어지는 화살의 앞머리 불꽃 파티클 (없으면 비워 둠). 화살과 같은 속도로 앞머리 자리에서 함께 떨어지고 착탄 순간 사라진다")]
    [SerializeField] private ParticleSystem _heads;
    [Tooltip("화살 피벗에서 앞머리(촉)까지 거리(m)")]
    [SerializeField] private float _headOffset = 0.55f;

    private Vector3 _center;
    private Vector3 _forward;
    private Vector3 _right;
    private float _halfWidth;
    private float _halfLength;
    private int _rows;
    private float _firstLandTime;
    private float _rowInterval;
    private float _fallSeconds;
    private float _elapsed;
    private int _nextRow;
    private int _nextImpactRow;
    private bool _playing;

    /// <summary>
    /// center를 중심으로 forward 쪽으로 길게 놓인 직사각형(폭 halfWidth×2, 길이 halfLength×2)에 화살비를 내린다.
    /// 첫 줄(시전자에게 가까운 쪽)은 firstLandDelay초 뒤에, 이후 줄은 rowInterval초 간격으로 착탄한다.
    /// muzzle은 발사 순간 화살이 솟는 위치다.
    /// 돌려주는 값 = 첫 줄의 실제 착탄 시각(초). 떨어지는 시간보다 빨리 닿을 수 없어 firstLandDelay보다 늦을 수 있다 (피해 시각을 여기에 맞춘다).
    /// </summary>
    public float Play(Vector3 muzzle, Vector3 center, Vector3 forward, float halfWidth, float halfLength, int rows, float firstLandDelay,
                     float rowInterval)
    {
        forward.y = 0f;
        _forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        _right = Vector3.Cross(Vector3.up, _forward);
        _center = center;
        _halfWidth = halfWidth;
        _halfLength = halfLength;
        _rows = Mathf.Max(1, rows);
        _rowInterval = rowInterval;
        _fallSeconds = _spawnHeight / (_fallSpeed * Mathf.Cos(_tiltDegrees * Mathf.Deg2Rad));
        // 떨어지는 시간보다 빨리 착탄할 수는 없다
        _firstLandTime = Mathf.Max(firstLandDelay, _fallSeconds);
        _elapsed = 0f;
        _nextRow = 0;
        _nextImpactRow = 0;
        _playing = true;

        transform.SetPositionAndRotation(center, Quaternion.LookRotation(_forward));
        EmitLaunch(muzzle);
        return _firstLandTime;
    }

    private void Update()
    {
        if (!_playing)
        {
            return;
        }

        _elapsed += Time.deltaTime;

        // 줄마다 착탄 시각에서 낙하 시간만큼 앞서 화살을 띄운다
        while (_nextRow < _rows && _elapsed >= LandTime(_nextRow) - _fallSeconds)
        {
            EmitRow(_nextRow);
            _nextRow++;
        }

        while (_nextImpactRow < _rows && _elapsed >= LandTime(_nextImpactRow))
        {
            EmitImpact(_nextImpactRow);
            _nextImpactRow++;
        }

        if (_elapsed >= LandTime(_rows - 1) + _stickSeconds + 0.5f)
        {
            Destroy(gameObject);
        }
    }

    private float LandTime(int row)
    {
        return _firstLandTime + _rowInterval * row;
    }

    // 줄의 띠 안에서 무작위 자리로 떨어지는 화살들. 기운 방향을 거슬러 올라간 하늘에서 출발한다.
    private void EmitRow(int row)
    {
        // 화살 파티클이 비어 있는 프리팹이면 떨어지는 화살만 빠진다 (착탄 이펙트·피해는 그대로)
        if (_arrows == null)
        {
            return;
        }

        float tilt = _tiltDegrees * Mathf.Deg2Rad;
        Vector3 direction = (Vector3.down * Mathf.Cos(tilt) + _forward * Mathf.Sin(tilt)).normalized;
        float distance = _fallSpeed * _fallSeconds;
        float depth = _halfLength * 2f / _rows;
        float rowNear = -_halfLength + depth * row;

        var emit = new ParticleSystem.EmitParams
        {
            velocity = direction * _fallSpeed,
            rotation3D = Quaternion.LookRotation(direction).eulerAngles,
            startLifetime = _fallSeconds + _stickSeconds,
        };

        // 앞머리 불꽃: 화살과 같이 떨어지다 촉이 바닥에 닿는 순간 사라진다
        var head = new ParticleSystem.EmitParams
        {
            velocity = emit.velocity,
            startLifetime = Mathf.Max(0.01f, _fallSeconds - _headOffset / _fallSpeed),
        };

        for (int i = 0; i < _arrowsPerRow; i++)
        {
            Vector3 land = _center + _right * Random.Range(-_halfWidth, _halfWidth) + _forward * (rowNear + Random.Range(0f, depth));
            emit.position = land - direction * distance;
            _arrows.Emit(emit, 1);
            if (_heads != null)
            {
                head.position = emit.position + direction * _headOffset;
                _heads.Emit(head, 1);
            }
        }
    }

    // 발사: 시전자 위에서 화살이 진행 방향으로 조금 기울어 하늘로 솟는다
    private void EmitLaunch(Vector3 muzzle)
    {
        ParticleSystem system = _launchArrowSystem != null ? _launchArrowSystem : _arrows;
        if (system == null)
        {
            return;
        }

        for (int i = 0; i < _launchArrows; i++)
        {
            Vector3 direction = (Vector3.up + _forward * Random.Range(0.15f, 0.4f) + _right * Random.Range(-0.2f, 0.2f)).normalized;
            var emit = new ParticleSystem.EmitParams
            {
                position = muzzle + _right * Random.Range(-0.3f, 0.3f),
                velocity = direction * (_launchSpeed * Random.Range(0.85f, 1.1f)),
                rotation3D = Quaternion.LookRotation(direction).eulerAngles,
                startLifetime = 0.45f,
            };
            system.Emit(emit, 1);
        }
    }

    private void EmitImpact(int row)
    {
        if (_impact == null)
        {
            return;
        }

        float depth = _halfLength * 2f / _rows;
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < _arrowsPerRow; i += 2)
        {
            emit.position = _center + _right * Random.Range(-_halfWidth, _halfWidth)
                            + _forward * (-_halfLength + depth * (row + Random.value)) + Vector3.up * 0.1f;
            _impact.Emit(emit, 1);
        }
    }
}
