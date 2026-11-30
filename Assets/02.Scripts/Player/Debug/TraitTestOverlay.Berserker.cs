#if UNITY_EDITOR
using BoneBreaker;
using UnityEngine;

/// <summary>
/// TraitTestOverlay의 광전사 전용 부분: 투지 줄, 우클릭 판정 횟수·격노의 일격 카운터·충격파 거리 줄, 우클릭 사거리 바닥 선.
/// 직업이 광전사가 아니면 컴포넌트가 없어 아무것도 하지 않는다. 다른 직업을 더할 때는 이 파일을 본떠 TraitTestOverlay.직업.cs를 만든다.
/// </summary>
public partial class TraitTestOverlay
{
    private const float ReachLineSeconds = 1.5f;
    private const float ReachLineWidth = 0.12f;

    private BerserkerAttack _attack;
    private int _heavyStruck;
    private bool _furiousWasActive;
    private Material _lineMaterial;

    // 조종 캐릭터가 바뀌면 그 캐릭터의 광전사 공격으로 옮겨 건다 (광전사가 아니면 _attack은 null)
    private void BindBerserker(GameObject controlled)
    {
        _attack = controlled != null ? controlled.GetComponent<BerserkerAttack>() : null;
        _heavyStruck = 0;
        if (_attack != null)
        {
            _attack.HeavyStruck += OnHeavyStruck;
        }
    }

    private void UnbindBerserker()
    {
        if (_attack != null)
        {
            _attack.HeavyStruck -= OnHeavyStruck;
        }
    }

    // 표적을 새로 세울 때 우클릭 판정 횟수를 처음부터 다시 센다
    private void ResetBerserkerCounts()
    {
        _heavyStruck = 0;
    }

    // 대지 베기 판정이 날 때마다(빗나가도) 센다. 격노의 일격이 세는 것과 같다. 사거리와 충격파 끝을 바닥에 잠깐 그린다
    private void OnHeavyStruck(int castId)
    {
        _heavyStruck++;
        ShowReachLine();
    }

    private void ShowReachLine()
    {
        if (_bound == null || _attack == null || _attack.LastHeavyReach <= 0f)
        {
            return;
        }

        Vector3 forward = _bound.transform.forward;
        forward.y = 0f;
        forward.Normalize();
        Vector3 start = _bound.transform.position + Vector3.up * 0.1f;
        float range = _attack.LastHeavyRange;
        float reach = _attack.LastHeavyReach;

        _lineMaterial ??= new Material(Shader.Find("Sprites/Default"));
        var go = new GameObject("ReachLine");
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = _lineMaterial;
        line.positionCount = 3;
        line.SetPosition(0, start);
        line.SetPosition(1, start + forward * range);
        line.SetPosition(2, start + forward * reach);
        line.widthMultiplier = ReachLineWidth;
        float split = Mathf.Clamp01(range / reach);
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.6f, 0.1f), 0f), new GradientColorKey(new Color(1f, 0.6f, 0.1f), split),
                new GradientColorKey(new Color(1f, 0.15f, 0.1f), Mathf.Min(split + 0.001f, 1f)), new GradientColorKey(new Color(1f, 0.15f, 0.1f), 1f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        line.colorGradient = gradient;
        Destroy(go, ReachLineSeconds);
    }

    // 화면 위쪽 줄: 투지 중첩
    private void AppendBerserkerStatus(GameObject controlled)
    {
        if (controlled != null && controlled.TryGetComponent(out BerserkerFury fury))
        {
            _text.AppendLine($"투지 {fury.Stacks}/{fury.MaxStacks}");
        }
    }

    // 화면 아래쪽 줄: 우클릭 판정 횟수와 격노의 일격 카운터(켜져 있을 때), 마지막 우클릭의 사거리·충격파 끝
    private void AppendBerserkerHeavy(ITraitRunner runner)
    {
        if (_attack == null)
        {
            return;
        }

        string furious = "";
        TraitData trait = Find("Trait_BZ_Heavy_FuriousBlow");
        bool active = runner != null && trait != null && IsActive(runner, trait);
        if (active != _furiousWasActive)
        {
            // 특성을 켜고 끌 때 특성 안의 카운터도 처음부터 다시 센다
            _furiousWasActive = active;
            _heavyStruck = 0;
        }

        if (active && trait.Behaviour is EveryNthCastBonusTrait nth && nth.Every > 0)
        {
            furious = $"  ·  격노의 일격 {_heavyStruck % nth.Every}/{nth.Every}";
        }

        string reach = _attack.LastHeavyReach > 0f
            ? $"마지막 사거리 {_attack.LastHeavyRange:F2}m, 충격파 끝 {_attack.LastHeavyReach:F2}m"
            : $"지금 충격파 끝 {_attack.HeavyReach:F2}m (아직 우클릭 안 함)";
        _text.AppendLine($"우클릭 판정 {_heavyStruck}회{furious}  ·  {reach}");
    }
}
#endif
