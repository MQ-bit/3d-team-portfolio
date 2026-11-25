using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적의 상태가 바뀌는 순간 경고음·특수 행동 소리를 낸다. 적 코드를 고치지 않고 EnemyController.CurrentState만 읽는다.
    /// EnemyThreatBridge가 적마다 붙인다 (11/24: 경고음이 연결되어 있지 않아 추가).
    ///   돌진(ChargeState) → Brute 돌진 경고 / 덮치기(PounceState) → Rogue 덮치기 경고
    ///   자폭 심지(FuseState) → 심지 소리를 상태가 끝날 때까지 반복 / 마법탄·버프(Wizard) → 각자 소리
    ///   (11/25 추가) 기본 공격(AttackState)·Brute 2연타(BruteComboState) → 판정 순간마다 휘두름 (종류별 음높이)
    ///   갑옷 깨짐(ArmorBreakState) / 벽 충돌 기절(WallStunState) / 덮치기 착지(PounceState에서 붙잡기·비틀거림으로 넘어갈 때)
    /// 휘두름은 상태가 바뀐 순간이 아니라 예비 동작(EnemyData.AttackWindup 등)이 끝나는 판정 순간에 낸다.
    /// 예비 동작 중 경직 등으로 상태가 바뀌면 내지 않는다 (상태가 그대로일 때만 시간을 센다).
    /// </summary>
    public sealed class EnemyStateSounds : MonoBehaviour
    {
        private EnemyController _enemy;
        private IEnemyState _last;
        private SoundHandle _fuse;
        private float _swingAt = float.PositiveInfinity;        // 이번 공격 상태에서 휘두름을 낼 시각 (Time.time)
        private float _secondSwingAt = float.PositiveInfinity;  // Brute 2연타의 둘째 휘두름 시각

        private void Awake()
        {
            _enemy = GetComponent<EnemyController>();
        }

        private void OnDisable()
        {
            StopFuse();
            _last = null;
        }

        private void Update()
        {
            if (_enemy == null)
            {
                return;
            }

            IEnemyState state = _enemy.CurrentState;
            if (state == _last)
            {
                TickSwings();
                return;
            }

            _swingAt = _secondSwingAt = float.PositiveInfinity;
            bool wasPouncing = _last is PounceState;

            bool wasFusing = _last is FuseState;
            if (wasFusing)
            {
                StopFuse();
            }

            Vector3 position = transform.position;
            if (state == _enemy.DeadState && _enemy.Type == EnemyType.Bomber)
            {
                // 폭탄병: 심지를 다 태우고 죽었으면 자폭, 그 전에 죽었으면 폭탄이 떨어져 심지 시간 뒤에 터진다 (DroppedBomb)
                if (wasFusing)
                {
                    SoundManager.Play(SoundId.Enemy_BombBlast, position);
                }
                else
                {
                    PlayDroppedBomb(position);
                }
            }

            _last = state;
            switch (state)
            {
                case ChargeState _:
                    SoundManager.Play(SoundId.Enemy_BruteCharge, position);
                    break;
                case PounceState _:
                    SoundManager.Play(SoundId.Enemy_RoguePounce, position);
                    break;
                case GrabState _ when wasPouncing:
                case RogueRecoverState _ when wasPouncing:
                    SoundManager.Play(SoundId.Enemy_RoguePounceLand, position);
                    break;
                case AttackState _:
                    _swingAt = Time.time + Windup;
                    break;
                case BruteComboState _:
                    _swingAt = Time.time + Windup;
                    _secondSwingAt = _swingAt + Mathf.Max(0f, _enemy.Data.ComboGapSeconds) + Mathf.Max(0.01f, _enemy.Data.ComboSecondWindup);
                    break;
                case ArmorBreakState _:
                    SoundManager.Play(SoundId.Enemy_BruteArmorBreak, position);
                    break;
                case WallStunState _:
                    SoundManager.Play(SoundId.Enemy_BruteWallStun, position);
                    break;
                case FuseState _:
                    _fuse = SoundManager.PlayLoop(SoundId.Enemy_BombFuse, gameObject);
                    break;
                case WizardBoltState _:
                    SoundManager.Play(SoundId.Enemy_WizardBolt, position);
                    break;
                case WizardBuffState _:
                    SoundManager.Play(SoundId.Enemy_WizardBuff, position);
                    break;
            }
        }

        private float Windup => _enemy.Data != null ? Mathf.Max(0f, _enemy.Data.AttackWindup) : 0f;

        // 공격 상태가 이어지는 동안 판정 시각이 되면 휘두름을 낸다
        private void TickSwings()
        {
            float now = Time.time;
            if (now >= _swingAt)
            {
                _swingAt = float.PositiveInfinity;
                PlaySwing();
            }

            if (now >= _secondSwingAt)
            {
                _secondSwingAt = float.PositiveInfinity;
                PlaySwing();
            }
        }

        // 적 피격음처럼 종류별 음높이를 준다 (Brute는 낮고 묵직하게)
        private void PlaySwing()
        {
            SoundSettings settings = SoundManager.Settings;
            float pitch = settings != null ? settings.GetEnemyPitch(_enemy.Type) : 1f;
            SoundManager.PlayTuned(SoundId.Enemy_AttackSwing, transform.position, null, pitch, 1f);
        }

        // 떨어진 폭탄: 투하음 → 심지(SpecialWarning초) → 폭발. 폭탄은 따로 놓여 있어 그 자리에서 낸다
        private void PlayDroppedBomb(Vector3 position)
        {
            float fuse = _enemy.Data != null ? _enemy.Data.SpecialWarning : 0f;
            SoundManager.Play(SoundId.Enemy_BombDrop, position);
            if (fuse <= 0f)
            {
                SoundManager.Play(SoundId.Enemy_BombBlast, position);
                return;
            }

            SoundHandle fuseLoop = SoundManager.Play(SoundId.Enemy_BombFuse, position);
            SoundManager.StopAfter(fuseLoop, fuse);
            SoundManager.PlayTuned(SoundId.Enemy_BombBlast, position, null, 1f, 1f, fuse);
        }

        private void StopFuse()
        {
            if (_fuse.IsValid)
            {
                SoundManager.Stop(_fuse);
                _fuse = default;
            }
        }
    }
}
