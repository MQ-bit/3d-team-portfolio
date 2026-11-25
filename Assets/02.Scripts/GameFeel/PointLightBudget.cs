using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.Rendering.Universal;
#endif

/// <summary>
/// 횃불·화로 같은 포인트 라이트의 비용을 줄인다.
///  - 빛이 닿는 범위(구)가 카메라 화면과 겹치지 않는 라이트는 꺼 둔다.
///  - 화면에 보이는 라이트 중 초점(플레이어)에 가장 가까운 몇 개만 그림자를 켠다. 포인트 라이트 그림자는 6방향을 그려 비싸다.
/// 라이트 목록은 시작할 때 한 번 모은다. 던전을 새로 만들어 라이트가 바뀌면 Refresh()를 부른다 (프레임마다 찾지 않는다).
/// 플레이어를 따라다니는 랜턴처럼 늘 켜 둘 빛은 _ignoreNames로 빼고, 씬에서 그림자를 직접 켜 둔다 (주 그림자 라이트 1개).
/// 그림자를 켠 라이트는 ShadowEyeEmbers 같은 연출이 NearestShadowLight로 가져다 쓴다.
/// </summary>
public class PointLightBudget : MonoBehaviour
{
    [Tooltip("화면 판정에 쓰는 카메라. 비우면 Camera.main")]
    [SerializeField] private Camera _camera;
    [Tooltip("그림자를 켤 라이트를 고르는 기준점 (플레이어). 비우면 카메라가 보는 바닥 지점")]
    [SerializeField] private Transform _focus;
    [Tooltip("그림자를 켜는 라이트 수")]
    [SerializeField, Min(0)] private int _shadowLights = 2;
    [Tooltip("그림자를 켠 라이트의 그림자 방식")]
    [SerializeField] private LightShadows _shadowType = LightShadows.Soft;
    [Tooltip("이 이름이 들어간 라이트는 끄거나 그림자를 바꾸지 않는다 (플레이어를 따라다니는 랜턴 등 항상 켜 둘 빛). " +
             "씬에서 그림자를 켜 두었으면 그림자 라이트로 함께 알려 준다")]
    [SerializeField] private string[] _ignoreNames = { "Lantern" };
    [Tooltip("라이트를 다시 고르는 간격(초). 0이면 매 프레임")]
    [SerializeField, Min(0f)] private float _interval = 0.2f;
    [Tooltip("화면 판정 여유(m). 화면 가장자리에서 라이트가 깜빡 켜지는 게 보이지 않게 범위를 이만큼 키워서 잰다")]
    [SerializeField, Min(0f)] private float _margin = 2f;

    private static PointLightBudget _active;

    private readonly List<Light> _lights = new List<Light>();
    private readonly List<Light> _shadowed = new List<Light>();
    // 관리하지 않지만 그림자를 켜 둔 라이트 (랜턴)
    private readonly List<Light> _pinnedShadow = new List<Light>();
    private readonly Plane[] _planes = new Plane[6];
    private float _nextUpdate;

    private void OnEnable()
    {
        _active = this;
        Refresh();
    }

    private void OnDisable()
    {
        if (_active == this)
        {
            _active = null;
        }

        // 끈 라이트를 원래대로 켜 둔다 (컴포넌트를 끄면 관리 전 상태로)
        foreach (Light light in _lights)
        {
            if (light != null)
            {
                light.enabled = true;
            }
        }
    }

    /// <summary>씬의 포인트 라이트를 다시 모은다. 던전 생성처럼 라이트가 새로 생기거나 사라진 뒤에 부른다.</summary>
    public void Refresh()
    {
        _lights.Clear();
        _pinnedShadow.Clear();
        foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (light.type != LightType.Point)
            {
                continue;
            }

            if (!IsIgnored(light))
            {
                _lights.Add(light);
            }
            else if (light.shadows != LightShadows.None)
            {
                _pinnedShadow.Add(light);
            }
        }

        _nextUpdate = 0f;
    }

    /// <summary>지금 그림자를 켠 라이트 중 point에 가장 가깝고 그 빛이 닿는 라이트. 없으면 null.</summary>
    public static Light NearestShadowLight(Vector3 point)
    {
        if (_active == null)
        {
            return null;
        }

        Light nearest = null;
        float best = float.MaxValue;
        FindNearest(_active._shadowed, point, ref nearest, ref best);
        FindNearest(_active._pinnedShadow, point, ref nearest, ref best);
        return nearest;
    }

    private static void FindNearest(List<Light> lights, Vector3 point, ref Light nearest, ref float best)
    {
        foreach (Light light in lights)
        {
            if (light == null || !light.isActiveAndEnabled)
            {
                continue;
            }

            float distance = (light.transform.position - point).sqrMagnitude;
            if (distance < best && distance < light.range * light.range)
            {
                best = distance;
                nearest = light;
            }
        }
    }

    private void LateUpdate()
    {
        if (Time.time < _nextUpdate)
        {
            return;
        }

        _nextUpdate = Time.time + _interval;
        Camera camera = _camera != null ? _camera : Camera.main;
        if (camera == null)
        {
            return;
        }

        GeometryUtility.CalculateFrustumPlanes(camera, _planes);
        Vector3 focus = GetFocus(camera);

        _shadowed.Clear();
        for (int i = _lights.Count - 1; i >= 0; i--)
        {
            Light light = _lights[i];
            if (light == null)
            {
                _lights.RemoveAt(i);
                continue;
            }

            float reach = light.range + _margin;
            var bounds = new Bounds(light.transform.position, Vector3.one * (reach * 2f));
            bool visible = GeometryUtility.TestPlanesAABB(_planes, bounds);
            light.enabled = visible;
            light.shadows = LightShadows.None;
            if (visible)
            {
                InsertByDistance(light, focus);
            }
        }

        foreach (Light light in _shadowed)
        {
            light.shadows = _shadowType;
        }
    }

    // 초점에 가까운 순으로 _shadowLights개까지만 남긴다 (라이트 수가 적어 정렬 대신 삽입)
    private void InsertByDistance(Light light, Vector3 focus)
    {
        if (_shadowLights <= 0)
        {
            return;
        }

        float distance = (light.transform.position - focus).sqrMagnitude;
        int index = _shadowed.Count;
        while (index > 0 && (_shadowed[index - 1].transform.position - focus).sqrMagnitude > distance)
        {
            index--;
        }

        if (index >= _shadowLights)
        {
            return;
        }

        _shadowed.Insert(index, light);
        if (_shadowed.Count > _shadowLights)
        {
            _shadowed.RemoveAt(_shadowed.Count - 1);
        }
    }

    private Vector3 GetFocus(Camera camera)
    {
        if (_focus != null)
        {
            return _focus.position;
        }

        // 카메라가 보는 방향이 높이 0 바닥과 만나는 지점
        Transform view = camera.transform;
        var ground = new Plane(Vector3.up, Vector3.zero);
        var ray = new Ray(view.position, view.forward);
        return ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : view.position;
    }

#if UNITY_EDITOR
    // 포인트 라이트 하나는 그림자 맵 6장을 쓴다. 기본값(High 1024)이면 한 개만으로 2048 아틀라스를 넘어 URP가 해상도를 깎는다.
    // URP는 이 단계값을 실행 중에 바꿀 수 없어(읽기 전용, 저장된 값만 씀) 에디터에서 열린 씬의 관리 대상 라이트에 Low로 저장한다.
    [ContextMenu("그림자 해상도 낮추기 (관리 라이트 Low)")]
    private void SetManagedShadowResolutionLow()
    {
        int count = 0;
        foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (light.type != LightType.Point || IsIgnored(light))
            {
                continue;
            }

            UniversalAdditionalLightData data = light.GetUniversalAdditionalLightData();
            var serialized = new UnityEditor.SerializedObject(data);
            serialized.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            if (serialized.ApplyModifiedProperties())
            {
                count++;
            }
        }

        Debug.Log($"[PointLightBudget] 포인트 라이트 {count}개의 그림자 해상도를 Low로 바꿨다", this);
    }
#endif

    private bool IsIgnored(Light light)
    {
        foreach (string name in _ignoreNames)
        {
            if (!string.IsNullOrEmpty(name) && light.name.Contains(name))
            {
                return true;
            }
        }

        return false;
    }
}
