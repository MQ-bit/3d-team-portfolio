using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: 피격·사망·부활 모션을 키로 바로 확인하게 하는 도구. 테스트 씬(Test_PlayerReaction)에 하나 둔다.
/// H 피격 / J 연속 피격(0.15초 간격 3번, 연속 피격 간격 제한 확인) / K 사망 / L 쓰러진 캐릭터 전원 부활 / T 슬로모션.
/// N 넘어짐, B 붙잡힘: 누를 때마다 켜고 끈다(켜면 쓰러져 누워 있고, 끄면 일어난다). 둘 다 꺼져야 일어난다.
/// 대상은 지금 조종 중인 캐릭터다. Tab으로 전환해 직업별로 확인한다. 화면에는 캐릭터마다 체력과 FullBody 레이어 상태를 보여 준다.
/// 정식 씬에는 두지 않는다.
/// </summary>
public class ReactionTestOverlay : MonoBehaviour
{
    // 확인용 피해량 (테스트 도구 값이라 게임 수치가 아니다)
    [SerializeField, Min(1f)] private float _hitDamage = 10f;
    [SerializeField, Min(0.01f)] private float _slowScale = 0.3f;

    private static readonly string[] StateNames =
    {
        "Empty", "HitA", "HitB", "Death", "DeathPose", "Revive", "KnockdownFall", "KnockdownLie", "KnockdownGetUp"
    };
    private static readonly Dictionary<int, string> StateByHash = BuildStateTable();

    private bool _slow;

    private static Dictionary<int, string> BuildStateTable()
    {
        var table = new Dictionary<int, string>();
        foreach (string name in StateNames)
        {
            table[Animator.StringToHash("FullBody." + name)] = name;
        }

        return table;
    }

    private void OnDisable()
    {
        Time.timeScale = 1f;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.hKey.wasPressedThisFrame)
        {
            Hit(PartyControl.Controlled);
        }

        if (keyboard.jKey.wasPressedThisFrame)
        {
            StartCoroutine(HitBurst(PartyControl.Controlled));
        }

        if (keyboard.kKey.wasPressedThisFrame)
        {
            Kill(PartyControl.Controlled);
        }

        if (keyboard.lKey.wasPressedThisFrame)
        {
            ReviveAll();
        }

        if (keyboard.nKey.wasPressedThisFrame)
        {
            ToggleStatus(PartyControl.Controlled, StatusType.Knockdown);
        }

        if (keyboard.bKey.wasPressedThisFrame)
        {
            ToggleStatus(PartyControl.Controlled, StatusType.Grabbed);
        }

        if (keyboard.tKey.wasPressedThisFrame)
        {
            _slow = !_slow;
            Time.timeScale = _slow ? _slowScale : 1f;
        }
    }

    private void Hit(GameObject target)
    {
        if (target == null || !target.TryGetComponent(out Health health))
        {
            return;
        }

        var info = new DamageInfo(_hitDamage, null, Team.Enemy, target.transform.position, DamageKind.Basic,
                                  SkillSlot.None, AttackIds.Next(), AttackIds.Next());
        health.TakeDamage(info);
    }

    private IEnumerator HitBurst(GameObject target)
    {
        for (int i = 0; i < 3; i++)
        {
            Hit(target);
            yield return new WaitForSeconds(0.15f);
        }
    }

    // 지속시간 0 = 풀 때까지 유지. 건 쪽(Source)이 없어서 자동으로 풀리지 않는다
    private static void ToggleStatus(GameObject target, StatusType type)
    {
        if (target == null || !target.TryGetComponent(out IStatusReceiver status))
        {
            return;
        }

        if (status.Has(type))
        {
            status.Remove(type);
        }
        else
        {
            status.Apply(new StatusEffect(type, 0f, 0f, null));
        }
    }

    private static void Kill(GameObject target)
    {
        if (target != null && target.TryGetComponent(out Health health))
        {
            health.Kill();
        }
    }

    private static void ReviveAll()
    {
        foreach (CharacterControl character in CharacterControl.All)
        {
            if (character.TryGetComponent(out Health health) && !health.IsAlive)
            {
                health.Revive(1f);
            }
        }
    }

    private void OnGUI()
    {
        GUI.skin.label.fontSize = 18;
        GUI.skin.label.fontStyle = FontStyle.Bold;

        GameObject controlled = PartyControl.Controlled;
        GUI.Label(new Rect(10, 150, 1400, 26),
            $"모션 확인 — 대상: {(controlled != null ? controlled.name : "없음")}   (Tab 캐릭터 전환 / H 피격 / J 연속 피격 / K 사망 / L 부활 / N 넘어짐 / B 붙잡힘 / T 슬로모션{(_slow ? " ON" : "")})");

        float y = 178f;
        foreach (CharacterControl character in CharacterControl.All)
        {
            string hp = "-";
            if (character.TryGetComponent(out Health health))
            {
                hp = $"{health.Current:F0}/{health.Max:F0}{(health.IsAlive ? string.Empty : " (쓰러짐)")}";
            }

            GUI.Label(new Rect(10, y, 1400, 26),
                $"{character.name,-12} {(character.Mode == ControlMode.Player ? "PLAYER" : "AI    ")}  체력 {hp}  FullBody: {CurrentState(character)}");
            y += 26f;
        }
    }

    private static string CurrentState(CharacterControl character)
    {
        Animator animator = character.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            return "-";
        }

        int layer = animator.GetLayerIndex("FullBody");
        if (layer < 0)
        {
            return "(레이어 없음)";
        }

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(layer);
        string current = StateByHash.TryGetValue(info.fullPathHash, out string name) ? name : "기타(회피 등)";
        if (animator.IsInTransition(layer))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(layer);
            current += " → " + (StateByHash.TryGetValue(next.fullPathHash, out string nextName) ? nextName : "기타");
        }

        return current;
    }
}
