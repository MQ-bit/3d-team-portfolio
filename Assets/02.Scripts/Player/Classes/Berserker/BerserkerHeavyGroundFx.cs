using UnityEngine;

/// <summary>
/// 광전사 대지 베기의 지면 연출: 내려친 뒤의 균열·먼지. 범위 테두리(예고선, 범위 끝 균열 조각)는 그리지 않는다.
/// 판정은 하지 않는다. 판정과 같은 값(충격파 거리·각도)은 BerserkerAttack이 계산해서 넘긴다.
/// </summary>
public sealed class BerserkerHeavyGroundFx
{
    private readonly Transform _owner;
    private readonly GameObject _legacyImpactEffect;
    // 연출 오브젝트는 한 번만 만들어 두고 켜고 끄며 재사용한다 (내려칠 때마다 만들고 지우지 않는다). 재질이 없으면 null.
    private readonly BerserkerHeavyImpactVfx _impactVfx;

    public BerserkerHeavyGroundFx(Transform owner, BerserkerSwingTrail trail, GameObject legacyImpactEffect,
        Material dust, Material crack, Material heat, Vector2[] crackSamples, Vector4[] crackLightSegments)
    {
        _owner = owner;
        _legacyImpactEffect = legacyImpactEffect;
        Material cueMaterial = trail.Material;   // 균열 조각 재질을 도끼 궤적과 같은 것으로 쓴다
        _impactVfx = BerserkerHeavyImpactVfx.Create(dust, crack, heat, crackSamples, crackLightSegments, cueMaterial);
    }

    /// <summary>
    /// 처음 켤 때 드는 렌더링 준비 비용(데칼·파티클·재질)을 미리 치르려고 연출을 발밑에서 한 번 켠다. 한 프레임 렌더링시킨 뒤 EndWarmup으로 끈다.
    /// </summary>
    public void Warmup(Vector3 forward)
    {
        var facing = Quaternion.LookRotation(forward);
        Vector3 point = _owner.position + forward * 2f;
        if (_impactVfx != null)
            _impactVfx.Play(point, facing, 3f, 80f);
    }

    public void EndWarmup()
    {
        if (_impactVfx != null)
            _impactVfx.Stop();
    }

    /// <summary>도끼가 땅을 내려친 순간의 연출. 균열·먼지를 재생한다.</summary>
    public void PlayImpact(Vector3 forward, Vector3 impactPoint, float waveDistance, float shockAngle)
    {
        var facing = Quaternion.LookRotation(forward);
        if (_impactVfx != null)
            _impactVfx.Play(impactPoint, facing, waveDistance, shockAngle);
        else
            SpawnLegacyImpact(forward, impactPoint);
    }

    /// <summary>재사용하던 연출 오브젝트를 지운다. 캐릭터가 사라질 때 한 번 부른다.</summary>
    public void Dispose()
    {
        if (_impactVfx != null)
            Object.Destroy(_impactVfx.gameObject);
    }

    // 이펙트 프리팹 루트의 위치·회전은 "앞(+Z)을 보는 캐릭터" 기준으로 만들어져 있다(회전은 Y축 회전만).
    // 그 값을 지금 캐릭터가 보는 방향에 얹어서 땅을 내려친 지점에 띄운다.
    // 프리팹 루트의 호(입자)는 도끼 궤적과 겹치므로 그리지 않고, 균열·파편만 보이게 한다. 입자 계산은 그대로 두어야 자식이 끝까지 재생된 뒤 정리된다.
    private void SpawnLegacyImpact(Vector3 forward, Vector3 impactPoint)
    {
        if (_legacyImpactEffect == null)
            return;

        Transform source = _legacyImpactEffect.transform;
        var facing = Quaternion.LookRotation(forward);
        GameObject effect = Object.Instantiate(_legacyImpactEffect, _owner.position + facing * source.localPosition, facing * source.localRotation);
        // 균열·파편은 사거리 끝이 아니라 도끼날이 내려찍은 지점에 둔다.
        if (effect.transform.childCount > 0)
        {
            Transform impact = effect.transform.GetChild(0);
            float height = impact.position.y - _owner.position.y;
            impact.position = impactPoint + Vector3.up * height;
            impact.localScale *= 1.2f;
        }
        if (effect.TryGetComponent(out ParticleSystemRenderer arc))
            arc.enabled = false;
    }
}
