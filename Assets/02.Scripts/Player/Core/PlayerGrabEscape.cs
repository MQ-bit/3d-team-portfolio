using BoneBreaker;
using UnityEngine;

/// <summary>
/// 붙잡힘에서 Space(DodgePressed) 연타로 빠져나온다. 붙잡힌 동안 눌린 횟수를 세고, 필요한 횟수를 채우면 붙잡힘만 푼다
/// (붙잡은 적은 StatusChanged로 스스로 떨어져 나간다). 조종 중(Player 모드)일 때만 센다: 동료는 F 구출로 풀린다.
/// 필요한 횟수는 적 데이터(Rogue의 EscapeMashCount)에서 읽는다. 0이면 연타로 풀 수 없다.
/// 넘어짐은 연타 대상이 아니다(시간이 지나면 풀린다). 연타 UI는 Progress를 읽는다.
/// </summary>
[RequireComponent(typeof(CharacterControl))]
public class PlayerGrabEscape : MonoBehaviour
{
    [SerializeField] private GameConfig _config;

    private CharacterControl _control;
    private IStatusReceiver _status;
    private int _count;
    private bool _active;

    /// <summary>눌러서 횟수가 늘 때와 0으로 돌아갈 때(풀림) (누른 횟수, 필요한 횟수). 연타 UI가 게이지와 반응 연출에 쓴다.</summary>
    public event System.Action<int, int> Changed;

    /// <summary>연타해야 하는 상태가 되거나 끝날 때. 연타 UI를 켜고 끄는 기준이다.</summary>
    public event System.Action<bool> ActiveChanged;

    /// <summary>지금 이 캐릭터가 붙잡혀 있고 조종 중이라 연타해야 하는가. 동료(AI 조종)나 연타로 풀 수 없는 경우는 false.</summary>
    public bool IsActive => _active;

    /// <summary>붙잡힌 동안 지금까지 누른 횟수.</summary>
    public int Count => _count;

    /// <summary>연타 진행도 0~1. 붙잡혀 있지 않거나 연타로 풀 수 없으면 0.</summary>
    public float Progress
    {
        get
        {
            int required = RequiredCount;
            return required > 0 ? Mathf.Clamp01((float)_count / required) : 0f;
        }
    }

    /// <summary>풀려나는 데 필요한 횟수. 0이면 연타로 풀 수 없다.</summary>
    public int RequiredCount
    {
        get
        {
            EnemyData rogue = _config != null ? _config.GetEnemy(EnemyType.Rogue) : null;
            return rogue != null ? rogue.EscapeMashCount : 0;
        }
    }

    private void Awake()
    {
        _control = GetComponent<CharacterControl>();
        _status = GetComponent<IStatusReceiver>();
        if (_config == null)
        {
            Debug.LogError($"[PlayerGrabEscape] {name}: GameConfig가 연결되지 않아 붙잡힘 연타 탈출을 쓰지 않습니다.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        int required = RequiredCount;
        bool grabbed = _status != null && _status.Has(StatusType.Grabbed);
        SetActive(grabbed && required > 0 && _control.Mode == ControlMode.Player);
        if (!grabbed)
        {
            SetCount(0, required);   // 풀렸거나 죽어서 수신기가 비면 다음 붙잡힘은 처음부터 센다
            return;
        }

        if (!_active || !_control.Intent.DodgePressed)
            return;

        SetCount(_count + 1, required);
        if (_count >= required)
        {
            SetCount(0, required);
            _status.Remove(StatusType.Grabbed);
        }
    }

    private void SetActive(bool active)
    {
        if (active == _active)
            return;

        _active = active;
        ActiveChanged?.Invoke(active);
    }

    private void SetCount(int count, int required)
    {
        if (count == _count)
            return;

        _count = count;
        Changed?.Invoke(_count, required);
    }
}
