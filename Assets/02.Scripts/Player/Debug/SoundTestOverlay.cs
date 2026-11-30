using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 소리 테스트 전용 (Test_PlayerReaction 씬): 세 영웅의 평타 소리(발사·충돌)를 한꺼번에 들어 본다.
/// 키 하나로 영웅들이 각자 사거리에 맞는 자리로 옮겨 같은 더미를 평타로 때린다. 영웅은 AIControl로 조종하고, 끝나면 조종 모드를 되돌린다.
/// 지금 조종 중인 영웅은 풀 볼륨, 나머지는 동료 볼륨(SoundManager가 자동 변환)이라 실제 파티 플레이와 같은 믹스로 들린다.
/// F9 세 영웅 동시 · F10 전사 · F11 쌍석궁 · F12 마법사 · F8 중지. (F1~F5·F7은 DebugCheats가 쓴다)
/// 실행 순서: CompanionBody(10)가 AI 영웅의 의도를 매 프레임 덮어쓰므로 그 뒤(100)에서 넣어야 다음 프레임에 CharacterControl(-300)이 우리 입력을 읽는다.
/// </summary>
[DefaultExecutionOrder(100)]
public class SoundTestOverlay : MonoBehaviour
{
    private const float RunSeconds = 4f;           // 한 번 시험하는 시간(전사 3타 콤보와 쌍석궁 연사가 충분히 나오는 길이)
    // 왼쪽 가운데 빈 곳: 위는 ControlTestOverlay·ReactionTestOverlay 글자(1080p에서 y 360까지), 아래는 TraitTestOverlay(y 900부터, 점검 결과가 있으면 위로 늘어남)
    private const float StripTopRatio = 0.37f;     // 화면 높이 비율(1080p에서 y 400)
    private const float StripWidth = 610f;
    private const float StripHeight = 78f;
    private const float DummyForward = 7f;        // 영웅들 중앙에서 더미까지의 거리
    private static readonly Vector3 MeleeOffset = new Vector3(-1.1f, 0f, -1.6f);     // 전사: 더미 가까이(부채꼴 범위 안)
    private static readonly Vector3 CrossbowOffset = new Vector3(0f, 0f, -6f);       // 쌍석궁: 사거리 안쪽
    private static readonly Vector3 MageOffset = new Vector3(1.8f, 0f, -6f);         // 마법사: 사거리 안쪽

    private struct Runner
    {
        public CharacterControl Control;
        public AIControl Ai;
        public ControlMode PreviousMode;
    }

    private readonly List<Runner> _runners = new();
    private SkillTestDummy _dummy;
    private float _endTime;
    private string _status = "대기 중";
    private GUIStyle _label;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.f9Key.wasPressedThisFrame) RunAll();
            if (keyboard.f10Key.wasPressedThisFrame) Run(ClassType.Berserker);
            if (keyboard.f11Key.wasPressedThisFrame) Run(ClassType.Crossbow);
            if (keyboard.f12Key.wasPressedThisFrame) Run(ClassType.Mage);
            if (keyboard.f8Key.wasPressedThisFrame) Stop();
        }

        if (_runners.Count == 0)
            return;

        foreach (Runner runner in _runners)
        {
            // 입력을 매 프레임 넣는다: 더미를 보고 평타를 계속 누른 채로 둔다
            runner.Ai.SetIntent(new ControlIntent { AimPoint = _dummy.transform.position, HasAim = true, BasicHeld = true });
        }

        if (Time.time >= _endTime)
            Stop();
    }

    private void OnDisable()
    {
        Stop();
    }

    public void RunAll()
    {
        Run(ClassType.Berserker, ClassType.Crossbow, ClassType.Mage);
    }

    public void Run(params ClassType[] classes)
    {
        Stop();
        EnsureDummy();
        Vector3 center = Vector3.zero;
        int found = 0;
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object != null) { center += member.Object.transform.position; found++; }
        }

        if (found == 0)
        {
            _status = "파티에 영웅이 없다";
            return;
        }

        if (!_dummy.gameObject.activeSelf || _dummy.transform.position == Vector3.zero)
        {
            center /= found;
            _dummy.transform.position = new Vector3(center.x, 1f, center.z + DummyForward);
        }

        Vector3 target = _dummy.transform.position;
        var names = new List<string>();
        foreach (ClassType classType in classes)
        {
            if (!TryFindMember(classType, out PartyMember member) || member.Object == null ||
                !member.Object.TryGetComponent(out CharacterControl control) || !member.Object.TryGetComponent(out AIControl ai))
            {
                continue;
            }

            Vector3 position = new Vector3(target.x, member.Object.transform.position.y, target.z) + OffsetOf(classType);
            Place(member.Object, position, target);
            _runners.Add(new Runner { Control = control, Ai = ai, PreviousMode = control.Mode });
            control.SetMode(ControlMode.AI);
            names.Add($"{classType}{(member.IsPlayer ? "(조종 중)" : "")}");
        }

        _endTime = Time.time + RunSeconds;
        _status = _runners.Count > 0 ? $"{RunSeconds:F0}초 동안 평타: {string.Join(", ", names)}" : "실행할 영웅을 찾지 못했다";
    }

    public void Stop()
    {
        foreach (Runner runner in _runners)
        {
            if (runner.Ai != null)
                runner.Ai.SetIntent(default);
            if (runner.Control != null && runner.Control.Mode != runner.PreviousMode)
                runner.Control.SetMode(runner.PreviousMode);
        }

        if (_runners.Count > 0)
            _status = "끝: 조종 모드를 되돌렸다";
        _runners.Clear();
    }

    private static bool TryFindMember(ClassType classType, out PartyMember found)
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.Class == classType)
            {
                found = member;
                return true;
            }
        }

        found = default;
        return false;
    }

    private static Vector3 OffsetOf(ClassType classType)
    {
        return classType switch
        {
            ClassType.Berserker => MeleeOffset,
            ClassType.Crossbow => CrossbowOffset,
            _ => MageOffset,
        };
    }

    // 영웅을 자리로 옮기고 더미를 보게 한다(Rigidbody와 보간 위치를 같이 옮긴다)
    private static void Place(GameObject hero, Vector3 position, Vector3 lookAt)
    {
        if (hero.TryGetComponent(out Rigidbody body))
        {
            body.position = position;
            body.linearVelocity = Vector3.zero;
        }

        hero.transform.position = position;
        Vector3 forward = lookAt - position;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.0001f)
            hero.transform.rotation = Quaternion.LookRotation(forward);
    }

    // 맞아 줄 더미: 항상 살아 있는 적 팀 대상(SkillTestDummy). 눈에 보이도록 캡슐로 만든다
    private void EnsureDummy()
    {
        if (_dummy != null)
            return;

        var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        capsule.name = "SoundTestDummy";
        capsule.transform.position = Vector3.zero;   // Run에서 영웅들 중앙 앞으로 옮긴다
        _dummy = capsule.AddComponent<SkillTestDummy>();
    }

    private void OnGUI()
    {
        if (UI_CharacterBook.IsVisible || UI_LevelUpReward.IsVisible)
        {
            return;
        }


        // 다른 오버레이가 GUI.skin.label 글꼴을 바꾸므로 자기 스타일을 쓴다
        _label ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, wordWrap = false };
        const float x = 10f;
        float top = Screen.height * StripTopRatio;
        GUI.Box(new Rect(x, top, StripWidth, StripHeight), GUIContent.none);
        GUI.Label(new Rect(x + 8f, top + 2f, StripWidth - 16f, 24f), "소리 테스트  F9 세 영웅 동시  F10 전사  F11 쌍석궁  F12 마법사  F8 중지", _label);
        GUI.Label(new Rect(x + 8f, top + 26f, StripWidth - 16f, 24f), $"상태: {_status}", _label);
        string controlled = PartyControl.Controlled != null ? PartyControl.Controlled.name : "없음";
        string hits = _dummy != null ? $"{_dummy.HitCount}회 / 피해 {_dummy.TotalDamage:F0}" : "-";
        GUI.Label(new Rect(x + 8f, top + 50f, StripWidth - 16f, 24f), $"조종 중: {controlled} (풀 볼륨, 나머지는 동료 볼륨)  ·  더미 맞은 횟수: {hits}", _label);
    }
}
