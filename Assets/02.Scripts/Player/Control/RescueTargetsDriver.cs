using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>RescueTargets를 채운다. 씬에 두지 않아도 플레이를 시작하면 자동으로 만들어진다.</summary>
    internal sealed class RescueTargetsDriver : MonoBehaviour
    {
        // 목록 갱신 간격(실제 시간 초). UI 표시용이라 이 정도면 충분하다
        private const float PollSeconds = 0.1f;
        private const float JailScanSeconds = 1f;

        private readonly List<RescueTarget> _next = new List<RescueTarget>();
        private Jail[] _jails = Array.Empty<Jail>();
        private float _nextPoll;
        private float _nextJailScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindFirstObjectByType<RescueTargetsDriver>() != null)
            {
                return;
            }

            DontDestroyOnLoad(new GameObject(nameof(RescueTargetsDriver)).AddComponent<RescueTargetsDriver>());
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll)
            {
                return;
            }

            _nextPoll = Time.unscaledTime + PollSeconds;

            // shortcut: 감옥은 목록·이벤트가 없어 일정 간격으로 씬을 다시 훑는다 (감옥이 몇 개 안 된다). Jail에 등록 목록이 생기면 그걸 쓴다.
            if (Time.unscaledTime >= _nextJailScan)
            {
                _nextJailScan = Time.unscaledTime + JailScanSeconds;
                _jails = FindObjectsByType<Jail>(FindObjectsSortMode.None);
            }

            _next.Clear();
            foreach (PartyMember member in Party.Members)
            {
                if (!member.IsPlayer && member.Object != null && member.Status != null && member.Status.Has(StatusType.Grabbed)
                    && (member.Health == null || member.Health.IsAlive))
                {
                    _next.Add(new RescueTarget(member.Object.transform, RescueKind.Grabbed, member.Object));
                }
            }

            GameObject player = Party.HasPlayer ? Party.Player.Object : null;
            if (player != null)
            {
                foreach (Jail jail in _jails)
                {
                    if (jail != null && jail.CanInteract(player))
                    {
                        _next.Add(new RescueTarget(jail.CellPoint, RescueKind.Jailed, null));
                    }
                }
            }

            RescueTargets.Replace(_next);
        }
    }
}
