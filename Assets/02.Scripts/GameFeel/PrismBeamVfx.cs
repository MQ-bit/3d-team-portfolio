using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 마법사 R 광선 연출. 공중의 구슬(hub)에서 바닥으로 내리꽂히는 광선 여러 개를 그리고,
/// 광선 끝이 바닥을 긋고 지나간 자리마다 불에 그을린 자국(데칼)을 잠깐 남긴다. 끝에서는 불씨와 돌조각이 튀고, 광선을 따라 마력 입자가 흩날린다.
/// 그을림 데칼은 시전 사이에 재사용한다(정적 대기열). 입자는 모두 시스템 하나씩에 Emit으로 쏘아 광선 수와 상관없이 그리기 호출이 늘지 않는다.
/// 광선 위치는 스킬(PiercingBeamSkill)이 매 프레임 SetBeam으로 넘긴다 (벽에 막힌 길이·판정과 맞추기 위해).
/// 광선 하나는 _beamPrefab 하나다 (가운데 LineRenderer, 감싸는 원통 Shell, 불꽃 BeamSparks, 바닥에 닿는 끝 빛무리 TipGlow). 그을림은 _scorchPrefab(GroundDecalVfx)을 일정 간격마다 찍는다.
/// Stop을 부르면 광선이 꺼지고 구슬이 줄어들며, 남은 그을림이 다 사라진 뒤 스스로 지운다.
/// </summary>
public class PrismBeamVfx : MonoBehaviour
{
    /// <summary>Stop 뒤 구슬이 줄어들어 사라지는 시간. 스킬이 구슬 복제본을 이만큼 뒤에 지운다.</summary>
    public const float HubShrinkSeconds = 0.25f;

    // 광선 프리팹의 불꽃 범위가 맞춰진 기준 길이
    private const float EffectLength = 10f;

    [SerializeField] private GameObject _beamPrefab;
    [Tooltip("그을림 자국 (GroundDecalVfx). 광선 끝이 이 거리만큼 움직일 때마다 하나씩 찍는다")]
    [SerializeField] private GroundDecalVfx _scorchPrefab;
    [SerializeField] private float _scorchSpacing = 1.1f;
    [Tooltip("그을림 자국이 남아 있다가 사라지는 데 걸리는 시간 (프리팹 Lifetime과 맞춘다)")]
    [SerializeField] private float _scorchLifetime = 2.2f;
    [Tooltip("광선 끝에서 튀는 불씨 (World 공간, 방출 0)")]
    [SerializeField] private ParticleSystem _tipEmbers;
    [SerializeField] private int _embersPerFrame = 2;
    [Tooltip("광선을 따라 날리는 마력 입자 (World 공간, 방출 0)")]
    [SerializeField] private ParticleSystem _beamMotes;
    [SerializeField] private int _motesPerFrame = 2;
    [Tooltip("광선 끝에서 바닥이 깨져 튀는 돌조각 (World 공간, 메시 입자, 방출 0)")]
    [SerializeField] private ParticleSystem _debris;
    [Tooltip("광선 하나가 돌조각을 튀기는 간격(초)")]
    [SerializeField] private float _debrisInterval = 0.07f;
    [Tooltip("광선 프리팹의 원통 껍질(자식 Shell, 로컬 +Z로 길이 1) 굵기 배율")]
    [SerializeField] private float _shellWidth = 1f;
    [Tooltip("구슬이 광선을 쏘는 동안 맥박치는 정도")]
    [SerializeField] private float _hubPulse = 0.12f;

    private readonly List<GameObject> _beams = new();
    private readonly List<LineRenderer> _lines = new();
    private readonly List<Transform> _sparks = new();
    private readonly List<Transform> _shells = new();
    private readonly List<Transform> _tips = new();
    // 그을림 데칼은 수십 개씩 생겼다 사라지므로 시전 사이에 재사용한다 (프리팹별 대기열)
    private static readonly Dictionary<GroundDecalVfx, Stack<GroundDecalVfx>> ScorchPools = new();
    private static readonly List<(GroundDecalVfx Decal, GroundDecalVfx Prefab, float ReturnTime)> LiveScorches = new();

    private Vector3[] _lastScorch;
    private bool[] _hasScorch;
    private float[] _nextDebris;
    private Transform _hub;
    private Vector3 _hubScale;
    private float _stopTime = -1f;
    private float _startTime;

    /// <summary>광선 beamCount개를 준비한다. hub는 광선이 나오는 구슬 (없어도 된다).</summary>
    public void Play(int beamCount, Transform hub)
    {
        _hub = hub;
        _hubScale = hub != null ? hub.localScale : Vector3.one;
        _startTime = Time.time;
        _lastScorch = new Vector3[beamCount];
        _hasScorch = new bool[beamCount];
        _nextDebris = new float[beamCount];
        for (int i = 0; i < beamCount; i++)
        {
            GameObject beam = _beamPrefab != null ? Instantiate(_beamPrefab, transform) : new GameObject("Beam");
            _beams.Add(beam);
            _lines.Add(beam.GetComponentInChildren<LineRenderer>());
            _sparks.Add(beam.transform.Find("BeamSparks"));
            _shells.Add(beam.transform.Find("Shell"));
            _tips.Add(beam.transform.Find("TipGlow"));
        }
    }

    /// <summary>광선 index를 from(구슬)에서 to(바닥 끝점)까지 그린다. 끝이 움직인 만큼 그을림을 남긴다.</summary>
    public void SetBeam(int index, Vector3 from, Vector3 to)
    {
        if (index < 0 || index >= _beams.Count || _stopTime >= 0f)
        {
            return;
        }

        Vector3 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.01f)
        {
            return;
        }

        _beams[index].transform.SetPositionAndRotation(from, Quaternion.LookRotation(delta / length));
        LineRenderer line = _lines[index];
        if (line != null && line.positionCount >= 2)
        {
            line.SetPosition(line.positionCount - 1, Vector3.forward * length);
        }

        Transform sparks = _sparks[index];
        if (sparks != null)
        {
            sparks.localPosition = Vector3.forward * (length * 0.5f);
            sparks.localScale = new Vector3(1f, 1f, length / EffectLength);
        }

        // 원통 껍질은 길이(Z)만 늘이고, 끝 빛무리는 바닥에 눕혀 끝점에 둔다
        Transform shell = _shells[index];
        if (shell != null)
        {
            shell.localScale = new Vector3(_shellWidth, _shellWidth, length);
        }

        Transform tip = _tips[index];
        if (tip != null)
        {
            tip.SetPositionAndRotation(to, Quaternion.identity);
        }

        EmitEmbers(to);
        EmitMotes(from, to);
        EmitDebris(index, to);
        LeaveScorch(index, to);
    }

    /// <summary>광선을 끄고 구슬을 줄인다. 그을림이 다 사라지면 스스로 지운다.</summary>
    public void Stop()
    {
        if (_stopTime >= 0f)
        {
            return;
        }

        _stopTime = Time.time;
        foreach (GameObject beam in _beams)
        {
            if (beam != null)
            {
                beam.SetActive(false);
            }
        }

        Destroy(gameObject, _scorchLifetime + 0.2f);
    }

    private void Update()
    {
        ReturnExpiredScorches();
        if (_hub == null)
        {
            return;
        }

        if (_stopTime < 0f)
        {
            float pulse = 1f + Mathf.Sin((Time.time - _startTime) * 18f) * _hubPulse;
            _hub.localScale = _hubScale * pulse;
            return;
        }

        float shrink = 1f - Mathf.Clamp01((Time.time - _stopTime) / HubShrinkSeconds);
        _hub.localScale = _hubScale * (shrink * shrink);
    }

    private void EmitEmbers(Vector3 at)
    {
        if (_tipEmbers == null)
        {
            return;
        }

        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < _embersPerFrame; i++)
        {
            emit.position = at + Vector3.up * 0.05f;
            Vector3 spray = Random.insideUnitSphere;
            spray.y = Mathf.Abs(spray.y) + 0.6f;
            emit.velocity = spray.normalized * Random.Range(1.5f, 4f);
            _tipEmbers.Emit(emit, 1);
        }
    }

    // 끝점이 간격만큼 움직일 때마다 지나온 방향으로 길게 눕힌 그을림을 찍는다
    private void LeaveScorch(int index, Vector3 at)
    {
        if (_scorchPrefab == null)
        {
            return;
        }

        if (!_hasScorch[index])
        {
            _hasScorch[index] = true;
            _lastScorch[index] = at;
            return;
        }

        Vector3 moved = at - _lastScorch[index];
        moved.y = 0f;
        if (moved.magnitude < _scorchSpacing)
        {
            return;
        }

        Vector3 middle = _lastScorch[index] + moved * 0.5f;
        float yaw = Mathf.Atan2(moved.x, moved.z) * Mathf.Rad2Deg + Random.Range(-12f, 12f);
        TakeScorch(middle, Quaternion.Euler(0f, yaw, 0f));
        _lastScorch[index] = at;
    }

    // 광선을 따라 마력 입자가 흩날린다: 광선 위 무작위 지점에서 옆·위로 튕겨 나간다
    private void EmitMotes(Vector3 from, Vector3 to)
    {
        if (_beamMotes == null)
        {
            return;
        }

        Vector3 along = (to - from).normalized;
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < _motesPerFrame; i++)
        {
            emit.position = Vector3.Lerp(from, to, Random.Range(0.15f, 1f));
            Vector3 side = Vector3.Cross(along, Random.onUnitSphere).normalized;
            emit.velocity = side * Random.Range(1.5f, 4f) + Vector3.up * Random.Range(0.5f, 2f) + along * Random.Range(1f, 3f);
            _beamMotes.Emit(emit, 1);
        }
    }

    // 광선 끝에서 바닥이 깨져 돌조각이 튄다 (광선마다 간격을 두고)
    private void EmitDebris(int index, Vector3 at)
    {
        if (_debris == null || Time.time < _nextDebris[index])
        {
            return;
        }

        _nextDebris[index] = Time.time + _debrisInterval;
        Vector3 spray = Random.insideUnitSphere;
        spray.y = Mathf.Abs(spray.y) * 1.5f + 1f;
        var emit = new ParticleSystem.EmitParams
        {
            position = at + Vector3.up * 0.1f,
            velocity = spray.normalized * Random.Range(3f, 6.5f),
            rotation3D = Random.rotation.eulerAngles,
            angularVelocity3D = Random.insideUnitSphere * 720f,
        };
        _debris.Emit(emit, 1);
    }

    // 쉬고 있는 그을림을 꺼내 쓰고, 없을 때만 새로 만든다. 수명이 다하면 ReturnExpiredScorches가 거둔다
    private void TakeScorch(Vector3 position, Quaternion rotation)
    {
        if (!ScorchPools.TryGetValue(_scorchPrefab, out Stack<GroundDecalVfx> pool))
        {
            pool = new Stack<GroundDecalVfx>();
            ScorchPools[_scorchPrefab] = pool;
        }

        GroundDecalVfx scorch = null;
        while (pool.Count > 0 && scorch == null)
        {
            scorch = pool.Pop();   // 씬이 바뀌어 지워진 것은 건너뛴다
        }

        if (scorch == null)
        {
            scorch = Instantiate(_scorchPrefab);
        }

        scorch.transform.SetPositionAndRotation(position, rotation);
        scorch.gameObject.SetActive(false);   // 다시 켜야 GroundDecalVfx가 처음부터 재생한다
        scorch.gameObject.SetActive(true);
        LiveScorches.Add((scorch, _scorchPrefab, Time.time + _scorchLifetime + 0.1f));
    }

    private static void ReturnExpiredScorches()
    {
        for (int i = LiveScorches.Count - 1; i >= 0; i--)
        {
            (GroundDecalVfx decal, GroundDecalVfx prefab, float returnTime) = LiveScorches[i];
            if (decal != null && Time.time < returnTime)
            {
                continue;
            }

            LiveScorches.RemoveAt(i);
            if (decal == null)
            {
                continue;
            }

            decal.gameObject.SetActive(false);
            if (ScorchPools.TryGetValue(prefab, out Stack<GroundDecalVfx> pool))
            {
                pool.Push(decal);
            }
        }
    }
}
