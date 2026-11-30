using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 몸 테두리 빛 (11/26 송재현). 동료가 적(해골)과 생김새가 비슷해 무리 속에서 안 보이던 문제를 막는다.
    /// 몸(Model 아래 메시) 렌더러마다 외곽선 재질(Companion_Outline 셰이더)을 하나 더 붙이고, 직업색을 MaterialPropertyBlock으로 준다.
    /// 플레이어가 조종 중인 캐릭터는 끈다 (조종이 바뀌면 PartyControl.ControlledChanged로 다시 정한다).
    /// CompanionSpawner가 동료를 만들 때 붙인다.
    /// 11/29: 동료 둘레에 적이 몰리거나 카메라가 멀리 비추면 테두리를 유동적으로 두껍게 한다 (_OutlineWidth를 MaterialPropertyBlock으로).
    /// </summary>
    public sealed class CompanionOutline : MonoBehaviour
    {
        // 외곽선을 붙일 몸 메시를 찾는 자식 이름 (영웅 프리팹 공통)
        private const string ModelChild = "Model";
        private static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int WidthId = Shader.PropertyToID("_OutlineWidth");

        // 11/29 (송재현): 동료를 잃어버리기 쉬울 때 테두리를 두껍게 한다 (연출 값, 게임플레이 수치 아님)
        // 두께 = 재질 두께 × 카메라 배율 × (1 + 적 무리 보정)
        private const float ReferenceCameraDistance = 20f;  // 이 거리(QuarterViewCamera 기본)보다 멀리 비추면 그만큼 두껍게
        private const float MaxCameraScale = 1.6f;
        private const float CrowdRadius = 8f;                // 동료 둘레 이 거리 안의 살아 있는 적을 센다 (m)
        private const int CrowdFullCount = 6;                // 이만큼 모이면 무리 보정 최대
        private const float MaxCrowdBoost = 0.6f;            // 무리 보정 최대 (+60%). 최대 두께 = 재질 두께 × 1.6 × 1.6
        private const float CrowdCheckInterval = 0.25f;      // 적 수를 세는 간격 (초)
        private const float WidthResponse = 4f;              // 두께가 목표를 따라가는 빠르기 (1/초)

        private readonly List<(Renderer renderer, Material[] original)> _renderers = new List<(Renderer, Material[])>();
        private Material _material;
        private Color _color;
        private bool _shown;
        private MaterialPropertyBlock _block;
        private float _baseWidth;
        private float _width;
        private float _crowdBoost;
        private float _nextCrowdCheck;
        private Camera _camera;

        /// <param name="material">Companion_Outline 셰이더 재질 (04.Art/VFX/Materials/M_CompanionOutline)</param>
        /// <param name="color">직업색 (HDR 배율은 호출하는 쪽이 곱한다)</param>
        public void Init(Material material, Color color)
        {
            _material = material;
            _color = color;
            _baseWidth = material != null && material.HasProperty(WidthId) ? material.GetFloat(WidthId) : 0f;
            _width = _baseWidth;
            Transform model = transform.Find(ModelChild);
            if (model == null || _material == null)
            {
                return;
            }

            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is SkinnedMeshRenderer || renderer is MeshRenderer)
                {
                    _renderers.Add((renderer, renderer.sharedMaterials));
                }
            }

            Refresh();
        }

        private void OnEnable()
        {
            PartyControl.ControlledChanged += OnControlledChanged;
            Refresh();
        }

        private void OnDisable()
        {
            PartyControl.ControlledChanged -= OnControlledChanged;
        }

        private void OnDestroy()
        {
            Show(false);
        }

        private void OnControlledChanged(GameObject previous, GameObject next) => Refresh();

        // 주변에 적이 많거나 카메라가 멀리 비추면 테두리를 두껍게 한다 (부드럽게 따라간다)
        private void LateUpdate()
        {
            if (!_shown || _baseWidth <= 0f)
            {
                return;
            }

            if (Time.time >= _nextCrowdCheck)
            {
                _nextCrowdCheck = Time.time + CrowdCheckInterval;
                _crowdBoost = MaxCrowdBoost * Mathf.Clamp01(CountNearbyThreats() / (float)CrowdFullCount);
            }

            if (_camera == null || !_camera.isActiveAndEnabled)
            {
                _camera = Camera.main;
            }

            float cameraScale = 1f;
            if (_camera != null)
            {
                float distance = Vector3.Distance(_camera.transform.position, transform.position);
                cameraScale = Mathf.Clamp(distance / ReferenceCameraDistance, 1f, MaxCameraScale);
            }

            float target = _baseWidth * cameraScale * (1f + _crowdBoost);
            float next = Mathf.Lerp(_width, target, 1f - Mathf.Exp(-WidthResponse * Time.unscaledDeltaTime));
            if (Mathf.Abs(next - _width) < 0.0001f)
            {
                return;
            }

            _width = next;
            ApplyBlock();
        }

        // 활성 적 목록(CombatRegistry)을 직접 돈다 (물리 쿼리로 다시 찾지 않는다)
        private int CountNearbyThreats()
        {
            Vector3 center = transform.position;
            float radiusSqr = CrowdRadius * CrowdRadius;
            int count = 0;
            IReadOnlyList<ICompanionThreat> threats = CombatRegistry.Threats;
            for (int i = 0; i < threats.Count; i++)
            {
                ICompanionThreat threat = threats[i];
                Transform body = threat?.PingTransform;
                if (body == null || !threat.IsPingAlive)
                {
                    continue;
                }

                if ((body.position - center).sqrMagnitude <= radiusSqr)
                {
                    count++;
                }
            }

            return count;
        }

        private void ApplyBlock()
        {
            _block ??= new MaterialPropertyBlock();
            foreach ((Renderer renderer, Material[] _) in _renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                renderer.GetPropertyBlock(_block);
                _block.SetColor(ColorId, _color);
                _block.SetFloat(WidthId, _width);
                renderer.SetPropertyBlock(_block);
            }
        }

        private void Refresh()
        {
            Show(_material != null && PartyControl.Controlled != gameObject);
        }

        private void Show(bool show)
        {
            if (show == _shown)
            {
                return;
            }

            _shown = show;
            _block ??= new MaterialPropertyBlock();
            foreach ((Renderer renderer, Material[] original) in _renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                if (!show)
                {
                    renderer.sharedMaterials = original;
                    continue;
                }

                var materials = new Material[original.Length + 1];
                original.CopyTo(materials, 0);
                materials[original.Length] = _material;
                renderer.sharedMaterials = materials;
            }

            if (show)
            {
                ApplyBlock();
            }
        }
    }
}
