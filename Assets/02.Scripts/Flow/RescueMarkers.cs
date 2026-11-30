using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥에 붙잡힌 동료의 구출 요청 (JU19).
    /// 11/26: 갇힌 동료 초상화 아이콘(늘 떠 있던 다음 구출 대상 표시)을 없앴다. 길 안내는 길잡이 빛(Wayfinder)이 맡고,
    /// 대신 플레이어가 MapRules.RescueCallDistance 안에 오면 갇힌 동료가 감옥 쪽에서 말풍선으로 "여기야, 구해 줘"를 외친다.
    /// 말은 직업 성격에 맞춘 대사(_callLines)를 돌아가며 RescueCallInterval마다 하고, 말풍선은 직업색 테두리 + 초상화이며
    /// 감옥이 화면 밖이면 그쪽 화면 가장자리에 붙어 화살표로 방향을 가리킨다 (SpeechBubbles 말하는 대상 모양, 그리기는 SpeechBubbleView).
    /// 11/26: 구하지 않고 지나치면(한 번 부르는 거리 안에 들어왔다가 벗어나면) 멀리서도 RescueFarCallInterval마다
    /// "나도 데려가" 대사(_farCallLines)로 계속 부른다. 말풍선은 화면 가장자리에 붙어 감옥 쪽을 가리킨다.
    /// 11/26: 탈출구 "출구" 표시도 없앴다. 탈출구는 문 위 빛기둥(EscapeBeacon)으로 알아본다.
    /// 동료 목록은 CompanionSpawner가 만든 것을 직접 돈다.
    /// </summary>
    public sealed class RescueMarkers : MonoBehaviour
    {
        // 연출 값: 구출 요청 말풍선이 떠 있는 시간 (초, 실제 시간)
        private const float CallBubbleSeconds = 2.6f;

        [Serializable]
        private struct Portrait
        {
            public ClassType ClassType;
            public Sprite Sprite;
        }

        [Serializable]
        private struct CallLines
        {
            public ClassType ClassType;
            public string[] Lines;
        }

        private sealed class Caller
        {
            public float NextAt;
            public int LastLine = -1;
            public bool InRange;
            public bool Heard;      // 한 번이라도 부르는 거리 안에 들어왔는지 (그 뒤 멀어지면 지나친 것)
            public int LastFarLine = -1;
        }

        [Tooltip("갇힌 동료 목록을 읽는다 (같은 Run 프리팹의 CompanionSpawner)")]
        [SerializeField] private CompanionSpawner _spawner;
        [Tooltip("직업별 초상화 (04.Art/UI/HUD/Portrait_*)")]
        [SerializeField] private Portrait[] _portraits;
        [Tooltip("갇힌 동료가 구출을 부르는 대사 (직업 성격대로: 광전사 거칠고 호기롭게, 쌍석궁 가볍고 재빠르게, 메이지 차분하게)")]
        [SerializeField]
        private CallLines[] _callLines =
        {
            new CallLines
            {
                ClassType = ClassType.Berserker,
                Lines = new[] { "어이! 여기다, 이쪽!", "이 창살만 아니었어도 다 부쉈다!", "꺼내 줘! 같이 부숴 주마!", "여기 갇혔다! 빨리 와라!" },
            },
            new CallLines
            {
                ClassType = ClassType.Crossbow,
                Lines = new[] { "쉿, 여기야 여기!", "이쪽이야! 꺼내 주면 은혜는 갚을게!", "여기 갇혔어! 석궁만 있었어도…", "어이, 이쪽 좀 봐!" },
            },
            new CallLines
            {
                ClassType = ClassType.Mage,
                Lines = new[] { "이쪽이야… 봉인 때문에 못 나가.", "사슬만 풀어 주면 함께 싸울게.", "마력이 막혔어… 도와줘!", "여기야, 목소리 나는 쪽으로!" },
            },
        };
        [Tooltip("구하지 않고 지나친 뒤 멀리서 부르는 대사 (11/26)")]
        [SerializeField]
        private CallLines[] _farCallLines =
        {
            new CallLines
            {
                ClassType = ClassType.Berserker,
                Lines = new[] { "어이! 나도 데려가라!", "그냥 가는 거냐?! 돌아와!", "나 없이 버틸 수 있겠어?!", "여기 두고 가지 마라!" },
            },
            new CallLines
            {
                ClassType = ClassType.Crossbow,
                Lines = new[] { "잠깐, 나도 데려가!", "설마 그냥 가는 거야?", "돌아와! 화살 한 발이라도 보탤게!", "나 여기 있다니까!" },
            },
            new CallLines
            {
                ClassType = ClassType.Mage,
                Lines = new[] { "…나도 데려가 줘.", "두고 가지 마… 아직 싸울 수 있어.", "돌아와 줘, 혼자는 위험해.", "여기 있어… 잊지 마." },
            },
        };
        [Tooltip("직업색을 찾지 못했을 때 테두리·화살표 색 (미니맵 감옥 아이콘과 같은 주황)")]
        [SerializeField] private Color _color = new Color(1f, 0.65f, 0.2f);

        [Tooltip("구출 요청 거리·간격(RescueCallDistance·RescueCallInterval)을 읽는 맵 규칙. 비우면 24m·6초")]
        [SerializeField] private Generation.MapRules _mapRules;

        private readonly Dictionary<Companion, Caller> _callers = new Dictionary<Companion, Caller>();

        private void Awake()
        {
            if (_spawner == null)
            {
                Debug.LogError($"[RescueMarkers] {name}: CompanionSpawner가 비어 있어 구출 표시를 하지 않습니다.", this);
                enabled = false;
                return;
            }
        }

        private void LateUpdate()
        {
            Vector3 player = Party.HasPlayer ? Party.Player.Object.transform.position : Vector3.zero;
            UpdateCalls(player);
        }

        // 거리 안의 갇힌 동료가 감옥 쪽에서 구출을 부른다. 처음 들어오면 바로, 그 뒤로는 간격마다 다른 대사로
        private void UpdateCalls(Vector3 player)
        {
            float distance = _mapRules != null ? _mapRules.RescueCallDistance : 24f;
            float interval = _mapRules != null ? _mapRules.RescueCallInterval : 6f;
            float farInterval = _mapRules != null ? _mapRules.RescueFarCallInterval : 12f;
            float now = Time.unscaledTime;
            foreach (Companion companion in _spawner.Spawned)
            {
                if (companion == null)
                {
                    continue;
                }

                if (!_callers.TryGetValue(companion, out Caller caller))
                {
                    caller = new Caller();
                    _callers.Add(companion, caller);
                }

                bool jailed = Party.HasPlayer && IsJailed(companion);
                bool inRange = jailed && (companion.transform.position - player).sqrMagnitude <= distance * distance;
                // 구하지 않고 지나쳤으면 멀리서도 계속 부른다
                bool farCall = jailed && !inRange && caller.Heard && farInterval > 0f;
                if (!inRange && !farCall)
                {
                    if (caller.InRange)
                    {
                        caller.InRange = false;
                        SpeechBubbles.ClearStyle(companion.transform);
                    }

                    continue;
                }

                if (inRange && !caller.InRange)
                {
                    caller.InRange = true;
                    caller.Heard = true;
                    caller.NextAt = now;
                }
                else if (farCall && caller.InRange)
                {
                    // 막 벗어났다: 조금 있다가 "나도 데려가"로 부른다
                    caller.InRange = false;
                    caller.NextAt = now + interval;
                }

                if (now < caller.NextAt)
                {
                    continue;
                }

                caller.NextAt = now + (inRange ? interval : farInterval);
                string line = inRange ? PickLine(_callLines, companion.Class, ref caller.LastLine)
                    : PickLine(_farCallLines, companion.Class, ref caller.LastFarLine);
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                // 말하기 직전마다 모양을 다시 정한다 (판을 다시 시작하면 SpeechBubbles.Clear가 지운다)
                SpeechBubbles.SetStyle(companion.transform, new SpeechBubbles.SpeakerStyle
                {
                    Tint = ClassColor(companion),
                    Portrait = FindPortrait(companion.Class),
                    PinToEdge = true,
                    Seconds = CallBubbleSeconds,
                });
                SpeechBubbles.Say(companion.transform, line, SpeechKind.Alert);
            }
        }

        // 그 직업 대사 중 방금 한 말이 아닌 것을 무작위로
        private static string PickLine(CallLines[] table, ClassType classType, ref int lastLine)
        {
            if (table == null)
            {
                return null;
            }

            foreach (CallLines entry in table)
            {
                if (entry.ClassType != classType || entry.Lines == null || entry.Lines.Length == 0)
                {
                    continue;
                }

                int count = entry.Lines.Length;
                int pick = UnityEngine.Random.Range(0, count);
                if (count > 1 && pick == lastLine)
                {
                    pick = (pick + 1 + UnityEngine.Random.Range(0, count - 1)) % count;
                }

                lastLine = pick;
                return entry.Lines[pick];
            }

            return null;
        }

        private static bool IsJailed(Companion companion) =>
            companion.State == RescueState.Jailed && companion.gameObject.activeInHierarchy;

        // 동료 뇌가 들고 있는 설정(GameConfig)에서 직업색을 읽는다. 갇힌 동안 뇌는 꺼져 있어도 설정은 있다
        private Color ClassColor(Companion companion)
        {
            if (companion.TryGetComponent(out CompanionBrain brain) && brain.Config != null && brain.Config.Companion != null
                && brain.Config.Companion.TryGetProfile(companion.Class, out CompanionClassProfile profile))
            {
                return new Color(profile.Tint.r, profile.Tint.g, profile.Tint.b, 1f);
            }

            return _color;
        }

        private Sprite FindPortrait(ClassType classType)
        {
            if (_portraits == null)
            {
                return null;
            }

            foreach (Portrait portrait in _portraits)
            {
                if (portrait.ClassType == classType)
                {
                    return portrait.Sprite;
                }
            }

            return null;
        }
    }
}
