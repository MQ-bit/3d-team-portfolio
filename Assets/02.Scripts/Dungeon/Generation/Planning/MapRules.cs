using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 절차적 던전 생성 규칙의 수치 (노션 "절차적 던전 생성 규칙 (구상안)" 3장).
    /// 생성 결과를 보고 고칠 값은 모두 여기 둔다. 프로토타입이라 조정하기 쉽게 public 필드로 연다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Map Rules", fileName = "MapRules")]
    public class MapRules : ScriptableObject
    {
        [Header("격자 (3.1)")]
        [Tooltip("큰 격자 가로·세로 구역 수")]
        public Vector2Int Zones = new Vector2Int(5, 6);
        [Tooltip("구역 한 변의 타일 수")]
        [Min(3)] public int ZoneTiles = 5;
        [Tooltip("타일 한 변 (m). 던전 모듈 CellSize와 같다")]
        public float TileSize = 4f;
        [Tooltip("높이 1단 (m). KayKit 단상 블록 높이")]
        public float LevelHeight = 2f;
        [Min(0)] public int MaxLevel = 2;

        [Header("메인 길 (3.2)")]
        public Vector2Int MainPathLength = new Vector2Int(8, 10);
        [Tooltip("한 줄에서 옆으로 0칸, 1칸, 2칸 갈 비중")]
        public float[] SideStepWeights = { 0.5f, 0.35f, 0.15f };
        [Tooltip("옆으로 안 가고 곧장 앞으로만 가는 줄이 연달아 이보다 많으면 다시 뽑는다")]
        [Min(1)] public int MaxStraightRows = 2;

        [Header("역할 (3.3, CombatRulesData와 같은 비율)")]
        [Range(0f, 1f)] public float FirstJailRatio = 0.125f;
        [Range(0f, 1f)] public float BlockedWallRatio = 0.35f;
        [Range(0f, 1f)] public float SecondJailRatio = 0.5f;
        [Tooltip("두 번째 막힌 벽 (11/24 추가, 두 번째 감옥 뒤). 0이면 놓지 않는다")]
        [Range(0f, 1f)] public float SecondBlockedWallRatio = 0f;
        [Tooltip("가안 (11/27). 감옥 구역은 시작 구역에서 격자 거리(가로+세로 구역 수)가 이 이상이어야 한다. " +
                 "메인 길이 꺾여 순서상 뒤인 감옥이 시작 바로 옆에 붙는 것을 막는다. 모자라면 메인 길 뒤 구역으로 민다")]
        [Min(1)] public int MinJailStartZones = 3;

        [Header("잔가지 (3.4)")]
        public Vector2Int BranchCount = new Vector2Int(2, 3);
        public Vector2Int BranchLength = new Vector2Int(1, 2);

        [Header("넓은 방 (가안, 11/25)")]
        [Tooltip("가안. 이웃 구역 여러 개를 경계 없이 한 방으로 묶은 넓은 방 수 (최소, 최대). 0이면 만들지 않는다")]
        public Vector2Int HallCount = new Vector2Int(0, 0);
        [Tooltip("가안. 넓은 방 한 변의 최대 구역 수 (2 이상). 한 변은 최소 2구역")]
        [Min(2)] public int HallMaxSide = 3;
        [Tooltip("가안. 넓은 방 하나에 묶는 최대 구역 수")]
        [Min(4)] public int HallMaxZones = 6;
        [Tooltip("가안. 넓은 방끼리 메인 길 순서로 최소 이만큼 떨어진다 (방이 한곳에 몰리지 않고 중간중간 나오게)")]
        [Min(0)] public int HallMinGap = 3;
        [Tooltip("가안. 넓은 방 직사각형에서 모서리 구역 하나를 빼서 L자 등으로 만들 확률 (메인 길 밖 구역만 뺀다)")]
        [Range(0f, 1f)] public float HallCornerDropChance = 0.5f;
        [Tooltip("가안. 넓은 방 바깥 모서리를 비스듬히 깎는 크기 (타일, 최소·최대). 방이 반듯한 네모로 보이지 않게 한다")]
        public Vector2Int HallCornerCut = new Vector2Int(1, 3);
        [Tooltip("가안 (11/26). 넓은 방 하나에 기둥 하나를 방 안쪽 빈 바닥(둘레 5×5칸이 모두 빈 바닥)에 세울 확률. 넓은 방이 텅 비어 보이지 않게 한다")]
        [Range(0f, 1f)] public float HallPillarChance = 0.6f;

        [Header("통로 (가안, 11/25)")]
        [Tooltip("가안. 넓은 방이 아닌 보통 메인 구역을 통로로 좁힐 확률. 통로는 열린 면끼리 잇는 길만 남긴다")]
        [Range(0f, 1f)] public float CorridorChance = 0f;
        [Tooltip("가안. 통로 폭. 길 양옆으로 이만큼(타일) 더 남긴다 (1이면 3타일 = 12m)")]
        [Min(0)] public int CorridorRadius = 1;

        [Header("높이 (3.5)")]
        [Tooltip("메인 길에서 높이가 바뀌는 횟수")]
        public Vector2Int LevelChanges = new Vector2Int(2, 4);
        [Header("경계 (3.7)")]
        [Tooltip("이웃 구역 사이 열린 폭 (타일)")]
        public Vector2Int OpeningWidth = new Vector2Int(2, 5);
        [Tooltip("가안 (11/26). 막힌 벽이 막는 열린 면 폭 (타일, 최소·최대). 여러 칸이면 칸 사이 벽 없이 창살이 이어진다")]
        public Vector2Int GimmickOpeningWidth = new Vector2Int(1, 3);

        [Header("구역 안 (3.6)")]
        [Tooltip("구역 안 걸을 수 있는 칸 비율 최소")]
        [Range(0f, 1f)] public float MinOpenRatio = 0.6f;
        [Tooltip("구역 가장자리 칸을 막힘으로 깎을 확률. 구역이 반듯한 사각형(방)으로 보이지 않게 한다. 모서리는 CornerErosionMultiplier배")]
        [Range(0f, 1f)] public float BorderErosion = 0.35f;
        [Tooltip("가안. 모서리 칸은 깎을 확률(BorderErosion)에 이 배율을 곱한다 (최대 1)")]
        [Min(1f)] public float CornerErosionMultiplier = 1.8f;
        [Tooltip("가안. 열린 면에서 안쪽으로 이만큼(타일)은 비워 둔다 (입구에 기둥·단상이 서서 막지 않게)")]
        [Min(1)] public int OpeningClearDepth = 2;

        [Header("장식")]
        [Tooltip("북·동쪽 벽 몇 칸마다 횃불을 다는지")]
        [Min(1)] public int TorchEveryWalls = 4;
        [Tooltip("가안. 화로를 놓을 때 다른 불빛(횃불·화로)과 떨어져야 하는 최소 거리(m). 작을수록 밝고 불빛이 많아진다")]
        [Min(2f)] public float LightSpacing = 9f;

        [Header("부서지는 소품 (가안)")]
        [Tooltip("가안. 구역마다 벽가에 놓는 통·상자 무더기 수 (최소, 최대). 무더기 하나는 1~3개")]
        public Vector2Int PropClustersPerZone = new Vector2Int(2, 3);
        [Tooltip("가안. 통·상자 무더기끼리 떨어져야 하는 최소 거리(m)")]
        [Min(0f)] public float PropClusterSpacing = 6f;

        [Header("함정 (가안)")]
        [Tooltip("가안. 가시 함정끼리 떨어져야 하는 최소 거리(m). 0이면 놓지 않는다")]
        [Min(0f)] public float SpikeTrapSpacing = 24f;

        [Header("회복 제단 (가안, 11/25)")]
        [Tooltip("가안. 넓은 방에 놓는 회복 제단 수. 넓은 방을 메인 길 순서로 고르게 나눠 고른다. 0이면 놓지 않는다")]
        [Min(0)] public int AltarCount = 0;
        [Tooltip("가안. 회복 제단끼리 주 경로에서 떨어져야 하는 최소 구역 수(1구역 20m). 못 맞추면 제단을 덜 놓는다")]
        [Min(0)] public int AltarMinMainGap = 0;

        [Header("보물 상자 (가안, 11/29)")]
        [Tooltip("가안. 맵에 놓는 보물 상자 수 (최소, 최대). 열면 레벨과 상관없이 증강 카드를 한 번 더 고른다. 곁가지 끝 방을 먼저 고른다")]
        public Vector2Int ChestCount = new Vector2Int(2, 3);
        [Tooltip("가안. 보물 상자끼리 떨어져야 하는 최소 거리(m)")]
        [Min(0f)] public float ChestSpacing = 30f;

        [Header("습격 방 (가안, 11/26)")]
        [Tooltip("가안. 들어서면 적이 방 안 여러 곳에서 솟아나는 넓은 방 수. 회복 제단이 없는 넓은 방을 메인 길 순서로 고르게 고른다. 0이면 없음")]
        [Min(0)] public int RaidRoomCount = 0;   // 11/26: 마지막 감옥 뒤(후반부) 넓은 방에서만 고른다
        [Tooltip("가안. 방 가장자리에서 이 칸 수(1칸 4m)보다 안쪽에 들어서야 습격이 시작된다")]
        [Min(0)] public int RaidTriggerInset = 1;
        [Tooltip("가안. 습격 방 하나에 미리 골라 두는 적 등장 자리 수 (방 곳곳에 고르게 퍼뜨린다)")]
        [Min(2)] public int RaidSpawnPoints = 10;

        [Header("표시 (가안)")]
        [Tooltip("지금 쓰지 않음 (11/26 머리 위 표시를 없앰). 예전: 갇힌 동료와 탈출구를 이 거리(m) 안에서만 화면에 표시")]
        [Min(0f)] public float MarkerRevealDistance = 28f;
        [Tooltip("가안 (11/26). 갇힌 동료는 플레이어가 이 거리(m) 안에 오면 감옥 쪽에서 말풍선으로 구출을 부른다 (화면 밖이면 그쪽 가장자리에)")]
        [Min(0f)] public float RescueCallDistance = 24f;
        [Tooltip("가안 (11/26). 갇힌 동료가 구출을 부르는 간격 (초). 거리 안에 처음 들어오면 바로 한 번 부른다")]
        [Min(1f)] public float RescueCallInterval = 6f;
        [Tooltip("가안 (11/26). 갇힌 동료를 구하지 않고 지나치면(부르는 거리 안에 왔다가 벗어나면) 멀리서도 이 간격(초)마다 \"나도 데려가\"를 외친다. 0이면 끔")]
        [Min(0f)] public float RescueFarCallInterval = 12f;

        [Header("재시도 (3.10)")]
        [Min(1)] public int MaxAttempts = 30;
        [Tooltip("가안. 구역 하나에 템플릿을 다시 뽑는 최대 횟수")]
        [Min(1)] public int TemplateAttempts = 12;
    }
}
