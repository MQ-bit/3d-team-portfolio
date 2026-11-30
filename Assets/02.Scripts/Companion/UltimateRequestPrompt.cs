using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 동료 궁극기 요청 안내 (11/23). 동료가 "지금이야!"라고 요청하면(CompanionUltimateHint) 그 동료 머리 위에
    /// 숫자 키 모양 [1]과 "궁극기"를 금색으로 띄워 무엇을 누르면 되는지 바로 알게 한다. 숨 쉬듯 커졌다 작아진다.
    /// 그 동료에게 지시하거나(GameEvents.CommandIssued) 요청 시간이 지나면 사라진다.
    /// 씬을 고치지 않도록 처음 쓸 때 스스로 하나 만든다. 크기·높이·시간은 연출 값이다.
    /// </summary>
    public class UltimateRequestPrompt : MonoBehaviour
    {
        private const int SortingOrder = 30;
        private const float HeadHeight = 3.4f;   // 말풍선 위에 뜨게
        private const float KeySize = 46f;
        private const float PulseSpeed = 6f;

        private static UltimateRequestPrompt _instance;

        private readonly List<Entry> _entries = new List<Entry>();
        private RectTransform _root;
        private Camera _camera;

        private sealed class Entry
        {
            public Transform Target;
            public ClassType Class;
            public float Until;
            public RectTransform Rect;
            public Text Key;
        }

        // 11/30 소리: 궁극기 요청 말풍선(급한 말)과 이 안내가 같은 프레임에 뜨므로, 말풍선 소리 쪽이 안내 종과 겹치지 않게 확인한다
        private static Transform _lastShownTarget;
        private static int _lastShownFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetShownStatics()
        {
            _lastShownTarget = null;
            _lastShownFrame = -1;
        }

        /// <summary>이번(또는 바로 전) 프레임에 target 머리 위에 궁극기 요청 안내를 띄웠는지. 말풍선 소리는 프레임 끝에 처리하므로 한 프레임 여유를 둔다.</summary>
        public static bool WasShownThisFrame(Transform target)
        {
            return target != null && _lastShownTarget == target && Time.frameCount - _lastShownFrame <= 1;
        }

        /// <summary>target 머리 위에 key 안내를 seconds 동안 띄운다. 같은 동료면 새로 갱신한다.</summary>
        public static void Show(Transform target, ClassType classType, int key, float seconds)
        {
            if (target == null)
            {
                return;
            }

            if (_instance == null)
            {
                var go = new GameObject(nameof(UltimateRequestPrompt));
                _instance = go.AddComponent<UltimateRequestPrompt>();
            }

            _instance.Add(target, classType, key, seconds);
            _lastShownTarget = target;
            _lastShownFrame = Time.frameCount;
            // 11/30: 지금 숫자 키로 궁극기를 지시하라는 신호
            SoundManager.Play(SoundId.UI_UltRequest);
        }

        private void Awake()
        {
            Canvas canvas = UIKit.CreateCanvas("UltimateRequestCanvas", transform, SortingOrder, out CanvasGroup group);
            group.blocksRaycasts = false;
            group.interactable = false;
            _root = (RectTransform)canvas.transform;
            GameEvents.CommandIssued += OnCommandIssued;
        }

        private void OnDestroy()
        {
            GameEvents.CommandIssued -= OnCommandIssued;
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void OnCommandIssued(ClassType classType)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Class == classType)
                {
                    entry.Until = 0f;
                }
            }
        }

        private void Add(Transform target, ClassType classType, int key, float seconds)
        {
            Entry entry = _entries.Find(e => e.Target == target);
            if (entry == null)
            {
                entry = Build(target, classType);
                _entries.Add(entry);
            }

            entry.Key.text = key.ToString();
            entry.Until = Time.unscaledTime + seconds;
        }

        private void LateUpdate()
        {
            if (_camera == null || !_camera.isActiveAndEnabled)
            {
                _camera = Camera.main;
            }

            float now = Time.unscaledTime;
            float pulse = 1f + 0.08f * Mathf.Sin(now * PulseSpeed);
            foreach (Entry entry in _entries)
            {
                bool show = entry.Target != null && entry.Target.gameObject.activeInHierarchy && now < entry.Until && _camera != null;
                Vector3 screen = show ? _camera.WorldToScreenPoint(entry.Target.position + Vector3.up * HeadHeight) : Vector3.zero;
                show &= screen.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen, null, out Vector2 local)
                        && Place(entry, local);
                if (entry.Rect.gameObject.activeSelf != show)
                {
                    entry.Rect.gameObject.SetActive(show);
                }

                if (show)
                {
                    entry.Rect.localScale = Vector3.one * pulse;
                }
            }
        }

        private static bool Place(Entry entry, Vector2 local)
        {
            entry.Rect.anchoredPosition = local;
            return true;
        }

        // [키] 궁극기 — 키 모양 판 + 글자
        private Entry Build(Transform target, ClassType classType)
        {
            UIThemeData theme = UIKit.Theme;
            var rootObject = new GameObject("Request_" + classType, typeof(RectTransform));
            var rect = (RectTransform)rootObject.transform;
            rect.SetParent(_root, false);
            rect.sizeDelta = new Vector2(170f, KeySize);

            Image glow = UIKit.CreateImage("Glow", rect, UIKit.SoftGlow, new Color(theme.Accent.r, theme.Accent.g, theme.Accent.b, 0.35f));
            glow.rectTransform.sizeDelta = new Vector2(220f, 110f);

            Image cap = UIKit.CreateImage("KeyCap", rect, theme.Panel, new Color(0.08f, 0.07f, 0.09f, 0.95f));
            UIKit.Place(cap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-50f, 0f), new Vector2(KeySize, KeySize));
            Image capFrame = UIKit.CreateImage("KeyFrame", cap.rectTransform, theme.Frame, theme.Accent);
            UIKit.Stretch(capFrame.rectTransform, -4f);
            Text key = UIKit.CreateText("Key", cap.rectTransform, "1", 30, theme.Accent, FontStyle.Bold);
            UIKit.Stretch(key.rectTransform);

            Text label = UIKit.CreateText("Label", rect, "궁극기!", 30, theme.Accent, FontStyle.Bold);
            label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            UIKit.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(28f, 0f), new Vector2(120f, KeySize));

            rootObject.SetActive(false);
            return new Entry { Target = target, Class = classType, Rect = rect, Key = key };
        }
    }
}
