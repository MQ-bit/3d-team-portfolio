using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// Q·E·R 스킬 발동 (ISkillCaster). CharacterControl이 있으면 그 Intent의 Q·E·R 플래그를 읽는다.
/// 키보드는 PlayerControl(플레이어 모드)이 Intent에 넣으므로, 한 씬에 플레이어가 여럿이어도(T 전환) 조작하지 않는 캐릭터는 키를 받지 않는다.
/// CharacterControl이 없는 캐릭터(더미)는 예전처럼 키보드를 직접 읽고, 조작 여부는 PlayerMovement가 켜져 있는지로 본다.
/// 여기서는 해금·쿨타임 확인과 쿨타임 시작만 하고, 실제 동작은 슬롯에 연결한 SkillBehaviour가 한다.
/// </summary>
[RequireComponent(typeof(SkillCooldowns), typeof(PlayerAim))]
public class PlayerSkill : MonoBehaviour, ISkillCaster
{
    // 시전 시에는 레벨 성장을 적용하고, 동료 피해 배율은 CombatEvents에서 한 번만 적용한다.
    private const float PlayerDamageScale = 1f;

    private static readonly List<PlayerSkill> Enabled = new();
    public static event Action<ClassType, string> CastUnavailable;

    [SerializeField] private SkillBehaviour _skillQ;
    [SerializeField] private SkillBehaviour _skillE;
    [SerializeField] private SkillBehaviour _skillR;
    [Tooltip("회피 중에 누른 Q·E·R을 기억해 두는 시간(초). 회피에서 빠져나오는 순간 시전한다. 0이면 기억하지 않는다 (입력 감도 값)")]
    [SerializeField, Min(0f)] private float _dodgeBufferSeconds = 0.4f;

    private SkillSlot _bufferedSlot;
    private float _bufferedUntil;

    private SkillCooldowns _cooldowns;
    private PlayerAim _aim;
    private PlayerMovement _movement;
    private CharacterControl _control;
    private ISkillBook _skillBook;
    private SkillBook _levelBook;
    private ITraitRunner _traitRunner;
    private PlayerAnimator _animator;

    /// <summary>지금 플레이어가 조작하는 캐릭터인지. CharacterControl이 있으면 모드(Player)로, 없으면 PlayerMovement가 켜져 있는지로 본다.</summary>
    public bool IsControlled => isActiveAndEnabled
        && (_control != null ? _control.Mode == ControlMode.Player : _movement == null || _movement.enabled);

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

    /// <summary>켜져 있는 모든 PlayerSkill. 씬을 뒤지지 않고 이 목록을 돈다.</summary>
    public static IReadOnlyList<PlayerSkill> All => Enabled;

    /// <summary>
    /// body가 지금 스킬 때문에 회피(Space)를 할 수 없는지. 회피를 시작하는 코드가 부른다.
    /// PlayerSkill이 꺼져 있어도(동료) 스킬은 시전될 수 있으므로 스킬 컴포넌트를 직접 본다.
    /// </summary>
    public static bool BlocksDodge(GameObject body)
    {
        if (body == null)
        {
            return false;
        }

        foreach (SkillBehaviour skill in body.GetComponents<SkillBehaviour>())
        {
            if (skill.BlocksDodge)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>씬에서 지금 조작 중인 캐릭터의 PlayerSkill. 없으면 null.</summary>
    public static PlayerSkill FindControlled()
    {
        foreach (PlayerSkill skill in Enabled)
        {
            if (skill.IsControlled)
            {
                return skill;
            }
        }

        return null;
    }

    private void OnEnable()
    {
        Enabled.Add(this);
    }

    private void OnDisable()
    {
        Enabled.Remove(this);
    }

    private void Awake()
    {
        _cooldowns = GetComponent<SkillCooldowns>();
        _aim = GetComponent<PlayerAim>();
        _movement = GetComponent<PlayerMovement>();
        _control = GetComponent<CharacterControl>();
        _skillBook = GetComponent<ISkillBook>();
        _levelBook = GetComponent<SkillBook>();   // 없으면 레벨 성장 없음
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
        // 조종 구조(CharacterControl)가 있으면 Intent만 읽는다. 키보드는 PlayerControl이, AI는 AIControl이 Intent에 넣는다.
        // 조종 구조가 없는 캐릭터(테스트 더미)는 조작 중일 때 키보드·마우스 의도를 바로 쓴다
        ControlIntent intent;
        if (_control != null)
            intent = _control.Intent;
        else if (IsControlled)
            intent = PlayerDeviceInput.Current;
        else
            return;

        Vector3 aimPoint = intent.HasAim ? intent.AimPoint : _aim.AimPoint;
        if (intent.DodgePressed)
        {
            _bufferedUntil = 0f;   // 회피를 다시 누르면 기억한 스킬은 버린다
        }

        if (intent.SkillQPressed)
        {
            Press(SkillSlot.Q, aimPoint);
        }

        if (intent.SkillEPressed)
        {
            Press(SkillSlot.E, aimPoint);
        }

        if (intent.SkillRPressed)
        {
            Press(SkillSlot.R, aimPoint);
        }

        // 회피 중에 눌러 둔 스킬은 회피에서 빠져나오는 순간 조준점을 새로 읽어 쓴다
        if (_bufferedUntil > 0f && Time.time <= _bufferedUntil && (_animator == null || !_animator.BlocksSkillForDodge))
        {
            _bufferedUntil = 0f;
            TryCastFromInput(_bufferedSlot, aimPoint);
        }
    }

    private void TryCastFromInput(SkillSlot slot, Vector3 aimPoint)
    {
        if (TryCast(slot, aimPoint) || !IsControlled
            || (_movement != null && !_movement.isActiveAndEnabled)
            || GetSkill(slot)?.Data == null)
        {
            return;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(slot))
        {
            return;
        }

        _cooldowns.GetResourceShortage(slot, out bool lacksMana, out bool lacksOrbs);
        bool usesOrbResource = _cooldowns.UsesResource(slot);
        bool cooling = !usesOrbResource && _cooldowns.GetCharges(slot) <= 0
            && _cooldowns.GetRemaining(slot) > 0f;
        string reason = lacksOrbs ? "마법 구슬이 부족합니다" : null;
        if (!lacksOrbs && lacksMana)
        {
            reason = _cooldowns.ResourceName switch
            {
                "마나" => "마나가 부족합니다",
                "기력" => "기력이 부족합니다",
                "분노" => "분노가 부족합니다",
                _ => $"{_cooldowns.ResourceName} 수치가 부족합니다",
            };
        }
        if (cooling)
        {
            reason = "스킬이 아직 준비되지 않았습니다";
        }

        if (reason != null)
        {
            CastUnavailable?.Invoke(ClassType, reason);
        }
    }

    // 회피 중에 누른 Q·E·R은 버리지 않고 마지막 하나를 잠깐 기억한다 (회피 → 스킬 연계). 그 밖에는 바로 시전한다
    private void Press(SkillSlot slot, Vector3 aimPoint)
    {
        if (_dodgeBufferSeconds > 0f && _animator != null && _animator.BlocksSkillForDodge)
        {
            _bufferedSlot = slot;
            _bufferedUntil = Time.time + _dodgeBufferSeconds;
            return;
        }

        TryCastFromInput(slot, aimPoint);
    }

    public bool CanCast(SkillSlot slot)
    {
        // 감옥 대기·판 종료는 CharacterInput이 이동을 꺼서 행동을 잠근다.
        // PlayerSkill 자체는 동료 AI가 꺼 둔 상태에서도 직접 호출하므로 enabled로 막지 않는다.
        if (_movement != null && !_movement.isActiveAndEnabled)
        {
            return false;
        }

        SkillBehaviour skill = GetSkill(slot);
        if (skill == null || skill.Data == null)
        {
            return false;
        }

        if (_skillBook != null && !_skillBook.IsUnlocked(slot))
        {
            return false;
        }

        // 회피 중에는 PlaySkill이 모션을 무시하므로 시전 자체를 막는다 (쿨타임도 쓰지 않는다).
        // 회피에서 빠져나오는 전환 중에는 받는다: 스킬 모션이 걷히는 회피 자세 아래에서 이어 올라온다
        if (IsAnySkillCasting() || (_animator != null && _animator.BlocksSkillForDodge))
        {
            return false;
        }

        return _cooldowns.GetCharges(slot) > 0 && _cooldowns.HasEnoughClassResource(slot) && skill.CanExecute;
    }

    public bool TryCast(SkillSlot slot, Vector3 aimPoint)
    {
        // 유지 스킬의 재입력도 CanCast를 건너뛰기 전에 같은 행동 잠금을 확인한다.
        if (_movement != null && !_movement.isActiveAndEnabled)
        {
            return false;
        }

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

        // Q·E·R의 피해는 그 스킬의 레벨(랭크, 레벨업 보상)만큼 오른다
        float damageScale = PlayerDamageScale * (_levelBook != null ? _levelBook.GetDamageMultiplier(slot) : 1f);
        var context = new SkillCastContext(gameObject, slot, skill.Data, aimPoint, rank, AttackIds.Next(),
                                           damageScale, stats, traits);

        if (!_cooldowns.TrySpendClassResource(slot))
        {
            return false;
        }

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

    /// <summary>그 칸 스킬의 수치 (조준 표시가 사거리·범위를 읽는다, 11/26). 없으면 null.</summary>
    public SkillData GetData(SkillSlot slot) => GetSkill(slot) != null ? GetSkill(slot).Data : null;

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
