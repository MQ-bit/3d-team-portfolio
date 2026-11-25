using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 우클릭 중력장: 조준 지면 점에 반경 radius의 구 범위를 seconds 동안 둔다. 안에 있는 적에게 짧은 둔화를 계속 다시 걸고(나가면 곧 풀린다),
    /// 둔화가 걸린 동안만 감전 표시(ElectricShockBuff)를 붙인다. 바닥 연출은 MageGravityFieldVfx가 따로 맡는다.
    /// 둔화 면역은 받는 쪽(IStatusFilter)이 정하고, 면역이라 둔화가 안 걸린 적에게는 감전 표시도 붙이지 않는다.
    /// </summary>
    public sealed class MageGravityField : MonoBehaviour
    {
        // 둔화를 다시 거는 간격과, 범위를 나간 뒤 둔화가 남는 여유 (판정 여유값)
        private const float RefreshInterval = 0.15f;
        private const float LingerSeconds = 0.15f;

        private static readonly List<IDamageable> Found = new();

        private readonly Dictionary<IDamageable, ElectricShockBuff> _buffs = new();
        private readonly HashSet<IDamageable> _inside = new();
        private readonly List<IDamageable> _leaving = new();

        private GameObject _caster;
        private SkillData _skill;
        private ElectricShockBuff _buffPrefab;
        private float _radius;
        private float _speedMultiplier;
        private float _endTime;
        private float _nextRefresh;

        public static MageGravityField Spawn(GameObject caster, SkillData skill, Vector3 center, float radius, float seconds,
                                             float speedMultiplier, ElectricShockBuff buffPrefab)
        {
            if (seconds <= 0f || radius <= 0f)
                return null;

            MageGravityField field = new GameObject("Mage gravity field").AddComponent<MageGravityField>();
            field.transform.position = center;
            field._caster = caster;
            field._skill = skill;
            field._radius = radius;
            field._speedMultiplier = Mathf.Clamp01(speedMultiplier);
            field._buffPrefab = buffPrefab;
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
            _inside.Clear();
            SkillTargeting.FindEnemies(_caster, transform.position, _radius, Found);
            foreach (IDamageable target in Found)
            {
                if (!target.IsAlive || target is not Component component || !component.TryGetComponent(out IStatusReceiver receiver))
                    continue;
                receiver.Apply(new StatusEffect(StatusType.Slow, RefreshInterval + LingerSeconds, _speedMultiplier, _caster, _skill));
                if (!receiver.Has(StatusType.Slow))
                    continue;
                _inside.Add(target);
                if (!_buffs.TryGetValue(target, out ElectricShockBuff buff) || buff == null)
                {
                    buff = ElectricShockBuff.Attach(_buffPrefab, component);
                    if (buff == null) continue;
                    _buffs[target] = buff;
                }

                buff.Keep();
            }

            // 범위를 나갔거나 죽었거나 풀로 돌아간 적의 감전 표시를 끈다
            foreach (KeyValuePair<IDamageable, ElectricShockBuff> entry in _buffs)
            {
                if (!_inside.Contains(entry.Key))
                    _leaving.Add(entry.Key);
            }

            foreach (IDamageable target in _leaving)
            {
                Release(_buffs[target]);
                _buffs.Remove(target);
            }

            _leaving.Clear();
        }

        private static void Release(ElectricShockBuff buff)
        {
            if (buff == null) return;
            // 풀로 돌아가 꺼진 적에 붙어 있으면 Update가 돌지 않으니 바로 지운다
            if (!buff.isActiveAndEnabled) Destroy(buff.gameObject);
            else buff.Release();
        }

        private void OnDestroy()
        {
            foreach (ElectricShockBuff buff in _buffs.Values)
                Release(buff);
            _buffs.Clear();
        }
    }
}
