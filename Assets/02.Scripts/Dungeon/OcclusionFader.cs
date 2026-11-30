using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 카메라에 붙인다. 카메라에서 파티 전원(플레이어와 합류한 동료)까지 구를 쏴서 걸리는 FadeableWall(벽·기둥·잔해·감옥)을 반투명하게 한다.
    /// 쿼터뷰에서 카메라 쪽(남·서) 벽이 캐릭터를 가리는 문제를, 벽을 낮추지 않고 해결한다.
    /// 갇힌 동료는 아직 파티에 없어서 기준에 들지 않는다 (감옥 안이 보이는 것보다 감옥이 감옥으로 보이는 게 낫다).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class OcclusionFader : MonoBehaviour
    {
        private const int MaxHits = 32;

        [Tooltip("반투명용 재질 (KayKit 재질을 복사해 Surface Type을 Transparent로 바꾼 것)")]
        [SerializeField] private Material _fadeMaterial;
        [Tooltip("가장 투명할 때의 알파")]
        [SerializeField, Range(0f, 1f)] private float _fadedAlpha = 0.25f;
        [Tooltip("1초에 바뀌는 정도 (0→1)")]
        [SerializeField, Min(0.1f)] private float _fadeSpeed = 6f;
        [Tooltip("구 반지름 (m). 클수록 캐릭터 주변 벽까지 넓게 비친다")]
        [SerializeField, Min(0f)] private float _radius = 0.8f;
        [Tooltip("캐릭터 발에서 이 높이를 겨눈다")]
        [SerializeField] private float _targetHeight = 1f;

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        private readonly HashSet<FadeableWall> _occluding = new HashSet<FadeableWall>();
        private readonly HashSet<FadeableWall> _active = new HashSet<FadeableWall>();
        private readonly List<FadeableWall> _finished = new List<FadeableWall>();

        private void LateUpdate()
        {
            _occluding.Clear();
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object != null)
                {
                    FindOccluders(member.Object.transform.position + Vector3.up * _targetHeight);
                }
            }

            _finished.Clear();
            foreach (FadeableWall wall in _active)
            {
                if (wall == null)
                {
                    _finished.Add(wall);
                    continue;
                }

                wall.Tick(_occluding.Contains(wall), _fadeMaterial, _fadedAlpha, _fadeSpeed, Time.deltaTime);
                if (wall.Idle)
                {
                    _finished.Add(wall);
                }
            }

            foreach (FadeableWall wall in _finished)
            {
                _active.Remove(wall);
            }
        }

        private void FindOccluders(Vector3 target)
        {
            Vector3 origin = transform.position;
            Vector3 toTarget = target - origin;
            float distance = toTarget.magnitude - _radius;
            if (distance <= 0f)
            {
                return;
            }

            int count = Physics.SphereCastNonAlloc(origin, _radius, toTarget / toTarget.magnitude, _hits, distance, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                FadeableWall wall = _hits[i].collider.GetComponentInParent<FadeableWall>();
                if (wall != null)
                {
                    _occluding.Add(wall);
                    _active.Add(wall);
                }
            }
        }
    }
}
