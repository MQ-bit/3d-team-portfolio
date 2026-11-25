using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 창살에 걸린 3D 자물쇠와 부서지는 연출 (11/23 JailLockBreakVfx 대체, 11/24 개선).
    /// - 감옥(Jail)이 켜질 때 창살을 바닥에 묶어 두는 사슬과 자물쇠를 단다 (11/25): 가로 창살에 감은 사슬과 문 앞 바닥 고리에서 올라온 사슬을
    ///   자물쇠(몸통·놋쇠 앞판·열쇠 구멍·고리)가 채우고 있다. 창살이 위로 올라가는 성문식이라 "자물쇠가 창살을 붙잡고 있다"가 보이게 한 것이다.
    /// - 감옥을 열면(Jail.Unlocking) 자물쇠가 점점 세게 덜컥거리며 몸통에 붉은 금이 달아오르다가 Jail.UnlockSeconds 직전에 터진다:
    ///   고리는 위로 튀어 돌며 날아가고, 몸통은 두 쪽으로 갈라져 떨어지고, 사슬이 풀려 떨어지고, 쇳조각·불티·먼지가 튀고 불빛이 번쩍인다.
    ///   그 순간 묶여 있던 창살이 올라간다. 바닥 고리는 박혀 있는 것이라 그대로 남는다.
    /// - 오프닝처럼 Jail이 없는 곳은 Create로 달고 Break로 터뜨린다 (직업 선택 무대는 Jail을 그대로 써서 같은 연출이 나온다).
    /// 모양은 기본 도형으로 코드에서 만든다 (에셋 없음, 충돌체 없음). 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class JailPadlock : MonoBehaviour
    {
        // ── 배치 (문틀 기준, 앞 = +Z. 창살을 못 읽었을 때의 기본 자리만 감옥 기준, 감옥 앞 = +X) ──
        private static readonly Vector3 JailLocalPosition = new Vector3(2.16f, 1.15f, 0f);   // 창살 메시를 못 읽었을 때만 쓰는 자리
        private const float HangBelowBar = 0.12f;      // 자물쇠 고리 꼭대기가 사슬을 감은 가로 창살 가운데보다 아래로 내려온 거리 (m)
        private const float LockOutward = 0.22f;       // 자물쇠가 창살 앞면에서 바깥(문틀 +Z)으로 떨어진 거리 (m)
        private const float LockFloorGap = 0.25f;      // 자물쇠 밑과 바닥 사이 최소 거리. 이만큼 안 남는 낮은 가로 창살에는 감지 않는다 (m)
        private const float RingOutward = 0.4f;        // 바닥 고리가 창살 앞면에서 바깥으로 떨어진 거리 (m)
        private const float RingSide = 0.32f;          // 바닥 고리가 가운데에서 옆(문틀 +X)으로 비켜 난 거리 (m)
        private const float LinkPitch = 0.075f;        // 사슬 고리 간격 (m)
        private const float ChainSag = 0.06f;          // 사슬이 처지는 정도 (길이 비율)
        private const float BodyWidth = 0.34f;
        private const float BodyHeight = 0.3f;
        private const float BodyDepth = 0.14f;
        private const float ShackleHeight = 0.16f;   // 몸통 위로 나온 고리 높이
        private const float JailLockScale = 1.45f;   // 멀리서도 보이게 실제보다 크게

        // ── 시간 (초) ──
        private const float JailBreakDelay = Jail.UnlockSeconds - 0.06f;
        private const float RattleRampSeconds = 0.4f;
        private const float FlyingSeconds = 1.2f;
        private const float Gravity = 9f;

        private static Material _iron;
        private static Material _brass;
        private static Material _crack;
        private static Material _spark;
        private static Material _dust;

        private Jail _jail;
        private readonly List<Transform> _links = new List<Transform>();
        private Transform _bodyLeft;
        private Transform _bodyRight;
        private Transform _shackle;
        private readonly List<Transform> _chips = new List<Transform>();
        private readonly List<Vector3> _chipVelocity = new List<Vector3>();
        private Renderer[] _cracks;
        private Light _flash;
        private ParticleSystem _sparks;
        private ParticleSystem _embers;
        private ParticleSystem _smoke;
        private MaterialPropertyBlock _block;
        private float _startAt = -1f;
        private float _breakDelay;
        private bool _burst;
        private float _burstAt;
        private Vector3 _leftVelocity;
        private Vector3 _rightVelocity;
        private Vector3 _shackleVelocity;
        private Vector3 _leftSpin;
        private Vector3 _rightSpin;
        private Vector3 _shackleSpin;
        private Vector3 _restPosition;
        private Quaternion _restRotation;

        /// <summary>
        /// 감옥에 사슬과 자물쇠를 단다 (Jail.Awake가 부른다). 이미 있으면 그대로 둔다.
        /// 창살 메시를 못 읽으면 감옥 기준 기본 자리에 자물쇠만 단다.
        /// </summary>
        public static void Attach(Jail jail, Transform bars)
        {
            if (jail == null || jail.GetComponentInChildren<JailPadlock>(true) != null)
            {
                return;
            }

            JailPadlock padlock = Attach(bars, JailLockScale);
            if (padlock == null)
            {
                padlock = Create(jail.transform, JailLocalPosition, Quaternion.Euler(0f, 90f, 0f), JailLockScale);
            }

            padlock._jail = jail;
        }

        /// <summary>
        /// 창살 문에 사슬과 자물쇠를 단다. 감옥(Jail)과 오프닝 감방이 같이 쓴다 (11/25 통일). 창살 메시를 못 읽으면 null.
        /// 자리는 창살 메시(Gate_DoorBars)에서 잰다: 자물쇠가 바닥에 닿지 않는 가장 낮은 가로 창살에 사슬을 감고,
        /// 그 바로 앞 아래에 자물쇠를 달고, 문 앞 바닥 고리에서 올라온 사슬과 잇는다. 창살 모양이 바뀌어도 따라간다.
        /// 문틀(창살의 부모) 기준으로 놓는다: 원점 높이가 바닥, +Z가 문 바깥(자물쇠가 보이는 쪽)이다.
        /// </summary>
        public static JailPadlock Attach(Transform bars, float scale)
        {
            if (!TryGetLayout(bars, scale, out Layout layout))
            {
                return null;
            }

            Transform frame = bars.parent;
            JailPadlock padlock = Create(frame, layout.LockCenter, Quaternion.identity, scale);
            Transform chain = new GameObject("PadlockChain").transform;
            chain.SetParent(frame, false);
            padlock.AddWrap(chain, layout.Bar, layout.BarHalfDepth);
            padlock.AddChain(chain, layout.Bar + Vector3.forward * layout.BarHalfDepth, layout.Hook);
            padlock.AddChain(chain, layout.Ring + Vector3.up * 0.07f, layout.Hook);
            AddFloorRing(chain, layout.Ring);
            return padlock;
        }

        /// <summary>Attach가 자물쇠를 달 자리 (월드). 오프닝 빌더가 열쇠가 날아와 부딪힐 곳을 정할 때 쓴다.</summary>
        public static bool TryGetLockPoint(Transform bars, float scale, out Vector3 world)
        {
            world = default;
            if (!TryGetLayout(bars, scale, out Layout layout))
            {
                return false;
            }

            world = bars.parent.TransformPoint(layout.LockCenter);
            return true;
        }

        // 문틀 기준 자리들: 사슬을 감을 가로 창살 가운데, 자물쇠 고리 꼭대기, 자물쇠 가운데, 바닥 고리
        private struct Layout
        {
            public Vector3 Bar;
            public float BarHalfDepth;
            public Vector3 Hook;
            public Vector3 LockCenter;
            public Vector3 Ring;
        }

        private static bool TryGetLayout(Transform bars, float scale, out Layout layout)
        {
            layout = default;
            float lockHeight = (BodyHeight + ShackleHeight) * scale;
            if (bars == null || bars.parent == null || !TryFindTieBar(bars, HangBelowBar + lockHeight + LockFloorGap, out Vector3 bar, out float halfDepth))
            {
                return false;
            }

            // 문틀 기준: 앞(문 바깥) = +Z, 옆 = +X
            layout.Bar = bar;
            layout.BarHalfDepth = halfDepth;
            layout.Hook = bar + Vector3.forward * (halfDepth + LockOutward) + Vector3.down * HangBelowBar;
            layout.LockCenter = layout.Hook + Vector3.down * ((BodyHeight * 0.5f + ShackleHeight) * scale);
            layout.Ring = new Vector3(bar.x + RingSide, 0f, bar.z + halfDepth + RingOutward);
            return true;
        }

        // 창살 메시에서 가로 창살 높이들을 찾아, 그 아래로 needBelow만큼 남는 가장 낮은 것의 가운데(문틀 기준)를 돌려준다.
        // 가로 창살은 문 폭 끝까지 이어져 있어서, 메시 좌우 끝에 있는 꼭짓점의 높이만 모으면 가로 창살 높이가 나온다
        private static bool TryFindTieBar(Transform bars, float needBelow, out Vector3 point, out float halfDepth)
        {
            point = default;
            halfDepth = 0f;
            if (!bars.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
            {
                return false;
            }

            Transform frame = bars.parent;
            Mesh mesh = filter.sharedMesh;
            Bounds bounds = mesh.bounds;
            var heights = new List<float>();
            foreach (Vector3 v in mesh.vertices)
            {
                if (Mathf.Abs(v.x - bounds.center.x) >= bounds.extents.x * 0.95f)
                {
                    heights.Add(v.y);
                }
            }

            heights.Sort();
            for (int start = 0; start < heights.Count;)
            {
                // 높이가 이어진 꼭짓점 묶음 하나 = 가로 창살 하나
                int end = start;
                while (end + 1 < heights.Count && heights[end + 1] - heights[end] < 0.05f)
                {
                    end++;
                }

                var local = new Vector3(bounds.center.x, (heights[start] + heights[end]) * 0.5f, bounds.center.z);
                Vector3 candidate = frame.InverseTransformPoint(bars.TransformPoint(local));
                if (candidate.y >= needBelow)
                {
                    point = candidate;
                    halfDepth = Mathf.Abs(frame.InverseTransformVector(bars.TransformVector(new Vector3(0f, 0f, bounds.extents.z))).z);
                    return true;
                }

                start = end + 1;
            }

            return false;
        }

        /// <summary>parent 아래에 자물쇠를 단다. 자물쇠 앞면(+Z)이 rotation 방향을 본다. 터뜨리려면 Break를 부른다.</summary>
        public static JailPadlock Create(Transform parent, Vector3 localPosition, Quaternion localRotation, float scale)
        {
            var go = new GameObject("Padlock");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = Vector3.one * scale;
            JailPadlock padlock = go.AddComponent<JailPadlock>();
            padlock.Build();
            return padlock;
        }

        /// <summary>덜컥거리기 시작해 delay초 뒤에 터진다 (이미 시작했으면 무시).</summary>
        public void Break(float delay)
        {
            if (_startAt >= 0f)
            {
                return;
            }

            _startAt = Time.unscaledTime;
            _breakDelay = Mathf.Max(0f, delay);
            _restPosition = transform.localPosition;
            _restRotation = transform.localRotation;
        }

        private void OnEnable()
        {
            Jail.Unlocking += OnUnlocking;
        }

        private void OnDisable()
        {
            Jail.Unlocking -= OnUnlocking;
        }

        private void OnUnlocking(Jail jail)
        {
            if (jail != null && jail == _jail)
            {
                Break(JailBreakDelay);
            }
        }

        private void Update()
        {
            if (_startAt < 0f)
            {
                return;
            }

            float t = Time.unscaledTime - _startAt;
            if (t < _breakDelay)
            {
                Rattle(t);
                return;
            }

            if (!_burst)
            {
                Burst();
            }

            Fly(Time.unscaledTime - _burstAt, Time.unscaledDeltaTime);
        }

        // 덜컥거림: 점점 세게 흔들리고, 금이 붉게 달아오른다
        private void Rattle(float t)
        {
            float strength = Mathf.Clamp01(t / RattleRampSeconds);
            float shake = (Mathf.Sin(t * 70f) * 14f + Mathf.Sin(t * 113f) * 5f) * strength;
            transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, shake);
            transform.localPosition = _restPosition + transform.parent.InverseTransformVector(Vector3.up) * (Mathf.Abs(Mathf.Sin(t * 35f)) * 0.03f * strength);

            float glow = _breakDelay > 0f ? Mathf.Clamp01(t / _breakDelay) : 1f;
            SetCrackGlow(glow * glow);
        }

        private void Burst()
        {
            _burst = true;
            _burstAt = Time.unscaledTime;
            Vector3 outward = transform.forward;
            Vector3 side = transform.right;

            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                piece.SetParent(null, true);
            }

            _leftVelocity = outward * 1.3f + Vector3.up * 1.8f - side * 1.1f;
            _rightVelocity = outward * 1.5f + Vector3.up * 1.4f + side * 1.2f;
            _shackleVelocity = outward * 0.8f + Vector3.up * 4.4f + side * 0.5f;
            _leftSpin = new Vector3(260f, 120f, -380f);
            _rightSpin = new Vector3(-220f, -160f, 420f);
            _shackleSpin = new Vector3(-400f, 600f, 180f);

            for (int i = 0; i < _chips.Count; i++)
            {
                _chips[i].SetParent(null, true);
                float angle = (i + 0.5f) / _chips.Count * Mathf.PI * 2f;
                _chipVelocity.Add(outward * Random.Range(1.5f, 2.8f) + (side * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)) * Random.Range(1.5f, 2.6f));
            }

            // 자물쇠가 풀리면 사슬도 풀려 떨어진다
            foreach (Transform link in _links)
            {
                if (link == null)
                {
                    continue;
                }

                link.SetParent(null, true);
                _chips.Add(link);
                _chipVelocity.Add(outward * Random.Range(0.2f, 0.9f) + side * Random.Range(-0.5f, 0.5f) + Vector3.up * Random.Range(0f, 1.2f));
            }

            SetCrackGlow(1f);
            _sparks.Play();
            _embers.Play();
            _smoke.Play();
            SoundManager.Play(SoundId.Gimmick_LockBreak, transform.position);

            float life = FlyingSeconds + 0.1f;
            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                Destroy(piece.gameObject, life);
            }

            foreach (Transform chip in _chips)
            {
                Destroy(chip.gameObject, life);
            }
        }

        // 날아가는 조각. 바닥 아래로 내려가기 전에 작아지며 사라진다
        private void Fly(float after, float dt)
        {
            Vector3 fall = Vector3.down * Gravity * dt;
            _leftVelocity += fall;
            _rightVelocity += fall;
            _shackleVelocity += fall;
            Move(_bodyLeft, _leftVelocity, _leftSpin, dt);
            Move(_bodyRight, _rightVelocity, _rightSpin, dt);
            Move(_shackle, _shackleVelocity, _shackleSpin, dt);
            for (int i = 0; i < _chips.Count; i++)
            {
                _chipVelocity[i] += fall;
                Move(_chips[i], _chipVelocity[i], new Vector3(500f, 300f, 200f), dt);
            }

            if (_flash != null)
            {
                _flash.intensity = Mathf.Max(0f, 9f * (1f - after / 0.3f));
            }

            // 갈라진 면의 금은 식어 간다
            SetCrackGlow(Mathf.Clamp01(1f - after / 0.5f));

            float shrink = Mathf.Clamp01(1f - (after - 0.6f) / 0.4f);
            foreach (Transform piece in new[] { _bodyLeft, _bodyRight, _shackle })
            {
                if (piece != null)
                {
                    piece.localScale = Vector3.one * transform.lossyScale.x * shrink;
                }
            }

            if (after > FlyingSeconds)
            {
                Destroy(gameObject);
            }
        }

        private static void Move(Transform piece, Vector3 velocity, Vector3 spin, float dt)
        {
            if (piece == null)
            {
                return;
            }

            piece.position += velocity * dt;
            piece.Rotate(spin * dt, Space.World);
        }

        private void SetCrackGlow(float amount)
        {
            if (_cracks == null)
            {
                return;
            }

            _block ??= new MaterialPropertyBlock();
            var color = Color.Lerp(new Color(0.08f, 0.05f, 0.04f), new Color(1f, 0.45f, 0.12f) * 4f, amount);
            foreach (Renderer crack in _cracks)
            {
                if (crack == null)
                {
                    continue;
                }

                crack.GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", color);
                _block.SetColor("_EmissionColor", color);
                crack.SetPropertyBlock(_block);
            }
        }

        // ── 사슬 ──

        // a에서 b까지 살짝 처진 사슬 (문틀 기준 좌표). 고리는 납작한 상자를 번갈아 90도 돌려 놓는다
        private void AddChain(Transform parent, Vector3 a, Vector3 b)
        {
            float length = Vector3.Distance(a, b);
            int count = Mathf.Max(2, Mathf.CeilToInt(length / LinkPitch));
            Vector3 sag = Vector3.down * (length * ChainSag);
            for (int i = 0; i < count; i++)
            {
                float t0 = (float)i / count;
                float t1 = (float)(i + 1) / count;
                Vector3 p0 = Vector3.Lerp(a, b, t0) + sag * (4f * t0 * (1f - t0));
                Vector3 p1 = Vector3.Lerp(a, b, t1) + sag * (4f * t1 * (1f - t1));
                AddLink(parent, (p0 + p1) * 0.5f, p1 - p0, i % 2 == 0 ? 0f : 90f);
            }
        }

        // 가로 창살을 한 바퀴 감은 사슬 (창살 둘레에 고리 네 개). 가로 창살은 문틀 기준 X로 뻗어 있다
        private void AddWrap(Transform parent, Vector3 barCenter, float barHalfDepth)
        {
            float radius = barHalfDepth + 0.03f;
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * 0.5f;
                Vector3 offset = new Vector3(0f, Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                var along = new Vector3(0f, Mathf.Cos(angle), -Mathf.Sin(angle));
                AddLink(parent, barCenter + offset, along * LinkPitch, i % 2 == 0 ? 0f : 90f);
            }
        }

        private void AddLink(Transform parent, Vector3 center, Vector3 along, float roll)
        {
            if (along.sqrMagnitude < 1e-6f)
            {
                return;
            }

            Quaternion rotation = Quaternion.LookRotation(along.normalized) * Quaternion.Euler(0f, 0f, roll);
            _links.Add(Part(PrimitiveType.Cube, parent, center, new Vector3(0.06f, 0.02f, LinkPitch * 1.25f), _iron, rotation).transform);
        }

        // 바닥에 박힌 쇠고리 (받침 + 기둥 둘 + 윗고리). 풀린 뒤에도 그대로 남는다
        private static void AddFloorRing(Transform parent, Vector3 floorPoint)
        {
            EnsureMaterials();
            float half = 0.06f;
            Part(PrimitiveType.Cube, parent, floorPoint + new Vector3(0f, 0.005f, 0f), new Vector3(0.2f, 0.01f, 0.12f), _iron);
            foreach (float x in new[] { -half, half })
            {
                Part(PrimitiveType.Cube, parent, floorPoint + new Vector3(x, 0.035f, 0f), new Vector3(0.03f, 0.06f, 0.03f), _iron);
            }

            Part(PrimitiveType.Cube, parent, floorPoint + new Vector3(0f, 0.07f, 0f), new Vector3(half * 2f + 0.03f, 0.025f, 0.03f), _iron);
        }

        // ── 모양 만들기 ──

        private void Build()
        {
            EnsureMaterials();

            // 몸통은 처음부터 좌우 두 쪽으로 만들어 두고, 터질 때 따로 날린다 (붙어 있을 때는 한 덩어리로 보인다)
            float half = BodyWidth * 0.5f;
            _bodyLeft = BodyHalf("BodyLeft", -half * 0.5f, half);
            _bodyRight = BodyHalf("BodyRight", half * 0.5f, half);

            // 열쇠 구멍 (오른쪽 조각에 붙는다)
            Part(PrimitiveType.Cylinder, _bodyRight, new Vector3(-half * 0.5f, 0.02f, BodyDepth * 0.5f + 0.018f), new Vector3(0.05f, 0.006f, 0.05f), _iron, Quaternion.Euler(90f, 0f, 0f));
            Part(PrimitiveType.Cube, _bodyRight, new Vector3(-half * 0.5f, -0.035f, BodyDepth * 0.5f + 0.018f), new Vector3(0.018f, 0.05f, 0.012f), _iron);

            // 금: 갈라질 자리를 따라 지그재그로 (처음엔 거의 안 보이다가 달아오른다)
            var cracks = new List<Renderer>();
            float front = BodyDepth * 0.5f + 0.02f;
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(0.01f, 0.08f, front), new Vector3(0.012f, 0.12f, 0.01f), _crack, Quaternion.Euler(0f, 0f, 12f)));
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(-0.012f, -0.05f, front), new Vector3(0.012f, 0.13f, 0.01f), _crack, Quaternion.Euler(0f, 0f, -15f)));
            cracks.Add(Part(PrimitiveType.Cube, transform, new Vector3(0.06f, 0.0f, front), new Vector3(0.07f, 0.01f, 0.01f), _crack, Quaternion.Euler(0f, 0f, 25f)));
            _cracks = cracks.ToArray();

            // 고리: 양쪽 기둥 + 위 아치 (원기둥 세 개)
            _shackle = new GameObject("Shackle").transform;
            _shackle.SetParent(transform, false);
            float legX = BodyWidth * 0.32f;
            float legHeight = ShackleHeight;
            foreach (float x in new[] { -legX, legX })
            {
                Part(PrimitiveType.Cylinder, _shackle, new Vector3(x, BodyHeight * 0.5f + legHeight * 0.5f, 0f), new Vector3(0.045f, legHeight * 0.5f, 0.045f), _iron);
            }

            Part(PrimitiveType.Cylinder, _shackle, new Vector3(0f, BodyHeight * 0.5f + legHeight, 0f), new Vector3(0.045f, legX, 0.045f), _iron, Quaternion.Euler(0f, 0f, 90f));

            // 터질 때 튀는 쇳조각 (안쪽에 숨겨 둔다)
            for (int i = 0; i < 5; i++)
            {
                Transform chip = new GameObject("Chip").transform;
                chip.SetParent(transform, false);
                chip.localPosition = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(-0.08f, 0.08f), 0f);
                Part(PrimitiveType.Cube, chip, Vector3.zero, Vector3.one * Random.Range(0.03f, 0.05f), i % 2 == 0 ? _iron : _brass);
                _chips.Add(chip);
            }

            _flash = new GameObject("Flash").AddComponent<Light>();
            _flash.transform.SetParent(transform, false);
            _flash.transform.localPosition = new Vector3(0f, 0f, 0.4f);
            _flash.type = LightType.Point;
            _flash.color = new Color(1f, 0.6f, 0.3f);
            _flash.range = 5f;
            _flash.intensity = 0f;
            _flash.shadows = LightShadows.None;

            _sparks = CreateSparks("Sparks", 45, new Vector2(3f, 7f), new Vector2(0.25f, 0.6f), 1.4f);
            _embers = CreateSparks("Embers", 14, new Vector2(0.6f, 1.6f), new Vector2(0.6f, 1.2f), 0.25f);
            _smoke = CreateSmoke();
            SetCrackGlow(0f);
        }

        // 몸통 반쪽: 쇠 몸통 + 놋쇠 앞판
        private Transform BodyHalf(string name, float centerX, float width)
        {
            Transform half = new GameObject(name).transform;
            half.SetParent(transform, false);
            half.localPosition = new Vector3(centerX, 0f, 0f);
            Part(PrimitiveType.Cube, half, Vector3.zero, new Vector3(width, BodyHeight, BodyDepth), _iron);
            Part(PrimitiveType.Cube, half, new Vector3(0f, 0f, BodyDepth * 0.5f + 0.005f), new Vector3(width * 0.8f, BodyHeight * 0.75f, 0.02f), _brass);
            return half;
        }

        private static Renderer Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Quaternion? rotation = null)
        {
            // 충돌체 없이 만든다 (길찾기 지도를 막지 않게, VisualPrimitive 참고)
            return VisualPrimitive.Create(type, parent, position, rotation ?? Quaternion.identity, scale, material);
        }

        private ParticleSystem CreateSparks(string name, short count, Vector2 speed, Vector2 lifetime, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.05f, 0.1f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.45f, 0.12f));
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.08f;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _spark;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1.5f;
            return ps;
        }

        private ParticleSystem CreateSmoke()
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startColor = new Color(0.55f, 0.5f, 0.45f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;
            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _dust;
            return ps;
        }

        // 머티리얼은 한 번만 만들어 모든 자물쇠가 같이 쓴다 (금의 밝기는 자물쇠마다 PropertyBlock으로 바꾼다)
        private static void EnsureMaterials()
        {
            if (_iron != null)
            {
                return;
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _iron = new Material(lit) { name = "PadlockIron", hideFlags = HideFlags.HideAndDontSave };
            _iron.SetColor("_BaseColor", new Color(0.2f, 0.19f, 0.19f));
            _iron.SetFloat("_Metallic", 0.8f);
            _iron.SetFloat("_Smoothness", 0.45f);
            _brass = new Material(lit) { name = "PadlockBrass", hideFlags = HideFlags.HideAndDontSave };
            _brass.SetColor("_BaseColor", new Color(0.55f, 0.4f, 0.16f));
            _brass.SetFloat("_Metallic", 0.9f);
            _brass.SetFloat("_Smoothness", 0.55f);
            _crack = new Material(lit) { name = "PadlockCrack", hideFlags = HideFlags.HideAndDontSave };
            _crack.EnableKeyword("_EMISSION");
            _crack.SetColor("_BaseColor", new Color(0.08f, 0.05f, 0.04f));
            _crack.SetColor("_EmissionColor", Color.black);

            var owned = new List<Object>();
            Texture2D dot = CutsceneUtility.SoftDot(owned);
            _spark = CutsceneUtility.ParticleMaterial(dot, true, owned);
            _dust = CutsceneUtility.ParticleMaterial(dot, false, owned);
        }
    }
}
