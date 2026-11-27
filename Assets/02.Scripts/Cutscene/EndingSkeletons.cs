using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// 탈출 엔딩의 해골들 (11/27 송재현). 플레이어가 악당 쪽이라는 걸 엔딩에서도 느끼게, 탈출을 막으려던 해골들이
/// 말풍선으로 애원·불평하다가 문과 함께 날아간다.
/// - 해골마다 자리·방향과 박자(Beat) 목록을 갖는다. 박자 시각은 엔딩 Timeline 시간(초)이고, 그때 동작을 바꾸고·말하고·밀려난다.
/// - 동작은 클립을 직접 재생한다 (Animator 컨트롤러를 비우고 PlayableGraph를 수동으로 돌린다). Timeline을 다시 만들지 않으려고 Timeline 밖에서 돈다.
/// - 말풍선은 게임과 같은 SpeechBubbles·SpeechBubbleView를 쓴다. 엔딩 씬엔 핑 시스템이 없어서 여기서 Tick을 부른다.
/// 내용(대사·시각·클립)은 EndingSceneBuilder의 「Setup Ending Skeleton Story」 메뉴가 채운다. 수치는 모두 연출 값이다.
/// </summary>
public sealed class EndingSkeletons : MonoBehaviour
{
    private static readonly Color BoneTint = new Color(0.93f, 0.88f, 0.74f);

    [Serializable]
    public struct Beat
    {
        [Tooltip("엔딩 Timeline 시간 (초)")]
        public float Time;
        [Tooltip("이때부터 재생할 동작. 비우면 하던 동작을 이어 간다")]
        public AnimationClip Clip;
        public bool Loop;
        [Tooltip("말풍선 대사. 비우면 말하지 않는다")]
        public string Line;
        [Tooltip("MoveSeconds가 0보다 크면 이 자리(이 오브젝트 기준)로 밀려난다")]
        public Vector3 MoveTo;
        public float MoveSeconds;
        [Tooltip("밀려나는 동안 뜨는 높이 (m)")]
        public float Hop;
        [Tooltip("밀려나는 동안 도는 각도 (도)")]
        public float Spin;
    }

    [Serializable]
    public struct Actor
    {
        public string Name;
        public GameObject Prefab;
        [Tooltip("이 오브젝트 기준 자리")]
        public Vector3 Position;
        [Tooltip("바라보는 방향 (도, 0이 +Z)")]
        public float Yaw;
        [Tooltip("말풍선이 떠 있는 시간 (초)")]
        public float BubbleSeconds;
        public Beat[] Beats;
    }

    private sealed class Running
    {
        public Actor Data;
        public Transform Slot;
        public PlayableGraph Graph;
        public AnimationPlayableOutput Output;
        public AnimationClipPlayable Playable;
        public AnimationClip Clip;
        public bool Loop;
        public float ClipStart;
        public int Next;
        public float MoveStart = -1f;
        public float MoveSeconds;
        public Vector3 MoveFrom;
        public Vector3 MoveTo;
        public float Hop;
        public float YawFrom;
        public float Spin;
    }

    [SerializeField] private CutscenePlayer _player;
    [SerializeField] private Actor[] _actors;

    private readonly List<Running> _running = new();
    private float _startTime;
    private bool _done;

    private void Start()
    {
        SpeechBubbles.Clear();
        if (FindFirstObjectByType<SpeechBubbleView>() == null)
        {
            new GameObject("SpeechBubbles").AddComponent<SpeechBubbleView>();
        }

        _startTime = Time.time;
        foreach (Actor actor in _actors ?? Array.Empty<Actor>())
        {
            Spawn(actor);
        }

        if (_player != null)
        {
            _player.Finished += OnFinished;
        }
    }

    private void OnDestroy()
    {
        if (_player != null)
        {
            _player.Finished -= OnFinished;
        }

        foreach (Running running in _running)
        {
            SpeechBubbles.ClearStyle(running.Slot);
            if (running.Graph.IsValid())
            {
                running.Graph.Destroy();
            }
        }

        SpeechBubbles.Clear();
    }

    // 엔딩이 끝나면(건너뛰기 포함) 말풍선을 치워 후일담·결과 화면에 남지 않게 한다
    private void OnFinished()
    {
        _done = true;
        SpeechBubbles.Clear();
    }

    private void Spawn(Actor actor)
    {
        Transform slot = new GameObject("Skeleton_" + actor.Name).transform;
        slot.SetParent(transform, false);
        slot.localPosition = actor.Position;
        slot.localRotation = Quaternion.Euler(0f, actor.Yaw, 0f);

        GameObject visual = CutsceneUtility.SpawnVisual(actor.Prefab, slot, actor.Name, true);
        Animator animator = visual != null ? visual.GetComponentInChildren<Animator>() : null;
        if (animator == null)
        {
            Debug.LogWarning($"[EndingSkeletons] {actor.Name}: 프리팹이나 Animator가 없어 세우지 않습니다.", this);
            Destroy(slot.gameObject);
            return;
        }

        animator.applyRootMotion = false;
        var running = new Running { Data = actor, Slot = slot };
        running.Graph = PlayableGraph.Create("EndingSkeleton_" + actor.Name);
        running.Graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        running.Output = AnimationPlayableOutput.Create(running.Graph, "Body", animator);
        SpeechBubbles.SetStyle(slot, new SpeechBubbles.SpeakerStyle { Tint = BoneTint, Seconds = actor.BubbleSeconds });
        _running.Add(running);
    }

    private void Update()
    {
        if (_done)
        {
            return;
        }

        float now = _player != null && _player.Director != null ? (float)_player.Director.time : Time.time - _startTime;
        foreach (Running running in _running)
        {
            Beat[] beats = running.Data.Beats ?? Array.Empty<Beat>();
            while (running.Next < beats.Length && now >= beats[running.Next].Time)
            {
                Apply(running, beats[running.Next], now);
                running.Next++;
            }

            Animate(running, now);
            Move(running, now);
        }

        SpeechBubbles.Tick();
    }

    private void Apply(Running running, Beat beat, float now)
    {
        if (beat.Clip != null)
        {
            if (running.Playable.IsValid())
            {
                running.Playable.Destroy();
            }

            running.Playable = AnimationClipPlayable.Create(running.Graph, beat.Clip);
            running.Playable.SetApplyFootIK(false);
            running.Output.SetSourcePlayable(running.Playable);
            running.Clip = beat.Clip;
            running.Loop = beat.Loop;
            running.ClipStart = now;
        }

        if (!string.IsNullOrEmpty(beat.Line))
        {
            SpeechBubbles.Say(running.Slot, beat.Line, SpeechKind.Accept);
        }

        if (beat.MoveSeconds > 0f)
        {
            running.MoveStart = now;
            running.MoveSeconds = beat.MoveSeconds;
            running.MoveFrom = running.Slot.localPosition;
            running.MoveTo = beat.MoveTo;
            running.Hop = beat.Hop;
            running.YawFrom = running.Slot.localEulerAngles.y;
            running.Spin = beat.Spin;
        }
    }

    // 반복 동작은 감고, 한 번짜리는 마지막 자세에서 멈춘다
    private static void Animate(Running running, float now)
    {
        if (!running.Playable.IsValid() || running.Clip == null)
        {
            return;
        }

        float length = Mathf.Max(0.01f, running.Clip.length);
        float t = now - running.ClipStart;
        running.Playable.SetTime(running.Loop ? t % length : Mathf.Min(t, length - 0.001f));
        running.Graph.Evaluate();
    }

    // 밀려날 때: 빨리 나가다 느려지고(ease-out), 가운데에서 가장 높이 뜬다
    private static void Move(Running running, float now)
    {
        if (running.MoveStart < 0f)
        {
            return;
        }

        float t = Mathf.Clamp01((now - running.MoveStart) / running.MoveSeconds);
        float eased = 1f - (1f - t) * (1f - t);
        var position = Vector3.Lerp(running.MoveFrom, running.MoveTo, eased);
        position.y += running.Hop * 4f * t * (1f - t);
        running.Slot.localPosition = position;
        running.Slot.localRotation = Quaternion.Euler(0f, running.YawFrom + running.Spin * eased, 0f);
        if (t >= 1f)
        {
            running.MoveStart = -1f;
        }
    }
}
