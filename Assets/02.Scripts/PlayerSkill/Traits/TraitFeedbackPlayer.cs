using BoneBreaker;
using UnityEngine;

/// <summary>
/// 특성 연출을 띄우는 캐릭터 쪽 부품. 특성 코드는 TraitFeedback의 정적 함수 한 줄로 부르고, 실제 프리팹·직업 색은 여기서 정한다.
/// 연출 프리팹은 흰색으로 만들어 두고, 띄울 때 모든 파티클의 시작 색에 직업 색(_color)을 곱한다.
/// - 발동(Proc): 강화가 터진 적중 지점에 섬광·불티·고리 (A 발동형 강화)
/// - 회복(Heal): 맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 + 몸에서 피어오르는 회복 기운 (C 회복·흡혈형)
/// - 펄스(Pulse): 발밑에서 퍼지는 고리와 솟는 빛 (D 자원·대기시간 변동형)
/// - 해제(Whirl): 둔화를 풀어 내는 순간 사방으로 퍼지는 공기 파동
/// - 불티(Spark): 위력이 오른 공격이 맞을 때 작게 튀는 불티 (수치형 위력 특성)
/// - 광택(Sheen): 구슬이 다시 차오를 때 표면에 빛이 비쳐 반들반들 빛남
/// 상태 버프형(B: 이동 속도 반딧불이, 흑철)은 상태 효과(StatusDef)로 걸고 연출은 StatusVfxPresenter가 띄운다.
/// 이 부품은 그 연출에 곱할 직업 색(IStatusVfxTint)만 알려 준다.
/// 같은 연출이 한 프레임에 여러 번 불려도 겹쳐 번쩍이지 않게 짧은 간격을 둔다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class TraitFeedbackPlayer : MonoBehaviour, IStatusVfxTint
{
    // 같은 연출을 다시 띄울 수 있는 최소 간격(초). 여러 적을 한 번에 맞혀도 한두 번만 보이게 한다 (연출 파라미터)
    private const float ProcInterval = 0.06f;
    private const float DrainInterval = 0.12f;
    private const float AbsorbInterval = 0.45f;
    private const float PulseInterval = 0.2f;
    // 몸에서 피어오르는 연출을 띄우는 높이(발밑 기준, m)
    private const float ChestHeight = 1f;
    // 띄운 연출을 지우는 시간(초). 모든 연출 프리팹은 이보다 짧게 끝난다
    private const float SpawnLifetime = 3f;

    [Tooltip("이 캐릭터의 특성 연출 색 (직업 색). 직업 색을 쓰는 상태 효과 연출에도 곱한다")]
    [SerializeField] private Color _color = Color.white;
    [Tooltip("강화가 터진 적중 지점에 띄우는 섬광 (흰색 프리팹)")]
    [SerializeField] private GameObject _procPrefab;
    [Tooltip("맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 (BloodDrainVfx, 흰색 프리팹)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("회복할 때 몸에서 피어오르는 기운 (흰색 프리팹)")]
    [SerializeField] private GameObject _absorbPrefab;
    [Tooltip("대기시간이 줄거나 초기화될 때 발밑에서 퍼지는 고리 (흰색 프리팹)")]
    [SerializeField] private GameObject _pulsePrefab;
    [Tooltip("둔화를 풀어 내는 순간 사방으로 퍼지는 공기 파동 (직업 색을 곱하지 않는다)")]
    [SerializeField] private GameObject _whirlPrefab;
    [Tooltip("위력이 오른 공격이 맞을 때 튀는 작은 불티 (흰색 프리팹, 발동 섬광보다 작다)")]
    [SerializeField] private GameObject _sparkPrefab;
    [Tooltip("자원(구슬)이 다시 차오를 때 그 표면에 빛이 비쳐 반들반들 빛나는 연출 (OrbSheenVfx). 직업 색을 곱하지 않는다")]
    [SerializeField] private OrbSheenVfx _sheenPrefab;

    private float _nextProc;
    private float _nextSpark;
    private float _nextDrain;
    private float _nextAbsorb;
    private float _nextPulse;

    public Color Color => _color;

    public void PlayWhirl()
    {
        if (_whirlPrefab != null)
        {
            // 공기 파동은 바람색(흰 빛)이라 직업 색을 곱하지 않는다. 자리에 남아 사방으로 퍼진다
            Spawn(_whirlPrefab, transform.position, null, false);
        }
    }

    /// <summary>위력이 오른 공격의 적중 지점에 작은 불티. 여러 적을 한 번에 맞혀도 몇 번만 보인다.</summary>
    public void PlaySpark(Vector3 point)
    {
        if (_sparkPrefab == null || Time.time < _nextSpark)
        {
            return;
        }

        _nextSpark = Time.time + ProcInterval;
        Spawn(_sparkPrefab, point, null);
    }

    /// <summary>다시 차오른 구슬 표면에 빛이 비쳐 반들반들 빛난다 (구슬을 따라다닌다).</summary>
    public void PlaySheen(Transform orb)
    {
        if (_sheenPrefab == null || orb == null)
        {
            return;
        }

        OrbSheenVfx sheen = Instantiate(_sheenPrefab, orb.position, Quaternion.identity);
        sheen.Play(orb);
    }

    public void PlayProc(Vector3 point)
    {
        if (_procPrefab == null || Time.time < _nextProc)
        {
            return;
        }

        _nextProc = Time.time + ProcInterval;
        Spawn(_procPrefab, point, null);
    }

    /// <summary>회복 연출. source가 있으면 그 자리에서 빛 줄기를 끌어오고, 없으면 몸의 회복 기운만 띄운다.</summary>
    public void PlayHeal(Vector3? source)
    {
        if (source.HasValue && _drainPrefab != null && Time.time >= _nextDrain)
        {
            _nextDrain = Time.time + DrainInterval;
            GameObject drain = Spawn(_drainPrefab, source.Value, null);
            if (drain != null && drain.TryGetComponent(out BloodDrainVfx vfx))
            {
                vfx.Play(transform);
            }
        }

        if (_absorbPrefab != null && Time.time >= _nextAbsorb)
        {
            _nextAbsorb = Time.time + AbsorbInterval;
            Spawn(_absorbPrefab, transform.position + Vector3.up * ChestHeight, transform);
        }
    }

    public void PlayPulse()
    {
        if (_pulsePrefab == null || Time.time < _nextPulse)
        {
            return;
        }

        _nextPulse = Time.time + PulseInterval;
        Spawn(_pulsePrefab, transform.position, transform);
    }

    private GameObject Spawn(GameObject prefab, Vector3 position, Transform parent, bool tint = true)
    {
        GameObject instance = Instantiate(prefab, position, Quaternion.identity, parent);
        Destroy(instance, SpawnLifetime);
        if (tint)
        {
            StatusVfxPresenter.Tint(instance, _color);
        }

        return instance;
    }
}
