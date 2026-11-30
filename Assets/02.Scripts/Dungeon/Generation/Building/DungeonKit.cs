using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 생성기가 놓는 에셋 목록 (KayKit 던전 팩). 크기는 실측 기준: 바닥 4×4m, 벽 4m 길이·4m 높이,
    /// 단상 블록 2×2×2m(앞면 +Z), 계단 4m 길이·4m 높이(기준점이 위쪽 끝, +Z로 내려감).
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Dungeon Kit", fileName = "DungeonKit")]
    public class DungeonKit : ScriptableObject
    {
        [Header("바닥")]
        public GameObject[] Floors;
        [Tooltip("Floors와 같은 순서의 비중")]
        public float[] FloorWeights;

        [Header("벽")]
        public GameObject Wall;
        [Tooltip("벽이 꺾이거나 끝나는 꼭짓점에 세운다")]
        public GameObject WallPillar;
        [Tooltip("막힌 벽 기믹 프리팹 (JH27). 비워 두면 그 자리를 길로 비워 두고 BlockedWallSlot 표시만 남긴다. " +
                 "넣으면 슬롯 위치·방향에 그대로 생성한다 (충돌체·상호작용은 프리팹이 직접 갖는다)")]
        public GameObject GimmickWall;
        [Tooltip("탈출 지점에 놓는 프리팹. 탈출 판정(EscapeZone 트리거)과 포털 이펙트를 함께 갖는다")]
        public GameObject EscapeMarker;
        [Tooltip("감옥 자리에 놓는 감옥 프리팹 (문이 로컬 +X). 비워 두면 표시만 남겨서 동료가 나오지 않는다. " +
                 "NavMesh를 굽기 전에 놓으므로 감옥 벽이 길 계산에 들어간다")]
        public GameObject Jail;

        [Header("높이")]
        [Tooltip("한 면이 드러난 단상 블록 (앞면 +Z)")]
        public GameObject FoundationFront;
        [Tooltip("두 면(+X, +Z)이 드러난 단상 블록")]
        public GameObject FoundationCorner;
        [Tooltip("난간 없는 2m 폭 계단 조각 (타일 하나에 둘)")]
        public GameObject StairsCenter;
        [Tooltip("계단 +X쪽 끝 난간 조각 (기준점 기준 x 1~2.5)")]
        public GameObject StairsRailPosX;
        [Tooltip("계단 -X쪽 끝 난간 조각 (기준점 기준 x -2.5~-1)")]
        public GameObject StairsRailNegX;
        [Tooltip("단상 가장자리 난간 (뛰어내리기 없음)")]
        public GameObject Railing;

        [Header("소품")]
        public GameObject Pillar;
        [Tooltip("기둥 충돌 상자 크기 (m, 바닥 기준). 메시 경계 상자는 위쪽 장식까지 감싸 실제 기둥보다 넓어 NavMesh가 크게 파인다. " +
                 "그래서 바닥 받침 크기에 맞춘 상자를 따로 쓴다 (pillar_decorated 받침 1.5m)")]
        public Vector3 PillarCollider = new Vector3(1.5f, 4f, 1.5f);
        public GameObject Barrier;
        [Tooltip("기준점이 +X 끝에 있고 -X로 4m 뻗는 잔해")]
        public GameObject Rubble;
        [Tooltip("벽걸이 횃불 (불빛 포함). 북·동쪽 벽에 MapRules.TorchEveryWalls마다 단다")]
        public GameObject Torch;
        [Tooltip("세우는 화로 (불빛 포함). 횃불이 닿지 않는 어두운 곳의 벽가에 MapRules.LightSpacing 간격으로 채운다. 비우면 놓지 않는다")]
        public GameObject Brazier;

        [Header("부서지는 소품 (HJ22)")]
        [Tooltip("작은 통·상자 (BreakableProp, 바닥 한 변 1m 안팎). 벽가 어디에나 놓는다. 비우면 통·상자를 놓지 않는다")]
        public GameObject[] SmallBreakables;
        [Tooltip("큰 통·상자 (바닥 한 변 2m 이하). 앞이 트인 넓은 칸의 벽가에만 놓는다")]
        public GameObject[] LargeBreakables;

        [Header("기믹")]
        [Tooltip("가시 함정 (PeriodicTrap). 빈 바닥 칸 가운데에 MapRules.SpikeTrapSpacing 간격으로 놓는다. 비우면 놓지 않는다")]
        public GameObject SpikeTrap;

        [Tooltip("넓은 방에 놓는 회복 제단 (HealingAltar). 비우면 놓지 않는다")]
        public GameObject HealingAltar;

        [Tooltip("습격 방 (RaidRoom). 회복 제단이 없는 넓은 방 가운데에 놓는다. 비우면 습격 방이 없다")]
        public GameObject RaidRoom;

        [Tooltip("습격 방 출구를 칸마다 막는 철창 벽 (RaidGate). 비우면 습격 방이 길을 막지 않는다")]
        public GameObject RaidGate;

        [Tooltip("보물 상자 모델 (KayKit chest_gold, 뚜껑 노드 이름에 lid). 생성기가 TreasureChest를 붙여 곁가지 방에 놓는다. 비우면 놓지 않는다 (11/29)")]
        public GameObject TreasureChest;

        [Tooltip("빈 보물 상자 모델 (KayKit chest). 보물을 얻고 나면 상자 몸통을 이 모델의 몸통(동전 없음)으로 바꾼다. 비우면 동전이 남는다")]
        public GameObject TreasureChestEmpty;
    }
}
