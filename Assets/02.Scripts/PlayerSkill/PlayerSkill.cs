using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Q·E·R 스킬 발동 (ISkillCaster). PlayerInput(Invoke Unity Events)의 SkillQ/SkillE/SkillR 액션을 OnSkillQ/E/R에 연결한다.
/// 여기서는 해금·쿨타임 확인과 쿨타임 시작만 하고, 실제 동작은 슬롯에 연결한 SkillBehaviour가 한다.
/// </summary>
[RequireComponent(typeof(SkillCooldowns), typeof(PlayerAim))]
public class PlayerSkill : MonoBehaviour, ISkillCaster
{
    // 동료는 0.8, 플레이어는 1 (SkillCastContext.DamageScale)
    private const float PlayerDamageScale = 1f;

    [SerializeField] private SkillBehaviour _skillQ;
    [SerializeField] private SkillBehaviour _skillE;
    [SerializeField] private SkillBehaviour _skillR;

    private SkillCooldowns _cooldowns;
    private PlayerAim _aim;
    private ISkillBook _skillBook;
    private ITraitRunner _traitRunner;
    private PlayerAnimator _animator;

    private void Awake()
    {
        _cooldowns = GetComponent<SkillCooldowns>();
        _aim = GetComponent<PlayerAim>();
        _skillBook = GetComponent<ISkillBook>();
        _traitRunner = GetComponent<ITraitRunner>();
        _animator = GetComponent<PlayerAnimator>();
        FillEmptySlots();
    }

    private void Start()
    {
        RegisterCooldown(SkillSlot.Q, _skillQ);
        RegisterCooldown(SkillSlot.E, _skillE);
        RegisterCooldown(SkillSlot.R, _skillR);
    }

    public void OnSkillQ(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            TryCast(SkillSlot.Q, _aim.AimPoint);
        }
    }

    public void OnSkillE(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            TryCast(SkillSlot.E, _aim.AimPoint);
        }
    }

    public void OnSkillR(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            TryCast(SkillSlot.R, _aim.AimPoint);
        }
    }

    public bool CanCast(SkillSlot slot)
    {
        SkillBehaviour skill = GetSkill(slot);
        if (skill == null || skill.Data == null)
        {
            return false;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(slot))
        {
            return false;
        }

        // 회피 중에는 PlaySkill이 모션을 무시하므로 시전 자체를 막는다 (쿨타임도 쓰지 않는다)
        if (IsAnySkillCasting() || (_animator != null && _animator.IsDodging))
        {
            return false;
        }

        return _cooldowns.GetCharges(slot) > 0 && skill.CanExecute;
    }

    public bool TryCast(SkillSlot slot, Vector3 aimPoint)
    {
        SkillBehaviour skill = GetSkill(slot);
        if (skill != null && skill.IsChanneling)
        {
            skill.Recast(aimPoint);
            return true;
        }

        if (!CanCast(slot))
        {
            return false;
        }

        int rank = _skillBook != null ? _skillBook.GetRank(slot) : 1;
        StatSnapshot stats = _traitRunner != null ? _traitRunner.Stats : StatSnapshot.Empty;
        IReadOnlyList<TraitData> traits = _traitRunner != null
            ? _traitRunner.GetActiveTraits(slot)
            : Array.Empty<TraitData>();

        var context = new SkillCastContext(gameObject, slot, skill.Data, aimPoint, rank, AttackIds.Next(),
                                           PlayerDamageScale, stats, traits);

        _cooldowns.StartCooldown(slot);
        skill.Execute(context);
        return true;
    }

    public void CancelChannel()
    {
        CancelIfChanneling(_skillQ);
        CancelIfChanneling(_skillE);
        CancelIfChanneling(_skillR);
    }

    // 인스펙터에서 비워 둔 슬롯은 같은 오브젝트의 스킬 중 Data.Slot이 맞는 것으로 채운다
    private void FillEmptySlots()
    {
        foreach (SkillBehaviour skill in GetComponents<SkillBehaviour>())
        {
            if (skill.Data == null)
            {
                continue;
            }

            switch (skill.Data.Slot)
            {
                case SkillSlot.Q when _skillQ == null:
                    _skillQ = skill;
                    break;
                case SkillSlot.E when _skillE == null:
                    _skillE = skill;
                    break;
                case SkillSlot.R when _skillR == null:
                    _skillR = skill;
                    break;
            }
        }
    }

    private bool IsAnySkillCasting()
    {
        return (_skillQ != null && _skillQ.IsCasting)
               || (_skillE != null && _skillE.IsCasting)
               || (_skillR != null && _skillR.IsCasting);
    }

    private void RegisterCooldown(SkillSlot slot, SkillBehaviour skill)
    {
        _cooldowns.Register(slot, skill != null ? skill.Data : null);
    }

    private SkillBehaviour GetSkill(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Q => _skillQ,
            SkillSlot.E => _skillE,
            SkillSlot.R => _skillR,
            _ => null
        };
    }

    private static void CancelIfChanneling(SkillBehaviour skill)
    {
        if (skill != null && skill.IsChanneling)
        {
            skill.Cancel();
        }
    }
}
