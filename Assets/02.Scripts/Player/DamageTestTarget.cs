using BoneBreaker;
using UnityEngine;

/// <summary>피격 확인용 대상. F를 누르면 상호작용한 플레이어가 적 팀 피해를 받는다. 적 공격이 연결되면 지운다.</summary>
public sealed class DamageTestTarget : MonoBehaviour, IInteractable
{
    [SerializeField] private string _prompt = "피해 테스트";
    [SerializeField, Min(0f)] private float _damage = 30f;

    private int _attackId;

    public string Prompt => _prompt;
    public float HoldSeconds => 0f;

    public bool CanInteract(GameObject user) => isActiveAndEnabled && user != null;

    public void Interact(GameObject user)
    {
        IDamageable target = user != null ? user.GetComponent<IDamageable>() : null;
        if (target == null) return;

        _attackId++;
        var info = new DamageInfo(_damage, gameObject, Team.Enemy, user.transform.position,
            DamageKind.Basic, SkillSlot.None, _attackId, _attackId);
        DamageResult result = target.TakeDamage(in info);
        IHealth health = user.GetComponent<IHealth>();
        string hp = health != null ? $"{health.Current}/{health.Max}" : "-";
        Debug.Log($"[피해 테스트] {user.name}: 피해 {result.FinalAmount} (실제 {result.AppliedAmount}), 체력 {hp}, 사망 {result.IsKilled}", this);
    }
}
