using UnityEngine;

namespace BoneBreaker
{
    public interface IInteractable
    {
        /// <summary>"구출", "벽 열기", "일으키기"</summary>
        string Prompt { get; }
        /// <summary>0 = 한 번 누르기, 3 = 막힌 벽.</summary>
        float HoldSeconds { get; }
        bool CanInteract(GameObject user);
        void Interact(GameObject user);
    }
}
