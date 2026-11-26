using UnityEngine;

/// <summary>
/// 특성 연출을 띄우는 캐릭터 쪽 부품. 특성 코드는 TraitFeedback의 정적 함수 한 줄로 부르고, 실제 프리팹·직업 색은 여기서 정한다.
/// 연출 프리팹은 흰색으로 만들어 두고, 띄울 때 모든 파티클의 시작 색에 직업 색(_color)을 곱한다.
/// - 발동(Proc): 강화가 터진 적중 지점에 섬광·불티·고리 (A 발동형 강화)
/// - 회복(Heal): 맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 + 몸에서 피어오르는 회복 기운 (C 회복·흡혈형)
/// - 펄스(Pulse): 발밑에서 퍼지는 고리와 솟는 빛 (D 자원·대기시간 변동형)
/// 같은 연출이 한 프레임에 여러 번 불려도 겹쳐 번쩍이지 않게 짧은 간격을 둔다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class TraitFeedbackPlayer : MonoBehaviour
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

    [Tooltip("이 캐릭터의 특성 연출 색 (직업 색)")]
    [SerializeField] private Color _color = Color.white;
    [Tooltip("강화가 터진 적중 지점에 띄우는 섬광 (흰색 프리팹)")]
    [SerializeField] private GameObject _procPrefab;
    [Tooltip("맞은 적에게서 캐릭터로 빨려 오는 빛 줄기 (BloodDrainVfx, 흰색 프리팹)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("회복할 때 몸에서 피어오르는 기운 (흰색 프리팹)")]
    [SerializeField] private GameObject _absorbPrefab;
    [Tooltip("대기시간이 줄거나 초기화될 때 발밑에서 퍼지는 고리 (흰색 프리팹)")]
    [SerializeField] private GameObject _pulsePrefab;

    private float _nextProc;
    private float _nextDrain;
    private float _nextAbsorb;
    private float _nextPulse;

    public Color Color => _color;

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

    private GameObject Spawn(GameObject prefab, Vector3 position, Transform parent)
    {
        GameObject instance = Instantiate(prefab, position, Quaternion.identity, parent);
        foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = system.main;
            ParticleSystem.MinMaxGradient start = main.startColor;
            start.color *= _color;
            start.colorMin *= _color;
            start.colorMax *= _color;
            main.startColor = start;
        }

        Destroy(instance, SpawnLifetime);
        return instance;
    }
}
