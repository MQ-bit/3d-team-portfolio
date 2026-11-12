using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 타격 파티클. HitFeedbackHub.Hit을 받아, 맞은 적의 몸 표면(공격자 쪽)에 파티클을 만든다.
/// 기본으로 평타·강공격에만 _defaultSpark를 쓰고, 스킬은 각자 이펙트가 있으므로 비워 둔다.
/// 직업·공격 종류별로 바꾸려면 _overrides에 넣는다. 프리팹을 비워 두면 그 조합은 파티클을 내지 않는다
/// (예: 쌍석궁 평타는 볼트가 이미 착탄 이펙트를 낸다).
/// 파티클 프리팹은 재생이 끝나면 스스로 사라져야 한다 (Stop Action = Destroy).
/// </summary>
public class HitSparkSpawner : MonoBehaviour
{
    // 공격자 가슴 높이. 이 점에서 가장 가까운 적 몸 표면에 파티클을 둔다
    private const float AttackerChestHeight = 1f;

    [Serializable]
    private struct Rule
    {
        public ClassType ClassType;
        public DamageKind Kind;
        [Tooltip("비워 두면 이 조합은 파티클을 내지 않는다")]
        public GameObject Prefab;
    }

    [Tooltip("평타·강공격 기본 파티클")]
    [SerializeField] private GameObject _defaultSpark;
    [Tooltip("직업·공격 종류별 예외 (스킬에 파티클을 넣을 때도 여기에 넣는다)")]
    [SerializeField] private Rule[] _overrides;

    private void OnEnable()
    {
        HitFeedbackHub.Hit += OnHit;
    }

    private void OnDisable()
    {
        HitFeedbackHub.Hit -= OnHit;
    }

    private void OnHit(HitReport report)
    {
        GameObject prefab = PickPrefab(report.Info);
        if (prefab == null || report.Target is not Component target)
        {
            return;
        }

        Vector3 attacker = report.Info.Attacker != null
            ? report.Info.Attacker.transform.position + Vector3.up * AttackerChestHeight
            : report.Info.HitPoint;
        Collider body = target.GetComponentInChildren<Collider>();
        Vector3 point = body != null ? body.ClosestPoint(attacker) : report.Info.HitPoint;
        Vector3 toAttacker = attacker - point;
        Quaternion rotation = toAttacker.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toAttacker) : Quaternion.identity;

        Instantiate(prefab, point, rotation);
    }

    private GameObject PickPrefab(in DamageInfo info)
    {
        if (TryFindClass(info.Attacker, out ClassType classType) && _overrides != null)
        {
            foreach (Rule rule in _overrides)
            {
                if (rule.ClassType == classType && rule.Kind == info.Kind)
                {
                    return rule.Prefab;
                }
            }
        }

        return info.Kind is DamageKind.Basic or DamageKind.Heavy ? _defaultSpark : null;
    }

    // 공격자의 직업은 Party에서 찾는다 (플레이어·동료가 등록돼 있다)
    private static bool TryFindClass(GameObject attacker, out ClassType classType)
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object == attacker)
            {
                classType = member.Class;
                return true;
            }
        }

        classType = default;
        return false;
    }
}
