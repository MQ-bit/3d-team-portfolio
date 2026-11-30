using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 우클릭 중력장: 조준 지면 점에 반경 radius의 구 범위를 seconds 동안 둔다. 안에 있는 적에게 짧은 둔화를 계속 다시 건다(나가면 곧 풀린다).
    /// 둔화는 중력장 둔화 효과(StatusDef, 종류 Slow)로 걸고, 감전 표시는 그 효과의 유지 연출로 대상의 StatusVfxPresenter가 띄운다.
    /// 바닥 연출은 MageGravityFieldVfx가 따로 맡는다. 둔화 면역은 받는 쪽(IStatusFilter)이 정하고, 안 걸리면 감전 표시도 없다.
    /// </summary>
    public sealed class MageGravityField : MonoBehaviour
    {
        // 둔화를 다시 거는 간격과, 범위를 나간 뒤 둔화가 남는 여유 (판정 여유값)
        private const float RefreshInterval = 0.15f;
        private const float LingerSeconds = 0.15f;

        private static readonly List<IDamageable> Found = new();

        private GameObject _caster;
        private SkillData _skill;
        private StatusDef _slowStatus;
        private float _radius;
        private float _speedMultiplier;
        private float _endTime;
        private float _nextRefresh;

        /// <summary>slowStatus가 비어 있으면 연출 없는 기본 둔화(StatusType.Slow)로 건다.</summary>
        public static MageGravityField Spawn(GameObject caster, SkillData skill, Vector3 center, float radius, float seconds,
                                             float speedMultiplier, StatusDef slowStatus)
        {
            if (seconds <= 0f || radius <= 0f)
                return null;

            MageGravityField field = new GameObject("Mage gravity field").AddComponent<MageGravityField>();
            field.transform.position = center;
            field._caster = caster;
            field._skill = skill;
            field._radius = radius;
            field._speedMultiplier = Mathf.Clamp01(speedMultiplier);
            field._slowStatus = slowStatus;
            field._endTime = Time.time + seconds;
            field.Refresh();
            return field;
        }

        private void Update()
        {
            if (Time.time >= _endTime)
            {
                Destroy(gameObject);
                return;
            }

            if (Time.time >= _nextRefresh)
                Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.time + RefreshInterval;
            SkillTargeting.FindEnemies(_caster, transform.position, _radius, Found);
            float seconds = RefreshInterval + LingerSeconds;
            foreach (IDamageable target in Found)
            {
                if (!target.IsAlive || target is not Component component || !component.TryGetComponent(out IStatusReceiver receiver))
                    continue;
                receiver.Apply(_slowStatus != null
                    ? new StatusEffect(_slowStatus, seconds, _caster, _speedMultiplier, _skill)
                    : new StatusEffect(StatusType.Slow, seconds, _speedMultiplier, _caster, _skill));
            }
        }
    }
}
