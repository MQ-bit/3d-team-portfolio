using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 회복 제단 (11/25). 처음에는 꺼져 있고, 플레이어가 F로 켜면 촛불이 차례로 켜지며 바닥 원이 퍼진 뒤(켜짐),
    /// GimmickData.AltarActiveSeconds 동안 원(AltarRadius) 안의 파티원을 초마다 회복하고, 촛불이 차례로 꺼지며 원이 사라진다.
    /// 한 번만 쓸 수 있다. 켜 둔 동안에는 싸우면서 원 안에 머물기만 하면 된다.
    /// 길을 막지 않도록 몸 충돌체는 두지 않고, F 상호작용용 Interactable 트리거(_interactArea)만 둔다.
    /// 파티원은 Party 목록을 직접 돈다 (물리 쿼리를 쓰지 않는다). 수치는 GimmickData, 아래 연출 값만 여기 둔다.
    /// </summary>
    public sealed class HealingAltar : MonoBehaviour, IInteractable
    {
        // 연출 값
        private const string PromptText = "회복 제단 밝히기";
        private const float TickSeconds = 0.25f;
        // 회복 반복음 (연출 값)
        private const float HealQuietSeconds = 0.6f;     // 이만큼 회복이 없으면 끈다 (회복 틱 0.25초보다 넉넉히)
        private const float HealFadeInSeconds = 0.6f;
        private const float HealFadeOutSeconds = 0.8f;
        private float _lastHealedAt = float.NegativeInfinity;
        private SoundHandle _healLoop;
        private const float HeightTolerance = 1.5f;   // 같은 층으로 볼 높이 차 (판정 여유값)
        private const int RingSegments = 64;
        private const float RingHeight = 0.06f;
        private const float RingWidth = 0.12f;
        private const float IdleRingAlpha = 0.18f;      // 쓰기 전: 여기 뭔가 있다는 것만 흐리게
        private const float ActiveRingAlpha = 0.85f;
        private const float IgniteSeconds = 1.6f;       // 촛불이 하나씩 켜지며 원이 퍼지는 시간 (하나씩 켜지는 게 보이게)
        private const float FadeSeconds = 0.8f;         // 촛불이 차례로 꺼지며 원이 사라지는 시간
        private const float PulseSpeed = 5f;
        private const float HealFlash = 0.6f;
        private const float CandleScale = 1.4f;          // 카메라 거리에서도 초가 보이게 키운다
        private const float CandleEdgeInset = 0.5f;      // 둘레 초는 원 가장자리에서 이만큼 안쪽에 선다
        private const float FlameHeight = 1.05f;         // 초 원점에서 불꽃까지 높이 (candle_lit 기준, 크기 배율 전)
        private const float CenterFlameHeight = 0.87f;   // 가운데 삼단 촛대(candle_triple)의 가장 높은 심지 높이
        private const float GlowSize = 0.8f;             // 켜져 있는 동안 불꽃 둘레에 은은히 감도는 후광 크기
        private const float GlowRate = 3f;
        private const float FireScale = 1.2f;            // 횃불 불(VFX_Env_TorchFire)을 카메라 거리에서 보이게 키운다
        private const float CenterFireScale = 1.4f;      // 가운데 삼단 촛대는 조금 크게
        private const float BurstSize = 1.8f;            // 켜지는 순간 터지는 빛 크기
        private const int SparkCount = 8;
        // 회복받는 캐릭터 연출: 제단에서 흘러가는 빛 줄기, 발밑에서 피어오르는 빛 알갱이, 몸에서 번쩍이는 빛
        private const int StreamPerTick = 5;
        private const float StreamSeconds = 0.45f;
        private const int MotesPerTick = 9;
        private const float MoteRadius = 0.7f;
        private const float BodyFlashEvery = 0.5f;
        private const float BodyHeight = 1f;

        [Tooltip("반지름·회복량·켜져 있는 시간 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("켜질 때 차례로 켜지는 촛불 자리. 자리마다 켜진 초(Lit)와 꺼진 초(Unlit)를 둘 다 두고 하나만 켠다")]
        [SerializeField] private CandleSlot[] _candles;
        [Tooltip("제단 빛. 켜져 있는 동안만 밝다")]
        [SerializeField] private Light _light;
        [Tooltip("바닥 원 (반지름은 GimmickData로 그린다)")]
        [SerializeField] private LineRenderer _ring;
        [Tooltip("F 상호작용 범위 (Interactable 레이어 트리거). 다 쓰면 끈다")]
        [SerializeField] private Collider _interactArea;
        [SerializeField] private Color _ringColor = new Color(1f, 0.25f, 0.18f, 1f);
        [Tooltip("촛불 빛 재질 (부드러운 빛, 더하기 혼합. BoltGlowAdd)")]
        [SerializeField] private Material _glowMaterial;
        [SerializeField] private Color _flameColor = new Color(1f, 0.32f, 0.2f, 1f);
        [Tooltip("초마다 붙이는 불 (VFX_Env_TorchFire). 불꽃 색은 _fireTint를 곱해 붉게 만든다")]
        [SerializeField] private GameObject _firePrefab;
        [SerializeField] private Color _fireTint = new Color(1f, 0.45f, 0.38f, 1f);

        [System.Serializable]
        private struct CandleSlot
        {
            public GameObject Lit;
            public GameObject Unlit;
        }

        private bool _used;
        private ParticleSystem[] _flames;
        private ParticleSystem[] _fires;
        private ParticleSystem _healFx;
        private float _bodyFlashTimer;
        private bool[] _litState;
        private float _baseIntensity;
        private float _flash;

        private static readonly List<HealingAltar> HealingNow = new List<HealingAltar>();

        /// <summary>지금 켜져서 회복 중인 제단 (동료 AI가 원 안으로 들어갈 때 읽는다).</summary>
        public static IReadOnlyList<HealingAltar> Healing => HealingNow;

        public GimmickData Data => _data;

        public string Prompt => PromptText;

        public float HoldSeconds => 0f;

        public bool CanInteract(GameObject user) =>
            !_used && _data != null && Party.HasPlayer && user == Party.Player.Object;

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            _used = true;
            if (_interactArea != null)
            {
                _interactArea.enabled = false;
            }

            // 11/30: 촛불이 차례로 붙으며 켜지는 소리
            SoundManager.Play(SoundId.Gimmick_AltarOn, transform.position);
            StartCoroutine(Run());
        }

        private void Awake()
        {
            if (_data == null)
            {
                Debug.LogError($"[HealingAltar] {name}: GimmickData가 비어 있어 제단을 쓸 수 없습니다.", this);
                enabled = false;
                return;
            }

            _baseIntensity = _light != null ? _light.intensity : 0f;
            ArrangeCandles();
            if (_glowMaterial != null)
            {
                _healFx = CreateFlame(Vector3.zero);
                _healFx.gameObject.name = "HealFx";
                ParticleSystem.MainModule main = _healFx.main;
                main.maxParticles = 300;
            }

            DrawRing();
            SetLitCount(0);
            SetRing(1f, IdleRingAlpha);
            SetLight(0f);
        }

        // 켜짐 → 회복 → 꺼짐. 켜지는 동안부터 회복을 시작한다 (누르자마자 반응이 오게)
        private IEnumerator Run()
        {
            int count = _candles != null ? _candles.Length : 0;
            float tick = 0f;
            float t = 0f;
            float active = _data.AltarActiveSeconds;
            float total = IgniteSeconds + active;
            HealingNow.Add(this);
            while (t < total)
            {
                float ignite = Mathf.Clamp01(t / IgniteSeconds);
                SetLitCount(Mathf.CeilToInt(ignite * count));
                _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 2f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * PulseSpeed);
                SetRing(Mathf.SmoothStep(0.1f, 1f, ignite), Mathf.Lerp(IdleRingAlpha, ActiveRingAlpha * (0.75f + 0.25f * pulse), ignite) + _flash * 0.15f);
                SetLight(ignite * (1f + 0.3f * _flash));

                tick -= Time.deltaTime;
                if (tick <= 0f)
                {
                    tick += TickSeconds;
                    if (HealParty(_data.AltarHealPerSecond * TickSeconds))
                    {
                        _flash = HealFlash;
                        _lastHealedAt = Time.time;
                    }
                }

                UpdateHealSound();

                t += Time.deltaTime;
                yield return null;
            }

            HealingNow.Remove(this);
            StopHealSound();

            // 촛불이 차례로 꺼지고 원이 흐려지며 사라진다
            for (float f = 0f; f < FadeSeconds; f += Time.deltaTime)
            {
                float left = 1f - f / FadeSeconds;
                SetLitCount(Mathf.CeilToInt(left * count));
                SetRing(1f, ActiveRingAlpha * left);
                SetLight(left);
                yield return null;
            }

            SetLitCount(0);
            if (_ring != null)
            {
                _ring.enabled = false;
            }

            if (_light != null)
            {
                _light.enabled = false;
            }
        }

        private void OnDisable()
        {
            HealingNow.Remove(this);
            StopHealSound();
        }

        // 11/30 소리: 원 안에서 실제로 체력이 차는 동안만 회복 기운이 은은하게 이어진다.
        // 다 차거나 원을 나가 HealQuietSeconds 동안 회복이 없으면 서서히 사라진다 (연출 값)
        private void UpdateHealSound()
        {
            bool healing = Time.time - _lastHealedAt < HealQuietSeconds;
            if (healing && !_healLoop.IsValid)
            {
                _healLoop = SoundManager.PlayLoop(SoundId.Gimmick_HealLoop, gameObject, HealFadeInSeconds);
            }
            else if (!healing)
            {
                StopHealSound();
            }
        }

        private void StopHealSound()
        {
            if (_healLoop.IsValid)
            {
                SoundManager.Stop(_healLoop, HealFadeOutSeconds);
                _healLoop = default;
            }
        }

        // 원 안의 살아 있는 파티원을 회복한다. 누군가 실제로 회복됐으면 true
        private bool HealParty(float amount)
        {
            Vector3 center = transform.position;
            float radiusSqr = _data.AltarRadius * _data.AltarRadius;
            bool healed = false;
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null || member.Health == null || !member.Health.IsAlive)
                {
                    continue;
                }

                Vector3 offset = member.Object.transform.position - center;
                if (Mathf.Abs(offset.y) > HeightTolerance || offset.x * offset.x + offset.z * offset.z > radiusSqr)
                {
                    continue;
                }

                if (member.Health.Heal(amount) > 0f)
                {
                    healed = true;
                    EmitHealFx(member.Object.transform.position);
                }
            }

            _bodyFlashTimer -= TickSeconds;
            if (_bodyFlashTimer <= 0f)
            {
                _bodyFlashTimer = BodyFlashEvery;
            }

            return healed;
        }

        // 회복받는 캐릭터에게: 가운데 촛대에서 빛 줄기가 흘러가고, 발밑에서 빛 알갱이가 피어오르고, 0.5초마다 몸이 번쩍인다
        private void EmitHealFx(Vector3 target)
        {
            if (_healFx == null)
            {
                return;
            }

            var bright = Color.Lerp(_flameColor, Color.white, 0.3f);
            Vector3 source = _flames != null && _flames.Length > 0 && _flames[0] != null ? _flames[0].transform.position : transform.position + Vector3.up;
            Vector3 chest = target + Vector3.up * BodyHeight;
            for (int i = 0; i < StreamPerTick; i++)
            {
                Vector3 start = source + Random.insideUnitSphere * 0.2f;
                _healFx.Emit(new ParticleSystem.EmitParams
                {
                    position = start,
                    velocity = (chest - start) / StreamSeconds + Vector3.up * Random.Range(0.5f, 1.5f),
                    startSize = Random.Range(0.55f, 0.85f),
                    startLifetime = StreamSeconds,
                    startColor = _flameColor,
                }, 1);
            }

            for (int i = 0; i < MotesPerTick; i++)
            {
                Vector2 ring = Random.insideUnitCircle * MoteRadius;
                _healFx.Emit(new ParticleSystem.EmitParams
                {
                    position = target + new Vector3(ring.x, 0.1f, ring.y),
                    velocity = new Vector3(0f, Random.Range(2f, 3.5f), 0f),
                    startSize = Random.Range(0.45f, 0.75f),
                    startLifetime = Random.Range(0.8f, 1.2f),
                    startColor = bright,
                }, 1);
            }

            if (_bodyFlashTimer <= 0f)
            {
                _healFx.Emit(new ParticleSystem.EmitParams
                {
                    position = chest,
                    velocity = Vector3.zero,
                    startSize = 3.4f,
                    startLifetime = 0.45f,
                    startColor = bright,
                }, 1);
            }
        }

        // 앞에서부터 lit개의 촛불만 켠다 (가운데 촛대가 0번이라 먼저 켜지고 마지막에 꺼진다)
        private void SetLitCount(int lit)
        {
            int count = _candles != null ? _candles.Length : 0;
            for (int i = 0; i < count; i++)
            {
                bool on = i < lit;
                SetFlame(i, on);
                if (_candles[i].Lit != null && _candles[i].Lit.activeSelf != on)
                {
                    _candles[i].Lit.SetActive(on);
                }

                if (_candles[i].Unlit != null && _candles[i].Unlit.activeSelf == on)
                {
                    _candles[i].Unlit.SetActive(!on);
                }
            }
        }

        // 둘레 초를 원(AltarRadius) 가장자리로 옮기고 키운다. 촛불마다 빛 파티클을 하나씩 붙인다
        private void ArrangeCandles()
        {
            int count = _candles != null ? _candles.Length : 0;
            _flames = new ParticleSystem[count];
            _fires = new ParticleSystem[count];
            _litState = new bool[count];
            float edge = Mathf.Max(0.5f, _data.AltarRadius - CandleEdgeInset);
            for (int i = 0; i < count; i++)
            {
                foreach (GameObject candle in new[] { _candles[i].Lit, _candles[i].Unlit })
                {
                    if (candle == null)
                    {
                        continue;
                    }

                    candle.transform.localScale = Vector3.one * CandleScale;
                    var flat = new Vector3(candle.transform.localPosition.x, 0f, candle.transform.localPosition.z);
                    // 0번은 제단 위 가운데 촛대라 옮기지 않는다
                    if (i > 0 && flat.sqrMagnitude > 0.01f)
                    {
                        candle.transform.localPosition = flat.normalized * edge + Vector3.up * candle.transform.localPosition.y;
                    }
                }

                Transform anchor = _candles[i].Lit != null ? _candles[i].Lit.transform : null;
                if (anchor == null)
                {
                    continue;
                }

                Vector3 flame = anchor.localPosition + Vector3.up * (i == 0 ? CenterFlameHeight : FlameHeight) * CandleScale;
                if (_glowMaterial != null)
                {
                    _flames[i] = CreateFlame(flame);
                }

                _fires[i] = CreateFire(flame, i == 0 ? CenterFireScale : FireScale);
            }
        }

        // 횃불 불을 초 위에 작게 붙이고 붉게 물들인다. 꺼 둔 채로 두었다가 촛불이 켜질 때 튼다
        private ParticleSystem CreateFire(Vector3 localPosition, float scale)
        {
            if (_firePrefab == null)
            {
                return null;
            }

            GameObject fire = Instantiate(_firePrefab, transform);
            fire.transform.localPosition = localPosition;
            fire.transform.localScale = Vector3.one * scale;
            foreach (ParticleSystem part in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (part.name == "Smoke")
                {
                    continue;
                }

                ParticleSystem.MainModule main = part.main;
                main.startColor = main.startColor.color * _fireTint;
            }

            ParticleSystem root = fire.GetComponent<ParticleSystem>();
            root.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return root;
        }

        private ParticleSystem CreateFlame(Vector3 localPosition)
        {
            var go = new GameObject("CandleGlow");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = 0.7f;
            main.startSpeed = 0.35f;
            main.startSize = GlowSize;
            main.startColor = _flameColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        // 꺼져 있던 촛불이 켜지는 순간 불이 붙으며 큰 빛이 터지고 불티가 튄다. 켜져 있는 동안은 불이 타고 둘레에 후광이 감돈다
        private void SetFlame(int index, bool on)
        {
            if (_litState == null || index >= _litState.Length || _litState[index] == on)
            {
                return;
            }

            _litState[index] = on;
            if (_fires != null && _fires[index] != null)
            {
                if (on)
                {
                    _fires[index].Play(true);
                }
                else
                {
                    _fires[index].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            ParticleSystem ps = _flames[index];
            if (ps == null)
            {
                return;
            }

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = on ? GlowRate : 0f;
            if (!on)
            {
                return;
            }

            var burst = new ParticleSystem.EmitParams
            {
                startSize = BurstSize,
                startLifetime = 0.35f,
                velocity = Vector3.zero,
                startColor = Color.Lerp(_flameColor, Color.white, 0.35f),
                applyShapeToPosition = true,
            };
            ps.Emit(burst, 1);
            for (int i = 0; i < SparkCount; i++)
            {
                var spark = new ParticleSystem.EmitParams
                {
                    startSize = 0.22f,
                    startLifetime = Random.Range(0.4f, 0.7f),
                    velocity = new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(1.8f, 3f), Random.Range(-0.8f, 0.8f)),
                    startColor = _flameColor,
                    applyShapeToPosition = true,
                };
                ps.Emit(spark, 1);
            }
        }

        private void SetRing(float scale01, float alpha)
        {
            if (_ring == null)
            {
                return;
            }

            _ring.transform.localScale = new Vector3(scale01, 1f, scale01);
            Color color = _ringColor;
            color.a = Mathf.Clamp01(alpha);
            _ring.startColor = color;
            _ring.endColor = color;
        }

        private void SetLight(float amount01)
        {
            if (_light == null)
            {
                return;
            }

            _light.enabled = amount01 > 0f;
            _light.intensity = _baseIntensity * amount01;
        }

        private void DrawRing()
        {
            if (_ring == null)
            {
                return;
            }

            _ring.useWorldSpace = false;
            _ring.loop = true;
            _ring.positionCount = RingSegments;
            _ring.widthMultiplier = RingWidth;
            float radius = _data.AltarRadius;
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / RingSegments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, RingHeight, Mathf.Sin(angle) * radius));
            }
        }
    }
}
