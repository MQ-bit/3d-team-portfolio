using UnityEngine;

/// <summary>
/// 마력 폭풍 연출 (3D). Play로 시작하면 buildUp초 동안:
/// - 처음: 가운데 마력 구체가 부풀며 생기고, 띠들이 바깥에서 휘감겨 들어와 구체 둘레를 돈다.
/// - 모이는 동안: 띠 수가 늘어나고 점점 진해지며 빨리 돈다. 바닥에는 판정 범위만 한 마법진이 그려진다.
/// - 끝 무렵: 띠들이 빠르게 조여 구체를 감싼다.
/// - 폭발: 구체가 깨져 미리 잘라 둔 조각(_shatterRoot)들이 사방으로 굴러 날아가고, 띠는 바깥으로 흩어지며,
///   반투명한 마력 파편(돌 파편 메시)도 함께 튄다.
/// 판정은 하지 않는다: 피해·넉백은 ArcaneStormSkill이 같은 시각(buildUp)에 준다. 다 끝나면 스스로 사라진다.
/// 띠는 자식으로 미리 놓아 두고(_bands, 띠 메시는 로컬 XZ 평면의 고리), 순서대로 켠다.
/// </summary>
public class ArcaneStormVfx : MonoBehaviour
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int StreakId = Shader.PropertyToID("_StreakStrength");
    // 밀어내기 파장이 다 퍼지는 시간과 바닥 위 높이 (연출)
    private const float WaveSeconds = 0.35f;
    private const float WaveHeight = 0.15f;

    [SerializeField] private Transform _core;
    [SerializeField] private Transform[] _bands;
    [Tooltip("판정 범위를 보여 줄 바닥 마법진 (없으면 비워 둠)")]
    [SerializeField] private MagicCircleVfx _circlePrefab;
    [Tooltip("폭발 때 사방으로 튀는 마력 파편 (World 공간, 메시 입자, 방출 0)")]
    [SerializeField] private ParticleSystem _shards;
    [Tooltip("모이는 동안 구체로 빨려 드는 마력 알갱이 (Looping)")]
    [SerializeField] private ParticleSystem _motes;
    [SerializeField] private int _shardCount = 70;
    [Tooltip("띠가 구체 둘레를 도는 반지름 (구체 반지름 대비 배율): 처음 → 조이기 전 → 다 감쌌을 때")]
    [SerializeField] private float _orbitStart = 3.2f;
    [SerializeField] private float _orbitMid = 2.2f;
    [SerializeField] private float _orbitWrapped = 1.1f;
    [Tooltip("모으는 시간 중 마지막 이 비율 동안 띠가 빠르게 조인다")]
    [SerializeField, Range(0.05f, 0.9f)] private float _wrapPortion = 0.3f;
    [SerializeField] private float _spinStart = 200f;
    [SerializeField] private float _spinEnd = 900f;
    [SerializeField] private int _startBands = 2;
    [Tooltip("구체를 잘라 둔 조각들의 부모 (꺼 둔 채로 둔다). 폭발 때 구체 대신 켜져 사방으로 흩어진다")]
    [SerializeField] private Transform _shatterRoot;
    [SerializeField] private float _shatterSpeed = 16f;

    private bool _fromOrb;
    private Vector3[] _pieceVelocity;
    private Vector3[] _pieceSpin;
    private Vector3[] _pieceScale;

    private MaterialPropertyBlock _block;
    private Renderer[] _bandRenderers;
    private Renderer _coreRenderer;
    private Vector3[] _bandAxes;
    private float[] _bandAngles;
    private float[] _bandAppear;
    private Vector3 _coreScale;
    private float _coreRadius;
    private float _buildUp;
    private float _elapsed;
    private bool _burst;
    private float _burstTime;
    private MagicCircleVfx _circle;
    private Transform _groundAnchor;
    // 폭발 때 바닥을 따라 퍼지는 밀어내기 파장 (띠 하나를 바닥에 눕혀 복제한다). 반경 0이면 없다
    private float _waveRadius;
    private float _groundY;
    private Transform _wave;
    private Renderer _waveRenderer;
    // 끌어당기는 폭풍(특성 "응집하는 폭풍"): 파장이 바깥에서 중심으로 조여 들고, 파편도 바깥 둘레에서 중심으로 빨려 든다
    private bool _implode;

    /// <summary>다 자란 가운데 구체의 지름(m). 날아오는 구체를 이 크기까지 키워 자연스럽게 이어 붙일 때 쓴다.</summary>
    public float CoreDiameter => _core != null ? _core.localScale.x : 1f;

    /// <summary>
    /// buildUp초 동안 모았다가 터진다. radius는 판정 반지름(바닥 마법진 크기), groundY는 바닥 높이.
    /// fromOrb면 구체가 이미 날아와 커진 상태로 시작한다 (튀어나오는 등장 없이 띠만 휘감겨 든다).
    /// implode면 밀어내는 대신 끌어당기는 폭발로 보인다: 파장이 바깥에서 중심으로 조여 들고 파편이 중심으로 빨려 든다.
    /// </summary>
    public void Play(float buildUp, float radius, float groundY, bool fromOrb = false, float waveRadius = 0f, bool implode = false)
    {
        _buildUp = Mathf.Max(0.2f, buildUp);
        _waveRadius = waveRadius;
        _implode = implode;
        _groundY = groundY;
        _block = new MaterialPropertyBlock();
        _coreScale = _core.localScale;
        _coreRadius = _coreScale.x * 0.5f;
        _coreRenderer = _core.GetComponent<Renderer>();
        // fromOrb면 날아온 구체가 이미 다 큰 상태로 이어지므로 튀어나오는 등장을 건너뛴다
        _fromOrb = fromOrb;
        _core.localScale = fromOrb ? _coreScale * 0.9f : Vector3.zero;

        int count = _bands.Length;
        _bandRenderers = new Renderer[count];
        _bandAxes = new Vector3[count];
        _bandAngles = new float[count];
        _bandAppear = new float[count];
        for (int i = 0; i < count; i++)
        {
            _bandRenderers[i] = _bands[i].GetComponent<Renderer>();
            _bandAxes[i] = Random.onUnitSphere;
            _bandAngles[i] = Random.Range(0f, 360f);
            // 처음 몇 개는 바로, 나머지는 모으는 시간의 70% 안에 차례로 나타난다
            _bandAppear[i] = i < _startBands ? 0f : Mathf.Lerp(0.1f, 0.7f, (i - _startBands) / (float)Mathf.Max(1, count - _startBands)) * _buildUp;
            _bands[i].gameObject.SetActive(false);
        }

        if (_circlePrefab != null)
        {
            _groundAnchor = new GameObject("StormGround").transform;
            _groundAnchor.position = new Vector3(transform.position.x, groundY, transform.position.z);
            _circle = Instantiate(_circlePrefab, _groundAnchor.position, Quaternion.identity);
            _circle.Begin(_groundAnchor, _buildUp, radius * 2f);
        }

        if (_motes != null)
        {
            _motes.Play();
        }
    }

    private void Update()
    {
        if (_block == null)
        {
            return;
        }

        _elapsed += Time.deltaTime;
        if (!_burst)
        {
            UpdateBuildUp();
            if (_elapsed >= _buildUp)
            {
                Burst();
            }

            return;
        }

        UpdateBurst(_elapsed - _burstTime);
    }

    private void UpdateBuildUp()
    {
        float t = Mathf.Clamp01(_elapsed / _buildUp);

        // 구체: 처음 0.35초에 튀어나오듯 부풀고, 모일수록 조금씩 커지며 맥박친다
        float appear = _fromOrb ? 1f : Mathf.Clamp01(_elapsed / 0.35f);
        float pop = _fromOrb ? 1f : 1f + Mathf.Sin(appear * Mathf.PI) * 0.25f;
        float pulse = 1f + Mathf.Sin(_elapsed * Mathf.Lerp(6f, 22f, t)) * Mathf.Lerp(0.02f, 0.08f, t);
        _core.localScale = _coreScale * (EaseOut(appear) * pop * pulse * Mathf.Lerp(0.9f, 1.15f, t));
        _core.Rotate(0f, 0f, Mathf.Lerp(90f, 360f, t) * Time.deltaTime, Space.Self);
        SetFloat(_coreRenderer, StreakId, Mathf.Lerp(0.5f, 1.6f, t));

        float wrapStart = 1f - _wrapPortion;
        float spin = Mathf.Lerp(_spinStart, _spinEnd, t * t);
        for (int i = 0; i < _bands.Length; i++)
        {
            float age = _elapsed - _bandAppear[i];
            if (age < 0f)
            {
                continue;
            }

            Transform band = _bands[i];
            if (!band.gameObject.activeSelf)
            {
                band.gameObject.SetActive(true);
            }

            // 반지름: 나타날 때 바깥에서 휘감겨 들어오고, 마지막 구간에서 빠르게 조여 구체를 감싼다
            float enter = EaseOut(Mathf.Clamp01(age / 0.4f));
            float orbit = Mathf.Lerp(_orbitStart, _orbitMid, enter);
            if (t > wrapStart)
            {
                float wrap = (t - wrapStart) / _wrapPortion;
                orbit = Mathf.Lerp(orbit, _orbitWrapped, wrap * wrap * (3f - 2f * wrap));
            }

            // 축이 천천히 흔들려 띠들이 겹치며 감기는 느낌을 준다
            _bandAxes[i] = Quaternion.AngleAxis(40f * Time.deltaTime, Vector3.Cross(_bandAxes[i], Vector3.up).normalized) * _bandAxes[i];
            _bandAngles[i] += spin * Time.deltaTime * (i % 2 == 0 ? 1f : -1f);
            band.localRotation = Quaternion.FromToRotation(Vector3.up, _bandAxes[i]) * Quaternion.Euler(0f, _bandAngles[i], 0f);
            band.localScale = Vector3.one * (_coreRadius * orbit);
            // 진하기: 나타날 때 서서히, 모일수록 진해진다
            SetFloat(_bandRenderers[i], IntensityId, enter * Mathf.Lerp(0.5f, 1.8f, t));
        }
    }

    private void Burst()
    {
        _burst = true;
        _burstTime = _elapsed;
        if (_circle != null)
        {
            _circle.Vanish(false);
        }

        if (_motes != null)
        {
            _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Shatter();
        SpawnWave();

        if (_shards != null)
        {
            var emit = new ParticleSystem.EmitParams();
            Vector3 center = transform.position;
            for (int i = 0; i < _shardCount; i++)
            {
                if (_implode && _waveRadius > 0f)
                {
                    // 바깥 둘레 바닥 가까이에서 생겨 중심으로 빨려 든다 (파장이 조여 드는 시간 안에 도착)
                    Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(0.7f, 1f) * _waveRadius;
                    var start = new Vector3(center.x + ring.x, _groundY + Random.Range(0.1f, 1.2f), center.z + ring.y);
                    emit.position = start;
                    emit.velocity = (center - start) / (WaveSeconds * Random.Range(1f, 1.6f));
                    emit.rotation3D = Random.rotation.eulerAngles;
                    emit.angularVelocity3D = Random.insideUnitSphere * 720f;
                    _shards.Emit(emit, 1);
                    continue;
                }

                Vector3 direction = Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) * 0.6f + 0.1f;
                direction.Normalize();
                emit.position = center + direction * (_coreRadius * 0.8f);
                emit.velocity = direction * Random.Range(10f, 20f);
                emit.rotation3D = Random.rotation.eulerAngles;
                emit.angularVelocity3D = Random.insideUnitSphere * 720f;
                _shards.Emit(emit, 1);
            }
        }
    }

    // 밀어내기 파장: 띠 하나를 복제해 바닥에 눕힌다 (띠 메시는 로컬 XZ 평면의 반지름 1 고리라 크기 = 반지름)
    private void SpawnWave()
    {
        if (_waveRadius <= 0f || _bands.Length == 0)
        {
            return;
        }

        var position = new Vector3(transform.position.x, _groundY + WaveHeight, transform.position.z);
        _wave = Instantiate(_bands[0].gameObject, position, Quaternion.identity, transform).transform;
        _wave.gameObject.SetActive(true);
        _waveRenderer = _wave.GetComponent<Renderer>();
        SetWave(0f);
    }

    // 파장이 time초 동안 바깥으로 퍼진 모습: 구체 크기에서 파장 반경까지 빠르게 퍼지며 옅어진다
    private void SetWave(float time)
    {
        if (_wave == null)
        {
            return;
        }

        float spread = Mathf.Clamp01(time / WaveSeconds);
        float scale = transform.lossyScale.x > 0.0001f ? transform.lossyScale.x : 1f;
        // 끌어당기는 폭풍은 거꾸로: 파장 반경에서 구체 크기로 조여 들며 진해졌다가 사라진다
        float radius = _implode
            ? Mathf.Lerp(_waveRadius, _coreRadius, spread * spread)
            : Mathf.Lerp(_coreRadius, _waveRadius, EaseOut(spread));
        _wave.localScale = Vector3.one * (radius / scale);
        SetFloat(_waveRenderer, IntensityId, _implode ? Mathf.Lerp(1.5f, 3f, spread) * (1f - spread * spread * spread) : Mathf.Lerp(3f, 0f, spread * spread));
        if (spread >= 1f)
        {
            _wave.gameObject.SetActive(false);
        }
    }

    // 구체를 미리 잘라 둔 조각들로 바꿔 끼운다: 조각마다 구체 중심에서 바깥으로 튀어 나가며 굴러간다
    private void Shatter()
    {
        if (_shatterRoot == null)
        {
            return;
        }

        _shatterRoot.localScale = _core.localScale;
        _shatterRoot.localRotation = _core.localRotation;
        _shatterRoot.gameObject.SetActive(true);
        _core.gameObject.SetActive(false);

        int count = _shatterRoot.childCount;
        _pieceVelocity = new Vector3[count];
        _pieceSpin = new Vector3[count];
        _pieceScale = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            Transform piece = _shatterRoot.GetChild(i);
            Vector3 outward = (piece.position - transform.position).normalized;
            outward.y = outward.y * 0.7f + 0.25f;
            _pieceVelocity[i] = outward.normalized * Random.Range(_shatterSpeed * 0.6f, _shatterSpeed * 1.2f);
            _pieceSpin[i] = Random.insideUnitSphere * 900f;
            _pieceScale[i] = piece.localScale;
        }
    }

    private void UpdatePieces(float time)
    {
        if (_pieceVelocity == null)
        {
            return;
        }

        float dt = Time.deltaTime;
        float drag = Mathf.Exp(-3f * dt);
        // 0.2초 뒤부터 줄어들며 사라진다
        float shrink = 1f - Mathf.Clamp01((time - 0.2f) / 0.3f);
        for (int i = 0; i < _pieceVelocity.Length; i++)
        {
            Transform piece = _shatterRoot.GetChild(i);
            _pieceVelocity[i] = _pieceVelocity[i] * drag + Vector3.down * (9f * dt);
            piece.position += _pieceVelocity[i] * dt;
            piece.Rotate(_pieceSpin[i] * dt, Space.Self);
            piece.localScale = _pieceScale[i] * shrink;
        }
    }

    // 폭발: 구체가 깨져 조각이 흩어지고 띠는 바깥으로 흩어지며 옅어진다
    private void UpdateBurst(float time)
    {
        UpdatePieces(time);
        SetWave(time);
        if (_shatterRoot == null)
        {
            float flash = Mathf.Clamp01(time / 0.12f);
            float fade = Mathf.Clamp01((time - 0.12f) / 0.25f);
            _core.localScale = _coreScale * Mathf.Lerp(1.15f, 1.8f, flash) * (1f - fade);
        }
        for (int i = 0; i < _bands.Length; i++)
        {
            if (!_bands[i].gameObject.activeSelf)
            {
                continue;
            }

            float spread = Mathf.Clamp01(time / 0.22f);
            _bands[i].localScale = Vector3.one * (_coreRadius * Mathf.Lerp(_orbitWrapped, _orbitStart * 1.6f, EaseOut(spread)));
            SetFloat(_bandRenderers[i], IntensityId, Mathf.Lerp(2.4f, 0f, spread));
        }

        if (time > 1.1f)
        {
            if (_groundAnchor != null)
            {
                Destroy(_groundAnchor.gameObject);
            }

            Destroy(gameObject);
        }
    }

    private void SetFloat(Renderer target, int id, float value)
    {
        if (target == null)
        {
            return;
        }

        target.GetPropertyBlock(_block);
        _block.SetFloat(id, value);
        target.SetPropertyBlock(_block);
    }

    private static float EaseOut(float t)
    {
        return 1f - (1f - t) * (1f - t);
    }
}
