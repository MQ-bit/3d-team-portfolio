using BoneBreaker;
using UnityEngine;

/// <summary>상호작용 연결 확인용 대상. 콜라이더 오브젝트를 Interactable 레이어로 둔다.</summary>
public sealed class InteractionTestTarget : MonoBehaviour, IInteractable
{
    [SerializeField] private string _prompt = "테스트 상호작용";
    [SerializeField] private float _holdSeconds;
    [SerializeField] private bool _available = true;
    [SerializeField] private int _interactionCount;
    [SerializeField] private GameObject _lastUser;

    public string Prompt => _prompt;
    public float HoldSeconds => _holdSeconds;
    public bool Available { get => _available; set => _available = value; }
    public int InteractionCount => _interactionCount;
    public GameObject LastUser => _lastUser;

    public bool CanInteract(GameObject user) => isActiveAndEnabled && _available && user != null;

    public void Interact(GameObject user)
    {
        if (!CanInteract(user)) return;
        _interactionCount++;
        _lastUser = user;
        Debug.Log($"[Interaction test] {user.name}: {_prompt} ({_interactionCount})", this);
    }
}
