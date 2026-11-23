using System;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 같은 Minion 프리팹이 무리로 나와도 다 똑같아 보이지 않게, 꺼낼 때마다 무기·방패·망토 조합 하나를 고른다.
    /// 모델(Animator가 붙은 자식)에 붙인다. 모델을 바꾼 Variant(폭탄병 등)에는 이 컴포넌트가 없다.
    /// 풀에서 꺼낼 때마다 다시 켜지므로(OnEnable) 같은 개체도 다음 등장에는 다른 모습이 된다.
    /// 판정·수치에는 영향이 없는 순수 연출이다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MinionLooks : MonoBehaviour
    {
        [Serializable]
        private struct Look
        {
            public string Name;
            [Tooltip("이 모습에서 켤 부품. _parts에 있는데 여기 없는 부품은 꺼진다")]
            public GameObject[] Show;
        }

        [Tooltip("모습마다 켜고 끌 부품 전부 (무기·방패·망토 등)")]
        [SerializeField] private GameObject[] _parts;

        [SerializeField] private Look[] _looks;

        [Tooltip("등장할 때 모델 크기를 이 범위에서 고른다 (키 차이 연출)")]
        [SerializeField] private Vector2 _scaleRange = new Vector2(0.94f, 1.06f);

        // 모든 Minion이 함께 돌려 쓰는 순번. 무작위로 고르면 같은 모습이 몰려 나올 수 있어 차례로 나눠 준다
        private static int _nextLook;

        private Vector3 _baseScale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _nextLook = UnityEngine.Random.Range(0, 1000);
        }

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        private void OnEnable()
        {
            if (_looks == null || _looks.Length == 0)
                return;

            int index = _nextLook % _looks.Length;
            _nextLook++;
            Apply(index);

            float scale = UnityEngine.Random.Range(_scaleRange.x, _scaleRange.y);
            transform.localScale = _baseScale * scale;
        }

        private void Apply(int index)
        {
            GameObject[] show = _looks[index].Show;
            foreach (GameObject part in _parts)
            {
                if (part == null)
                    continue;

                part.SetActive(show != null && Array.IndexOf(show, part) >= 0);
            }
        }
    }
}
