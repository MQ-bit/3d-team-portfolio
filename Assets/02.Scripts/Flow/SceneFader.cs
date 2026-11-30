using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 씬 전환 연출 (11/23). 모든 화면 전환(직업 선택 → 오프닝 → 던전 → 엔딩 → 결과, 다시 하기)을 같은 검은 페이드로 잇는다.
    /// SceneFader.Load(이름)를 부르면 화면을 검게 가린 뒤 씬을 불러오고, 새 씬이 뜨면 다시 걷는다.
    /// 시간은 UIKit.Theme.FadeSeconds (실제 시간: 결과 화면처럼 시간이 멈춘 상태에서도 돈다).
    /// 씬을 고치지 않도록 처음 쓸 때 스스로 하나 만든다.
    /// </summary>
    public class SceneFader : MonoBehaviour
    {
        private const int SortingOrder = 1000;   // 모든 화면 위

        private static SceneFader _instance;
        private static bool _quitting;

        private CanvasGroup _group;
        private bool _loading;

        /// <summary>검게 가린 뒤 씬을 불러온다. 이미 넘어가는 중이면 무시한다.</summary>
        public static void Load(string sceneName)
        {
            if (_quitting)
            {
                return;
            }

            Instance.StartLoad(() => SceneManager.LoadScene(sceneName));
        }

        /// <summary>빌드 번호로 불러온다 (같은 씬 다시 하기).</summary>
        public static void Load(int buildIndex)
        {
            if (_quitting)
            {
                return;
            }

            Instance.StartLoad(() => SceneManager.LoadScene(buildIndex));
        }

        // 게임을 끄는 중(에디터 플레이 종료 포함)에는 새로 만들지 않는다. 플레이를 다시 시작하면 지운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        private static void OnQuitting() => _quitting = true;

        private static SceneFader Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject(nameof(SceneFader));
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<SceneFader>();
                }

                return _instance;
            }
        }

        private void Awake()
        {
            UIKit.CreateCanvas("FadeCanvas", transform, SortingOrder, out _group);
            Image black = UIKit.CreateImage("Black", _group.transform, null, Color.black);
            black.raycastTarget = true;   // 가려진 동안 클릭을 막는다
            UIKit.Stretch(black.rectTransform);
            SetAlpha(0f);
        }

        private void StartLoad(System.Action load)
        {
            if (_loading)
            {
                return;
            }

            StartCoroutine(Run(load));
        }

        private IEnumerator Run(System.Action load)
        {
            _loading = true;
            yield return Fade(0f, 1f);
            load();
            // 새 씬의 Awake·Start가 돈 뒤(한 프레임) 걷는다
            yield return null;
            yield return Fade(1f, 0f);
            _loading = false;
        }

        private IEnumerator Fade(float from, float to)
        {
            float seconds = UIKit.Theme.FadeSeconds;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetAlpha(Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }

            SetAlpha(to);
        }

        private void SetAlpha(float alpha)
        {
            _group.alpha = alpha;
            _group.blocksRaycasts = alpha > 0f;
        }
    }
}
