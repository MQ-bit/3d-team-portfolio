
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>구슬이 캐릭터 둘레를 수평으로 돈다. 구슬마다 시작 각도(_phase)를 다르게 주면 간격을 두고 같이 돈다.</summary>
    public class MageOrbitOrb : MonoBehaviour
    {
        [SerializeField] private Transform _center;
        [SerializeField] private float _radius = 1f;
        [SerializeField] private float _height = 1.7f;
        [SerializeField] private float _degreesPerSecond = 90f;
        [SerializeField] private float _phase;
        [SerializeField] private float _bobHeight = 0.05f;
        [SerializeField] private float _bobSpeed = 2f;

        private PlayerAnimator _owner;
        private readonly List<Renderer> _renderers = new();
        private readonly List<Renderer> _hidden = new();

        private void Awake()
        {
            _owner = GetComponentInParent<PlayerAnimator>();   // 날아가는 복제본은 부모가 없어 null이다
        }

        private void LateUpdate()
        {
            if (_center == null)
                return;

            // 쓰러진 동안에는 시체 위를 도는 구슬이 어색하므로 숨긴다. 스킬이 이 사이에 구슬을 다시 보이게 해도 매 프레임 다시 숨긴다
            if (_owner != null && _owner.IsDead)
            {
                HideWhileDead();
                return;
            }

            if (_hidden.Count > 0)
                RestoreHidden();

            float angle = (_phase + Time.time * _degreesPerSecond) * Mathf.Deg2Rad;
            var offset = new Vector3(Mathf.Cos(angle) * _radius, _height + Mathf.Sin(Time.time * _bobSpeed + _phase) * _bobHeight, Mathf.Sin(angle) * _radius);
            transform.position = _center.position + offset;
        }

        // 켜져 있던 렌더러만 끄고 기억해 둔다: 스킬로 날아가 있던 구슬(이미 꺼짐)을 되살아날 때 잘못 켜지 않게
        private void HideWhileDead()
        {
            GetComponentsInChildren(_renderers);
            foreach (Renderer target in _renderers)
            {
                if (!target.enabled)
                    continue;

                target.enabled = false;
                _hidden.Add(target);
            }
        }

        private void RestoreHidden()
        {
            foreach (Renderer target in _hidden)
            {
                if (target != null)
                    target.enabled = true;
            }

            _hidden.Clear();
        }
    }
}
