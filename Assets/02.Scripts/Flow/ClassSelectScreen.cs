using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoneBreaker
{
    /// <summary>
    /// 임시 직업 선택 화면. 버튼이 Select 메서드를 부르면 선택을 저장하고 던전 씬을 불러온다.
    /// </summary>
    public class ClassSelectScreen : MonoBehaviour
    {
        [Tooltip("선택 후 불러올 던전 씬 이름 (Build Settings에 들어 있어야 한다)")]
        [SerializeField] private string _dungeonSceneName = "Test_FixedMap";

        public void SelectBerserker()
        {
            Select(ClassType.Berserker);
        }

        public void SelectCrossbow()
        {
            Select(ClassType.Crossbow);
        }

        public void SelectMage()
        {
            Select(ClassType.Mage);
        }

        private void Select(ClassType classType)
        {
            ClassSelection.Select(classType);
            GameSession.Reset();
            SceneManager.LoadScene(_dungeonSceneName);
        }
    }
}
