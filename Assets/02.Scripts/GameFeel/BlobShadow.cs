using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 캐릭터 발밑의 블롭 그림자. 실시간 그림자맵 대신 데칼 하나로 그려서 섀도 캐스터 패스 비용이 없다.
/// 매 프레임 발 위에서 아래로 바닥을 찾아 데칼을 바닥에 두고, 바닥에서 높이 뜰수록 작고 흐리게 만든다.
/// 데칼은 바닥 렌더링 레이어(Ground)가 붙은 표면에만 그려져 경사·계단에도 붙고 캐릭터·벽에는 묻지 않는다.
/// 일반 몹처럼 블롭만 쓰는 캐릭터는 메시의 Cast Shadows를 Off로 둬서 그림자가 두 번 생기지 않게 한다.
/// 플레이어처럼 실시간 그림자를 유지하는 캐릭터에는 불투명도를 낮춰 발 접지감(접촉 그림자)용으로 쓴다.
/// </summary>
public class BlobShadow : MonoBehaviour
{
    [Tooltip("자식 DecalProjector. 머티리얼은 M_VFX_LandingShadow_Decal, 렌더링 레이어는 Ground")]
    [SerializeField] private DecalProjector _projector;
    [Tooltip("그림자 주인 캐릭터. 비우면 부모를 쓴다. 이 아래 콜라이더는 바닥으로 치지 않는다")]
    [SerializeField] private Transform _owner;
    [Tooltip("바닥 판정 마스크 (Ground·Environment). 레이어 배정 전에는 Everything으로 두고, 자기 콜라이더는 코드에서 거른다")]
    [SerializeField] private LayerMask _groundMask = ~0;
    [Tooltip("땅에 서 있을 때 그림자 지름(m)")]
    [SerializeField, Min(0.05f)] private float _size = 1.6f;
    [Tooltip("땅에 서 있을 때 불투명도 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _opacity = 0.9f;
    [Tooltip("이 높이(m)만큼 뜨면 그림자가 사라진다")]
    [SerializeField, Min(0.1f)] private float _fadeHeight = 4f;
    [Tooltip("가장 높이 떴을 때의 크기 배율")]
    [SerializeField, Range(0f, 1f)] private float _minSizeScale = 0.5f;
    [Tooltip("투영 깊이(m). 바닥점 위아래로 절반씩 덮어 경사에서도 끊기지 않게 한다")]
    [SerializeField, Min(0.05f)] private float _projectionDepth = 1f;

    // 발이 바닥에 살짝 묻혀 있어도 바닥을 놓치지 않도록 이만큼 위에서 레이를 쏜다 (물리 판정 여유값).
    private const float ProbeLift = 0.3f;

    // shortcut: 자기 콜라이더(몸통·무기 등)를 건너뛰려고 최대 8개까지 받는다. 8개가 모두 자기 것이면 이번 프레임은 그림자를 숨긴다.
    private readonly RaycastHit[] _hits = new RaycastHit[8];

    private void Awake()
    {
        if (_owner == null)
        {
            _owner = transform.parent != null ? transform.parent : transform;
        }

        // 데칼은 캐릭터를 따라 돌지 않게 LateUpdate에서 월드 기준으로 직접 놓는다.
        if (_projector != null)
        {
            _projector.pivot = Vector3.zero;
        }
    }

    private void OnDisable()
    {
        if (_projector != null)
        {
            _projector.fadeFactor = 0f;
        }
    }

    private void LateUpdate()
    {
        if (_projector == null)
        {
            return;
        }

        Vector3 origin = _owner.position + Vector3.up * ProbeLift;
        float maxDistance = ProbeLift + _fadeHeight;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, maxDistance, _groundMask, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        Vector3 point = default;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.distance >= nearest || hit.collider.transform.IsChildOf(_owner))
            {
                continue;
            }

            nearest = hit.distance;
            point = hit.point;
        }

        if (nearest == float.MaxValue)
        {
            _projector.fadeFactor = 0f;
            return;
        }

        float t = Mathf.Clamp01((nearest - ProbeLift) / _fadeHeight);
        float size = _size * Mathf.Lerp(1f, _minSizeScale, t);

        Transform projectorTransform = _projector.transform;
        projectorTransform.SetPositionAndRotation(point, Quaternion.Euler(90f, 0f, 0f));
        _projector.size = new Vector3(size, size, _projectionDepth);
        _projector.fadeFactor = _opacity * (1f - t);
    }
}
