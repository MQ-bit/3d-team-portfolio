using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 마법사 둘레를 도는 구슬을 스킬 지점으로 날려 보낸다 (관통 광선 Q, 마력 폭풍 E, 마력 구체 R이 같이 쓴다).
/// 쉬고 있는 구슬 하나를 숨기고, 같은 모습의 복제본이 검은 잔상을 남기며 살짝 휘어 날아가 targetDiameter까지 커진다.
/// 다 쓰면 Return으로 원래 구슬을 다시 보이게 한다. 구슬이 모두 나가 있으면 날리지 않고 바로 끝난다.
/// 마법 구슬 마나(MageOrbMana)가 있으면 이번 시전이 잡아 둔 구슬을 날리고, 그 구슬은 Return으로 돌아오지 않고 마나 회복으로 다시 생긴다.
/// 날아가는 중인 복제본은 기억해 두었다가, 시전이 끊기거나(Abort) 마법사가 꺼지면(OnDisable) 지운다 (허공에 남지 않게).
/// </summary>
public class MageOrbLaunch : MonoBehaviour
{
    // 날아가며 위로 휘는 높이, 잔상 간격 (연출)
    private const float FlightArc = 0.8f;
    private const float GhostInterval = 0.025f;

    /// <summary>날려 보낸 구슬 하나. Flyer는 날아가는 복제본이고, Arrived는 도착했는지다 (keepFlyer면 도착한 뒤에도 남는다).</summary>
    public class Launch
    {
        public Transform Source;
        public GameObject Flyer;
        public bool Arrived;
    }

    [Tooltip("날려 보낼 수 있는 구슬들 (쉬고 있는 것부터 쓴다)")]
    [SerializeField] private Transform[] _orbs;
    [SerializeField] private float _flightSeconds = 0.35f;
    [Tooltip("날아가는 구슬이 남기는 잔상 재질 (쌍석궁 회피 잔상과 같은 알파 재질)")]
    [SerializeField] private Material _ghostMaterial;
    [SerializeField] private Color _ghostColor = new(0.03f, 0.02f, 0.05f, 0.8f);
    [SerializeField] private float _ghostSeconds = 0.4f;

    private readonly System.Collections.Generic.HashSet<Transform> _away = new();
    private readonly System.Collections.Generic.HashSet<GameObject> _inFlight = new();
    private MageOrbMana _mana;

    private void Awake()
    {
        _mana = GetComponent<MageOrbMana>();
    }

    /// <summary>날릴 수 있는 구슬이 하나라도 있는지.</summary>
    public bool CanLaunch
    {
        get
        {
            if (_mana != null)
            {
                return true;
            }

            if (_orbs == null)
            {
                return false;
            }

            foreach (Transform orb in _orbs)
            {
                if (orb != null && !_away.Contains(orb))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private void OnDisable()
    {
        foreach (Transform orb in _away)
        {
            SetVisible(orb, true);
        }

        _away.Clear();

        // 꺼지면 날던 코루틴도 멈추므로, 날던 복제본을 허공에 남기지 않는다
        foreach (GameObject flyer in _inFlight)
        {
            if (flyer != null)
            {
                Destroy(flyer);
            }
        }

        _inFlight.Clear();
    }

    /// <summary>시전이 끊겨 아직 날던 복제본을 지운다 (도착한 복제본은 스킬이 지운다).</summary>
    public void Abort(Launch launch)
    {
        if (launch == null || launch.Flyer == null || !_inFlight.Remove(launch.Flyer))
        {
            return;
        }

        Destroy(launch.Flyer);
        launch.Flyer = null;
    }

    /// <summary>
    /// 구슬 하나를 target으로 날린다. result에 날린 구슬이 담긴다(없으면 Source가 null).
    /// keepFlyer면 도착한 복제본을 지우지 않고 result.Flyer로 넘긴다 (스킬이 다 쓰고 지운다).
    /// </summary>
    public IEnumerator Fly(Vector3 target, float targetDiameter, bool keepFlyer, Launch result)
    {
        Transform source = TakeOrb();
        result.Source = source;
        if (source == null)
        {
            yield break;
        }

        GameObject flyer = Instantiate(source.gameObject, source.position, source.rotation);
        // 원본 구슬을 돌리는 컴포넌트는 복제본에서 빼서 제자리를 돌지 않게 한다
        foreach (MonoBehaviour behaviour in flyer.GetComponents<MonoBehaviour>())
        {
            behaviour.enabled = false;
            Destroy(behaviour);
        }

        // 마나에서 꺼낸 구슬은 이미 숨겨져 있어 복제본도 숨은 채로 만들어진다
        SetVisible(flyer.transform, true);
        result.Flyer = flyer;
        _inFlight.Add(flyer);
        SetVisible(source, false);
        Vector3 start = flyer.transform.position;
        float startDiameter = source.lossyScale.x;
        float nextGhost = 0f;
        for (float t = 0f; t < _flightSeconds; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / _flightSeconds);
            // 점점 빨라지며 살짝 위로 휘어 날아가고, 도착할 무렵 확 커진다
            flyer.transform.position = Vector3.Lerp(start, target, k * k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * FlightArc);
            flyer.transform.localScale = Vector3.one * Mathf.Lerp(startDiameter, targetDiameter, k * k * k);
            if (_ghostMaterial != null && t >= nextGhost)
            {
                Afterimage.Spawn(flyer.transform, Vector3.zero, _ghostMaterial, _ghostColor, _ghostSeconds);
                nextGhost = t + GhostInterval;
            }

            yield return null;
        }

        flyer.transform.position = target;
        flyer.transform.localScale = Vector3.one * targetDiameter;
        _inFlight.Remove(flyer);
        result.Arrived = true;
        if (!keepFlyer)
        {
            Destroy(flyer);
            result.Flyer = null;
        }
    }

    /// <summary>날려 보낸 구슬을 마법사 곁에 다시 보이게 한다.</summary>
    public void Return(Launch launch)
    {
        if (launch == null || launch.Source == null)
        {
            return;
        }

        // 마나 구슬은 돌아오지 않고 회복 시간이 지나면 다시 생긴다
        if (_mana != null)
        {
            launch.Source = null;
            return;
        }

        _away.Remove(launch.Source);
        SetVisible(launch.Source, true);
        launch.Source = null;
    }

    private Transform TakeOrb()
    {
        if (_mana != null)
        {
            return _mana.TakeReserved();
        }

        if (_orbs == null)
        {
            return null;
        }

        foreach (Transform orb in _orbs)
        {
            if (orb != null && _away.Add(orb))
            {
                return orb;
            }
        }

        return null;
    }

    private static void SetVisible(Transform orb, bool visible)
    {
        if (orb == null)
        {
            return;
        }

        foreach (Renderer target in orb.GetComponentsInChildren<Renderer>(true))
        {
            target.enabled = visible;
        }
    }
}
