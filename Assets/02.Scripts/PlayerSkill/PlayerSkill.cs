using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Q·E·R 스킬 발동 (ISkillCaster). 조작 중인 캐릭터일 때만 Q·E·R 키를 읽는다.
/// 한 씬에 플레이어가 여럿이면(Tab 전환) 조작하지 않는 캐릭터는 PlayerMovement가 꺼져 있으므로, 그 캐릭터는 키를 무시한다.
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
    private PlayerMovement _movement;
    private ISkillBook _skillBook;
    private ITraitRunner _traitRunner;
    private PlayerAnimator _animator;

    /// <summary>지금 플레이어가 조작하는 캐릭터인지. 조작하지 않는 캐릭터는 PlayerMovement가 꺼져 있다.</summary>
    public bool IsControlled => isActiveAndEnabled && (_movement == null || _movement.enabled);

    /// <summary>스킬의 직업. 슬롯에 연결한 스킬 데이터에서 읽는다 (HUD가 직업별 아이콘을 고를 때 쓴다).</summary>
    public ClassType ClassType
    {
        get
        {
            SkillBehaviour skill = _skillQ != null ? _skillQ : _skillE != null ? _skillE : _skillR;
            return skill != null && skill.Data != null ? skill.Data.ClassType : ClassType.Berserker;
        }
    }

    public SkillCooldowns Cooldowns => _cooldowns;

    /// <summary>씬에서 지금 조작 중인 캐릭터의 PlayerSkill. 없으면 null.</summary>
    public static PlayerSkill FindControlled()
    {
        foreach (PlayerSkill skill in FindObjectsByType<PlayerSkill>(FindObjectsSortMode.None))
        {
            if (skill.IsControlled)
            {
                return skill;
            }
        }

        return null;
    }

    private void Awake()
    {
        _cooldowns = GetComponent<SkillCooldowns>();
        _aim = GetComponent<PlayerAim>();
        _movement = GetComponent<PlayerMovement>();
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

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !IsControlled)
        {
            return;
        }

        if (keyboard.qKey.wasPressedThisFrame)
        {
            TryCast(SkillSlot.Q, _aim.AimPoint);
        }

        if (keyboard.eKey.wasPressedThisFrame)
        {
            TryCast(SkillSlot.E, _aim.AimPoint);
        }

        if (keyboard.rKey.wasPressedThisFrame)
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
