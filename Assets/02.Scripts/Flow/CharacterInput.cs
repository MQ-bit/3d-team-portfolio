using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 캐릭터 몸의 입력 컴포넌트를 한 번에 끄고 켠다 (임시). 지금 몸 스크립트가 키보드·마우스를 직접 읽어서,
    /// 끄지 않으면 감옥 동료가 플레이어 입력을 따라 하고, 결과 화면 버튼을 누를 때 공격이 나간다.
    /// 끄는 방식은 PlayerSwitcher와 같다. 몸 스크립트에 새 입력 컴포넌트가 생기면 여기에도 넣는다.
    /// 몸·뇌 구조(CharacterControl)를 실행 코드가 읽게 되면 SetMode로 바꾸고 이 클래스를 지운다.
    /// </summary>
    public static class CharacterInput
    {
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");

        public static void SetEnabled(GameObject body, bool enabled)
        {
            if (body == null)
            {
                return;
            }

            // PlayerSkill(Q/E/R)과 PlayerInteraction(F)은 PlayerMovement가 꺼져 있으면 입력을 무시한다
            SetBehaviour<PlayerMovement>(body, enabled);
            SetBehaviour<PlayerAnimator>(body, enabled);
            SetBehaviour<PlayerAim>(body, enabled);
            SetBehaviour<BerserkerAttack>(body, enabled);
            SetBehaviour<RogueAttack>(body, enabled);
            SetBehaviour<MageAttack>(body, enabled);
            SetBehaviour<MageTeleport>(body, enabled);

            if (enabled)
            {
                return;
            }

            // 입력이 끊긴 순간의 속도와 달리기 모션이 남지 않게 멈춘다
            if (body.TryGetComponent(out Rigidbody rigidbody) && !rigidbody.isKinematic)
            {
                rigidbody.linearVelocity = Vector3.zero;
            }

            Animator animator = body.GetComponentInChildren<Animator>();
            if (animator != null && HasParameter(animator, IsMovingHash))
            {
                animator.SetBool(IsMovingHash, false);
            }
        }

        private static void SetBehaviour<T>(GameObject body, bool enabled) where T : Behaviour
        {
            if (body.TryGetComponent(out T behaviour))
            {
                behaviour.enabled = enabled;
            }
        }

        private static bool HasParameter(Animator animator, int hash)
        {
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash == hash)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
