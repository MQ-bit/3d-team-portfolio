using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 임시(프로토타입 발표용): 카메라를 바라보는 방향의 뒤로 빼서 더 넓게 보이게 한다.
    /// 기본으로 조금 빼 두고(넓게 보기), 합류한 동료 수만큼 더 빼고, 동료가 멀리 흩어져 있으면 화면에 담기도록 더 뺀다.
    /// 조종 캐릭터가 적에게 붙잡히면 반대로 앞으로 다가가 긴박하게 보여 주고, 풀리면 원래 거리로 돌아온다 (JU42, 11/25).
    /// 11/26 적에 따라 확대·축소 (송재현): 동료는 최대한 화면에 담고(_companionMaxDistance까지), 적은 다 담으려 하지 않고
    /// 둘레(_enemyRadius)에 많을수록 조금씩 뺀다. 가까운 적일수록, 특수 몬스터(브루트·로그·마법사)일수록 무게가 크다.
    /// 둘레에 적이 없으면(조용할 때) 조금 다가간다. 최종 거리는 _minDistance ~ _overallMaxDistance로 자른다.
    /// 어지럽지 않게 적 무게는 따로 천천히 따라가고(_enemySettleSeconds), 전체 거리도 천천히(_settleSeconds) 바뀐다.
    /// 적은 EnemyPool의 활성 목록을 직접 돈다 (물리 쿼리를 쓰지 않는다).
    /// 정식 카메라 연출은 카메라 담당 작업에서 대체하므로 모듈화하지 않았다. CameraMove는 고치지 않는다.
    /// CameraMove가 LateUpdate에서 위치를 잡은 뒤에 조종 캐릭터에서 카메라 쪽으로 빼고, 다음 프레임 Update에서 되돌려 둔다.
    /// 그래서 CameraMove의 따라가기 보간은 빼기 전 위치를 기준으로 계산된다 (빼는 거리가 프레임마다 쌓이지 않는다).
    /// 11/28 아래쪽 적 (송재현): 하단 HUD(스킬바·체력 구슬)에 가리는 화면 아래쪽에 가까운 적이 들어오면 잠시 카메라를 조금 더 빼서 넓게 보이고,
    /// BottomEnemyAlert를 켜 하단 HUD를 반투명하게 한다(UI_BottomHudFade). 판정은 빼기 전 카메라 위치(Update)에서 해서,
    /// 카메라가 빠지며 적이 화면 위로 올라가도 판정이 출렁이지 않는다. 마지막으로 본 뒤 _bottomHoldSeconds 동안 유지한다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PartyCameraPullback : MonoBehaviour
    {
        [Tooltip("연출 값. 동료가 없어도 항상 뒤로 빼는 거리 (m). 기본 시야를 넓힌다")]
        [SerializeField] private float _baseDistance = 0f;
        [Tooltip("연출 값. 첫 동료가 합류하면 더 뒤로 빼는 거리 (m)")]
        [SerializeField] private float _distancePerCompanion = 2f;
        [Tooltip("연출 값. 두 번째 동료부터 한 명당 더 빼는 거리 (m). 동료 2명일 때 너무 넓어지지 않게 작게 둔다")]
        [SerializeField] private float _distancePerExtraCompanion = 0.75f;
        [Tooltip("연출 값. 조종 캐릭터에서 가장 먼 동료까지 거리가 이보다 멀면 더 뺀다 (m)")]
        [SerializeField] private float _spreadFreeRadius = 6f;
        [Tooltip("연출 값. 위 거리를 넘은 1m마다 뒤로 빼는 거리 (m)")]
        [SerializeField] private float _distancePerSpread = 1.2f;
        [Tooltip("연출 값. 동료로 뒤로 빼는 거리 최대 (m). 동료는 최대한 담으므로 크게 둔다 (11/26)")]
        [SerializeField] private float _companionMaxDistance = 8f;
        [Tooltip("연출 값. 목표 거리까지 따라가는 데 걸리는 시간 (초). 클수록 천천히 바뀐다 (11/26: 어지럽지 않게 2초)")]
        [SerializeField] private float _settleSeconds = 2f;

        [Header("적에 따라 확대·축소 (11/26)")]
        [Tooltip("연출 값. 조종 캐릭터에서 이 거리(m) 안의 살아 있는 적만 센다")]
        [SerializeField] private float _enemyRadius = 12f;
        [Tooltip("연출 값. 미니언·폭탄병 한 마리 무게 (m). 바로 곁이면 이만큼, 둘레 끝이면 절반만 뺀다")]
        [SerializeField] private float _minionWeight = 0.2f;
        [Tooltip("연출 값. 특수 몬스터(브루트·로그·마법사) 한 마리 무게 (m)")]
        [SerializeField] private float _specialWeight = 0.8f;
        [Tooltip("연출 값. 적으로 빼는 거리 최대 (m). 적은 다 담으려 하지 않는다")]
        [SerializeField] private float _enemyMaxDistance = 3f;
        [Tooltip("연출 값. 적 무게가 바뀐 값을 따라가는 시간 (초). 적이 들락날락해도 카메라가 출렁이지 않게")]
        [SerializeField] private float _enemySettleSeconds = 1.5f;
        [Tooltip("연출 값. 둘레에 적이 하나도 없으면 이만큼 다가간다 (m)")]
        [SerializeField] private float _calmCloser = 1.5f;
        [Tooltip("연출 값. 최종 거리 최소 (m, 음수면 기본 자리보다 가까이). 11/28 -1.5 → -0.5: 가장 가까울 때도 조금 더 넓게")]
        [SerializeField] private float _minDistance = -0.5f;
        [Tooltip("연출 값. 최종 거리 최대 (m, 동료 + 적)")]
        [SerializeField] private float _overallMaxDistance = 10f;

        [Header("붙잡힘 (JU42)")]
        [Tooltip("연출 값. 조종 캐릭터가 붙잡히면 원래 거리보다 이만큼 앞으로 다가간다 (m). 풀리면 원래대로 돌아온다")]
        [SerializeField] private float _grabbedCloser = 5f;
        [Tooltip("연출 값. 붙잡혔을 때 다가가는 데 걸리는 시간 (초). 풀릴 때는 _settleSeconds로 돌아온다")]
        [SerializeField] private float _grabbedSmoothTime = 0.25f;

        [Header("아래쪽 적 (연출 값)")]
        [Tooltip("연출 값. 조종 캐릭터에서 이 거리(m) 안의 적만 본다")]
        [SerializeField] private float _bottomRadius = 14f;
        [Tooltip("연출 값. 화면 아래에서 이 높이(화면 비율 0~1)보다 아래에 있으면 하단 HUD에 가린 것으로 본다 (화면 밖 아래도 포함)")]
        [SerializeField] private float _bottomViewportY = 0.3f;
        [Tooltip("연출 값. 아래쪽 적이 있으면 카메라를 이만큼(m) 더 뺀다")]
        [SerializeField] private float _bottomExtraDistance = 1.8f;
        [Tooltip("연출 값. 마지막으로 아래쪽 적을 본 뒤 이 시간(초) 동안 넓게 보기·HUD 반투명을 유지한다")]
        [SerializeField] private float _bottomHoldSeconds = 1.5f;
        [Tooltip("연출 값. 아래쪽 적 때문에 빼고 돌아오는 빠르기 (초)")]
        [SerializeField] private float _bottomSettleSeconds = 0.4f;

        /// <summary>화면 아래쪽(하단 HUD 자리)에 가까운 적이 있는지. 하단 HUD가 읽고 반투명해진다 (UI_BottomHudFade).</summary>
        public static bool BottomEnemyAlert { get; private set; }

        private Camera _camera;
        private float _bottomUntil = float.NegativeInfinity;
        private float _bottomTerm;
        private float _current;
        private GameObject _statusOwner;
        private IStatusReceiver _status;
        private float _velocity;
        private Vector3 _applied;
        private BoneBreaker.Enemy.EnemyPool _pool;
        private float _enemyTerm;

        private void Start()
        {
            _current = _baseDistance;
            _camera = GetComponentInChildren<Camera>();
            if (_camera == null)
                _camera = Camera.main;
        }

        private void Update()
        {
            // 지난 프레임에 뺀 만큼 되돌려 CameraMove가 원래 위치에서 보간하게 한다
            transform.position -= _applied;
            _applied = Vector3.zero;
            // 빼기 전 위치에서 아래쪽 적을 본다
            if (EnemyAtBottom())
                _bottomUntil = Time.time + _bottomHoldSeconds;
            BottomEnemyAlert = Time.time < _bottomUntil;
        }

        private void LateUpdate()
        {
            bool grabbed = ControlledGrabbed();
            float target = grabbed ? -_grabbedCloser : TargetDistance();
            _current = Mathf.SmoothDamp(_current, target, ref _velocity, grabbed ? _grabbedSmoothTime : _settleSeconds);
            // 아래쪽 적은 따로 빠르게 따라간다 (붙잡혔을 때는 다가가는 연출이 우선)
            float bottom = BottomEnemyAlert && !grabbed ? _bottomExtraDistance : 0f;
            _bottomTerm = Mathf.Lerp(_bottomTerm, bottom, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, _bottomSettleSeconds)));
            _applied = AwayFromFocus() * (_current + _bottomTerm);
            transform.position += _applied;
        }

        private void OnDisable()
        {
            transform.position -= _applied;
            _applied = Vector3.zero;
            BottomEnemyAlert = false;
            _bottomUntil = float.NegativeInfinity;
        }

        // 조종 캐릭터 가까이의 살아 있는 적 중 화면 아래쪽(하단 HUD 자리 또는 그 아래 화면 밖)에 있는 적이 있는지.
        // 적은 EnemyPool 활성 목록을 직접 돈다 (물리 쿼리 없음)
        private bool EnemyAtBottom()
        {
            GameObject controlled = PartyControl.Controlled;
            if (_camera == null || controlled == null || !FindPool())
                return false;

            Vector3 center = controlled.transform.position;
            float radiusSqr = _bottomRadius * _bottomRadius;
            System.Collections.Generic.IReadOnlyList<BoneBreaker.Enemy.EnemyController> active = _pool.Active;
            for (int i = 0; i < active.Count; i++)
            {
                BoneBreaker.Enemy.EnemyController enemy = active[i];
                if (enemy == null || !enemy.Health.IsAlive)
                    continue;

                Vector3 position = enemy.transform.position;
                Vector3 offset = position - center;
                offset.y = 0f;
                if (offset.sqrMagnitude > radiusSqr)
                    continue;

                Vector3 viewport = _camera.WorldToViewportPoint(position);
                if (viewport.z > 0f && viewport.x > -0.1f && viewport.x < 1.1f && viewport.y < _bottomViewportY)
                    return true;
            }

            return false;
        }

        private bool FindPool()
        {
            if (_pool == null)
                _pool = FindFirstObjectByType<BoneBreaker.Enemy.EnemyPool>();   // 없을 때만 찾는다 (판마다 한 번)
            return _pool != null;
        }

        // 조종 캐릭터에서 카메라 쪽 방향. 이 선을 따라 움직이면 캐릭터가 화면에서 같은 자리에 머문다
        // (카메라가 보는 방향은 캐릭터를 정확히 지나지 않아서, 보는 방향으로 다가가면 캐릭터가 화면 아래로 밀린다)
        private Vector3 AwayFromFocus()
        {
            GameObject controlled = PartyControl.Controlled;
            if (controlled == null)
                return -transform.forward;

            Vector3 away = transform.position - controlled.transform.position;
            return away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
        }

        // 조종 중인 캐릭터가 적에게 붙잡혀 있는가 (조종 캐릭터가 바뀔 때만 상태 수신기를 다시 찾는다)
        private bool ControlledGrabbed()
        {
            GameObject controlled = PartyControl.Controlled;
            if (controlled != _statusOwner)
            {
                _statusOwner = controlled;
                _status = controlled != null ? controlled.GetComponent<IStatusReceiver>() : null;
            }

            return _status != null && _status.Has(StatusType.Grabbed);
        }

        private float TargetDistance()
        {
            GameObject controlled = PartyControl.Controlled;
            Vector3 center = controlled != null ? controlled.transform.position : Vector3.zero;
            int count = 0;
            float farthest = 0f;

            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null)
                    continue;

                if (!member.IsPlayer)
                    count++;

                // 퍼진 정도는 조종 중인 캐릭터 기준으로 나머지 파티원(플레이어 몸 포함)까지 잰다
                if (controlled == null || member.Object == controlled)
                    continue;

                Vector3 offset = member.Object.transform.position - center;
                offset.y = 0f;
                farthest = Mathf.Max(farthest, offset.magnitude);
            }

            float spread = Mathf.Max(0f, farthest - _spreadFreeRadius) * _distancePerSpread;
            float companions = count > 0 ? _distancePerCompanion + (count - 1) * _distancePerExtraCompanion : 0f;
            float party = Mathf.Min(_baseDistance + companions + spread, _companionMaxDistance);
            // 적 무게는 따로 천천히 따라간다 (한두 마리가 둘레를 들락날락해도 출렁이지 않게)
            float enemy = EnemyDistance(center);
            _enemyTerm = Mathf.Lerp(_enemyTerm, enemy, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, _enemySettleSeconds)));
            return Mathf.Clamp(party + _enemyTerm, _minDistance, _overallMaxDistance);
        }

        // 둘레 적이 많을수록 더 뺀다 (가까울수록·특수 몬스터일수록 무겁게). 하나도 없으면 다가간다
        private float EnemyDistance(Vector3 center)
        {
            if (!FindPool())
                return 0f;

            int count = 0;
            float weight = 0f;
            float radiusSqr = _enemyRadius * _enemyRadius;
            System.Collections.Generic.IReadOnlyList<BoneBreaker.Enemy.EnemyController> active = _pool.Active;
            for (int i = 0; i < active.Count; i++)
            {
                BoneBreaker.Enemy.EnemyController enemy = active[i];
                if (enemy == null || !enemy.Health.IsAlive)
                    continue;

                Vector3 offset = enemy.transform.position - center;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                if (sqr > radiusSqr)
                    continue;

                count++;
                bool special = enemy.Type != EnemyType.Minion && enemy.Type != EnemyType.Bomber;
                float near = 1f - 0.5f * Mathf.Sqrt(sqr) / Mathf.Max(0.01f, _enemyRadius);
                weight += (special ? _specialWeight : _minionWeight) * near;
            }

            if (count == 0)
                return -_calmCloser;

            return Mathf.Min(weight, _enemyMaxDistance);
        }
    }
}
