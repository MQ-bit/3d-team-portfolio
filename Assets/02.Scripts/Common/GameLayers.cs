using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 프로젝트 레이어(TagManager)의 번호와 용도별 쿼리 마스크. 레이어 번호를 숫자로 쓰지 않고 여기서 이름으로 얻는다.
    /// 레이어는 공간 안의 후보를 줄이는 데만 쓴다. 피아 구분은 Team, 기능 구분은 IDamageable·IInteractable로 한 번 더 확인한다.
    /// </summary>
    public static class GameLayers
    {
        public static readonly int Player = LayerMask.NameToLayer("Player");
        public static readonly int Companion = LayerMask.NameToLayer("Companion");
        public static readonly int Enemy = LayerMask.NameToLayer("Enemy");
        public static readonly int Breakable = LayerMask.NameToLayer("Breakable");
        public static readonly int Interactable = LayerMask.NameToLayer("Interactable");
        public static readonly int Environment = LayerMask.NameToLayer("Environment");
        public static readonly int Projectile = LayerMask.NameToLayer("Projectile");
        public static readonly int Ground = LayerMask.NameToLayer("Ground");
        public static readonly int Debris = LayerMask.NameToLayer("Debris");

        /// <summary>바닥·벽 판정 (발 디딤, 조준점, 시야·차폐, 벽 투명화, 투사체 벽 판정).</summary>
        public static readonly int TerrainMask = LayerMask.GetMask("Ground", "Environment");

        /// <summary>바닥만 (발 아래 높이 찾기).</summary>
        public static readonly int GroundMask = LayerMask.GetMask("Ground");

        /// <summary>파티(플레이어·동료) 캐릭터.</summary>
        public static readonly int PartyMask = LayerMask.GetMask("Player", "Companion");

        /// <summary>적 캐릭터.</summary>
        public static readonly int EnemyMask = LayerMask.GetMask("Enemy");

        /// <summary>공격 대상 후보. 맞을 편인지는 Team으로 거른다.</summary>
        public static readonly int TargetMask = LayerMask.GetMask("Enemy", "Player", "Companion", "Breakable");

        /// <summary>상호작용 대상 (IInteractable). 트리거까지 찾으려면 QueryTriggerInteraction.Collide로 쿼리한다.</summary>
        public static readonly int InteractableMask = LayerMask.GetMask("Interactable");

        /// <summary>투사체가 검사하는 것: 공격 대상 + 벽.</summary>
        public static readonly int ProjectileHitMask = TargetMask | TerrainMask;

        /// <summary>
        /// 바닥 렌더링 레이어(TagManager의 Rendering Layers "Ground"). 물리 레이어와 별개로, 보이는 바닥 메시의 Renderer에 붙인다.
        /// 바닥 데칼(인디케이터·균열·마법진 등)은 이 레이어가 붙은 표면에만 그려져 벽·소품·캐릭터에 묻지 않는다.
        /// </summary>
        public static readonly uint GroundRenderingLayerMask = RenderingLayerMask.GetMask("Ground");

        private static readonly int GroundRenderingLayerMaskId = Shader.PropertyToID("_GroundRenderingLayerMask");

        // 화면 깊이로 그리는 데칼 셰이더(Indicator_Ground, VFX_GlowDecal)가 바닥만 고르도록 마스크를 넘긴다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SetShaderGlobals()
        {
            Shader.SetGlobalInteger(GroundRenderingLayerMaskId, (int)GroundRenderingLayerMask);
        }

        /// <summary>layer에 있는 물체가 물리적으로 부딪히는 레이어 (Physics 충돌 매트릭스 기준). 몸 쓸기처럼 "실제로 막히는 것"을 미리 잴 때 쓴다.</summary>
        public static int CollisionMaskOf(int layer)
        {
            int mask = 0;
            for (int i = 0; i < 32; i++)
            {
                if (!Physics.GetIgnoreLayerCollision(layer, i))
                {
                    mask |= 1 << i;
                }
            }

            return mask;
        }

        /// <summary>파티 캐릭터의 레이어. 조종 중이면 Player, AI면 Companion.</summary>
        public static int CharacterLayer(ControlMode mode) => mode == ControlMode.Player ? Player : Companion;
    }
}
