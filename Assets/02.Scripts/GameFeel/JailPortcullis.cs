using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 문을 바닥까지 내려온 쇠창살(내리닫이 문)로 보이게 하고, 열 때 위로 끌어 올린다 (11/24).
    /// - 감옥 모델은 닫힘(벽+창살 창문 한 덩어리)과 열림(문틀) 두 개뿐이라, 처음부터 문틀을 보이고 그 안에 창살을 코드로 만들어 세운다.
    ///   문틀의 나무 문짝은 감춘다. 길막이(GateBlocker)·내비 장애물은 Jail이 그대로 맡는다.
    /// - Jail이 자물쇠가 터지는 순간 Raise를 부르면 덜컥 걸렸다가 위로 끌려 올라가 문 위 벽 속으로 들어간다. 실제 시간으로 움직인다.
    /// 모양은 기본 도형 (에셋 없음, 충돌체 없음). 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class JailPortcullis : MonoBehaviour
    {
        // ── 크기 (감옥 기준: 문틀 = x 2, 문 구멍 z -1~1, 높이 0~2.75) ──
        private const float GateX = 2f;
        private const float HalfWidth = 0.95f;
        private const float Height = 2.75f;
        private const int VerticalBars = 9;
        private const float BarThickness = 0.07f;
        private const float RiseHeight = 2.7f;     // 문 위 벽 속으로 들어갈 만큼

        // ── 시간 (초) ──
        private const float JoltSeconds = 0.12f;   // 처음에 덜컥 걸리는 시간
        private const float RiseSeconds = 0.9f;

        private static Material _iron;

        private Transform _bars;
        private bool _raised;

        /// <summary>감옥에 창살을 세운다 (Jail.Awake가 부른다). 닫힌 문 모델은 감추고 문틀을 보인다.</summary>
        public static JailPortcullis Attach(Jail jail, GameObject closedGate, GameObject openGate)
        {
            if (jail == null || openGate == null)
            {
                return null;
            }

            if (closedGate != null)
            {
                closedGate.SetActive(false);
            }

            openGate.SetActive(true);
            foreach (Transform child in openGate.transform)
            {
                child.gameObject.SetActive(false);   // 나무 문짝
            }

            var go = new GameObject("Portcullis");
            go.transform.SetParent(jail.transform, false);
            JailPortcullis portcullis = go.AddComponent<JailPortcullis>();
            portcullis.Build();
            return portcullis;
        }

        /// <summary>창살을 끌어 올린다 (소리 포함). 이미 올렸으면 무시.</summary>
        public void Raise()
        {
            if (_raised)
            {
                return;
            }

            _raised = true;
            SoundManager.Play(SoundId.Gimmick_JailBars, _bars.position);
            StartCoroutine(RaiseRoutine());
        }

        private IEnumerator RaiseRoutine()
        {
            Vector3 start = _bars.localPosition;
            float t = 0f;

            // 덜컥: 살짝 내려앉았다가 튄다
            while (t < JoltSeconds)
            {
                t += Time.unscaledDeltaTime;
                float k = t / JoltSeconds;
                _bars.localPosition = start + Vector3.up * (Mathf.Sin(k * Mathf.PI) * -0.04f);
                yield return null;
            }

            // 끌어 올림: 처음엔 힘겹게, 점점 빨라졌다가 끝에서 멈춘다. 사슬에 끌리듯 조금씩 흔들린다
            t = 0f;
            while (t < RiseSeconds)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / RiseSeconds);
                float eased = k * k * (3f - 2f * k);
                float wobble = Mathf.Sin(t * 40f) * 0.012f * (1f - k);
                _bars.localPosition = start + Vector3.up * (eased * RiseHeight) + Vector3.forward * wobble;
                yield return null;
            }

            _bars.localPosition = start + Vector3.up * RiseHeight;
            _bars.gameObject.SetActive(false);   // 벽 속에 들어간 뒤에는 그리지 않는다
        }

        private void Build()
        {
            EnsureMaterial();
            _bars = new GameObject("Bars").transform;
            _bars.SetParent(transform, false);
            _bars.localPosition = new Vector3(GateX, 0f, 0f);

            // 세로 창살 (아래 끝은 뾰족하게 보이도록 조금 길게)
            for (int i = 0; i < VerticalBars; i++)
            {
                float z = Mathf.Lerp(-HalfWidth, HalfWidth, i / (float)(VerticalBars - 1));
                Bar(new Vector3(0f, Height * 0.5f, z), new Vector3(BarThickness, Height * 0.5f, BarThickness), PrimitiveType.Cylinder);
                Bar(new Vector3(0f, 0.05f, z), new Vector3(BarThickness * 1.5f, 0.05f, BarThickness * 1.5f), PrimitiveType.Cube, 45f);
            }

            // 가로대 세 줄
            foreach (float y in new[] { 0.45f, 1.45f, 2.5f })
            {
                Bar(new Vector3(0f, y, 0f), new Vector3(BarThickness * 1.3f, BarThickness * 1.3f, HalfWidth * 2f + 0.1f), PrimitiveType.Cube);
            }
        }

        private void Bar(Vector3 position, Vector3 scale, PrimitiveType type, float yaw = 0f)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(_bars, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = _iron;
        }

        private static void EnsureMaterial()
        {
            if (_iron != null)
            {
                return;
            }

            _iron = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "PortcullisIron", hideFlags = HideFlags.HideAndDontSave };
            _iron.SetColor("_BaseColor", new Color(0.16f, 0.15f, 0.15f));
            _iron.SetFloat("_Metallic", 0.85f);
            _iron.SetFloat("_Smoothness", 0.4f);
        }
    }
}
