using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 상태 효과 연출의 연결점. StatusReceiver가 Awake에서 스스로 붙인다 (프리팹에 미리 둘 필요 없음).
    /// 수신기의 효과 목록이 바뀌면(EffectsChanged) 그 프레임 끝에 한 번 다시 읽어, StatusDef마다 유지 연출 하나를 켜고 끈다.
    /// - 같은 StatusDef가 여러 출처에서 걸려 있어도 연출은 하나이고, 세기는 가장 센 값을 쓴다.
    /// - StatusDef 없이 종류만으로 건 상태는 StatusVfxLibrary의 종류별 기본 연출을 쓴다. 같은 종류를 StatusDef로 건 효과가 있으면 기본 연출은 숨긴다.
    /// - 한 프레임 안에서 풀렸다 다시 걸리면(회피 중 → 회피 뒤처럼 단계가 바뀌는 효과) 연출을 끊지 않는다.
    /// - 사망하면 유지 연출이 사그라들고 풀림 연출은 띄우지 않는다. 비활성화(풀 반환·조종 전환)되면 바로 지운다.
    /// 판정·수치는 건드리지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StatusVfxPresenter : MonoBehaviour
    {
        // 일반 파티클 유지 연출이 방출을 멈춘 뒤 지우기까지, 한 번 띄우는 연출을 지우기까지 (연출 파라미터)
        private const float PlainFadeSeconds = 1.5f;
        private const float OneShotLifetime = 3f;
        // 콜라이더가 없을 때 쓰는 몸 높이 (m, 연출 파라미터)
        private const float FallbackHeight = 1.7f;

        private sealed class Shown
        {
            public GameObject Instance;
            public IStatusVfx Vfx;
            public float Intensity;
        }

        private readonly Dictionary<StatusDef, Shown> _shown = new Dictionary<StatusDef, Shown>();
        private readonly Dictionary<StatusDef, float> _wanted = new Dictionary<StatusDef, float>();
        private readonly List<StatusEffect> _effects = new List<StatusEffect>();
        private readonly List<StatusDef> _ended = new List<StatusDef>();
        private readonly List<Collider> _colliders = new List<Collider>();

        private StatusReceiver _receiver;
        private IHealth _health;
        private bool _isDirty;

        private void Awake()
        {
            _receiver = GetComponent<StatusReceiver>();
            _health = GetComponent<IHealth>();
        }

        private void OnEnable()
        {
            if (_receiver != null)
                _receiver.EffectsChanged += MarkDirty;
            _isDirty = true;
        }

        private void OnDisable()
        {
            if (_receiver != null)
                _receiver.EffectsChanged -= MarkDirty;
            HideAll();
        }

        private void LateUpdate()
        {
            if (!_isDirty)
                return;

            _isDirty = false;
            Sync();
        }

        private void MarkDirty()
        {
            _isDirty = true;
        }

        private void Sync()
        {
            _wanted.Clear();
            if (_receiver != null)
                _receiver.CopyActive(_effects);
            else
                _effects.Clear();

            // StatusDef로 건 효과를 먼저 모은다. 그 종류는 기본 연출을 숨긴다
            int coveredTypes = 0;
            foreach (StatusEffect effect in _effects)
            {
                if (effect.Def == null)
                    continue;
                if (effect.Def.HasType)
                    coveredTypes |= 1 << (int)effect.Def.Type;
                Want(effect.Def, effect.Intensity);
            }

            StatusVfxLibrary library = StatusVfxLibrary.Instance;
            if (library != null)
            {
                foreach (StatusEffect effect in _effects)
                {
                    if (effect.Def != null || (coveredTypes & (1 << (int)effect.Type)) != 0)
                        continue;
                    StatusDef fallback = library.GetDefault(effect.Type);
                    if (fallback != null)
                        Want(fallback, effect.Intensity);
                }
            }

            _ended.Clear();
            foreach (StatusDef def in _shown.Keys)
            {
                if (!_wanted.ContainsKey(def))
                    _ended.Add(def);
            }

            bool isAlive = _health == null || _health.IsAlive;
            foreach (StatusDef def in _ended)
            {
                End(def, _shown[def], false, isAlive);
                _shown.Remove(def);
            }

            foreach (KeyValuePair<StatusDef, float> pair in _wanted)
            {
                if (!_shown.TryGetValue(pair.Key, out Shown shown))
                {
                    _shown[pair.Key] = Begin(pair.Key, pair.Value);
                }
                else if (!Mathf.Approximately(shown.Intensity, pair.Value))
                {
                    shown.Intensity = pair.Value;
                    if (shown.Vfx != null && shown.Instance != null)
                        shown.Vfx.SetIntensity(pair.Value);
                }
            }
        }

        private void Want(StatusDef def, float intensity)
        {
            _wanted[def] = _wanted.TryGetValue(def, out float current) ? Mathf.Max(current, intensity) : intensity;
        }

        private Shown Begin(StatusDef def, float intensity)
        {
            var shown = new Shown { Intensity = intensity };
            Color tint = GetTint(def);
            SpawnOneShot(def.ApplyVfx, def.Anchor, tint);
            if (def.LoopVfx == null)
                return shown;

            GameObject instance = Instantiate(def.LoopVfx);
            instance.name = $"{def.LoopVfx.name} ({name})";
            shown.Instance = instance;
            if (instance.TryGetComponent(out IStatusVfx vfx))
            {
                shown.Vfx = vfx;
                vfx.Begin(new StatusVfxContext(transform, tint, intensity));
                return shown;
            }

            // 일반 파티클: 자리에 맞춰 캐릭터의 자식으로 붙인다. 프리팹 루트의 위치는 그 자리에서 띄우는 높이로 본다
            instance.transform.SetPositionAndRotation(GetAnchorPoint(def.Anchor) + def.LoopVfx.transform.localPosition, Quaternion.identity);
            instance.transform.SetParent(transform, true);
            Tint(instance, tint);
            return shown;
        }

        private void End(StatusDef def, Shown shown, bool immediate, bool playRemove)
        {
            if (playRemove)
                SpawnOneShot(def.RemoveVfx, def.Anchor, GetTint(def));

            if (shown.Instance == null)
                return;

            if (shown.Vfx != null)
            {
                shown.Vfx.End(immediate);
                return;
            }

            if (immediate)
            {
                Destroy(shown.Instance);
                return;
            }

            foreach (ParticleSystem system in shown.Instance.GetComponentsInChildren<ParticleSystem>())
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            Destroy(shown.Instance, PlainFadeSeconds);
        }

        private void HideAll()
        {
            foreach (KeyValuePair<StatusDef, Shown> pair in _shown)
            {
                End(pair.Key, pair.Value, true, false);
            }

            _shown.Clear();
        }

        private void SpawnOneShot(GameObject prefab, StatusVfxAnchor anchor, Color tint)
        {
            if (prefab == null)
                return;

            GameObject instance = Instantiate(prefab, GetAnchorPoint(anchor) + prefab.transform.localPosition, Quaternion.identity);
            Tint(instance, tint);
            Destroy(instance, OneShotLifetime);
        }

        private Color GetTint(StatusDef def)
        {
            return def.TintWithOwnerColor && TryGetComponent(out IStatusVfxTint tint) ? tint.Color : Color.white;
        }

        /// <summary>몸의 발밑·중심·머리 위치. 켜진 일반 콜라이더를 합친 크기로 잡는다.</summary>
        private Vector3 GetAnchorPoint(StatusVfxAnchor anchor)
        {
            Vector3 feet = transform.position;
            if (anchor == StatusVfxAnchor.Feet)
                return feet;

            GetComponentsInChildren(false, _colliders);
            bool isFound = false;
            var bounds = new Bounds(feet, Vector3.zero);
            foreach (Collider body in _colliders)
            {
                if (body.isTrigger || !body.enabled)
                    continue;
                if (!isFound)
                    bounds = body.bounds;
                else
                    bounds.Encapsulate(body.bounds);
                isFound = true;
            }

            _colliders.Clear();
            if (!isFound)
                return feet + Vector3.up * (anchor == StatusVfxAnchor.Head ? FallbackHeight : FallbackHeight * 0.5f);

            return anchor == StatusVfxAnchor.Head ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) : bounds.center;
        }

        /// <summary>모든 파티클의 시작 색에 tint를 곱한다 (흰색 프리팹을 직업 색으로 물들인다).</summary>
        public static void Tint(GameObject instance, Color tint)
        {
            if (tint == Color.white)
                return;

            foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = system.main;
                ParticleSystem.MinMaxGradient start = main.startColor;
                start.color *= tint;
                start.colorMin *= tint;
                start.colorMax *= tint;
                main.startColor = start;
            }
        }
    }
}
