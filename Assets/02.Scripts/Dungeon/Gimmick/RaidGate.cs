using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 습격 방 출구 한 칸(4m)을 막는 창살 (11/26). 감옥 문·막힌 벽과 같은 창살 연출(GateBars)을 쓴다:
    /// 평소에는 꼭대기 선 위로 올라가 보이지 않고(충돌체·NavMeshObstacle 꺼짐), 습격이 시작되면 위에서 내려와 길을 막고,
    /// 끝나면 덜컹거린 뒤 다시 위로 올라가 길을 연다.
    /// 창살은 문틀 없는 창살 판(Gate_PanelBars, 바닥까지 턱 없음)이라 칸마다 이어 놓으면 한 줄로 이어진 창살로 보인다.
    /// 넓은 방 입구는 8~20m라 DungeonBuilder가 경계의 열린 칸마다 하나씩 놓고 RaidRoom이 한꺼번에 여닫는다.
    /// 처음부터 길을 막으면 안 되므로 NavMesh 굽기에서는 빠진다(NavMeshModifier, 프리팹에 둠). 소리는 RaidRoom이 방 단위로 한 번만 낸다.
    /// 시간·덜컹거림은 GimmickData(막힌 벽과 같은 값)에서 읽는다.
    /// </summary>
    public sealed class RaidGate : MonoBehaviour
    {
        [Tooltip("창살이 내려오고 올라가는 시간·덜컹거림 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("내려오고 올라갈 창살 판 (Gate_PanelBars 메시)")]
        [SerializeField] private Transform _bars;
        [Tooltip("닫혀 있는 동안 길을 막는 충돌체 (Environment 레이어)")]
        [SerializeField] private Collider _blocker;
        [Tooltip("닫혀 있는 동안 NavMesh를 막는 장애물 (carve)")]
        [SerializeField] private NavMeshObstacle _obstacle;

        private BarsLift _lift;
        private Vector3 _barsHome;
        private float _rise;
        private Coroutine _moving;

        /// <summary>닫혀 있거나 닫히는 중인지.</summary>
        public bool IsClosed { get; private set; }

        private void Awake()
        {
            _lift = new BarsLift(_bars);
            if (_data == null || !_lift.IsValid)
            {
                Debug.LogError($"[RaidGate] {name}: GimmickData 또는 읽을 수 있는 창살 메시가 없습니다.", this);
                enabled = false;
                return;
            }

            _barsHome = _bars.localPosition;
            _rise = _lift.Height;
            _lift.Set(_rise);
            _bars.gameObject.SetActive(false);
            SetBlocking(false);
        }

        /// <summary>위에서 내려와 길을 막는다. 막는 것은 바로 켠다 (내려오는 중에 빠져나가지 않게).</summary>
        public void Close()
        {
            if (!enabled)
            {
                return;
            }

            IsClosed = true;
            SetBlocking(true);
            _bars.gameObject.SetActive(true);
            Restart(CloseRoutine());
        }

        /// <summary>덜컹거린 뒤 위로 올라가 길을 연다. 지나갈 만큼 올라가면 막는 것을 끈다.</summary>
        public void Open()
        {
            if (!enabled)
            {
                return;
            }

            IsClosed = false;
            Restart(OpenRoutine());
        }

        private void Restart(IEnumerator routine)
        {
            if (_moving != null)
            {
                StopCoroutine(_moving);
                _bars.localPosition = _barsHome;
            }

            _moving = StartCoroutine(routine);
        }

        private IEnumerator CloseRoutine()
        {
            float seconds = Mathf.Max(0.01f, _data.WallOpenSeconds);
            float from = _rise;
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                // 떨어지듯 끝으로 갈수록 빨라진다
                float k = Mathf.Clamp01(t / seconds);
                SetRise(Mathf.Lerp(from, 0f, k * k));
                yield return null;
            }

            SetRise(0f);
            _moving = null;
        }

        private IEnumerator OpenRoutine()
        {
            float elapsed = 0f;
            while (elapsed < _data.GateRattleSeconds)
            {
                elapsed += Time.deltaTime;
                float rattle = _data.GateRattle;
                _bars.localPosition = _barsHome + new Vector3(Random.Range(-rattle, rattle), Random.Range(0f, rattle), 0f);
                yield return null;
            }

            _bars.localPosition = _barsHome;
            float seconds = Mathf.Max(0.01f, _data.WallOpenSeconds);
            float from = _rise;
            float height = _lift.Height;
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                SetRise(Mathf.Lerp(from, height, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / seconds))));
                if (_rise >= height * _data.GatePassRatio)
                {
                    SetBlocking(false);
                }

                yield return null;
            }

            SetRise(height);
            SetBlocking(false);
            _bars.gameObject.SetActive(false);
            _moving = null;
        }

        private void SetRise(float rise)
        {
            _rise = rise;
            _lift.Set(rise);
        }

        private void SetBlocking(bool on)
        {
            if (_blocker != null)
            {
                _blocker.enabled = on;
            }

            if (_obstacle != null)
            {
                _obstacle.enabled = on;
            }
        }
    }
}
