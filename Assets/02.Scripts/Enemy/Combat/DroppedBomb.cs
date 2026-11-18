using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 폭탄병이 자폭하지 못하고 죽으면 머리 위 폭탄이 그 자리에 떨어져 심지가 다 타면 터진다.
    /// 폭탄병마다 하나를 처음 죽을 때 만들어 두고 다시 쓴다 (폭탄병 사망 연출 1.9초 > 심지 시간이라 겹치지 않는다).
    /// 폭탄병이 풀로 돌아가도 남아 있도록 씬 최상위에 둔다.
    /// </summary>
    public sealed class DroppedBomb : MonoBehaviour
    {
        // 심지 시간 중 이 비율이 지나면 경고 원을 진하게 깜빡인다 (FuseState와 같은 값)
        private const float LockedProgress = 0.6f;

        [Tooltip("머리 위에서 바닥까지 떨어지는 시간(초). 연출 값")]
        [SerializeField, Min(0.01f)] private float _dropSeconds = 0.3f;
        [Tooltip("떨어질 때 살짝 튀어 오르는 높이(m). 연출 값")]
        [SerializeField, Min(0f)] private float _dropHop = 0.4f;

        private TelegraphView _telegraph;
        private BomberFuseView _fuse;
        private GameObject _attacker;
        private Vector3 _from;
        private Vector3 _ground;
        private float _fuseSeconds;
        private float _radius;
        private float _damage;
        private LayerMask _targetMask;
        private GameObject _explosionVfx;
        private float _elapsed;
        private bool _armed;

        public bool IsArmed => _armed;

        private void Awake()
        {
            _telegraph = GetComponent<TelegraphView>();
            _fuse = GetComponent<BomberFuseView>();
        }

        /// <summary>from(머리 위 폭탄 자리)에서 ground(바닥)로 떨어뜨리고 심지를 붙인다. 이미 타고 있었으면 처음부터 다시.</summary>
        public void Drop(GameObject attacker, Vector3 from, Vector3 ground, float fuseSeconds, float radius, float damage,
                         LayerMask targetMask, GameObject explosionVfx)
        {
            _attacker = attacker;
            _from = from;
            _ground = ground;
            _fuseSeconds = Mathf.Max(0f, fuseSeconds);
            _radius = radius;
            _damage = damage;
            _targetMask = targetMask;
            _explosionVfx = explosionVfx;
            _elapsed = 0f;
            _armed = true;

            transform.SetPositionAndRotation(from, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            gameObject.SetActive(true);
            if (_fuse != null)
                _fuse.ResetView();
        }

        private void Update()
        {
            // 프리팹을 켠 채로 만들었거나 Drop 전에 켜졌으면 아무것도 하지 않는다
            if (!_armed)
                return;

            _elapsed += Time.deltaTime;
            MoveDrop();

            float progress = _fuseSeconds > 0f ? Mathf.Clamp01(_elapsed / _fuseSeconds) : 1f;
            if (_fuse != null)
                _fuse.SetBurn(progress);
            if (_telegraph != null)
                _telegraph.ShowCircle(_ground, _radius, progress, progress >= LockedProgress);

            if (_elapsed >= _fuseSeconds)
                Explode();
        }

        private void OnDisable()
        {
            if (_telegraph != null)
                _telegraph.Hide();
        }

        // 머리 위에서 바닥으로 포물선(가속 낙하 + 살짝 튀어 오름)
        private void MoveDrop()
        {
            float u = Mathf.Clamp01(_elapsed / _dropSeconds);
            var position = Vector3.Lerp(_from, _ground, u * u);
            position.y += _dropHop * 4f * u * (1f - u);
            transform.position = position;
        }

        private void Explode()
        {
            _armed = false;
            gameObject.SetActive(false);
            BomberBlast.Explode(_attacker, _ground, _radius, _damage, _targetMask, _explosionVfx);
            _attacker = null;
        }
    }
}
