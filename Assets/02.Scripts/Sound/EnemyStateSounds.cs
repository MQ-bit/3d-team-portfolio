using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적의 상태가 바뀌는 순간 경고음·특수 행동 소리를 낸다. 적 코드를 고치지 않고 EnemyController.CurrentState만 읽는다.
    /// EnemyThreatBridge가 적마다 붙인다 (11/24: 경고음이 연결되어 있지 않아 추가).
    ///   돌진(ChargeState) → Brute 돌진 경고 / 덮치기(PounceState) → Rogue 덮치기 경고
    ///   자폭 심지(FuseState) → 심지 소리를 상태가 끝날 때까지 반복 / 마법탄·버프(Wizard) → 각자 소리
    /// </summary>
    public sealed class EnemyStateSounds : MonoBehaviour
    {
        private EnemyController _enemy;
        private IEnemyState _last;
        private SoundHandle _fuse;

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
                return;
            }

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
