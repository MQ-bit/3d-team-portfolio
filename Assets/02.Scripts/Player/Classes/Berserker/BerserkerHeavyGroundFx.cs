using UnityEngine;

/// <summary>
/// 광전사 대지 베기의 지면 연출: 내려치기 직전의 범위 예고, 내려친 뒤의 균열·먼지·범위 끝 균열 조각.
/// 판정은 하지 않는다. 판정과 같은 값(범위·각도·충격파 거리)은 BerserkerAttack이 계산해서 넘긴다.
/// </summary>
public sealed class BerserkerHeavyGroundFx
{
    private const float WarmupSeconds = 0.05f;   // 한두 프레임만 보이고 사라진다

    private readonly Transform _owner;
    private readonly BerserkerSwingTrail _trail;   // 균열 조각 재질을 도끼 궤적과 같은 것으로 쓴다
    private readonly GameObject _legacyImpactEffect;
    private readonly Material _dust;
    private readonly Material _crack;
    private readonly Material _heat;
    private readonly Vector2[] _crackSamples;
    private readonly Vector4[] _crackLightSegments;
    private BerserkerHeavyRangeCue _preview;

    public BerserkerHeavyGroundFx(Transform owner, BerserkerSwingTrail trail, GameObject legacyImpactEffect,
        Material dust, Material crack, Material heat, Vector2[] crackSamples, Vector4[] crackLightSegments)
    {
        _owner = owner;
        _trail = trail;
        _legacyImpactEffect = legacyImpactEffect;
        _dust = dust;
        _crack = crack;
        _heat = heat;
        _crackSamples = crackSamples;
        _crackLightSegments = crackLightSegments;
    }

    /// <summary>
    /// 처음 쓸 때 생기는 끊김(셰이더·데칼·파티클 준비)을 미리 치른다. 실제 연출을 발밑에 한 번 만들어 한두 프레임 렌더링시킨 뒤 지운다.
    /// 캐릭터가 생길 때 한 번만 부른다.
    /// </summary>
    public void Warmup(Vector3 forward)
    {
        if (_dust == null || _crack == null)
            return;

        Quaternion facing = Quaternion.LookRotation(forward);
        Vector3 point = _owner.position + forward * 2f;
        BerserkerHeavyRangeCue cue = BerserkerHeavyRangeCue.Spawn(_owner.position, facing, point, 4f, 120f, 3f, 80f, _trail.Material, preview: false);
        BerserkerHeavyImpactVfx vfx = BerserkerHeavyImpactVfx.Spawn(point, facing, 3f, 80f,
            _dust, _crack, _heat, _crackSamples, _crackLightSegments, _trail.Material);
        if (cue != null)
            Object.Destroy(cue.gameObject, WarmupSeconds);
        if (vfx != null)
            Object.Destroy(vfx.gameObject, WarmupSeconds);
    }

    /// <summary>내려치기 직전 범위 예고를 만들거나 갱신한다.</summary>
    public void UpdatePreview(Vector3 forward, Vector3 impact, float range, float angle, float waveRange, float shockAngle)
    {
        Quaternion facing = Quaternion.LookRotation(forward);
        if (_preview == null)
        {
            _preview = BerserkerHeavyRangeCue.Spawn(_owner.position, facing, impact,
                range, angle, waveRange, shockAngle, _trail.Material, preview: true);
        }
        else
        {
            _preview.SetRange(_owner.position, facing, impact, range, angle, waveRange, shockAngle);
        }
    }

    public void ClearPreview()
    {
        if (_preview != null)
            Object.Destroy(_preview.gameObject);
        _preview = null;
    }

    /// <summary>도끼가 땅을 내려친 순간의 연출. 예고는 지우고 실제 균열·먼지를 띄운다.</summary>
    public void PlayImpact(Vector3 forward, Vector3 impactPoint, float range, float angle, float waveDistance, float shockAngle)
    {
        ClearPreview();
        Quaternion facing = Quaternion.LookRotation(forward);
        BerserkerHeavyRangeCue.Spawn(_owner.position, facing, impactPoint,
            range, angle, waveDistance, shockAngle, _trail.Material, preview: false);
        if (_dust != null && _crack != null)
        {
            BerserkerHeavyImpactVfx.Spawn(impactPoint, facing, waveDistance, shockAngle,
                _dust, _crack, _heat, _crackSamples, _crackLightSegments, _trail.Material);
        }
        else
        {
            SpawnLegacyImpact(forward, impactPoint);
        }
    }

    // 이펙트 프리팹 루트의 위치·회전은 "앞(+Z)을 보는 캐릭터" 기준으로 만들어져 있다(회전은 Y축 회전만).
    // 그 값을 지금 캐릭터가 보는 방향에 얹어서 땅을 내려친 지점에 띄운다.
    // 프리팹 루트의 호(입자)는 도끼 궤적과 겹치므로 그리지 않고, 균열·파편만 보이게 한다. 입자 계산은 그대로 두어야 자식이 끝까지 재생된 뒤 정리된다.
    private void SpawnLegacyImpact(Vector3 forward, Vector3 impactPoint)
    {
        if (_legacyImpactEffect == null)
            return;

        Transform source = _legacyImpactEffect.transform;
        Quaternion facing = Quaternion.LookRotation(forward);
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
