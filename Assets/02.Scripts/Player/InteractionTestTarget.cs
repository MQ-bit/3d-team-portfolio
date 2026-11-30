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

    /// <summary>테스트 씬에서 코드로 만들 때 문구와 길게 누르는 시간을 정한다 (ReactionTestOverlay 5번 키).</summary>
    public void Setup(string prompt, float holdSeconds)
    {
        _prompt = prompt;
        _holdSeconds = holdSeconds;
    }

    public bool CanInteract(GameObject user) => isActiveAndEnabled && _available && user != null;

    public void Interact(GameObject user)
    {
        if (!CanInteract(user)) return;
        _interactionCount++;
        _lastUser = user;
        Debug.Log($"[Interaction test] {user.name}: {_prompt} ({_interactionCount})", this);
    }
}
