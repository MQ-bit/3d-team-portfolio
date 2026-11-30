using System.Collections;
using UnityEngine;

/// <summary>
/// 마법 중독이 터지는 연출 (프리팹 루트에 둔다). 적 몸통 중심에 만들면:
/// 1) 몸 둘레에서 흘러나오던 보라 기운이 가스처럼 머리 위 한 점(_apexHeight)으로 _suctionSeconds 동안 빨려 들어가고,
/// 2) 그 점에서 보라 폭발(_burstPrefab)이 터진다.
/// 가스 입자는 Emit으로 직접 내며 각 입자의 속도를 꼭대기 점을 향하게 정해, 수명이 끝날 때 꼭대기에 모이게 한다.
/// 입자는 루트 기준 Local 공간이고 몸통 축을 중심으로 돌며(궤도 속도) 올라가므로, 축에 가까워질수록 소용돌이가 좁아지며 꼭대기로 감겨 든다.
/// 결은 중독의 구슬 기운과 같게 맞춘다 (보라 불꽃 결·검보라 연기·보라 알갱이), 꼬리를 끄는 혼(_souls)이 소용돌이치며 빨려 올라간다.
/// 폭발 시각은 SuctionSeconds로 알 수 있다 (스킬이 추가 피해를 그 순간에 맞춰 준다).
/// </summary>
public class PoisonDetonateVfx : MonoBehaviour
{
    [Tooltip("빨려 드는 보라 불꽃 결 (중독의 구슬 기운과 같은 결, Emit으로만 내는 파티클, Local 공간)")]
    [SerializeField] private ParticleSystem _gas;
    [Tooltip("함께 빨려 드는 검보라 연기 (Emit으로만 내는 파티클, Local 공간)")]
    [SerializeField] private ParticleSystem _smoke;
    [Tooltip("함께 빨려 드는 작은 보라 알갱이 (Emit으로만, Local 공간)")]
    [SerializeField] private ParticleSystem _motes;
    [Tooltip("꼬리를 끌며 소용돌이치듯 빨려 올라가는 혼 (Trails를 쓰는 파티클, Emit으로만, Local 공간)")]
    [SerializeField] private ParticleSystem _souls;
    [SerializeField] private int _moteCount = 30;
    [SerializeField] private int _soulCount = 6;
    [Tooltip("꼭대기 점에 모이며 커지는 보라 빛 (자동 재생, 빨아들이는 동안만)")]
    [SerializeField] private ParticleSystem _gather;
    [Tooltip("다 빨아들인 뒤 꼭대기 점에서 터지는 보라 폭발 (재생이 끝나면 스스로 사라진다)")]
    [SerializeField] private GameObject _burstPrefab;
    [Tooltip("몸통 중심에서 꼭대기 점까지의 높이(m)")]
    [SerializeField] private float _apexHeight = 1.1f;
    [Tooltip("가스가 흘러나오는 몸 둘레 반경(m)")]
    [SerializeField] private float _bodyRadius = 0.55f;
    [Tooltip("가스가 흘러나오는 몸통 위아래 범위(m, 중심 기준)")]
    [SerializeField] private float _bodyHalfHeight = 0.6f;
    [SerializeField] private float _suctionSeconds = 0.4f;
    [SerializeField] private int _gasCount = 36;
    [SerializeField] private int _smokeCount = 14;
    [SerializeField] private float _lingerSeconds = 1.5f;

    /// <summary>가스가 꼭대기에 다 모여 폭발하기까지 걸리는 시간(초).</summary>
    public float SuctionSeconds => _suctionSeconds;

    [Tooltip("폭발 크기 배율 (_burstPrefab 루트 크기)")]
    [SerializeField] private float _burstScale = 1.4f;

    private Transform _follow;
    private Vector3 _followOffset;

    /// <summary>
    /// 몸통 중심(center)에 만들어 빨아들이기 → 폭발을 재생한다. follow가 있으면 그 대상을 따라다닌다
    /// (맞은 적이 밀려나거나 넘어져도 가스가 몸에서 빨려 올라간다).
    /// </summary>
    public static PoisonDetonateVfx Play(PoisonDetonateVfx prefab, Vector3 center, Transform follow = null)
    {
        if (prefab == null)
        {
            return null;
        }

        PoisonDetonateVfx vfx = Instantiate(prefab, center, Quaternion.identity);
        vfx._follow = follow;
        vfx._followOffset = follow != null ? center - follow.position : Vector3.zero;
        vfx.StartCoroutine(vfx.Run());
        return vfx;
    }

    private void LateUpdate()
    {
        if (_follow != null && _follow.gameObject.activeInHierarchy)
        {
            transform.position = _follow.position + _followOffset;
        }
    }

    private IEnumerator Run()
    {
        // 가스·연기는 Local 공간이라 루트를 따라 움직인다: 꼭대기 점도 루트 기준으로 둔다
        Vector3 apex = Vector3.up * _apexHeight;
        if (_gather != null)
        {
            _gather.transform.localPosition = apex;
        }

        // 가스를 한 번에 다 내지 않고 앞쪽 절반 동안 나눠 내어, 줄기가 연달아 빨려 드는 느낌을 준다
        // 혼은 처음에 한꺼번에 몸에서 떨어져 나와 끝까지 소용돌이치며 올라간다
        EmitToward(_souls, apex, _soulCount, _suctionSeconds);

        int bursts = 8;
        for (int i = 0; i < bursts; i++)
        {
            float remaining = _suctionSeconds - _suctionSeconds * 0.5f * i / bursts;
            EmitToward(_gas, apex, _gasCount / bursts, remaining);
            EmitToward(_smoke, apex, _smokeCount / bursts, remaining);
            EmitToward(_motes, apex, _moteCount / bursts, remaining);
            yield return new WaitForSeconds(_suctionSeconds * 0.5f / bursts);
        }

        yield return new WaitForSeconds(_suctionSeconds * 0.5f);

        if (_gather != null)
        {
            _gather.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        if (_burstPrefab != null)
        {
            GameObject burst = Instantiate(_burstPrefab, transform.position + apex, Quaternion.identity);
            burst.transform.localScale *= _burstScale;
        }

        _follow = null;
        Destroy(gameObject, _lingerSeconds);
    }

    // 몸 둘레의 무작위 자리에서 count개를 내되, 각자 lifetime이 끝날 때 꼭대기 점에 닿도록 속도를 정한다 (루트 기준 Local 좌표)
    private void EmitToward(ParticleSystem system, Vector3 apex, int count, float lifetime)
    {
        if (system == null || count <= 0 || lifetime <= 0.01f)
        {
            return;
        }

        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(_bodyRadius * 0.6f, _bodyRadius);
            var start = new Vector3(ring.x, Random.Range(-_bodyHalfHeight, _bodyHalfHeight), ring.y);
            float life = lifetime * Random.Range(0.85f, 1f);
            emit.position = start;
            emit.velocity = (apex - start) / life;
            emit.startLifetime = life;
            system.Emit(emit, 1);
        }
    }
}
