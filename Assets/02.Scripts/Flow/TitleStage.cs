using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BoneBreaker
{
    /// <summary>
    /// 타이틀 배경 무대의 움직임 (11/29 송재현). 무대는 TitleStageBuilder가 만든 던전 홀이고,
    /// 악당이 풀려나기 전 해골 군단의 평화로운 하루를 보여 준다 (보초·청소·수다·짐 나르기).
    /// 해골마다 동작을 반복해서 입힌다. 봉인된 감옥 안에는 플레이어(광전사)가 갇혀 있다: 시작할 때 감옥 자리(Jail.CellPoint)에
    /// 직업 모습(ClassPrefabs, 겉모습만)을 세우고 대기 동작을 반복한다 (직업 선택 무대와 같은 방식).
    /// 11/29: 같은 동작이 짧게 되풀이돼 보이지 않게, 쉬는 동작(RestClip)이 있으면 동작 한 번 → 쉬기(RestSeconds 사이 무작위) → 다시 동작으로
    /// 번갈아 돈다 (둘 사이는 부드럽게 섞는다). 해골마다 재생 속도도 조금씩 달리해 박자가 맞지 않게 한다.
    /// 11/29: 짝(Group이 같은 해골)은 한 박자로 같이 움직인다. 같은 마디 동안 역할(Role) 0은 동작·1은 쉬기, 다음 마디는 반대로 바뀐다
    /// (수다: 한 명이 말하면 한 명이 듣는다). 역할이 같으면 같은 동작을 함께 한다 (보초 둘).
    /// 짝은 속도를 1로 맞춘다. 마디 길이는 짝의 첫 해골 RestSeconds 사이 무작위 (지금 동작 길이보다 짧지는 않게).
    /// 값은 모두 연출 값이다.
    /// </summary>
    public sealed class TitleStage : MonoBehaviour
    {
        private const float BlendSeconds = 0.3f;

        [System.Serializable]
        public struct Actor
        {
            public Animator Animator;
            public AnimationClip Clip;
            [Tooltip("연출 값. 동작을 시작할 위치 (0~1, 여럿이 똑같이 움직이지 않게)")]
            [Range(0f, 1f)] public float Offset;
            [Tooltip("동작 사이에 쉬는 동작 (비우면 동작만 되풀이)")]
            public AnimationClip RestClip;
            [Tooltip("연출 값. 쉬는 시간 (초, 최소~최대 사이 무작위)")]
            public Vector2 RestSeconds;
            [Tooltip("연출 값. 재생 속도 범위 (시작할 때 이 사이 무작위)")]
            public Vector2 Speed;
            [Tooltip("짝 번호 (0 = 혼자). 같은 번호끼리 한 박자로 움직인다")]
            public int Group;
            [Tooltip("짝 안의 역할 (0 또는 1). 한 마디 동안 0이 동작하면 1은 쉬고, 다음 마디는 반대")]
            public int Role;
        }

        private sealed class GroupState
        {
            public readonly List<Runner> Members = new();
            public bool Swapped;
            public float End;
        }

        private sealed class Runner
        {
            public PlayableGraph Graph;
            public AnimationMixerPlayable Mixer;
            public AnimationClipPlayable Action;
            public AnimationClipPlayable Rest;
            public float ActionLength;
            public float RestLength;
            public Vector2 RestSeconds;
            public bool Resting;
            public float PhaseEnd;
            public float Weight;   // 쉬는 동작 비중 (0 = 동작, 1 = 쉬기)
            public int Group;
            public int Role;
        }

        [SerializeField] private Actor[] _actors = System.Array.Empty<Actor>();

        [Header("감옥에 갇힌 플레이어")]
        [SerializeField] private ClassPrefabs _classPrefabs;
        [SerializeField] private Jail _jail;
        [SerializeField] private ClassType _prisonerClass = ClassType.Berserker;
        [Tooltip("갇힌 플레이어의 대기 동작")]
        [SerializeField] private AnimationClip _prisonerClip;
        [Tooltip("연출 값. 창살 쪽으로 내세우는 거리 (m, 직업 선택 무대와 같은 값)")]
        [SerializeField] private float _prisonerForward = 1.4f;
        [Tooltip("연출 값. 옆으로 비키는 거리 (m, 감옥 자리 기준 오른쪽 +). 문 앞에서 봉인석을 닦는 경비병에 가리지 않게")]
        [SerializeField] private float _prisonerSide = -0.6f;

        private readonly List<Runner> _runners = new();
        private readonly Dictionary<int, GroupState> _groups = new();

        private void Start()
        {
            SpawnPrisoner();
            foreach (Actor actor in _actors)
            {
                Runner runner = Play(actor.Animator, actor.Clip, actor.Offset, actor.RestClip, actor.RestSeconds,
                    actor.Group != 0 ? Vector2.one : actor.Speed);
                if (runner == null || actor.Group == 0 || !runner.Rest.IsValid())
                {
                    continue;
                }

                runner.Group = actor.Group;
                runner.Role = actor.Role;
                if (!_groups.TryGetValue(actor.Group, out GroupState group))
                {
                    group = new GroupState();
                    _groups.Add(actor.Group, group);
                }

                group.Members.Add(runner);
            }

            foreach (GroupState group in _groups.Values)
            {
                StartBeat(group, Time.unscaledTime);
            }
        }

        private void SpawnPrisoner()
        {
            GameObject prefab = _classPrefabs != null ? _classPrefabs.Get(_prisonerClass) : null;
            if (prefab == null || _jail == null)
            {
                return;
            }

            GameObject prisoner = CutsceneUtility.SpawnVisual(prefab, _jail.CellPoint, "Prisoner_" + _prisonerClass, false);
            if (prisoner == null)
            {
                return;
            }

            prisoner.transform.localPosition += Vector3.forward * _prisonerForward + Vector3.right * _prisonerSide;
            Play(prisoner.GetComponentInChildren<Animator>(), _prisonerClip, 0f, null, Vector2.zero, Vector2.one);
        }

        private Runner Play(Animator animator, AnimationClip clip, float offset, AnimationClip restClip, Vector2 restSeconds, Vector2 speed)
        {
            if (animator == null || clip == null)
            {
                return null;
            }

            animator.applyRootMotion = false;
            float rate = speed.y > 0f ? Random.Range(Mathf.Min(speed.x, speed.y), Mathf.Max(speed.x, speed.y)) : 1f;
            var runner = new Runner
            {
                Graph = PlayableGraph.Create("TitleActor"),
                ActionLength = clip.length,
                RestSeconds = restSeconds,
            };
            runner.Graph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            runner.Mixer = AnimationMixerPlayable.Create(runner.Graph, 2);
            runner.Action = AnimationClipPlayable.Create(runner.Graph, clip);
            runner.Action.SetSpeed(rate);
            runner.Graph.Connect(runner.Action, 0, runner.Mixer, 0);
            if (restClip != null)
            {
                runner.Rest = AnimationClipPlayable.Create(runner.Graph, restClip);
                runner.Rest.SetSpeed(rate);
                runner.RestLength = restClip.length;
                runner.Graph.Connect(runner.Rest, 0, runner.Mixer, 1);
            }

            // 시작 자리: 쉬는 동작이 있으면 Offset만큼 쉬다가 시작해 서로 엇갈리게 한다
            if (restClip != null)
            {
                runner.Resting = true;
                runner.Weight = 1f;
                runner.PhaseEnd = Time.unscaledTime + offset * Mathf.Max(restSeconds.y, 0.1f);
            }
            else
            {
                runner.Action.SetTime(offset * clip.length);
            }

            ApplyWeights(runner);
            AnimationPlayableOutput.Create(runner.Graph, "Animation", animator).SetSourcePlayable(runner.Mixer);
            runner.Graph.Play();
            _runners.Add(runner);
            return runner;
        }

        // 짝의 새 마디: 역할에 따라 동작·쉬기를 처음부터 다시 시작하고 마디 끝 시각을 정한다
        private static void StartBeat(GroupState group, float now)
        {
            float longest = 0f;
            foreach (Runner member in group.Members)
            {
                bool acting = (member.Role == 0) != group.Swapped;
                member.Resting = !acting;
                if (acting)
                {
                    member.Action.SetTime(0);
                    longest = Mathf.Max(longest, member.ActionLength);
                }
                else
                {
                    member.Rest.SetTime(0);
                }
            }

            Vector2 range = group.Members[0].RestSeconds;
            group.End = now + Mathf.Max(longest, Random.Range(range.x, range.y));
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            foreach (GroupState group in _groups.Values)
            {
                if (now >= group.End)
                {
                    group.Swapped = !group.Swapped;
                    StartBeat(group, now);
                }
            }

            foreach (Runner runner in _runners)
            {
                if (!runner.Graph.IsValid())
                {
                    continue;
                }

                if (runner.Group != 0)
                {
                    // 짝: 마디가 이어지는 동안 동작·쉬기를 되풀이한다 (바꾸는 건 마디가 정한다)
                    Wrap(runner.Resting ? runner.Rest : runner.Action, runner.Resting ? runner.RestLength : runner.ActionLength);
                    runner.Weight = Mathf.MoveTowards(runner.Weight, runner.Resting ? 1f : 0f, Time.unscaledDeltaTime / BlendSeconds);
                    ApplyWeights(runner);
                    continue;
                }

                if (!runner.Rest.IsValid())
                {
                    Wrap(runner.Action, runner.ActionLength);
                    continue;
                }

                if (runner.Resting)
                {
                    Wrap(runner.Rest, runner.RestLength);
                    if (now >= runner.PhaseEnd)
                    {
                        runner.Resting = false;
                        runner.Action.SetTime(0);
                    }
                }
                else if (runner.Action.GetTime() >= runner.ActionLength)
                {
                    // 동작 한 번이 끝나면 쉰다 (쉬는 동작은 처음부터)
                    runner.Resting = true;
                    runner.Rest.SetTime(0);
                    runner.PhaseEnd = now + Random.Range(runner.RestSeconds.x, runner.RestSeconds.y);
                }

                runner.Weight = Mathf.MoveTowards(runner.Weight, runner.Resting ? 1f : 0f, Time.unscaledDeltaTime / BlendSeconds);
                ApplyWeights(runner);
            }
        }

        private static void Wrap(AnimationClipPlayable playable, float length)
        {
            if (length > 0f && playable.GetTime() >= length)
            {
                playable.SetTime(playable.GetTime() % length);
            }
        }

        private static void ApplyWeights(Runner runner)
        {
            bool hasRest = runner.Rest.IsValid();
            runner.Mixer.SetInputWeight(0, hasRest ? 1f - runner.Weight : 1f);
            runner.Mixer.SetInputWeight(1, hasRest ? runner.Weight : 0f);
        }

        private void OnDestroy()
        {
            foreach (Runner runner in _runners)
            {
                if (runner.Graph.IsValid())
                {
                    runner.Graph.Destroy();
                }
            }

            _runners.Clear();
        }
    }
}
