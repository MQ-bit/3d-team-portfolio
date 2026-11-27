using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 손(무기)에 붙는 강화 준비 표시 (IStatusVfx). "다음 공격이 강해진다" 같은 버프가 켜져 있는 동안 무기를 쥔 손에 빛이 감돈다.
/// 프리팹 루트 아래 자식 연출(_fx)을 오른손(handslot.r)에 붙이고, _bothHands면 왼손(handslot.l)에도 복제해 붙인다.
/// 손을 못 찾으면 몸 중심에 붙인다. _fx 외의 자식(발밑 고리 등)은 발밑에 남는다 (위에서 보면 손이 몸에 가려지기 쉬워 함께 둔다).
/// 색은 직업 색(StatusDef.TintWithOwnerColor)을 곱한다.
/// 끝나면 더 만들지 않고 남은 알갱이가 사라진 뒤 스스로 지운다. 판정·수치는 건드리지 않는다.
/// </summary>
public sealed class StatusHandVfx : MonoBehaviour, IStatusVfx
{
    // 손 뼈 이름 (KayKit 캐릭터 공통). 몸 중심 높이는 손을 못 찾았을 때만 쓴다 (연출 파라미터)
    private const string RightHand = "handslot.r";
    private const string LeftHand = "handslot.l";
    private const float FallbackHeight = 1f;

    [Tooltip("손에 붙일 연출 (이 프리팹의 자식, 반복 재생 파티클)")]
    [SerializeField] private GameObject _fx;
    [Tooltip("양손에 모두 붙일지 (쌍석궁처럼 양손에 무기를 쥔 경우)")]
    [SerializeField] private bool _bothHands;
    [Tooltip("손 기준 연출 위치 (손 뼈의 로컬 좌표, m). 무기 날 쪽으로 옮길 때 쓴다")]
    [SerializeField] private Vector3 _offset;

    private readonly List<GameObject> _instances = new();
    private bool _ending;

    public void Begin(in StatusVfxContext context)
    {
        if (context.Target == null || _fx == null)
        {
            Destroy(gameObject);
            return;
        }

        Attach(_fx, Find(context.Target, RightHand), context);
        if (_bothHands)
        {
            Transform left = Find(context.Target, LeftHand);
            if (left != null)
            {
                Attach(Instantiate(_fx), left, context);
            }
        }

        // 손 연출 외의 자식(발밑 고리 등)은 이 오브젝트에 남아 발밑을 따라다닌다
        _instances.Add(gameObject);
        transform.SetParent(context.Target, false);
        foreach (GameObject instance in _instances)
        {
            StatusVfxPresenter.Tint(instance, context.Tint);
            foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                system.Play(true);
            }
        }
    }

    public void SetIntensity(float intensity)
    {
    }

    public void End(bool immediate)
    {
        if (immediate)
        {
            DestroyAll();
            return;
        }

        _ending = true;
        foreach (GameObject instance in _instances)
        {
            if (instance == null)
            {
                continue;
            }

            foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void LateUpdate()
    {
        if (!_ending)
        {
            return;
        }

        foreach (GameObject instance in _instances)
        {
            if (instance == null)
            {
                continue;
            }

            foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system.particleCount > 0)
                {
                    return;
                }
            }
        }

        DestroyAll();
    }

    private void OnDestroy()
    {
        // 손에 붙인 연출은 이 오브젝트 밖에 있으니 같이 지운다
        foreach (GameObject instance in _instances)
        {
            if (instance != null && instance != gameObject)
            {
                Destroy(instance);
            }
        }
    }

    private void DestroyAll()
    {
        foreach (GameObject instance in _instances)
        {
            if (instance != null && instance != gameObject)
            {
                Destroy(instance);
            }
        }

        _instances.Clear();
        Destroy(gameObject);
    }

    private void Attach(GameObject instance, Transform hand, in StatusVfxContext context)
    {
        if (hand != null)
        {
            instance.transform.SetParent(hand, false);
            instance.transform.localPosition = _offset;
        }
        else
        {
            instance.transform.SetParent(context.Target, false);
            instance.transform.localPosition = Vector3.up * FallbackHeight;
        }

        instance.transform.localRotation = Quaternion.identity;
        _instances.Add(instance);
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
            {
                return child;
            }
        }

        return null;
    }
}
