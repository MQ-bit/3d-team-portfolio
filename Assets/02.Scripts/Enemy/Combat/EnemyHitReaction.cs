using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 맞은 쪽이 거는 일반·연계 경직 (설계서 5-2). 시간은 GameFeelData(0.2 / 연계 0.4초), 내성은 EnemyData에서 읽는다.
    /// 거부·무적(피해 0)·처치·주기 피해(SkillTick)는 경직 없음.
    /// 스킬 고유 경직은 스킬 코드가 IStatusReceiver로 따로 건다 (JU12 수신기가 생기면 적에게도 적용된다).
    /// </summary>
    [RequireComponent(typeof(EnemyController), typeof(Health))]
    public class EnemyHitReaction : MonoBehaviour
    {
        [Tooltip("일반·연계 경직 시간 (Rules/GameFeel.asset)")]
        [SerializeField] private GameFeelData _feel;

        private EnemyController _controller;
        private Health _health;

        private void Awake()
        {
            _controller = GetComponent<EnemyController>();
            _health = GetComponent<Health>();
            if (_feel == null)
            {
                Debug.LogError($"[EnemyHitReaction] {name}: GameFeelData가 비어 있어 경직을 걸지 않습니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            _health.Damaged += OnDamaged;
        }

        private void OnDisable()
        {
            _health.Damaged -= OnDamaged;
        }

        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            // 처치는 경직 대신 사망 연출로 간다 (Damaged 다음에 Died가 온다)
            if (!result.Accepted || result.FinalAmount <= 0f || result.IsKilled)
                return;
            if (info.Kind == DamageKind.SkillTick)
                return;

            float seconds = result.ComboCount >= 2 ? _feel.ComboStaggerSeconds : _feel.NormalStaggerSeconds;
            // Brute처럼 내성이 있으면 줄어든다 (1이면 경직 없음)
            seconds *= 1f - _controller.Data.GetStaggerResistance(info.Kind);
            _controller.Stagger(seconds);
        }
    }
}
