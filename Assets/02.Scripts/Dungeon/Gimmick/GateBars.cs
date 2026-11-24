using System;
using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 철창 벽의 창살만 바닥으로 내리는 연출. 막힌 벽(GimmickWall)과 감옥 문(Jail)이 같이 쓴다 (11/24 통일).
    /// 벽틀은 그대로 두고, 창살(Gate_Bars 메시, GateMeshSplitter가 나눔)만 잠깐 덜컹거린 뒤 바닥 아래로 내려간다.
    /// 내려갈 깊이는 창살 모델의 꼭대기 높이(바닥 기준)라서 다 내려가면 바닥에 완전히 가려진다.
    /// 그 깊이의 GatePassRatio만큼 내려가는 순간 onPassable을 한 번 부른다. 시간·덜컹거림은 GimmickData에서 읽는다.
    /// </summary>
    public static class GateBars
    {
        /// <param name="bars">내릴 창살. 부모의 원점 높이를 바닥으로 본다</param>
        /// <param name="sound">내려가기 시작할 때 낼 소리 이름표 (비우면 소리 없음)</param>
        /// <param name="unscaled">true면 실제 시간으로 움직인다 (게임이 느려진 연출 중에도 같은 빠르기)</param>
        public static IEnumerator Lower(Transform bars, GimmickData data, string sound, Action onPassable, bool unscaled)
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

            if (bars == null || data == null)
            {
                Pass();
                yield break;
            }

            float depth = DepthToHide(bars);
            Vector3 start = bars.localPosition;
            float elapsed = 0f;
            while (elapsed < data.GateRattleSeconds)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float rattle = data.GateRattle;
                bars.localPosition = start + new Vector3(UnityEngine.Random.Range(-rattle, rattle), UnityEngine.Random.Range(-rattle, 0f), 0f);
                yield return null;
            }

            if (!string.IsNullOrEmpty(sound))
            {
                SoundManager.Play(sound, bars.position);
            }

            elapsed = 0f;
            float seconds = data.WallOpenSeconds;
            while (elapsed < seconds)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float drop = Mathf.SmoothStep(0f, depth, Mathf.Clamp01(elapsed / seconds));
                bars.localPosition = start + Vector3.down * drop;
                if (drop >= depth * data.GatePassRatio)
                {
                    Pass();
                }

                yield return null;
            }

            // 다 내려간 창살은 바닥 아래에 숨어 있으니 꺼 둔다
            bars.localPosition = start + Vector3.down * depth;
            bars.gameObject.SetActive(false);
            Pass();
        }

        // 창살 꼭대기가 바닥(부모 원점 높이)보다 얼마나 위에 있는지 (부모 기준 거리)
        private static float DepthToHide(Transform bars)
        {
            if (!bars.TryGetComponent(out Renderer renderer))
            {
                return 0f;
            }

            Transform floor = bars.parent != null ? bars.parent : bars;
            float topWorld = renderer.bounds.max.y;
            float floorWorld = floor.position.y;
            float scale = Mathf.Max(floor.lossyScale.y, 0.0001f);
            return Mathf.Max(0f, (topWorld - floorWorld) / scale);
        }
    }
}
