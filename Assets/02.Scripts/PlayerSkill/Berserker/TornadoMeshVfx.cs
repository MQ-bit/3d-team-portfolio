using UnityEngine;

/// <summary>
/// 회오리 메시 한 겹. Y축으로 계속 돌고, 켜질 때 _Fade를 0→1로 올려 나타난다.
/// FadeOut을 부르면 _Fade를 1→0으로 내려 사라진다 (오브젝트 삭제는 부른 쪽이 맡는다).
/// 머티리얼 에셋은 바꾸지 않고 MaterialPropertyBlock으로 _Fade만 넣는다.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class TornadoMeshVfx : MonoBehaviour
{
    private static readonly int FadeId = Shader.PropertyToID("_Fade");

    [Tooltip("회전 속도(도/초). 음수면 반대 방향")]
    [SerializeField] private float _spinDegreesPerSecond = 540f;
    [SerializeField, Min(0.01f)] private float _fadeInSeconds = 0.2f;

    private Renderer _renderer;
    private MaterialPropertyBlock _block;
    private float _fade;
    private float _fadeSpeed;
    private float _opacity = 1f;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        _fade = 0f;
        _fadeSpeed = 1f / _fadeInSeconds;
        Apply();
    }

    private void Update()
    {
        transform.Rotate(0f, _spinDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
        _fade = Mathf.Clamp01(_fade + _fadeSpeed * Time.deltaTime);
        Apply();
    }

    /// <summary>seconds 동안 사라진다.</summary>
    public void FadeOut(float seconds)
    {
        _fadeSpeed = -1f / Mathf.Max(0.01f, seconds);
    }

    /// <summary>전체 진하기 배율 (0~1). 나타나고 사라지는 _Fade에 곱한다 (예: 동료가 쓴 회오리는 옅게).</summary>
    public void SetOpacity(float opacity)
    {
        _opacity = Mathf.Clamp01(opacity);
        Apply();
    }

    private void Apply()
    {
        _renderer.GetPropertyBlock(_block);
        _block.SetFloat(FadeId, _fade * _opacity);
        _renderer.SetPropertyBlock(_block);
    }
}
