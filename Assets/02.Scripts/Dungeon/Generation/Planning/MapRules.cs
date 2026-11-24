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

        [Header("잔가지 (3.4)")]
        public Vector2Int BranchCount = new Vector2Int(2, 3);
        public Vector2Int BranchLength = new Vector2Int(1, 2);

        [Header("높이 (3.5)")]
        [Tooltip("메인 길에서 높이가 바뀌는 횟수")]
        public Vector2Int LevelChanges = new Vector2Int(2, 4);
        [Range(0f, 1f)] public float BranchLevelChangeChance = 0.3f;

        [Header("경계 (3.7)")]
        [Tooltip("이웃 구역 사이 열린 폭 (타일)")]
        public Vector2Int OpeningWidth = new Vector2Int(2, 5);
        [Min(1)] public int GimmickOpeningWidth = 2;

        [Header("구역 안 (3.6)")]
        [Tooltip("단상마다 계단을 이만큼 놓으려 한다. 이보다 적게 놓이면 단상을 바닥으로 낮춘다")]
        [Min(1)] public int PlatformStairs = 2;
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

        [Header("표시 (가안)")]
        [Tooltip("가안. 다음 구출 대상이 아닌 갇힌 동료와 탈출구는 플레이어가 이 거리(m) 안에 들어와야 화면에 표시한다 (RescueMarkers)")]
        [Min(0f)] public float MarkerRevealDistance = 28f;

        [Header("재시도 (3.10)")]
        [Min(1)] public int MaxAttempts = 30;
        [Tooltip("가안. 구역 하나에 템플릿을 다시 뽑는 최대 횟수")]
        [Min(1)] public int TemplateAttempts = 12;
    }
}
