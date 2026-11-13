using UnityEngine;

/// <summary>
/// 광선 하나가 바닥을 긋는 동선. 시작 방향·반지름에서 출발해 Duration 동안 안쪽 반지름까지 모이되, 광선마다 모양이 다르다.
/// 모든 동선은 같은 식 하나로 계산한다 (매 프레임 사인 몇 번이라 광선이 많아도 가볍고, 할당이 없다):
///   각도(t)   = 시작각 + 회전속도·t + 가속·t² + 흔들림·sin(빠르기·t + 위상)
///   반지름(t) = 바깥→안쪽 보간(진행도^지수) + 출렁임·sin(빠르기·t + 위상)·(1 − 진행도)
/// 계수 조합을 프리셋(나선, 지그재그, 꽃잎 고리, 늦은 소용돌이, 직선 돌진)으로 골라 광선마다 다른 길을 만든다.
/// </summary>
public struct BeamPath
{
    public enum Style
    {
        Spiral,
        ZigZag,
        Petal,
        LateCurl,
        Dive,
    }

    public Style Kind;
    private float _startAngle;
    private float _spin;
    private float _accel;
    private float _wobbleAmount;
    private float _wobbleSpeed;
    private float _wobblePhase;
    private float _ease;
    private float _surge;
    private float _surgeSpeed;
    private float _surgePhase;

    /// <summary>startAngle(도)에서 시작하는 style 동선. 회전 속도는 minSpeed~maxSpeed(도/초) 사이에서 고르고 방향은 무작위다.</summary>
    public static BeamPath Create(Style style, float startAngle, float minSpeed, float maxSpeed)
    {
        float sign = Random.value < 0.5f ? -1f : 1f;
        float speed = Random.Range(minSpeed, maxSpeed) * sign;
        var path = new BeamPath { Kind = style, _startAngle = startAngle, _ease = 1f, _wobblePhase = Random.Range(0f, 6.28f), _surgePhase = Random.Range(0f, 6.28f) };
        switch (style)
        {
            case Style.Spiral:
                path._spin = speed;
                path._ease = Random.Range(0.6f, 0.8f);
                break;
            case Style.ZigZag:
                // 크게 돌지 않고 좌우로 꺾이며 들어온다
                path._spin = speed * 0.25f;
                path._wobbleAmount = Random.Range(22f, 34f);
                path._wobbleSpeed = Random.Range(9f, 13f);
                path._ease = 1f;
                break;
            case Style.Petal:
                // 들어왔다 나갔다 고리를 그리며 돈다
                path._spin = speed * 0.7f;
                path._surge = Random.Range(1.2f, 2f);
                path._surgeSpeed = Random.Range(7f, 10f);
                path._ease = 0.85f;
                break;
            case Style.LateCurl:
                // 처음엔 곧게 들어오다 중심 가까이에서 휘몰아친다
                path._spin = speed * 0.1f;
                path._accel = speed * Random.Range(0.9f, 1.3f);
                path._ease = 1.6f;
                break;
            default:
                // 빠르게 곧장 파고들고 살짝 떨린다
                path._spin = speed * 0.15f;
                path._wobbleAmount = Random.Range(5f, 9f);
                path._wobbleSpeed = Random.Range(16f, 22f);
                path._ease = 0.45f;
                break;
        }

        return path;
    }

    /// <summary>elapsed초 시점의 방향(도)과 반지름. progress는 0~1 진행도.</summary>
    public void Evaluate(float elapsed, float progress, float outerRadius, float innerRadius, out float angle, out float radius)
    {
        angle = _startAngle + _spin * elapsed + _accel * elapsed * elapsed +
                _wobbleAmount * Mathf.Sin(_wobbleSpeed * elapsed + _wobblePhase);
        float pull = Mathf.Pow(Mathf.Clamp01(progress), _ease);
        radius = Mathf.Lerp(outerRadius, innerRadius, pull) +
                 _surge * Mathf.Sin(_surgeSpeed * elapsed + _surgePhase) * (1f - progress);
        radius = Mathf.Clamp(radius, innerRadius * 0.5f, outerRadius);
    }
}
