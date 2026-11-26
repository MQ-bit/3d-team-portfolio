using UnityEngine;

/// <summary>
/// 광전사 E 베기 잔상: 휘두르는 동안 도끼가 지나간 자리에 도끼 메시 모양 그대로의 반투명 붉은 빛 흔적을 촘촘히 찍는다.
/// 흔적은 그 순간 도끼의 위치·방향·크기(E 중 커진 크기 포함)로 찍혀 도끼 실루엣을 그대로 따라가고, 빠르게 휘둘러도 프레임 사이를 도끼 자세로 보간해 채운다.
/// 파티클 렌더러가 Mesh 모드(도끼 메시)여야 한다. 판정은 하지 않는다.
/// 공격 코드가 휘두르는 구간에 SetEmitting(true), 끝나면 false를 부른다.
/// </summary>
public sealed class AxeBladeAfterimage : MonoBehaviour
{
    // 한 프레임에 보간해 찍는 최대 수 (연출 파라미터)
    private const int MaxStampsPerFrame = 16;

    [Tooltip("잔상을 찍을 도끼 (도끼 메시가 붙은 Transform)")]
    [SerializeField] private Transform _axe;
    [Tooltip("도끼 로컬 기준 도끼날 머리 중심. 찍는 간격을 이 점이 움직인 거리로 잰다")]
    [SerializeField] private Vector3 _bladeCenter = new(0f, 0.86f, 0f);
    [Tooltip("흔적을 찍는 간격 (도끼날 중심이 이만큼 움직일 때마다, m)")]
    [SerializeField, Min(0.02f)] private float _spacing = 0.12f;
    [Tooltip("잔상 파티클 (World 공간, 렌더러 Mesh 모드·정렬 World, 방출 0. 색·수명은 파티클에서 정한다)")]
    [SerializeField] private ParticleSystem _particles;

    private bool _emitting;
    private bool _hasLast;
    private Vector3 _lastPos;
    private Quaternion _lastRot;
    private Vector3 _lastScale;
    private float _carry;

    public void SetEmitting(bool emitting)
    {
        if (emitting && !_emitting)
            _hasLast = false;
        _emitting = emitting;
    }

    private void LateUpdate()
    {
        if (!_emitting || _axe == null || _particles == null)
            return;

        Vector3 pos = _axe.position;
        Quaternion rot = _axe.rotation;
        Vector3 scale = _axe.lossyScale;
        if (!_hasLast)
        {
            Stamp(pos, rot, scale);
            _lastPos = pos;
            _lastRot = rot;
            _lastScale = scale;
            _hasLast = true;
            _carry = 0f;
            return;
        }

        // 지난 프레임 자세에서 지금 자세까지 간격마다 보간해 찍는다 (빠른 베기에도 실루엣이 끊기지 않게)
        Vector3 from = _lastPos + _lastRot * Vector3.Scale(_bladeCenter, _lastScale);
        Vector3 to = pos + rot * Vector3.Scale(_bladeCenter, scale);
        float distance = Vector3.Distance(from, to);
        float travelled = _carry + distance;
        int stamps = Mathf.Min(MaxStampsPerFrame, Mathf.FloorToInt(travelled / _spacing));
        for (int i = 1; i <= stamps; i++)
        {
            float u = Mathf.Clamp01((i * _spacing - _carry) / Mathf.Max(distance, 0.0001f));
            Stamp(Vector3.Lerp(_lastPos, pos, u), Quaternion.Slerp(_lastRot, rot, u), Vector3.Lerp(_lastScale, scale, u));
        }

        _carry = stamps > 0 ? travelled - stamps * _spacing : travelled;
        _lastPos = pos;
        _lastRot = rot;
        _lastScale = scale;
    }

    // 도끼 메시 하나를 그 순간 도끼 자세 그대로 찍는다 (렌더 정렬 World라 rotation3D가 월드 방향이다)
    private void Stamp(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        var emit = new ParticleSystem.EmitParams
        {
            position = position,
            rotation3D = rotation.eulerAngles,
            startSize3D = scale,
            applyShapeToPosition = false
        };
        _particles.Emit(emit, 1);
    }
}
