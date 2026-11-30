using System;
using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 봉인석 부수기 동작 (11/30 송재현). 봉인석 앞에서 F를 누르면 바로 깨지지 않고, 플레이어가 직업에 맞는 동작으로 부순다.
    /// - 광전사: 봉인석으로 다가서며 점프해 도끼로 내려찍는다 (FullBody.Heavy).
    /// - 석궁: 양손으로 번갈아 세 번 쏘고 마지막에 강하게 쏜다 (Arms·Torso 사격 모션 + 반동).
    /// - 마법사: 책을 들어 힘을 모은 뒤 마법을 날린다 (Skill.Prepare → Basic.Attack).
    /// 동작하는 동안은 이동·공격·스킬·회피·상호작용을 모두 막는다 (CharacterInput). 플레이어 스크립트는 고치지 않고 애니메이터 상태만 재생한다.
    /// 시간 값은 모두 애니메이션 클립 길이·타격 시점에 맞춘 연출 값이다. 게임 시간으로 흘러 일시정지하면 같이 멈춘다.
    /// </summary>
    public static class SealBreakAction
    {
        private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

        // 광전사: 점프 내려찍기 (Melee_1H_Attack_Jump_Chop 1.33초, 강공격 Windup 0.73초에 땅을 찍는다)
        private const float ChopImpact = 0.73f;
        private const float ChopEnd = 1.3f;
        private const float ChopReach = 1.2f;          // 내려찍을 때 봉인석과의 거리 (m). 이보다 멀면 다가선다

        // 석궁: 번갈아 세 발(0.4초 클립) + 강하게 한 발 (강공격 Windup 0.18초)
        private static readonly float[] ShotTimes = { 0f, 0.22f, 0.44f };
        private const float HeavyShotAt = 0.75f;
        private const float HeavyShotWindup = 0.18f;
        private const float ShotEnd = 1.35f;

        // 마법사: 책 들기(0.45초) → 힘 모으기 → 시전(Spellcast 0.55초, 평타 Windup 0.27초)
        private const float ChargePulseStep = 0.25f;
        private const float CastAt = 0.9f;
        private const float CastWindup = 0.27f;
        private const float CastEnd = 1.6f;

        // 직업을 모를 때: 짧게 멈췄다가 깬다
        private const float FallbackImpact = 0.3f;

        private const float TurnSeconds = 0.12f;       // 봉인석 쪽으로 몸을 돌리는 시간
        private const float MuzzleHeight = 1.2f;       // 화살·마법이 나가는 높이 (m)
        private const float MuzzleForward = 0.5f;
        private const float MuzzleSide = 0.25f;

        /// <summary>
        /// body가 seal을 부수는 동작을 한다. 타격 순간 onImpact를 부르고(여기서 봉인을 깨고 창살을 연다), 동작이 끝나면 조작을 돌려준다.
        /// Jail이 코루틴으로 돌린다.
        /// </summary>
        public static IEnumerator Play(GameObject body, JailSeal seal, Action onImpact)
        {
            if (body == null || seal == null)
            {
                onImpact?.Invoke();
                yield break;
            }

            CharacterInput.SetEnabled(body, false);
            Animator animator = body.GetComponentInChildren<Animator>();
            if (animator != null && HasParameter(animator, AttackSpeedHash))
            {
                animator.SetFloat(AttackSpeedHash, 1f);
            }

            bool impacted = false;
            void Impact()
            {
                if (impacted)
                {
                    return;
                }

                impacted = true;
                onImpact?.Invoke();
            }

            IEnumerator routine;
            if (body.TryGetComponent(out BerserkerAttack _))
            {
                routine = Chop(body, animator, seal, Impact);
            }
            else if (body.TryGetComponent(out RogueAttack _))
            {
                routine = Shoot(body, animator, seal, Impact);
            }
            else if (body.TryGetComponent(out MageAttack _))
            {
                routine = Cast(body, animator, seal, Impact);
            }
            else
            {
                routine = Fallback(body, seal, Impact);
            }

            while (body != null && routine.MoveNext())
            {
                yield return routine.Current;
            }

            Impact();   // 도중에 끊겨도 감옥은 꼭 열린다
            if (body == null)
            {
                yield break;
            }

            // 결과 화면 등으로 판이 끝났으면 조작을 돌려주지 않는다 (DungeonIntroCamera와 같은 규칙)
            GameFlow flow = UnityEngine.Object.FindFirstObjectByType<GameFlow>();
            if (flow == null || flow.State == RunState.Playing)
            {
                CharacterInput.SetEnabled(body, true);
            }
        }

        // 광전사: 봉인석으로 다가서며 뛰어올라 내려찍는다
        private static IEnumerator Chop(GameObject body, Animator animator, JailSeal seal, Action impact)
        {
            Transform self = body.transform;
            Vector3 stone = seal.transform.position;
            Vector3 start = self.position;
            Vector3 toStone = Flat(stone - start);
            Vector3 end = toStone.magnitude > ChopReach ? start + toStone - toStone.normalized * ChopReach : start;
            body.TryGetComponent(out Rigidbody rigidbody);

            PlayState(animator, "FullBody", "Heavy");
            float elapsed = 0f;
            while (elapsed < ChopImpact)
            {
                elapsed += Time.deltaTime;
                Face(self, stone, elapsed);
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / ChopImpact));
                MoveTo(self, rigidbody, Vector3.Lerp(start, end, t));
                yield return null;
            }

            seal.Strike(1f);
            impact();
            yield return new WaitForSeconds(ChopEnd - ChopImpact);
        }

        // 석궁: 오른손·왼손·오른손으로 쏘고, 마지막에 강하게 쏴서 깬다
        private static IEnumerator Shoot(GameObject body, Animator animator, JailSeal seal, Action impact)
        {
            Transform self = body.transform;
            body.TryGetComponent(out RogueMotionBake recoil);
            float elapsed = 0f;
            int shot = 0;
            bool heavyFired = false;
            bool broke = false;
            while (elapsed < ShotEnd)
            {
                Face(self, seal.transform.position, elapsed);
                if (shot < ShotTimes.Length && elapsed >= ShotTimes[shot])
                {
                    bool right = shot % 2 == 0;
                    PlayState(animator, "Arms", right ? "ShootR" : "ShootL");
                    PlayState(animator, "Torso", right ? "TorsoR" : "TorsoL");
                    if (recoil != null)
                    {
                        recoil.Kick(right ? RogueMotionBake.Right : RogueMotionBake.Left);
                    }

                    seal.Strike(0.45f, Muzzle(self, right ? 1f : -1f));
                    shot++;
                }

                if (!heavyFired && elapsed >= HeavyShotAt)
                {
                    PlayState(animator, "Arms", "Heavy");
                    PlayState(animator, "Torso", "TorsoHeavy");
                    heavyFired = true;
                }

                if (heavyFired && !broke && elapsed >= HeavyShotAt + HeavyShotWindup)
                {
                    broke = true;
                    if (recoil != null)
                    {
                        recoil.Kick(RogueMotionBake.Right);
                        recoil.Kick(RogueMotionBake.Left);
                    }

                    seal.Strike(1f, Muzzle(self, 0f));
                    impact();
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        // 마법사: 책을 들어 힘을 모으면 봉인석이 맥박치듯 울리고, 마법을 날려 깬다
        private static IEnumerator Cast(GameObject body, Animator animator, JailSeal seal, Action impact)
        {
            Transform self = body.transform;
            PlayState(animator, "Skill", "Prepare");
            float elapsed = 0f;
            float nextPulse = ChargePulseStep;
            bool cast = false;
            bool broke = false;
            while (elapsed < CastEnd)
            {
                Face(self, seal.transform.position, elapsed);
                if (!cast && elapsed >= nextPulse && elapsed < CastAt)
                {
                    seal.Strike(0.25f + 0.25f * elapsed / CastAt);   // 힘이 모일수록 세게 울린다
                    nextPulse += ChargePulseStep;
                }

                if (!cast && elapsed >= CastAt)
                {
                    PlayState(animator, "Skill", "Empty");
                    PlayState(animator, "Basic", "Attack");
                    cast = true;
                }

                if (cast && !broke && elapsed >= CastAt + CastWindup)
                {
                    broke = true;
                    seal.Strike(1f, Muzzle(self, 0f));
                    impact();
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private static IEnumerator Fallback(GameObject body, JailSeal seal, Action impact)
        {
            float elapsed = 0f;
            while (elapsed < FallbackImpact)
            {
                elapsed += Time.deltaTime;
                Face(body.transform, seal.transform.position, elapsed);
                yield return null;
            }

            seal.Strike(1f);
            impact();
        }

        // ── 도움 ──

        private static void PlayState(Animator animator, string layerName, string stateName)
        {
            if (animator == null)
            {
                return;
            }

            int layer = animator.GetLayerIndex(layerName);
            int state = Animator.StringToHash(layerName + "." + stateName);
            if (layer >= 0 && animator.HasState(layer, state))
            {
                animator.CrossFadeInFixedTime(state, 0.08f, layer, 0f);
            }
        }

        // 봉인석 쪽으로 몸을 돌린다 (처음 TurnSeconds 동안 부드럽게, 그 뒤엔 그대로 본다)
        private static void Face(Transform self, Vector3 target, float elapsed)
        {
            Vector3 direction = Flat(target - self.position);
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            var look = Quaternion.LookRotation(direction);
            self.rotation = elapsed >= TurnSeconds ? look : Quaternion.Slerp(self.rotation, look, Mathf.Clamp01(elapsed / TurnSeconds));
        }

        private static void MoveTo(Transform self, Rigidbody rigidbody, Vector3 position)
        {
            position.y = self.position.y;
            if (rigidbody != null)
            {
                rigidbody.position = position;
                if (!rigidbody.isKinematic)
                {
                    rigidbody.linearVelocity = Vector3.zero;
                }
            }

            self.position = position;
        }

        // 화살·마법이 나가는 자리. side: 오른손 +1, 왼손 -1, 가운데 0
        private static Vector3 Muzzle(Transform self, float side)
        {
            return self.position + Vector3.up * MuzzleHeight + self.forward * MuzzleForward + self.right * (MuzzleSide * side);
        }

        private static Vector3 Flat(Vector3 vector)
        {
            vector.y = 0f;
            return vector;
        }

        private static bool HasParameter(Animator animator, int hash)
        {
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash == hash)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
