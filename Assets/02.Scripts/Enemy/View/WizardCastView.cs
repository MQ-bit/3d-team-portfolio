using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 버프 시전 연출 (Docs/PossessionVFX.md). WizardBuffState가 시전 시작·진행·끝을 알리고, WizardBehaviour가 버프를 건 적마다 혼령을 보낸다.
    /// 시전 중: 지팡이 끝 빛(진행될수록 커짐)·검은 연기·몸 오라·곁에 뜬 마법책. 다 걸면 받는 적마다 해골 혼령이 날아가 유령이 내려앉고 눈에 불이 붙는다.
    /// 필드를 비우면 그 연출만 빠지고 버프는 그대로 동작한다. 컴포넌트가 없어도 동작한다 (폭탄병 BomberFuseView와 같은 방식).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WizardCastView : MonoBehaviour
    {
        [Header("시전")]
        [Tooltip("지팡이 끝 (혼령이 나가고 시전 빛이 모이는 곳). 비우면 머리 위")]
        [SerializeField] private Transform _staffTip;

        [Tooltip("시전 중 지팡이 끝에 모이는 빛 (EyeFire 재질, 반복). 시전이 진행될수록 커진다")]
        [SerializeField] private ParticleSystem _castGlow;

        [Tooltip("시전 중 마법사 둘레에 감기는 검은 연기 (DarkSmoke 재질, 반복)")]
        [SerializeField] private ParticleSystem _castSmoke;

        [Tooltip("시전하는 동안 마법사 몸에 일렁이는 오라 (재욱님 MageAuraVfx 재사용, 모델에 붙임). 비우면 없음")]
        [SerializeField] private MageAuraVfx _castAura;

        [Tooltip("시전하는 동안 곁에 떠서 책장이 넘어가는 빛나는 책 (VFX_Enemy_Spellbook, 마법사 자식). 비우면 없음")]
        [SerializeField] private SpellbookVfx _castBook;

        [Header("빙의")]
        [Tooltip("버프 받은 적에게 붙는 유령·눈 불 (VFX_Enemy_Possession). 비우면 연출 없이 버프만")]
        [SerializeField] private PossessionVfx _possessionVfx;

        [Tooltip("지팡이 끝에서 버프 받는 적에게 날아가는 해골 혼령 (VFX_Enemy_PossessionSpirit). 비우면 혼령 없이 바로 빙의 연출")]
        [SerializeField] private PossessionSpirit _spiritPrefab;

        [Tooltip("혼령을 하나씩 내보내는 간격(초). 연출 값 (데모 0.1)")]
        [SerializeField, Min(0f)] private float _spiritInterval = 0.1f;

        private readonly List<PossessionSpirit> _spirits = new List<PossessionSpirit>();

        /// <summary>시전을 시작한다: 오라·책·지팡이 빛·연기를 켠다.</summary>
        public void BeginCast()
        {
            if (_castAura != null)
                _castAura.Show();
            if (_castBook != null)
                _castBook.Show();
            SetCastParticles(true, 0f);
        }

        /// <summary>시전 진행도(0~1)만큼 지팡이 끝 빛을 키운다.</summary>
        public void SetProgress(float progress)
        {
            SetCastParticles(true, progress);
        }

        /// <summary>시전이 끝난다. released = 다 걸고 끝남(오라·책이 천천히 사라짐), false = 끊김(빨리 거둠). 시전마다 한 번만 부른다.</summary>
        public void EndCast(bool released)
        {
            SetCastParticles(false, released ? 1f : 0f);
            if (_castAura != null)
                _castAura.Hide(!released);
            if (_castBook != null)
                _castBook.Hide(!released);
        }

        /// <summary>order번째로 버프를 받은 적에게 지팡이 끝에서 혼령을 보낸다 (order × 간격 뒤 출발). 도착하면 빙의 연출.</summary>
        public void SendSpirit(EnemyController ally, int order)
        {
            if (_possessionVfx == null)
                return;

            if (_spiritPrefab == null)
            {
                ally.Haste.ShowPossession(_possessionVfx);
                return;
            }

            Vector3 from = _staffTip != null ? _staffTip.position : transform.position + Vector3.up * 2f;
            GetIdleSpirit().Launch(from, ally, order * _spiritInterval, _possessionVfx);
        }

        private void SetCastParticles(bool visible, float progress)
        {
            if (_castGlow != null)
            {
                if (visible && !_castGlow.isPlaying)
                    _castGlow.Play(true);
                else if (!visible && _castGlow.isPlaying)
                    _castGlow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _castGlow.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(progress));
            }

            if (_castSmoke != null)
            {
                if (visible && !_castSmoke.isPlaying)
                    _castSmoke.Play(true);
                else if (!visible && _castSmoke.isPlaying)
                    _castSmoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private PossessionSpirit GetIdleSpirit()
        {
            foreach (PossessionSpirit spirit in _spirits)
            {
                if (spirit != null && !spirit.IsBusy)
                    return spirit;
            }

            // 마법탄처럼 부모 없이 만들어 다시 쓴다 (마법사가 죽어도 날아가던 혼령은 도착한다)
            PossessionSpirit created = Instantiate(_spiritPrefab);
            created.name = $"{_spiritPrefab.name} ({name})";
            created.gameObject.SetActive(false);
            _spirits.Add(created);
            return created;
        }

        private void OnDestroy()
        {
            foreach (PossessionSpirit spirit in _spirits)
            {
                if (spirit != null)
                    Destroy(spirit.gameObject);
            }
        }
    }
}
