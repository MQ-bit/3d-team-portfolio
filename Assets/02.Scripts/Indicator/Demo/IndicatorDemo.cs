using System;
using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker.Indicators.Demo
{
    /// <summary>
    /// GroundIndicator 시연용 (Test_Indicator 씬, 문서 GIF 녹화). 게임 코드에서는 쓰지 않는다.
    /// 줄(Lane)마다 하나의 표시를 경고 → 고정 → 쉼 순서로 되풀이한다.
    /// OldView를 넣으면 같은 움직임을 기존 TelegraphView로 그려 새 표시와 나란히 비교한다.
    /// 적 경고의 크기·시간은 EnemyData에서 읽는다. 직업(플레이어 캐릭터)·기믹 줄의 크기·시간은 시연용 가안이다.
    /// </summary>
    public sealed class IndicatorDemo : MonoBehaviour
    {
        private enum Kind
        {
            BruteCharge,
            RoguePounce,
            MinionAttack,
            SkillCircle,
            SkillAim,
            GimmickBurst,
        }

        [Serializable]
        private class Lane
        {
            public Kind Kind;
            public Transform Actor;
            [Tooltip("넣으면 새 표시 대신 기존 TelegraphView로 그린다 (비교용)")]
            public TelegraphView OldView;
            public IndicatorStyle Style;
            [Tooltip("적 줄: 크기·시간을 읽을 데이터")]
            public EnemyData Data;
            [Tooltip("조준 중 좌우로 흔드는 각도(도)")]
            public float AimSwing = 35f;
            [Tooltip("가안 (시연용): 덮치기 착지 거리 / 스킬 반지름·길이 / 기믹 흩뿌림 반경(m)")]
            public float Distance = 5f;
            [Tooltip("가안 (시연용): 스킬·기믹 폭 또는 반지름(m)")]
            public float Size = 2.5f;
            [Tooltip("가안 (시연용): 스킬·기믹 경고 시간(초)")]
            public float Seconds = 1.2f;
            [Tooltip("시작 시점을 엇갈리게 (초)")]
            public float Offset;

            [NonSerialized] public GroundIndicator Indicator;
            [NonSerialized] public float BaseYaw;
            [NonSerialized] public float LockedYaw;
            [NonSerialized] public float NextBurst;
        }

        [SerializeField] private Lane[] _lanes = Array.Empty<Lane>();
        [Tooltip("한 번 끝나고 다음 경고까지 쉬는 시간(초)")]
        [SerializeField, Min(0f)] private float _restSeconds = 0.7f;
        [Tooltip("조준 흔들기 속도 (초당 왕복)")]
        [SerializeField, Min(0f)] private float _swingPerSecond = 0.6f;

        private float _time;

        private void Start()
        {
            foreach (Lane lane in _lanes)
            {
                if (lane.Actor != null)
                {
                    lane.BaseYaw = lane.Actor.eulerAngles.y;
                }
            }
        }

        private void Update()
        {
            _time += Time.deltaTime;
            foreach (Lane lane in _lanes)
            {
                if (lane.Actor != null)
                {
                    Tick(lane);
                }
            }
        }

        private void OnDisable()
        {
            foreach (Lane lane in _lanes)
            {
                GroundIndicator.Release(ref lane.Indicator);
                if (lane.OldView != null)
                {
                    lane.OldView.Hide();
                }
            }
        }

        private void Tick(Lane lane)
        {
            if (lane.Kind == Kind.GimmickBurst)
            {
                TickGimmick(lane);
                return;
            }

            GetTiming(lane, out float warning, out float lockAt);
            float cycle = warning + _restSeconds;
            float t = Mathf.Repeat(_time + lane.Offset, cycle);
            if (t >= warning)
            {
                Hide(lane);
                return;
            }

            bool locked = t >= lockAt;
            float swing = Mathf.Sin((_time + lane.Offset) * _swingPerSecond * 2f * Mathf.PI) * lane.AimSwing;
            if (!locked)
            {
                lane.LockedYaw = lane.BaseYaw + swing;
            }

            lane.Actor.rotation = Quaternion.Euler(0f, lane.LockedYaw, 0f);
            Vector3 origin = lane.Actor.position;
            Vector3 forward = lane.Actor.forward;
            float fill = warning > 0f ? t / warning : 1f;

            switch (lane.Kind)
            {
                case Kind.BruteCharge:
                    float width = lane.Data.ChargeWidth;
                    float length = lane.Data.SpecialRange;
                    if (lane.OldView != null)
                        lane.OldView.ShowRect(origin, forward, width, length, fill, locked);
                    else
                        Ensure(lane).Rect(origin, forward, width, length).SetFill(fill).SetLocked(locked);
                    break;

                case Kind.RoguePounce:
                    Vector3 landing = origin + forward * lane.Distance;
                    float radius = lane.Data.PounceCatchRadius;
                    if (lane.OldView != null)
                        lane.OldView.ShowCircle(landing, radius, fill, locked);
                    else
                        Ensure(lane).Circle(landing, radius).SetFill(fill).SetLocked(locked);
                    break;

                case Kind.MinionAttack:
                    Ensure(lane).Sector(origin, forward, lane.Data.AttackRange, lane.Data.AttackAngle).SetFill(fill).SetLocked(locked);
                    break;

                case Kind.SkillCircle:
                    Ensure(lane).Circle(origin, lane.Size).SetFill(fill).SetLocked(locked);
                    break;

                case Kind.SkillAim:
                    // 플레이어 조준: 차오르지 않고 범위만 따라다니다가 시전 순간 고정
                    Ensure(lane).Rect(origin, forward, lane.Size, lane.Distance).SetFill(locked ? 1f : 0f).SetLocked(locked);
                    break;
            }
        }

        private void GetTiming(Lane lane, out float warning, out float lockAt)
        {
            switch (lane.Kind)
            {
                case Kind.BruteCharge:
                    warning = lane.Data.SpecialWarning;
                    lockAt = lane.Data.ChargeAimLockSeconds;
                    break;
                case Kind.RoguePounce:
                    warning = lane.Data.SpecialWarning;
                    lockAt = lane.Data.PounceAimLockSeconds;
                    break;
                case Kind.MinionAttack:
                    warning = lane.Data.AttackWindup;
                    lockAt = warning;
                    break;
                case Kind.SkillAim:
                    warning = lane.Seconds;
                    lockAt = lane.Seconds * 0.7f;
                    break;
                default:
                    warning = lane.Seconds;
                    lockAt = lane.Seconds * 0.75f;
                    break;
            }
        }

        // 기믹: 주변 무작위 지점에 원을 띄우고 잊는다 (FillOver가 다 차면 스스로 반납)
        private void TickGimmick(Lane lane)
        {
            if (_time < lane.NextBurst)
            {
                return;
            }

            lane.NextBurst = _time + lane.Seconds * 0.45f;
            Vector2 offset = UnityEngine.Random.insideUnitCircle * lane.Distance;
            Vector3 point = lane.Actor.position + new Vector3(offset.x, 0f, offset.y);
            GroundIndicator.Get(lane.Style).Circle(point, lane.Size * UnityEngine.Random.Range(0.7f, 1.2f)).FillOver(lane.Seconds);
        }

        private static GroundIndicator Ensure(Lane lane)
        {
            if (lane.Indicator == null || !lane.Indicator.IsInUse)
            {
                lane.Indicator = GroundIndicator.Get(lane.Style, lane.Actor.gameObject);
            }

            return lane.Indicator;
        }

        private static void Hide(Lane lane)
        {
            GroundIndicator.Release(ref lane.Indicator);
            if (lane.OldView != null)
            {
                lane.OldView.Hide();
            }
        }
    }
}
