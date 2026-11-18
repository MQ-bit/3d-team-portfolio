using UnityEngine;

/// <summary>
/// 미리 구운 도끼 궤적. 휘두름 시작을 0초로 두고 프레임마다 완성된 리본 메시(정점 색 포함, 캐릭터 로컬 좌표)를 담는다.
/// 에디터의 BerserkerHeavySweepBaker가 만들고, 런타임은 시간에 맞는 메시를 끼우기만 한다.
/// </summary>
public sealed class BakedSweepData : ScriptableObject
{
    [SerializeField] private Mesh[] _frames;
    [SerializeField] private float _fps = 60f;
    [Tooltip("첫 프레임이 휘두름 시작 몇 초 뒤인지")]
    [SerializeField] private float _startOffset;

    public float EndTime => _startOffset + _frames.Length / _fps;

    public void Set(Mesh[] frames, float fps, float startOffset)
    {
        _frames = frames;
        _fps = fps;
        _startOffset = startOffset;
    }

    /// <summary>휘두름 시작 elapsed초 뒤의 메시. 아직 시작 전이거나 끝났으면 null.</summary>
    public Mesh GetFrame(float elapsed)
    {
        int index = Mathf.FloorToInt((elapsed - _startOffset) * _fps);
        return index >= 0 && index < _frames.Length ? _frames[index] : null;
    }
}

/// <summary>구운 궤적을 재생한다. 캐릭터의 자식 오브젝트 하나가 메시만 바꿔 끼우고 매 프레임 할당·계산은 없다.</summary>
public sealed class BakedSweepPlayer
{
    private readonly BakedSweepData _data;
    private readonly GameObject _object;
    private readonly MeshFilter _filter;
    private float _start;
    private float _speed = 1f;
    private bool _playing;

    public BakedSweepPlayer(Transform owner, BakedSweepData data, Material material)
    {
        _data = data;
        _object = new GameObject("AxeBakedSweep");
        _object.transform.SetParent(owner, false);
        _filter = _object.AddComponent<MeshFilter>();
        MeshRenderer renderer = _object.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>speed는 모션 재생 속도 배율이다. 궤적은 1배속 기준으로 구워져 있어 같은 배율로 빠르게 재생한다.</summary>
    public void Play(float startTime, float speed = 1f)
    {
        _start = startTime;
        _speed = speed;
        _playing = true;
        _filter.sharedMesh = null;
    }

    public void Stop()
    {
        _playing = false;
        _filter.sharedMesh = null;
    }

    public void Update(float now)
    {
        if (!_playing)
            return;

        float elapsed = (now - _start) * _speed;
        Mesh frame = _data.GetFrame(elapsed);
        if (_filter.sharedMesh != frame)
            _filter.sharedMesh = frame;
        if (elapsed >= _data.EndTime)
            _playing = false;
    }

    public void Dispose()
    {
        if (_object != null)
            Object.Destroy(_object);
    }
}
