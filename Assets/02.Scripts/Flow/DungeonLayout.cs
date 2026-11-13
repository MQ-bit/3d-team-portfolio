using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 맵이 게임 흐름에 알려 주는 위치 정보 (시작 위치, 감옥 목록). 하는 일은 알려 주기뿐이다.
    /// 고정 맵은 프리팹(Map_Fixed) 루트에 붙여 두고, 절차적 맵(JH22)은 생성기가 맵을 만든 뒤 채운다.
    /// 탈출 지점은 EscapeZone이 스스로 동작해서 넣지 않는다.
    /// </summary>
    public class DungeonLayout : MonoBehaviour
    {
        [Tooltip("플레이어가 시작하는 위치 (Map_Fixed의 Markers/Start)")]
        [SerializeField] private Transform _startPoint;
        [Tooltip("입구에서 가까운 순서. 프로토타입은 Jail_1 하나, JH25에서 두 번째 추가")]
        [SerializeField] private Jail[] _jails = System.Array.Empty<Jail>();

        public Transform StartPoint => _startPoint != null ? _startPoint : transform;
        public IReadOnlyList<Jail> Jails => _jails ?? System.Array.Empty<Jail>();
    }
}
