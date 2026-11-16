using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 본 게임 씬(Dungeon)에 하나 둔다. 이 씬에 있는 동안은 디버그 설정(DebugManager의 쿨타임 적용)과 상관없이 스킬 쿨타임을 적용한다.
    /// 디버그 설정 값은 바꾸지 않으므로(저장 안 함) 테스트 씬은 각자 설정대로 쿨타임 없이 계속 쓸 수 있다.
    /// </summary>
    public class ForceSkillCooldown : MonoBehaviour
    {
        private void OnEnable()
        {
            DebugManager.SetForceCooldown(true);
        }

        private void OnDisable()
        {
            DebugManager.SetForceCooldown(false);
        }
    }
}
