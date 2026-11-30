using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;

/// <summary>
/// 붙잡힘에서 Space(DodgePressed) 연타로 빠져나온다. 조종 중(Player 모드)일 때만 받는다: 동료는 F 구출로 풀린다.
/// 11/25(JU42): 횟수 대신 게이지(0~1)로 센다. 누를 때마다 1 / EscapeMashCount만큼 차고(Rogue 데이터), 누르지 않으면
/// GrabEscapeData.DecayPerSecond만큼 초마다 줄어서, 빨리 연타할수록 빨리 풀린다. 게이지가 차면 붙잡힘만 푼다
/// (붙잡은 적은 StatusChanged로 스스로 떨어져 나간다). 풀린 뒤에는 탈출 모션을 틀고 RecoverSeconds 동안 행동을 막는다
/// (IsRecovering, CharacterControl이 읽는다). 연타가 바로 대시로 나가지 않게 한다.
/// 넘어짐은 연타 대상이 아니다(시간이 지나면 풀린다). 연타 UI는 Progress·Changed·Escaped를 읽는다.
/// </summary>
[RequireComponent(typeof(CharacterControl))]
public class PlayerGrabEscape : MonoBehaviour
{
    [SerializeField] private GameConfig _config;
    [Tooltip("게이지가 줄어드는 속도·탈출 모션·풀린 뒤 막는 시간 (06.ScriptableObjects/Rules/GrabEscapeData). 비우면 줄지 않고 모션도 없다")]
    [SerializeField] private GrabEscapeData _data;

    private CharacterControl _control;
    private IStatusReceiver _status;
    private int _count;
    private float _gauge;
    private bool _active;
    private float _recoverUntil;

    /// <summary>눌러서 횟수가 늘 때와 0으로 돌아갈 때(풀림) (누른 횟수, 필요한 횟수). 연타 UI가 반응 연출에 쓴다.</summary>
    public event System.Action<int, int> Changed;

    /// <summary>연타해야 하는 상태가 되거나 끝날 때. 연타 UI를 켜고 끄는 기준이다.</summary>
    public event System.Action<bool> ActiveChanged;

    /// <summary>연타로 풀려난 순간.</summary>
    public event System.Action Escaped;

    /// <summary>지금 이 캐릭터가 붙잡혀 있고 조종 중이라 연타해야 하는가. 동료(AI 조종)나 연타로 풀 수 없는 경우는 false.</summary>
    public bool IsActive => _active;

    /// <summary>붙잡힌 동안 지금까지 누른 횟수.</summary>
    public int Count => _count;

    /// <summary>연타 게이지 0~1. 붙잡혀 있지 않거나 연타로 풀 수 없으면 0.</summary>
    public float Progress => _gauge;

    /// <summary>풀려난 뒤 탈출 모션 중이라 행동을 막는 동안인가.</summary>
    public bool IsRecovering => Time.time < _recoverUntil;

    /// <summary>게이지가 줄지 않을 때 풀리는 데 필요한 횟수 (한 번 누를 때 1 / 이 값만큼 찬다). 0이면 연타로 풀 수 없다.</summary>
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
            return;
        }

        if (_data == null)
            Debug.LogWarning($"[PlayerGrabEscape] {name}: GrabEscapeData가 비어 있어 게이지가 줄지 않고 탈출 모션도 없습니다.", this);
    }

    private void Update()
    {
        int required = RequiredCount;
        bool grabbed = _status != null && _status.Has(StatusType.Grabbed);
        SetActive(grabbed && required > 0 && _control.Mode == ControlMode.Player);
        if (!grabbed)
        {
            // 풀렸거나 죽어서 수신기가 비면 다음 붙잡힘은 처음부터 센다
            _gauge = 0f;
            SetCount(0, required);
            return;
        }

        if (!_active)
            return;

        if (_data != null)
            _gauge = Mathf.Max(0f, _gauge - _data.DecayPerSecond * Time.deltaTime);

        if (!_control.Intent.DodgePressed)
            return;

        _gauge = Mathf.Min(1f, _gauge + 1f / required);
        SetCount(_count + 1, required);
        if (_gauge >= 1f)
            Escape(required);
    }

    // 붙잡힘을 풀고 탈출 모션을 튼다. 모션·막는 시간 동안 연타가 대시로 나가지 않는다
    private void Escape(int required)
    {
        _gauge = 0f;
        SetCount(0, required);
        _status.Remove(StatusType.Grabbed);

        if (_data != null)
        {
            _recoverUntil = Time.time + _data.RecoverSeconds;
            if (_data.EscapeClip != null)
                RescueKickPose.TryPlay(gameObject, null, _data.EscapeClip, 1f, null);
        }

        Escaped?.Invoke();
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
