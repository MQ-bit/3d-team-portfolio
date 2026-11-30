using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

/// <summary>
/// 탈출 엔딩 연출 (Ending 씬): 세 직업이 탈출문 앞에 모이고, 광전사가 무기로 문을 내려쳐 박살 내면 바깥 빛이 쏟아져 들어오고
/// 셋이 빛 속으로 걸어 나간다. 장면 흐름은 Timeline(04.Art/Cutscene/Ending/Ending.playable)이 정하고, 재생·배속·다음 씬·진동은 CutscenePlayer가 맡는다.
/// 이 컴포넌트가 맡는 것:
/// - 시작할 때 세 직업 캐릭터를 자리(Timeline이 움직이는 슬롯)에 외형만 남겨 세우고, 각 몸 동작 트랙에 Animator를 연결한 뒤 재생한다.
/// - Timeline 신호를 받아 문 파괴를 낸다: 문짝을 숨기고 나무 조각을 물리로 튕겨 내고, 먼지·불티·진동·효과음.
/// 수치는 모두 연출 값이다.
/// </summary>
public sealed class EndingCutscene : MonoBehaviour
{
    [Serializable]
    private struct HeroSlot
    {
        public ClassType Class;
        [Tooltip("캐릭터가 서는 자리 (Timeline이 움직인다)")]
        public Transform Slot;
        [Tooltip("이 캐릭터의 몸 동작을 맡는 Timeline 트랙 이름")]
        public string BodyTrack;
    }

    [SerializeField] private CutscenePlayer _player;
    [Tooltip("직업별 프리팹 (06.ScriptableObjects/Flow/ClassPrefabs)")]
    [SerializeField] private ClassPrefabs _classPrefabs;
    [SerializeField] private HeroSlot[] _heroes;
    [Tooltip("부서지기 전의 문짝 (부서지면 숨긴다)")]
    [SerializeField] private GameObject _door;
    [Tooltip("부서질 때 튀어 나가는 나무 조각들 (처음엔 꺼 둔다)")]
    [SerializeField] private Rigidbody[] _planks;
    [Tooltip("무기가 문에 닿는 자리. 조각은 여기서 바깥쪽(파란 축)으로 튕겨 나간다")]
    [SerializeField] private Transform _impactPoint;
    [Tooltip("조각을 튕기는 힘")]
    [SerializeField] private float _smashForce = 9f;

    private readonly List<Object> _owned = new();
    private readonly List<GameObject> _spawned = new();
    private ParticleSystem _dust;
    private ParticleSystem _sparks;
    private ParticleSystem _motes;

    /// <summary>세운 캐릭터들 (테스트·녹화용).</summary>
    public IReadOnlyList<GameObject> Spawned => _spawned;

    private void Awake()
    {
        foreach (Rigidbody plank in _planks ?? Array.Empty<Rigidbody>())
        {
            if (plank != null)
            {
                plank.gameObject.SetActive(false);
            }
        }

        BuildParticles();
        // 엔딩 씬 곡 (11/30). 컷신·후일담·결과 화면까지 이어진다
        SoundEventBridge.SetSceneMusic(SoundId.BGM_Ending);
    }

    private void Start()
    {
        SpawnHeroes();
        if (_player != null)
        {
            _player.Play();
        }
    }

    private void OnDestroy()
    {
        SoundEventBridge.ClearSceneMusic(SoundId.BGM_Ending);
        foreach (Object owned in _owned)
        {
            Destroy(owned);
        }
    }

    // ── Timeline 신호 ──

    /// <summary>광전사가 무기를 치켜든다.</summary>
    public void OnWindUp()
    {
        SoundManager.Play(SoundId.Player_HeavySwing);
    }

    /// <summary>무기가 문에 닿는 순간: 문이 박살 나고 빛이 쏟아진다 (빛·번쩍임은 Timeline이 맡는다).</summary>
    public void OnSmash()
    {
        if (_player != null)
        {
            _player.Shake(0.35f);
        }

        if (_door != null)
        {
            _door.SetActive(false);
        }

        Vector3 impact = _impactPoint != null ? _impactPoint.position : transform.position;
        Vector3 outward = _impactPoint != null ? _impactPoint.forward : Vector3.forward;
        foreach (Rigidbody plank in _planks ?? Array.Empty<Rigidbody>())
        {
            if (plank == null)
            {
                continue;
            }

            plank.gameObject.SetActive(true);
            Vector3 away = (plank.position - impact).normalized;
            Vector3 push = (outward * 1.6f + away + Vector3.up * 0.35f).normalized * (_smashForce * UnityEngine.Random.Range(0.75f, 1.25f));
            plank.AddForce(push, ForceMode.VelocityChange);
            plank.AddTorque(UnityEngine.Random.insideUnitSphere * 12f, ForceMode.VelocityChange);
        }

        _dust.Emit(40);
        _sparks.Emit(30);
        _motes.Play();
        SoundManager.Play(SoundId.Player_HeavyHit);
        SoundManager.Play(SoundId.World_Break);
        SoundManager.Play(SoundId.Skill_LeapSlam_Land);
    }

    /// <summary>문 너머로 나간다.</summary>
    public void OnExit()
    {
        SoundManager.Play(SoundId.Gimmick_ExitOpen);
    }

    // ── 캐릭터 ──

    private void SpawnHeroes()
    {
        PlayableDirector director = _player != null ? _player.Director : null;
        foreach (HeroSlot hero in _heroes ?? Array.Empty<HeroSlot>())
        {
            GameObject prefab = _classPrefabs != null ? _classPrefabs.Get(hero.Class) : null;
            GameObject visual = CutsceneUtility.SpawnVisual(prefab, hero.Slot, $"Hero_{hero.Class}", true);
            if (visual == null)
            {
                Debug.LogWarning($"[EndingCutscene] {hero.Class} 프리팹이나 자리가 없어 캐릭터를 세우지 않습니다.", this);
                continue;
            }

            _spawned.Add(visual);
            Animator animator = visual.GetComponentInChildren<Animator>();
            if (director != null && animator != null)
            {
                Bind(director, hero.BodyTrack, animator);
            }
        }
    }

    private static void Bind(PlayableDirector director, string trackName, Object target)
    {
        foreach (PlayableBinding binding in director.playableAsset.outputs)
        {
            if (binding.streamName == trackName)
            {
                director.SetGenericBinding(binding.sourceObject, target);
            }
        }
    }

    // ── 파티클 ──

    private void BuildParticles()
    {
        Transform origin = _impactPoint != null ? _impactPoint : transform;
        Texture2D dot = CutsceneUtility.SoftDot(_owned);

        // 부서진 나무·돌 먼지
        _dust = CutsceneUtility.DustSystem(origin, CutsceneUtility.ParticleMaterial(dot, false, _owned), new Vector3(2f, 2.4f, 0.4f),
            new Color(0.55f, 0.47f, 0.38f, 0.8f), new Color(0.35f, 0.29f, 0.24f, 0.8f),
            new Vector2(0.8f, 1.6f), new Vector2(0.6f, 2.2f), new Vector2(0.25f, 0.7f), -0.05f);

        // 문 너머 빛에 반짝이는 불티
        Material additive = CutsceneUtility.ParticleMaterial(dot, true, _owned);
        _sparks = CutsceneUtility.DustSystem(origin, additive, new Vector3(1.6f, 2.2f, 0.2f),
            new Color(1f, 0.9f, 0.65f, 1f), new Color(1f, 0.7f, 0.35f, 1f),
            new Vector2(0.4f, 0.9f), new Vector2(2f, 6f), new Vector2(0.04f, 0.1f), 0.6f);

        // 빛줄기 속을 떠다니는 먼지 (부서진 뒤 계속 흩날린다)
        _motes = CutsceneUtility.DustSystem(origin, additive, new Vector3(2.2f, 2.6f, 3f),
            new Color(1f, 0.95f, 0.8f, 0.6f), new Color(1f, 0.85f, 0.6f, 0.4f),
            new Vector2(2f, 3.5f), new Vector2(0.05f, 0.25f), new Vector2(0.03f, 0.07f), -0.02f);
        ParticleSystem.EmissionModule emission = _motes.emission;
        emission.rateOverTime = 40f;
        _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}
