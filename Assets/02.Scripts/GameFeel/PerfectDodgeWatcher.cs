using BoneBreaker;
using UnityEngine;

/// <summary>
/// 저스트 회피 (features/GameFeelTest). GameFeel 프리팹에 GameFeelTuning과 함께 둔다. 플레이어 프리팹은 건드리지 않는다.
/// 조작 캐릭터의 Health.Damaged를 듣다가, 회피를 누른 뒤 PerfectDodgeWindow(가안) 안에 적의 공격이 회피 무적으로 0이 되면
/// 슬로모션 + 화면 펀치 + 높은 회피음을 내고 Q·E·R 남은 쿨타임을 줄인다.
/// 조작 캐릭터가 바뀌면 새 캐릭터로 옮겨 듣는다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(GameFeelTuning))]
public class PerfectDodgeWatcher : MonoBehaviour
{
    // 연출 파라미터: 저스트 회피음은 회피음을 높게 재생한다
    private const float SoundPitch = 1.6f;
    private const float PunchStrength = 0.6f;

    private static readonly SkillSlot[] RefundSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

    private GameFeelTuning _feel;
    private GameObject _tracked;
    private Health _health;
    private PlayerDodge _dodge;
    private SkillCooldowns _cooldowns;
    private float _lastPerfectTime = float.NegativeInfinity;

    private void Awake()
    {
        _feel = GetComponent<GameFeelTuning>();
    }

    private void OnDisable()
    {
        Unbind();
    }

    private void Update()
    {
        GameObject controlled = PartyControl.Controlled;
        if (controlled != _tracked)
            Bind(controlled);
    }

    private void Bind(GameObject controlled)
    {
        Unbind();
        _tracked = controlled;
        if (controlled == null)
            return;

        controlled.TryGetComponent(out _health);
        controlled.TryGetComponent(out _dodge);
        controlled.TryGetComponent(out _cooldowns);
        if (_health != null)
            _health.Damaged += OnDamaged;
    }

    private void Unbind()
    {
        if (_health != null)
            _health.Damaged -= OnDamaged;

        _tracked = null;
        _health = null;
        _dodge = null;
        _cooldowns = null;
    }

    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        GameFeelTuningData data = GameFeelTuning.Data;
        if (data == null || _dodge == null || info.AttackerTeam != Team.Enemy)
            return;
        // 원래 피해가 있었는데 회피 무적으로 0이 된 공격만 센다
        if (info.Amount <= 0f || result.FinalAmount > 0f)
            return;
        if (Time.time - _dodge.LastDodgeTime > data.PerfectDodgeWindow)
            return;
        if (Time.unscaledTime - _lastPerfectTime < data.PerfectDodgeInterval)
            return;

        _lastPerfectTime = Time.unscaledTime;
        _feel.SlowMotion(data.PerfectDodgeTimeScale, data.PerfectDodgeSeconds);
        _feel.Punch(PunchStrength);
        SoundManager.PlayTuned(SoundId.Player_Dodge, _tracked.transform.position, _tracked, SoundPitch, 1f);

        if (_cooldowns != null && data.PerfectDodgeCooldownRefund > 0f)
        {
            foreach (SkillSlot slot in RefundSlots)
                _cooldowns.Reduce(slot, data.PerfectDodgeCooldownRefund);
        }
    }
}
