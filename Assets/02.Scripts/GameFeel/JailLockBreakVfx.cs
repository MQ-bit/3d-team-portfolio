using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 감옥 구출 연출. F로 감옥을 열면(GameEvents.CompanionJoined) 그 감옥 위 공중에 사슬로 X자로 묶인 자물쇠가 잠깐 나타나
/// 열쇠 구멍에서부터 금이 세 번 번지고, 두 쪽으로 쪼개지며 쇳조각·불티·먼지 파티클이 터지고 사슬이 끊어져 떨어진다. 1.6초 뒤 사라진다.
/// 자물쇠·사슬·파편·불빛 그림과 파티클은 코드로 만든다 (에셋 없음). 자물쇠는 카메라를 향한다.
/// Jail·감옥 프리팹·Run 프리팹을 고치지 않도록 GameCursor처럼 첫 씬을 불러올 때 스스로 생기고 씬이 바뀌어도 남는다.
/// 시간 배율(TimeControl 슬로우·정지)과 상관없이 실제 시간으로 움직인다. 수치는 모두 연출 값이다.
/// </summary>
public sealed class JailLockBreakVfx : MonoBehaviour
{
    // ── 연출 값 (m, 초) ──
    private const float HeightAboveArea = 3.6f;       // 창살 앞 상호작용 영역 중심에서 자물쇠까지 높이
    private const float AppearSeconds = 0.16f;
    private static readonly float[] CrackTimes = { 0.2f, 0.32f, 0.44f };
    private const float ShatterTime = 0.58f;
    private const float EndTime = ShatterTime + 1.1f;
    private const float PieceGravity = 7f;
    private const float PieceFadeDelay = 0.2f;
    private const float PieceFadeSeconds = 0.5f;

    private const float LockWidth = 1.25f;
    private const float ChainHalfLength = 2.4f;
    private const float ChainThickness = 0.3f;
    private const float ChainAngle = 27f;
    private const float ChainCenterY = 0.07f;

    private static readonly Color Ember = new(1f, 0.58f, 0.2f);
    private static readonly Color HotCore = new(1f, 0.82f, 0.5f);

    // ── 그림 크기 (텍스처 픽셀) ──
    private const int LockW = 192;
    private const int LockH = 224;
    private const float LockPixelsPerUnit = LockW / LockWidth;
    private const int ChainTileW = 64;
    private const int ChainTileH = 48;
    private const int ChainTiles = 12;
    private const int GlowSize = 64;
    private const int DebrisCells = 4;
    private const int DebrisCellSize = 32;

    // 금(쪼개지는 선): 위에서 아래로. 열쇠 구멍(y 80)에서 시작해 위아래로 번진다
    private static readonly Vector2[] CrackLine =
    {
        new(96, 224), new(86, 204), new(104, 184), new(90, 166), new(108, 148), new(88, 130), new(102, 112),
        new(84, 94), new(96, 80), new(106, 64), new(89, 46), new(105, 28), new(91, 10), new(96, 0),
    };
    private const int ImpactIndex = 8;
    // 갈라진 잔금 (보이기만 하고 쪼개지지는 않는다): 시작점이 큰 금의 몇 번째 점인지와 꺾이는 점들
    private static readonly (int from, Vector2[] points)[] Branches =
    {
        (8, new Vector2[] { new(96, 80), new(76, 86), new(62, 78) }),
        (9, new Vector2[] { new(106, 64), new(124, 58), new(136, 66) }),
        (6, new Vector2[] { new(102, 112), new(122, 118), new(130, 106) }),
        (10, new Vector2[] { new(89, 46), new(70, 40), new(60, 30) }),
        (4, new Vector2[] { new(108, 148), new(124, 156) }),
        (11, new Vector2[] { new(105, 28), new(122, 22) }),
    };
    private static readonly float[] CrackReach = { 26f, 85f, 9999f };
    private static readonly float[] CrackGlow = { 0.55f, 0.8f, 1f };

    // 그리는 순서 (투명 오브젝트끼리)
    private const int OrderDust = 0;
    private const int OrderChain = 1;
    private const int OrderLock = 2;
    private const int OrderDebris = 3;
    private const int OrderSpark = 4;

    private sealed class Piece
    {
        public Transform Transform;
        public Renderer Renderer;
        public float Side;
        public Vector3 Home;
        public float HomeRotation;
        public Vector3 Velocity;
        public float AngularVelocity;
    }

    private sealed class Effect
    {
        public GameObject Root;
        public Transform Group;
        public Piece[] Halves;
        public Piece[] Chains;
        public ParticleSystem Sparks;
        public ParticleSystem Debris;
        public ParticleSystem Dust;
        public ParticleSystem Flash;
        public float Elapsed;
        public int CrackStage;
        public bool Shattered;
        public Vector2 ShakeDirection;
        public float Shake;
        public float Punch;
    }

    private readonly List<Effect> _effects = new();
    private readonly List<Object> _owned = new();
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static MaterialPropertyBlock _block;
    private Mesh _leftMesh;
    private Mesh _rightMesh;
    private Vector3 _leftOffset;
    private Vector3 _rightOffset;
    private Material[] _lockMaterials;
    private Sprite _chainLeft;
    private Sprite _chainRight;
    private Material _additive;
    private Material _debrisMaterial;
    private Material _dustMaterial;
    private Camera _camera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<JailLockBreakVfx>() != null)
        {
            return;
        }

        var go = new GameObject(nameof(JailLockBreakVfx));
        DontDestroyOnLoad(go);
        go.AddComponent<JailLockBreakVfx>();
    }

    private void Awake()
    {
        BuildAssets();
    }

    private void OnEnable()
    {
        GameEvents.CompanionJoined += OnCompanionJoined;
    }

    private void OnDisable()
    {
        GameEvents.CompanionJoined -= OnCompanionJoined;
        foreach (Effect effect in _effects)
        {
            if (effect.Root != null)
            {
                Destroy(effect.Root);
            }
        }

        _effects.Clear();
    }

    private void OnDestroy()
    {
        foreach (Object owned in _owned)
        {
            Destroy(owned);
        }
    }

    // 구출은 PlayerInteraction이 대상 감옥에 Interact를 부르는 중에 일어나므로, 이때의 대상이 방금 열린 감옥이다
    private void OnCompanionJoined(ClassType classType)
    {
        if (!Party.HasPlayer)
        {
            return;
        }

        GameObject player = Party.Player.Object;
        PlayerInteraction interaction = player != null ? player.GetComponent<PlayerInteraction>() : null;
        Transform target = interaction != null ? interaction.TargetTransform : null;
        // 디버그 등으로 다른 곳에서 합류했으면 눈앞의 감옥은 아직 잠겨 있다
        if (target == null || !target.TryGetComponent(out Jail jail) || jail.CanInteract(player))
        {
            return;
        }

        _effects.Add(Spawn(GetAnchor(jail)));
    }

    // 창살 앞 상호작용 영역(Interactable 레이어 트리거) 위 공중. 구출하면 영역이 꺼지므로 위치는 Transform으로 잡는다
    private static Vector3 GetAnchor(Jail jail)
    {
        foreach (Collider area in jail.GetComponentsInChildren<Collider>(true))
        {
            if (area.isTrigger && area.gameObject.layer == GameLayers.Interactable)
            {
                Vector3 center = area is BoxCollider box ? area.transform.TransformPoint(box.center) : area.transform.position;
                return center + Vector3.up * HeightAboveArea;
            }
        }

        return jail.transform.position + Vector3.up * (HeightAboveArea + 1f);
    }

    private void LateUpdate()
    {
        if (_effects.Count == 0)
        {
            return;
        }

        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            _camera = Camera.main;
        }

        float dt = Time.unscaledDeltaTime;
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            Effect effect = _effects[i];
            if (effect.Root == null || effect.Elapsed >= EndTime)
            {
                if (effect.Root != null)
                {
                    Destroy(effect.Root);
                }

                _effects.RemoveAt(i);
                continue;
            }

            Tick(effect, dt);
        }
    }

    // ── 진행 ──

    private void Tick(Effect effect, float dt)
    {
        effect.Elapsed += dt;
        if (_camera != null)
        {
            effect.Group.rotation = _camera.transform.rotation;
        }

        while (effect.CrackStage < CrackTimes.Length && effect.Elapsed >= CrackTimes[effect.CrackStage])
        {
            Crack(effect, effect.CrackStage);
            effect.CrackStage++;
        }

        if (!effect.Shattered && effect.Elapsed >= ShatterTime)
        {
            Shatter(effect);
        }

        if (!effect.Shattered)
        {
            // 툭 튀어나오며 커졌다가, 금이 갈 때마다 튕기듯 떨린다
            float appear = Mathf.Clamp01(effect.Elapsed / AppearSeconds);
            float pop = 1f + Mathf.Sin(appear * Mathf.PI) * 0.15f;
            effect.Shake *= Mathf.Exp(-dt * 28f);
            effect.Punch *= Mathf.Exp(-dt * 18f);
            Vector2 shake = effect.ShakeDirection * (effect.Shake * Mathf.Cos(effect.Elapsed * 95f));
            float scale = Mathf.Lerp(0.4f, 1f, 1f - (1f - appear) * (1f - appear)) * pop * (1f + effect.Punch);
            Transform lockGroup = effect.Halves[0].Transform.parent;
            lockGroup.localPosition = shake;
            lockGroup.localRotation = Quaternion.Euler(0f, 0f, shake.x * 25f);
            lockGroup.localScale = Vector3.one * scale;
            float chainScale = Mathf.Lerp(0.6f, 1f, appear);
            foreach (Piece chain in effect.Chains)
            {
                chain.Transform.localScale = new Vector3(chainScale, 1f, 1f);
            }

            SetAlpha(effect, appear);
            return;
        }

        float after = effect.Elapsed - ShatterTime;
        float alpha = 1f - Mathf.Clamp01((after - PieceFadeDelay) / PieceFadeSeconds);
        foreach (Piece piece in effect.Halves)
        {
            Move(piece, dt, alpha);
        }

        foreach (Piece piece in effect.Chains)
        {
            Move(piece, dt, alpha);
        }
    }

    private static void Move(Piece piece, float dt, float alpha)
    {
        piece.Velocity.y -= PieceGravity * dt;
        piece.Transform.localPosition += piece.Velocity * dt;
        piece.Transform.localRotation *= Quaternion.Euler(0f, 0f, piece.AngularVelocity * dt);
        SetPieceAlpha(piece, alpha);
    }

    private static void SetAlpha(Effect effect, float alpha)
    {
        foreach (Piece piece in effect.Halves)
        {
            SetPieceAlpha(piece, alpha);
        }

        foreach (Piece piece in effect.Chains)
        {
            SetPieceAlpha(piece, alpha);
        }
    }

    private static void SetPieceAlpha(Piece piece, float alpha)
    {
        var color = new Color(1f, 1f, 1f, alpha);
        if (piece.Renderer is SpriteRenderer sprite)
        {
            sprite.color = color;
            return;
        }

        _block ??= new MaterialPropertyBlock();
        _block.SetColor(BaseColorId, color);
        piece.Renderer.SetPropertyBlock(_block);
    }

    private void Crack(Effect effect, int stage)
    {
        effect.Halves[0].Renderer.sharedMaterial = _lockMaterials[stage + 1];
        effect.Halves[1].Renderer.sharedMaterial = _lockMaterials[stage + 1];
        effect.ShakeDirection = Random.insideUnitCircle.normalized;
        effect.Shake = 0.03f + stage * 0.02f;
        effect.Punch = 0.05f + stage * 0.03f;
        EmitSparks(effect.Sparks, 4 + stage * 3, 1.5f, 3.5f);
    }

    private void Shatter(Effect effect)
    {
        effect.Shattered = true;
        Transform lockGroup = effect.Halves[0].Transform.parent;
        lockGroup.localPosition = Vector3.zero;
        lockGroup.localRotation = Quaternion.identity;
        lockGroup.localScale = Vector3.one;
        SetAlpha(effect, 1f);

        // 두 쪽이 바깥으로 벌어지며 떨어진다
        effect.Halves[0].Velocity = new Vector3(-1.4f, 1.9f, 0f);
        effect.Halves[0].AngularVelocity = 70f;
        effect.Halves[1].Velocity = new Vector3(1.5f, 1.7f, 0f);
        effect.Halves[1].AngularVelocity = -65f;

        // 끊어진 사슬은 바깥쪽으로 튕겨 나가며 떨어진다
        foreach (Piece chain in effect.Chains)
        {
            chain.Transform.localScale = Vector3.one;
            float angle = chain.HomeRotation * Mathf.Deg2Rad;
            var axis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            chain.Velocity = axis * (chain.Side * Random.Range(2f, 2.8f)) + Vector3.up * 0.6f;
            chain.AngularVelocity = Random.Range(-50f, 50f);
        }

        effect.Debris.Emit(26);
        EmitSparks(effect.Sparks, 40, 3f, 8f);
        effect.Dust.Emit(9);
        effect.Flash.Emit(1);
    }

    private static void EmitSparks(ParticleSystem sparks, int count, float minSpeed, float maxSpeed)
    {
        ParticleSystem.MainModule main = sparks.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        sparks.Emit(count);
    }

    // ── 한 번의 연출 만들기 ──

    private Effect Spawn(Vector3 anchor)
    {
        var root = new GameObject("JailLockBreak");
        root.transform.position = anchor;
        var group = new GameObject("Group").transform;
        group.SetParent(root.transform, false);
        if (_camera == null)
        {
            _camera = Camera.main;
        }

        if (_camera != null)
        {
            group.rotation = _camera.transform.rotation;
        }

        var effect = new Effect { Root = root, Group = group };

        effect.Chains = new Piece[4];
        int index = 0;
        foreach (float angle in new[] { ChainAngle, -ChainAngle })
        {
            foreach (Sprite sprite in new[] { _chainLeft, _chainRight })
            {
                Piece chain = NewPiece("Chain", group, sprite, new Vector3(0f, ChainCenterY, 0f), angle, OrderChain);
                chain.Side = sprite == _chainLeft ? -1f : 1f;
                effect.Chains[index++] = chain;
            }
        }

        var lockGroup = new GameObject("Lock").transform;
        lockGroup.SetParent(group, false);
        effect.Halves = new[]
        {
            NewMeshPiece("LockLeft", lockGroup, _leftMesh, _leftOffset),
            NewMeshPiece("LockRight", lockGroup, _rightMesh, _rightOffset),
        };

        Vector3 impact = TextureToLocal(CrackLine[ImpactIndex]);
        effect.Sparks = NewSparks(group, impact);
        effect.Debris = NewDebris(group, impact);
        effect.Dust = NewDust(group, impact);
        effect.Flash = NewFlash(group, impact);
        SetAlpha(effect, 0f);
        return effect;
    }

    private Piece NewMeshPiece(string objectName, Transform parent, Mesh mesh, Vector3 position)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _lockMaterials[0];
        renderer.sortingOrder = OrderLock;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return new Piece { Transform = go.transform, Renderer = renderer, Home = position };
    }

    private static Vector3 TextureToLocal(Vector2 texel)
    {
        return new Vector3((texel.x / LockW - 0.5f) * LockWidth, (texel.y / LockH - 0.5f) * LockH / LockPixelsPerUnit, -0.02f);
    }

    private static Piece NewPiece(string objectName, Transform parent, Sprite sprite, Vector3 position, float rotation, int order)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return new Piece { Transform = go.transform, Renderer = renderer, Home = position, HomeRotation = rotation };
    }

    private static ParticleSystem NewSystem(string objectName, Transform parent, Vector3 position, Material material, int order)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        ParticleSystem system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.useUnscaledTime = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 128;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.08f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    // 금에서 튀는 불티: 빛줄기처럼 늘어나 날다가 식는다
    private ParticleSystem NewSparks(Transform parent, Vector3 position)
    {
        ParticleSystem system = NewSystem("Sparks", parent, position, _additive, OrderSpark);
        ParticleSystem.MainModule main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.startColor = HotCore;
        main.gravityModifier = 0.9f;

        ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = 2.5f;

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        color.color = Fade(HotCore, Ember, 0.6f);

        var renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.035f;
        renderer.lengthScale = 1.5f;
        return system;
    }

    // 쪼개질 때 떨어져 나가는 쇳조각: 돌면서 포물선으로 떨어진다
    private ParticleSystem NewDebris(Transform parent, Vector3 position)
    {
        ParticleSystem system = NewSystem("Debris", parent, position, _debrisMaterial, OrderDebris);
        ParticleSystem.MainModule main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.05f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.22f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 1.1f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.radius = 0.3f;

        ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-12f, 12f);

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        color.color = Fade(Color.white, new Color(0.7f, 0.65f, 0.6f), 0.7f);

        ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = DebrisCells;
        sheet.numTilesY = DebrisCells;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        return system;
    }

    // 부서진 자리에서 퍼지는 녹먼지
    private ParticleSystem NewDust(Transform parent, Vector3 position)
    {
        ParticleSystem system = NewSystem("Dust", parent, position, _dustMaterial, OrderDust);
        ParticleSystem.MainModule main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 0.95f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.33f, 0.24f, 0.18f, 0.55f);
        main.gravityModifier = -0.05f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.radius = 0.35f;

        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        color.color = Fade(Color.white, Color.white, 0.15f);
        return system;
    }

    // 쪼개지는 순간의 번쩍임
    private ParticleSystem NewFlash(Transform parent, Vector3 position)
    {
        ParticleSystem system = NewSystem("Flash", parent, position, _additive, OrderSpark);
        ParticleSystem.MainModule main = system.main;
        main.startLifetime = 0.2f;
        main.startSize = 2.4f;
        main.startSpeed = 0f;
        main.startColor = new Color(1f, 0.75f, 0.45f, 0.9f);

        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;

        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        color.color = Fade(Color.white, Color.white, 0f);
        return system;
    }

    // start에서 end 색으로 바뀌며 holdUntil 뒤로 투명해진다
    private static ParticleSystem.MinMaxGradient Fade(Color start, Color end, float holdUntil)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdUntil), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(gradient);
    }

    // ── 공용 그림·머티리얼 (한 번만 만든다) ──

    private void BuildAssets()
    {
        Color[] lockPixels = DrawLock();
        var lockTextures = new Texture2D[4];
        lockTextures[0] = NewTexture("JailLock_Intact", LockW, LockH, lockPixels, TextureWrapMode.Clamp);
        for (int stage = 0; stage < 3; stage++)
        {
            lockTextures[stage + 1] = NewTexture($"JailLock_Crack{stage + 1}", LockW, LockH, DrawCracks(lockPixels, stage), TextureWrapMode.Clamp);
        }

        List<Vector2[]> left = new();
        List<Vector2[]> right = new();
        for (int i = 0; i < CrackLine.Length - 1; i++)
        {
            Vector2 top = CrackLine[i];
            Vector2 bottom = CrackLine[i + 1];
            left.Add(new[] { new Vector2(0f, bottom.y), bottom, top, new Vector2(0f, top.y) });
            right.Add(new[] { bottom, new Vector2(LockW, bottom.y), new Vector2(LockW, top.y), top });
        }

        _leftMesh = NewHalfMesh("JailLock_Left", left, new Vector2(LockW * 0.3f, LockH * 0.45f), out _leftOffset);
        _rightMesh = NewHalfMesh("JailLock_Right", right, new Vector2(LockW * 0.7f, LockH * 0.45f), out _rightOffset);
        _lockMaterials = new Material[4];
        for (int i = 0; i < 4; i++)
        {
            _lockMaterials[i] = NewParticleMaterial($"JailLock_Lock{i}", lockTextures[i], false);
        }

        Texture2D chain = NewTexture("JailLock_Chain", ChainTileW * ChainTiles, ChainTileH, DrawChain(), TextureWrapMode.Clamp);
        float chainPixelsPerUnit = ChainTileH / ChainThickness;
        int halfWidth = Mathf.Min(ChainTileW * ChainTiles / 2, Mathf.RoundToInt(ChainHalfLength * chainPixelsPerUnit));
        int middle = ChainTileW * ChainTiles / 2;
        _chainLeft = Own(Sprite.Create(chain, new Rect(middle - halfWidth, 0, halfWidth, ChainTileH), new Vector2(1f, 0.5f), chainPixelsPerUnit));
        _chainRight = Own(Sprite.Create(chain, new Rect(middle, 0, halfWidth, ChainTileH), new Vector2(0f, 0.5f), chainPixelsPerUnit));

        Texture2D glow = NewTexture("JailLock_Glow", GlowSize, GlowSize, DrawGlow(), TextureWrapMode.Clamp);
        Texture2D debris = NewTexture("JailLock_Debris", DebrisCells * DebrisCellSize, DebrisCells * DebrisCellSize, DrawDebris(), TextureWrapMode.Clamp);
        _additive = NewParticleMaterial("JailLock_Additive", glow, true);
        _debrisMaterial = NewParticleMaterial("JailLock_Debris", debris, false);
        _dustMaterial = NewParticleMaterial("JailLock_Dust", glow, false);
    }

    // 금을 따라 자른 자물쇠 한 쪽. 조각의 축(pivotTexel)이 원점이고, offset만큼 옮기면 자물쇠 그림 안 제자리에 온다
    private Mesh NewHalfMesh(string meshName, List<Vector2[]> polygons, Vector2 pivotTexel, out Vector3 offset)
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        foreach (Vector2[] polygon in polygons)
        {
            int start = vertices.Count;
            foreach (Vector2 point in polygon)
            {
                vertices.Add((point - pivotTexel) / LockPixelsPerUnit);
                uvs.Add(new Vector2(point.x / LockW, point.y / LockH));
            }

            // 볼록 다각형이라 첫 점에서 부채꼴로 나눈다. 양면에서 보이도록 뒷면도 넣는다
            for (int i = 1; i < polygon.Length - 1; i++)
            {
                triangles.AddRange(new[] { start, start + i + 1, start + i, start, start + i, start + i + 1 });
            }
        }

        var mesh = Own(new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave });
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        offset = TextureToLocal(pivotTexel);
        offset.z = 0f;
        return mesh;
    }

    private Material NewParticleMaterial(string materialName, Texture texture, bool additive)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        var material = Own(new Material(shader) { name = materialName, hideFlags = HideFlags.HideAndDontSave });
        material.mainTexture = texture;
        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", texture);
        }

        // Berserker_Ember 같은 프로젝트 파티클 머티리얼과 같은 투명 설정
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", additive ? 2f : 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }

    private Texture2D NewTexture(string textureName, int width, int height, Color[] pixels, TextureWrapMode wrap)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = textureName,
            wrapMode = wrap,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        texture.SetPixels(pixels);
        texture.Apply(false);
        return Own(texture);
    }

    private T Own<T>(T owned) where T : Object
    {
        _owned.Add(owned);
        return owned;
    }

    // ── 그림 그리기 ──

    // 녹슨 무쇠 자물쇠: 둥근 고리(쇠막대) + 몸통(테두리 홈, 리벳 4개, 열쇠 구멍 판). 오른쪽 아래로 그림자
    private static Color[] DrawLock()
    {
        var pixels = new Color[LockW * LockH];
        var shadowOffset = new Vector2(4f, -5f);
        for (int y = 0; y < LockH; y++)
        {
            for (int x = 0; x < LockW; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);

                float shadowDistance = Mathf.Min(ShackleDistance(p - shadowOffset, out _), BodyDistance(p - shadowOffset));
                var color = new Color(0f, 0f, 0f, 0.55f * Mathf.Clamp01(1f - (shadowDistance + 1f) / 6f));

                float shackle = ShackleDistance(p, out float across);
                if (shackle < 1f)
                {
                    color = Over(color, ShackleColor(p, shackle, across), Coverage(shackle));
                }

                float body = BodyDistance(p);
                if (body < 1f)
                {
                    color = Over(color, BodyColor(p, body), Coverage(body));
                }

                pixels[y * LockW + x] = color;
            }
        }

        return pixels;
    }

    private static float Coverage(float distance) => Mathf.Clamp01(0.5f - distance);

    private static Color Over(Color under, Color over, float coverage)
    {
        float alpha = coverage + under.a * (1f - coverage);
        if (alpha <= 0f)
        {
            return Color.clear;
        }

        Color mixed = (over * coverage + under * (under.a * (1f - coverage))) / alpha;
        mixed.a = alpha;
        return mixed;
    }

    private static float BodyDistance(Vector2 p)
    {
        return RoundedBox(p - new Vector2(96f, 70f), new Vector2(74f, 56f), 16f);
    }

    // 고리: 위쪽 반원 + 몸통 속으로 들어가는 두 다리. across는 쇠막대 단면에서의 위치 (-1 바깥쪽 ~ 1 안쪽)
    private static float ShackleDistance(Vector2 p, out float across)
    {
        var center = new Vector2(96f, 150f);
        const float radius = 45f;
        const float half = 9f;
        if (p.y >= center.y)
        {
            float r = (p - center).magnitude;
            across = (radius - r) / half;
            return Mathf.Abs(r - radius) - half;
        }

        float dx = Mathf.Abs(p.x - center.x);
        across = (radius - dx) / half;
        float legX = Mathf.Abs(dx - radius) - half;
        float legY = Mathf.Abs(p.y - 132f) - 18f;
        return Mathf.Max(legX, legY);
    }

    private static Color ShackleColor(Vector2 p, float distance, float across)
    {
        // 둥근 쇠막대처럼 가운데가 밝고 가장자리가 어둡다. 위쪽에서 빛을 받는다
        float tube = 1f - across * across;
        float shade = 0.35f + 0.55f * tube + Mathf.Max(0f, 1f - Mathf.Abs(across + 0.35f) * 4f) * 0.35f;
        Color steel = new Color(0.46f, 0.47f, 0.5f) * shade;
        steel = Rust(steel, p, 0.5f);
        if (distance > -1.6f)
        {
            steel = Color.Lerp(steel, new Color(0.05f, 0.05f, 0.06f), 0.85f);
        }

        steel.a = 1f;
        return steel;
    }

    private static Color BodyColor(Vector2 p, float distance)
    {
        float depth = -distance;
        float height = Mathf.InverseLerp(14f, 126f, p.y);
        Color iron = Color.Lerp(new Color(0.13f, 0.12f, 0.13f), new Color(0.31f, 0.3f, 0.31f), height);

        // 테두리: 바깥 윤곽선 → 밝은 모서리 → 어두운 홈
        if (depth < 2f)
        {
            iron = new Color(0.05f, 0.04f, 0.05f);
        }
        else if (depth < 6f)
        {
            iron *= 1.55f + 0.25f * height;
        }
        else if (depth < 9f)
        {
            iron *= 0.62f;
        }

        // 가운데 가로 띠
        if (Mathf.Abs(p.y - 108f) < 5f && depth > 9f)
        {
            iron *= Mathf.Abs(p.y - 108f) > 3.5f ? 0.55f : 1.25f;
        }

        // 리벳
        foreach (Vector2 rivet in new[] { new Vector2(36f, 28f), new Vector2(156f, 28f), new Vector2(36f, 108f), new Vector2(156f, 108f) })
        {
            float d = (p - rivet).magnitude;
            if (d < 6f)
            {
                float dome = 1f - (p - rivet - new Vector2(-1.5f, 1.5f)).magnitude / 6f;
                iron = d > 5f ? new Color(0.05f, 0.05f, 0.05f) : new Color(0.25f, 0.24f, 0.25f) + Color.white * (Mathf.Max(0f, dome) * 0.45f);
            }
        }

        // 열쇠 구멍 판과 열쇠 구멍 (안쪽에 희미한 불빛)
        var keyCenter = new Vector2(96f, 80f);
        float plate = (p - keyCenter - new Vector2(0f, -10f)).magnitude;
        if (plate < 30f)
        {
            iron = plate > 28f ? new Color(0.06f, 0.05f, 0.05f) : iron * 1.3f + new Color(0.03f, 0.02f, 0.01f);
        }

        float hole = Mathf.Min((p - keyCenter).magnitude - 11f, KeySlot(p - keyCenter));
        if (hole < 1f)
        {
            float glow = Mathf.Clamp01((keyCenter.y - 6f - p.y) / 30f + 0.3f);
            Color inside = new Color(0.02f, 0.01f, 0.01f) + new Color(0.45f, 0.12f, 0.03f) * glow;
            iron = Color.Lerp(iron, inside, Coverage(hole));
            if (hole > -1.5f)
            {
                iron = Color.Lerp(iron, new Color(0.5f, 0.48f, 0.47f), 0.4f);
            }
        }

        iron = Rust(iron, p, 1f);
        iron.a = 1f;
        return iron;
    }

    private static float KeySlot(Vector2 local)
    {
        // 열쇠 구멍 아래쪽 사다리꼴 (아래로 갈수록 넓다)
        float t = Mathf.InverseLerp(0f, -32f, local.y);
        float halfWidth = Mathf.Lerp(4.5f, 8f, t);
        return Mathf.Max(Mathf.Abs(local.x) - halfWidth, Mathf.Abs(local.y + 16f) - 16f);
    }

    private static float RoundedBox(Vector2 p, Vector2 half, float radius)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - half + Vector2.one * radius;
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }

    private static Color Rust(Color color, Vector2 p, float amount)
    {
        float noise = Mathf.PerlinNoise(p.x * 0.055f + 3.1f, p.y * 0.055f + 7.7f) * 0.65f +
                      Mathf.PerlinNoise(p.x * 0.19f + 11f, p.y * 0.19f + 5f) * 0.35f;
        float rust = Mathf.SmoothStep(0.5f, 0.78f, noise) * 0.55f * amount;
        float brightness = (color.r + color.g + color.b) / 3f;
        color = Color.Lerp(color, new Color(0.42f, 0.2f, 0.09f) * (0.6f + brightness), rust);
        float grain = 0.9f + 0.2f * Mathf.PerlinNoise(p.x * 0.6f, p.y * 0.6f);
        return color * grain;
    }

    // 열쇠 구멍에서부터 금이 번진다. 금 속은 달군 쇠처럼 밝고, 둘레는 깨진 쇠라 어둡고, 바깥으로 불빛이 번진다
    private static Color[] DrawCracks(Color[] lockPixels, int stage)
    {
        List<(Vector2 a, Vector2 b)> segments = RevealedSegments(CrackReach[stage]);
        var pixels = (Color[])lockPixels.Clone();
        float glowStrength = CrackGlow[stage];
        for (int y = 0; y < LockH; y++)
        {
            for (int x = 0; x < LockW; x++)
            {
                int index = y * LockW + x;
                Color color = pixels[index];
                if (color.a < 0.6f || Mathf.Abs(x - 96) > 60)
                {
                    continue;
                }

                var p = new Vector2(x + 0.5f, y + 0.5f);
                float distance = float.MaxValue;
                foreach ((Vector2 a, Vector2 b) in segments)
                {
                    distance = Mathf.Min(distance, SegmentDistance(p, a, b));
                }

                if (distance < 1.2f)
                {
                    Color hot = Color.Lerp(HotCore, Ember, distance / 1.2f);
                    color = new Color(hot.r, hot.g, hot.b, color.a);
                }
                else if (distance < 2.6f)
                {
                    color = Color.Lerp(color, new Color(0.03f, 0.02f, 0.02f, color.a), 0.9f);
                }
                else
                {
                    float glow = Mathf.Exp(-(distance - 2.6f) / 4f) * 0.55f * glowStrength;
                    color += new Color(Ember.r, Ember.g, Ember.b, 0f) * glow;
                }

                pixels[index] = color;
            }
        }

        return pixels;
    }

    private static List<(Vector2, Vector2)> RevealedSegments(float reach)
    {
        var segments = new List<(Vector2, Vector2)>();
        var arc = new float[CrackLine.Length];
        for (int i = ImpactIndex - 1; i >= 0; i--)
        {
            arc[i] = arc[i + 1] + (CrackLine[i] - CrackLine[i + 1]).magnitude;
        }

        for (int i = ImpactIndex + 1; i < CrackLine.Length; i++)
        {
            arc[i] = arc[i - 1] + (CrackLine[i] - CrackLine[i - 1]).magnitude;
        }

        for (int i = 0; i < CrackLine.Length - 1; i++)
        {
            // 열쇠 구멍 쪽 끝(가까운 끝)부터 reach까지만 보인다
            bool towardTop = i < ImpactIndex;
            Vector2 near = towardTop ? CrackLine[i + 1] : CrackLine[i];
            Vector2 far = towardTop ? CrackLine[i] : CrackLine[i + 1];
            AddClipped(segments, near, far, reach - Mathf.Min(arc[i], arc[i + 1]));
        }

        foreach ((int from, Vector2[] points) in Branches)
        {
            float start = arc[from];
            for (int k = 0; k < points.Length - 1; k++)
            {
                AddClipped(segments, points[k], points[k + 1], reach - start);
                start += (points[k + 1] - points[k]).magnitude;
            }
        }

        return segments;
    }

    private static void AddClipped(List<(Vector2, Vector2)> segments, Vector2 near, Vector2 far, float length)
    {
        if (length <= 0f)
        {
            return;
        }

        float full = (far - near).magnitude;
        segments.Add((near, full <= length ? far : Vector2.Lerp(near, far, length / full)));
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return (p - (a + ab * t)).magnitude;
    }

    // 사슬: 정면으로 보이는 고리와 옆으로 누운 고리를 번갈아 가로로 잇는다
    private static Color[] DrawChain()
    {
        int width = ChainTileW * ChainTiles;
        var pixels = new Color[width * ChainTileH];
        for (int y = 0; y < ChainTileH; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var color = Color.clear;
                float local = x % ChainTileW + 0.5f;
                for (int wrap = -1; wrap <= 1; wrap++)
                {
                    var p = new Vector2(local + wrap * ChainTileW, y + 0.5f);
                    float bar = RoundedBox(p - new Vector2(48f, 24f), new Vector2(21f, 5.5f), 5.5f);
                    if (bar < 1f)
                    {
                        color = Over(color, LinkColor((p.y - 24f) / 5.5f, bar, 0.85f), Coverage(bar));
                    }

                    float ring = RoundedBox(p - new Vector2(16f, 24f), new Vector2(21f, 15f), 13f);
                    float band = Mathf.Abs(ring + 4f) - 4f;
                    if (band < 1f)
                    {
                        color = Over(color, LinkColor((ring + 4f) / 4f, band, 1f), Coverage(band));
                    }
                }

                // 끝으로 갈수록 흐려진다
                float edge = Mathf.Min(x, width - 1 - x) / (float)ChainTileW;
                color.a *= Mathf.Clamp01(edge);
                pixels[y * width + x] = color;
            }
        }

        return pixels;
    }

    private static Color LinkColor(float across, float distance, float brightness)
    {
        float c = Mathf.Clamp(across, -1f, 1f);
        float shade = (0.3f + 0.6f * (1f - c * c) + Mathf.Max(0f, 1f - Mathf.Abs(c + 0.4f) * 4f) * 0.3f) * brightness;
        Color iron = new Color(0.4f, 0.4f, 0.43f) * shade;
        if (distance > -1.3f)
        {
            iron = Color.Lerp(iron, new Color(0.04f, 0.04f, 0.05f), 0.85f);
        }

        iron.a = 1f;
        return iron;
    }

    // 쇳조각 16종: 칸마다 뾰족한 다각형 한 개. 한쪽 모서리는 달군 쇠처럼 빛난다
    private static Color[] DrawDebris()
    {
        int size = DebrisCells * DebrisCellSize;
        var pixels = new Color[size * size];
        var random = new System.Random(11);
        for (int cell = 0; cell < DebrisCells * DebrisCells; cell++)
        {
            int cellX = cell % DebrisCells * DebrisCellSize;
            int cellY = cell / DebrisCells * DebrisCellSize;
            int corners = 3 + random.Next(3);
            var points = new Vector2[corners];
            float spin = (float)(random.NextDouble() * Mathf.PI * 2.0);
            for (int k = 0; k < corners; k++)
            {
                float angle = spin + k * Mathf.PI * 2f / corners + (float)(random.NextDouble() * 0.5 - 0.25);
                float radius = DebrisCellSize * (0.3f + (float)random.NextDouble() * 0.17f);
                points[k] = new Vector2(16f, 16f) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }

            int hotEdge = random.Next(corners);
            for (int y = 0; y < DebrisCellSize; y++)
            {
                for (int x = 0; x < DebrisCellSize; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float inside = float.MaxValue;
                    float hot = float.MaxValue;
                    bool isInside = true;
                    for (int k = 0; k < corners; k++)
                    {
                        Vector2 a = points[k];
                        Vector2 b = points[(k + 1) % corners];
                        float side = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                        isInside &= side >= 0f;
                        float d = SegmentDistance(p, a, b);
                        inside = Mathf.Min(inside, d);
                        if (k == hotEdge)
                        {
                            hot = d;
                        }
                    }

                    float signed = isInside ? -inside : inside;
                    float coverage = Coverage(signed);
                    if (coverage <= 0f)
                    {
                        continue;
                    }

                    float shade = 0.75f + 0.5f * (p.y / DebrisCellSize) - (inside < 1.5f ? 0.35f : 0f);
                    Color color = Rust(new Color(0.3f, 0.29f, 0.3f) * shade, p + new Vector2(cellX, cellY), 1f);
                    color = Color.Lerp(color, HotCore, Mathf.Clamp01(1f - hot / 3f));
                    color.a = coverage;
                    pixels[(cellY + y) * size + cellX + x] = color;
                }
            }
        }

        return pixels;
    }

    private static Color[] DrawGlow()
    {
        var pixels = new Color[GlowSize * GlowSize];
        float half = GlowSize * 0.5f;
        for (int y = 0; y < GlowSize; y++)
        {
            for (int x = 0; x < GlowSize; x++)
            {
                float d = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                float a = Mathf.Clamp01(1f - d);
                pixels[y * GlowSize + x] = new Color(1f, 1f, 1f, a * a);
            }
        }

        return pixels;
    }
}
