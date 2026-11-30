using System;
using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 철창 문의 창살을 위로 끌어올리는 연출 (성문 창살처럼). 막힌 벽(GimmickWall)과 감옥 문(Jail)이 같이 쓴다.
    /// 문틀(wall_doorway)은 그대로 두고, 창살(Gate_DoorBars 메시, GateBarsBuilder가 만듦)만 잠깐 덜컹거린 뒤 올라간다 (11/25: 내리기 → 올리기).
    /// 창살이 문틀 꼭대기보다 위로 나가면 위에서 보는 카메라에 보이므로, 꼭대기 높이에서 잘라 낸다:
    /// 창살 조각이 모두 축에 맞춘 상자라서, 꼭짓점 높이를 꼭대기에서 멈추게만 하면 정확히 잘린 모양이 된다 (메시는 이 창살 전용 사본을 고친다).
    /// 올라갈 높이는 창살 꼭대기 높이(바닥 기준)라서 다 올라가면 창살 밑이 문 구멍 위쪽 벽 속으로 들어가 안 보인다.
    /// 그 높이의 GatePassRatio만큼 올라가는 순간 onPassable을 한 번 부른다. 시간·덜컹거림은 GimmickData에서 읽는다.
    /// </summary>
    public static class GateBars
    {
        // 잘린 면이 문틀 윗면과 겹쳐 깜빡이지 않도록 꼭대기보다 살짝 아래에서 자른다 (연출 값, m)
        private const float CutBelowTop = 0.02f;

        /// <param name="bars">올릴 창살. 부모(문틀)의 원점 높이를 바닥으로, 부모 렌더러 꼭대기를 자를 높이로 본다</param>
        /// <param name="sound">올라가기 시작할 때 낼 소리 이름표 (비우면 소리 없음)</param>
        /// <param name="unscaled">true면 실제 시간으로 움직인다 (게임이 느려진 연출 중에도 같은 빠르기)</param>
        /// <param name="cutTop">자를 높이 (창살 기준). NaN이면 부모(문틀) 렌더러 꼭대기. 문틀 없는 창살 판은 판 꼭대기를 넘긴다</param>
        public static IEnumerator Raise(Transform bars, GimmickData data, string sound, Action onPassable, bool unscaled,
            float cutTop = float.NaN)
        {
            bool passed = false;
            void Pass()
            {
                if (!passed)
                {
                    passed = true;
                    onPassable?.Invoke();
                }
            }

            if (bars == null || data == null || !bars.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
            {
                Pass();
                yield break;
            }

            float height = TopAboveFloor(bars);
            float cut = float.IsNaN(cutTop) ? CutHeightLocal(bars) : cutTop;
            Mesh mesh = filter.mesh;   // 이 창살 전용 사본
            Vector3[] original = mesh.vertices;
            var moved = new Vector3[original.Length];

            Vector3 start = bars.localPosition;
            float elapsed = 0f;
            while (elapsed < data.GateRattleSeconds)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float rattle = data.GateRattle;
                bars.localPosition = start + new Vector3(UnityEngine.Random.Range(-rattle, rattle), UnityEngine.Random.Range(0f, rattle), 0f);
                yield return null;
            }

            bars.localPosition = start;
            if (!string.IsNullOrEmpty(sound))
            {
                SoundManager.Play(sound, bars.position);
            }

            elapsed = 0f;
            float seconds = data.WallOpenSeconds;
            while (elapsed < seconds)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float rise = Mathf.SmoothStep(0f, height, Mathf.Clamp01(elapsed / seconds));
                Lift(mesh, original, moved, rise, cut);
                if (rise >= height * data.GatePassRatio)
                {
                    Pass();
                }

                yield return null;
            }

            // 다 올라간 창살은 문 구멍 위쪽 벽 속에 숨어 있으니 꺼 둔다
            Lift(mesh, original, moved, height, cut);
            bars.gameObject.SetActive(false);
            Pass();
        }

        /// <summary>창살 꼭대기 높이 (창살 메시 기준). 문틀 없는 창살 판을 이 높이에서 자르면 판 꼭대기 선으로 빨려 들어가 보인다.</summary>
        public static float MeshTop(Transform bars)
        {
            return bars != null && bars.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null
                ? filter.sharedMesh.bounds.max.y - CutBelowTop
                : float.PositiveInfinity;
        }

        // 꼭짓점을 rise만큼 올리고, 자를 높이를 넘는 꼭짓점은 그 높이에 멈춘다
        private static void Lift(Mesh mesh, Vector3[] original, Vector3[] moved, float rise, float cut)
        {
            for (int i = 0; i < original.Length; i++)
            {
                Vector3 v = original[i];
                v.y = Mathf.Min(v.y + rise, cut);
                moved[i] = v;
            }

            mesh.vertices = moved;
            mesh.RecalculateBounds();
        }

        // 창살 꼭대기가 바닥(부모 원점 높이)보다 얼마나 위에 있는지 (창살 기준 거리)
        private static float TopAboveFloor(Transform bars)
        {
            Transform floor = bars.parent != null ? bars.parent : bars;
            float top = bars.GetComponent<MeshFilter>().sharedMesh.bounds.max.y;
            float floorLocal = bars.InverseTransformPoint(floor.position).y;
            return Mathf.Max(0f, top - floorLocal);
        }

        // 문틀(부모 렌더러) 꼭대기 높이를 창살 기준으로. 문틀이 없으면 자르지 않는다
        private static float CutHeightLocal(Transform bars)
        {
            if (bars.parent == null || !bars.parent.TryGetComponent(out Renderer frame))
            {
                return float.PositiveInfinity;
            }

            Vector3 top = frame.bounds.center;
            top.y = frame.bounds.max.y;
            return bars.InverseTransformPoint(top).y - CutBelowTop;
        }
    }

    /// <summary>
    /// 창살을 여러 번 올리고 내리는 쪽(습격 방 출구 RaidGate)이 쓰는 꼭짓점 이동기 (11/26).
    /// 만들 때 원래 꼭짓점을 한 번 저장해 두고, Set(rise)로 그 위치에서 rise만큼 올린 모양을 만든다 (꼭대기 높이에서 잘림).
    /// rise = 0이면 다 내려와 닫힌 모양, rise = Height면 모두 꼭대기 선에 모여 보이지 않는다.
    /// </summary>
    public sealed class BarsLift
    {
        private readonly Mesh _mesh;
        private readonly Vector3[] _original;
        private readonly Vector3[] _moved;
        private readonly float _cut;

        /// <summary>다 올리는 데 필요한 높이 (창살 메시 기준).</summary>
        public float Height { get; }

        public bool IsValid => _mesh != null;

        public BarsLift(Transform bars)
        {
            if (bars == null || !bars.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
            {
                return;
            }

            _mesh = filter.mesh;   // 이 창살 전용 사본
            _original = _mesh.vertices;
            _moved = new Vector3[_original.Length];
            _cut = GateBars.MeshTop(bars);
            Height = Mathf.Max(0f, _cut - _mesh.bounds.min.y);
        }

        public void Set(float rise)
        {
            if (_mesh == null)
            {
                return;
            }

            for (int i = 0; i < _original.Length; i++)
            {
                Vector3 v = _original[i];
                v.y = Mathf.Min(v.y + rise, _cut);
                _moved[i] = v;
            }

            _mesh.vertices = _moved;
            _mesh.RecalculateBounds();
        }
    }
}
