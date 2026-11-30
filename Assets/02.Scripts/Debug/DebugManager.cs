using System;
using UnityEngine;

/// <summary>
/// 개발 중에만 쓰는 디버그 설정 모음 (싱글톤). 에디터와 Development 빌드에서만 동작하고, 출시 빌드에서는 만들어지지 않아 모든 설정이 기본 동작으로 돌아간다.
/// 씬에 두지 않아도 플레이를 시작하면 자동으로 만들어진다 (Hierarchy의 DontDestroyOnLoad 아래 "DebugManager").
/// 플레이 중 인스펙터에서 값을 바꾸면 바로 적용되고, 다음 플레이에도 유지된다.
/// 다른 코드는 인스턴스를 직접 만지지 않고 정적 프로퍼티(ApplyCooldown 등)만 읽는다.
/// </summary>
[DisallowMultipleComponent]
public class DebugManager : MonoBehaviour
{
    private const string ApplyCooldownPrefKey = "Debug.ApplyCooldown";

    [Tooltip("켜면 스킬 쿨타임과 충전을 정상적으로 적용한다. 끄면 쿨타임 없이 스킬을 계속 쓸 수 있다.")]
    [SerializeField] private bool _applyCooldown;

    public static DebugManager Instance { get; private set; }

    /// <summary>설정이 바뀌었을 때. 구독자는 정적 프로퍼티를 다시 읽는다.</summary>
    public static event Action Changed;

    /// <summary>스킬 쿨타임을 적용하는지. 출시 빌드이거나 DebugManager가 없으면 항상 true. 씬이 강제하면(ForceCooldown) 설정과 상관없이 true.</summary>
    public static bool ApplyCooldown => Instance == null || Instance._applyCooldown || ForceCooldown;

    /// <summary>
    /// 씬이 디버그 설정을 무시하고 쿨타임을 켤 때 쓴다 (본 게임 씬 Dungeon의 ForceSkillCooldown).
    /// 저장하지 않으므로 그 씬을 벗어나면 각자의 디버그 설정으로 돌아간다.
    /// </summary>
    public static bool ForceCooldown { get; private set; }

    public static void SetForceCooldown(bool isOn)
    {
        if (ForceCooldown == isOn)
        {
            return;
        }

        ForceCooldown = isOn;
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        Changed = null;
        ForceCooldown = false;
    }

    // 씬에 직접 둔 DebugManager가 없으면 만든다. 출시 빌드에서는 만들지 않는다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateIfMissing()
    {
        if (!Debug.isDebugBuild || Instance != null)
        {
            return;
        }

        DebugManager manager = new GameObject(nameof(DebugManager)).AddComponent<DebugManager>();
        manager.SetApplyCooldown(PlayerPrefs.GetInt(ApplyCooldownPrefKey, 0) != 0);
    }

    private void Awake()
    {
        // 출시 빌드에서는 씬에 놓여 있어도 동작하지 않게 지운다
        if (!Debug.isDebugBuild || (Instance != null && Instance != this))
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // 플레이 중 인스펙터에서 값을 바꿨을 때
    private void OnValidate()
    {
        if (Application.isPlaying && Instance == this)
        {
            Apply();
        }
    }

    public void SetApplyCooldown(bool isOn)
    {
        _applyCooldown = isOn;
        Apply();
    }

    private void Apply()
    {
        PlayerPrefs.SetInt(ApplyCooldownPrefKey, _applyCooldown ? 1 : 0);
        Changed?.Invoke();
    }
}
