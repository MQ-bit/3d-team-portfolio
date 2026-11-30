using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// StatusDef 없이 종류(StatusType)만으로 건 상태의 기본 연출 목록. 예) 적 돌진 넘어짐, 경직, 붙잡힘.
    /// Resources 폴더의 "StatusVfxLibrary" 에셋 하나를 StatusVfxPresenter가 읽는다 (06.ScriptableObjects/Status/Resources).
    /// 같은 종류를 StatusDef로 건 효과가 있으면 그쪽 연출만 보이고 기본 연출은 숨긴다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Status Vfx Library", fileName = "StatusVfxLibrary")]
    public sealed class StatusVfxLibrary : ScriptableObject
    {
        public const string ResourcePath = "StatusVfxLibrary";

        [Tooltip("종류별 기본 효과. 각 StatusDef의 _hasType·_type으로 종류를 정한다")]
        [SerializeField] private StatusDef[] _typeDefaults;

        private static StatusVfxLibrary _loaded;
        private static bool _triedLoad;

        /// <summary>Resources에서 한 번만 읽는다. 없으면 null (기본 연출 없음).</summary>
        public static StatusVfxLibrary Instance
        {
            get
            {
                if (!_triedLoad)
                {
                    _triedLoad = true;
                    _loaded = Resources.Load<StatusVfxLibrary>(ResourcePath);
                }

                return _loaded;
            }
        }

        public StatusDef GetDefault(StatusType type)
        {
            if (_typeDefaults == null)
                return null;

            foreach (StatusDef def in _typeDefaults)
            {
                if (def != null && def.HasType && def.Type == type)
                    return def;
            }

            return null;
        }

        // 도메인 리로드를 꺼도 에셋을 다시 읽게 한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart()
        {
            _loaded = null;
            _triedLoad = false;
        }
    }
}
