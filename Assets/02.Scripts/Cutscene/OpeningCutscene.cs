using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 오프닝 연출 (Opening 씬): 해골 경비병의 실수로 감방 창살이 열리는 장면. 감방 문은 게임 속 감옥과 같다 (11/25 통일):
/// 바닥 고리와 사슬로 묶인 창살을 자물쇠가 채우고 있고, 열쇠에 맞아 자물쇠가 터지면 창살이 위로 올라간다. 장면 흐름은 Timeline(04.Art/Cutscene/Opening/Opening.playable)이 정하고,
/// 재생·건너뛰기·다음 씬·카메라 진동은 CutscenePlayer가 맡는다. 이 컴포넌트는 Timeline으로 하기 어려운 것만 맡는다.
/// - 시작할 때 고른 직업(ClassSelection.Selected)의 캐릭터를 감방에 세운다 (직업 프리팹에서 외형만 남긴다).
/// - Timeline 신호(Signal)를 받아 소음 연출을 낸다: 카메라 진동, 천장 먼지, 바깥 불빛 번쩍임, 횃불 흔들림, 효과음.
/// 수치는 모두 연출 값이다.
/// </summary>
public sealed class OpeningCutscene : MonoBehaviour
{
    [SerializeField] private CutscenePlayer _player;
    [Tooltip("직업별 프리팹 (06.ScriptableObjects/Flow/ClassPrefabs)")]
    [SerializeField] private ClassPrefabs _classPrefabs;
    [Tooltip("갇힌 캐릭터가 서는 자리. 앞쪽(파란 축)이 창살을 본다")]
    [SerializeField] private Transform _heroPoint;
    [Tooltip("소음이 날 때 먼지가 떨어지는 자리 (감방·복도 위)")]
    [SerializeField] private Transform[] _dustPoints;
    [Tooltip("소음이 날 때 번쩍이는 바깥 불빛 (출입구 너머)")]
    [SerializeField] private Light _outsideFlash;
    [Tooltip("소음에 흔들리는 횃불 불빛")]
    [SerializeField] private Light[] _torchLights;
    [Tooltip("감방 문 창살 (Gate_DoorBars, 문틀의 자식). 시작할 때 사슬·자물쇠를 달고(JailPadlock), 열리는 신호에 올린다(GateBars)")]
    [SerializeField] private Transform _bars;
    [Tooltip("창살이 올라가는 시간·덜컹거림 (게임 속 감옥과 같은 06.ScriptableObjects/Dungeon/GimmickData)")]
    [SerializeField] private GimmickData _gimmickData;
    [Tooltip("테스트용: 고른 직업이 없을 때(이 씬을 바로 재생할 때) 세울 직업")]
    [SerializeField] private ClassType _fallbackClass = ClassType.Berserker;

    private readonly List<ParticleSystem> _dust = new();
    private readonly List<Object> _owned = new();
    private float[] _torchIntensity;
    private GameObject _hero;
    private JailPadlock _padlock;
    private float _flash;
    private float _flashIntensity;
    private float _time;

    /// <summary>감방에 세운 캐릭터 (테스트·녹화용).</summary>
    public GameObject Hero => _hero;

    private void Awake()
    {
        if (_outsideFlash != null)
        {
            _flashIntensity = _outsideFlash.intensity;
            _outsideFlash.intensity = 0f;
        }

        _torchIntensity = new float[_torchLights != null ? _torchLights.Length : 0];
        for (int i = 0; i < _torchIntensity.Length; i++)
        {
            _torchIntensity[i] = _torchLights[i] != null ? _torchLights[i].intensity : 0f;
        }

        BuildDust();
        AttachPadlock();
        SpawnHero(ClassSelection.HasSelection ? ClassSelection.Selected : _fallbackClass);
    }

    private void OnDestroy()
    {
        foreach (Object owned in _owned)
        {
            Destroy(owned);
        }
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        _time += dt;
        float shake = _player != null ? _player.ShakeAmount : 0f;

        // 바깥 번쩍임이 잦아들고, 흔들리는 동안 횃불이 깜빡인다
        _flash *= Mathf.Exp(-dt * 5f);
        if (_outsideFlash != null)
        {
            _outsideFlash.intensity = _flashIntensity * _flash;
        }

        for (int i = 0; i < _torchIntensity.Length; i++)
        {
            if (_torchLights[i] != null)
            {
                float flicker = 1f - Mathf.Clamp01(shake * 3f) * (0.5f + 0.5f * Mathf.PerlinNoise(_time * 9f, i * 3.1f));
                _torchLights[i].intensity = _torchIntensity[i] * flicker;
            }
        }
    }

    // ── Timeline 신호 (SignalReceiver가 부른다) ──

    /// <summary>바깥에서 큰 소음: 강한 진동, 먼지, 번쩍임, 폭발음.</summary>
    public void OnBigNoise()
    {
        Rumble(0.28f, 1f, 26);
        SoundManager.Play(SoundId.Enemy_BombBlast);
        SoundManager.Play(SoundId.World_Break);
    }

    /// <summary>이어지는 작은 진동 (열쇠가 굴러가게 만든다).</summary>
    public void OnAftershock()
    {
        Rumble(0.12f, 0.45f, 10);
        SoundManager.Play(SoundId.World_Break);
    }

    /// <summary>경비병 허리에서 열쇠꾸러미가 떨어짐.</summary>
    public void OnKeyDrop()
    {
        SoundManager.Play(SoundId.Gimmick_JailChain);
    }

    /// <summary>열쇠가 자물쇠에 부딪혀 잠금이 풀림.</summary>
    public void OnUnlock()
    {
        SoundManager.Play(SoundId.Gimmick_Lever);
        if (_padlock != null)
        {
            _padlock.Break(PadlockBreakDelay);   // 터지는 소리는 자물쇠가 낸다 (Gimmick_LockBreak)
        }
        else
        {
            SoundManager.Play(SoundId.Gimmick_JailChain);
        }
    }

    // ── 감방 창살·자물쇠: 게임 속 감옥과 같은 사슬 자물쇠 (JailPadlock)와 올라가는 창살 (GateBars) ──

    private const float PadlockBreakDelay = 0.25f;   // 열쇠가 부딪힌 뒤 덜컥거리다 터지기까지 (연출 값)
    /// <summary>자물쇠 크기 (연출 값). 카메라가 가까워 게임 속 감옥보다 작게 단다. 빌더가 열쇠가 부딪힐 곳을 잴 때도 쓴다.</summary>
    public const float PadlockScale = 0.85f;

    private void AttachPadlock()
    {
        if (_bars != null)
        {
            _padlock = JailPadlock.Attach(_bars, PadlockScale);
        }
    }

    /// <summary>자물쇠가 터지고 풀린 창살이 위로 올라감 (소리는 GateBars가 낸다).</summary>
    public void OnGateOpen()
    {
        if (_bars == null || _gimmickData == null)
        {
            SoundManager.Play(SoundId.Gimmick_JailBars);
            return;
        }

        StartCoroutine(GateBars.Raise(_bars, _gimmickData, SoundId.Gimmick_JailBars, null, true));
    }

    private void Rumble(float shake, float flash, int dustPerPoint)
    {
        if (_player != null)
        {
            _player.Shake(shake);
        }

        _flash = Mathf.Max(_flash, flash);
        foreach (ParticleSystem dust in _dust)
        {
            dust.Emit(dustPerPoint);
        }
    }

    // ── 갇힌 캐릭터 ──

    /// <summary>직업 프리팹을 외형만 남기고 감방에 세운다 (컨트롤러는 남겨 대기 동작을 한다).</summary>
    public void SpawnHero(ClassType classType)
    {
        if (_hero != null)
        {
            Destroy(_hero);
        }

        GameObject prefab = _classPrefabs != null ? _classPrefabs.Get(classType) : null;
        if (prefab == null || _heroPoint == null)
        {
            Debug.LogWarning($"[OpeningCutscene] {classType} 프리팹이나 자리가 없어 캐릭터를 세우지 않습니다.", this);
            return;
        }

        _hero = CutsceneUtility.SpawnVisual(prefab, _heroPoint, $"Hero_{classType}", false);
    }

    // ── 먼지 파티클 ──

    private void BuildDust()
    {
        if (_dustPoints == null || _dustPoints.Length == 0)
        {
            return;
        }

        Material material = CutsceneUtility.ParticleMaterial(CutsceneUtility.SoftDot(_owned), false, _owned);
        foreach (Transform point in _dustPoints)
        {
            if (point != null)
            {
                _dust.Add(CutsceneUtility.DustSystem(point, material, new Vector3(7f, 0.2f, 3f),
                    new Color(0.62f, 0.55f, 0.45f, 0.9f), new Color(0.4f, 0.34f, 0.28f, 0.9f),
                    new Vector2(1.2f, 2.2f), new Vector2(0f, 0.4f), new Vector2(0.04f, 0.16f), 0.35f));
            }
        }
    }
}
