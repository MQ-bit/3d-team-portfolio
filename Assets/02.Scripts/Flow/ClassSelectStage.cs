using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace BoneBreaker
{
    /// <summary>
    /// 3D 직업 선택 무대 (11/23). 감옥 세 칸에 직업 캐릭터가 하나씩 갇혀 있고, 플레이어가 그중 하나를 고른다.
    /// - 시작할 때 각 감옥의 CellPoint에 직업 캐릭터(외형만, CutsceneUtility.SpawnVisual)를 세운다.
    /// - 마우스가 가리키는 감옥에 위 조명이 밝아진다 → Hovered.
    /// - 누르면 Clicked. ClassSelectScreen이 선택을 저장하고 PlaySelect를 부르면, 그 감옥의 봉인석이 깨지며 창살이 열리고
    ///   나머지 감옥 조명은 꺼진다 (게임 속 구출과 같은 연출, Jail.OpenForCutscene).
    /// 무대는 BoneBreaker/Cutscene/Build Class Select Stage 메뉴(ClassSelectStageBuilder)가 만든다. 값은 모두 연출 값이다.
    /// </summary>
    public class ClassSelectStage : MonoBehaviour
    {
        private const float LightFollow = 6f;
        private const float RayDistance = 100f;
        private static readonly Vector3 PickAreaCenter = new(2.6f, 1.4f, 0f);   // 창살 문과 그 앞 (판정 여유값)
        private static readonly Vector3 PickAreaSize = new(2f, 2.8f, 4.6f);

        [Serializable]
        public struct Slot
        {
            public ClassType Class;
            public Jail Jail;
            [Tooltip("이 감옥 안을 비추는 조명")]
            public Light Spot;
        }

        [SerializeField] private ClassPrefabs _classPrefabs;
        internal ClassPrefabs ClassPrefabs => _classPrefabs;   // 직업 설명 판이 메이지 패시브(비전 구체) 데이터를 읽는다
        [SerializeField] private Slot[] _slots = Array.Empty<Slot>();
        [SerializeField] private Camera _camera;
        [Tooltip("감옥을 고를 때 마우스 광선이 맞히는 레이어 (감옥 InteractArea = Interactable)")]
        [SerializeField] private LayerMask _pickMask;

        [Header("조명 세기")]
        [SerializeField] private float _idleIntensity = 2.2f;
        [SerializeField] private float _hoverIntensity = 9f;
        [SerializeField] private float _selectedIntensity = 12f;
        [SerializeField] private float _dimmedIntensity = 0.05f;
        [Tooltip("캐릭터를 감옥 안쪽 자리(CellPoint)에서 창살 쪽으로 당기는 거리 (m)")]
        [SerializeField] private float _heroForward = 1.4f;
        [Tooltip("가리킨 캐릭터가 창살 쪽으로 한 걸음 나오는 거리 (m)")]
        [SerializeField] private float _hoverStep = 0.4f;
        [Tooltip("고른 뒤 다음 씬으로 넘어가기까지 (봉인석이 깨지고 창살이 열리는 것을 보여 준다). 이야기 연출(ClassSelectStory)이 있으면 쓰지 않는다")]
        [SerializeField] private float _selectHoldSeconds = 1.6f;

        private int _hovered = -1;
        private int _selected = -1;
        private bool _dimOthers;
        private Transform[] _heroes = Array.Empty<Transform>();
        private Vector3[] _heroHome = Array.Empty<Vector3>();

        /// <summary>가리키는 직업이 바뀔 때 (없으면 null).</summary>
        public event Action<ClassType?> Hovered;

        /// <summary>감옥을 눌렀을 때.</summary>
        public event Action<ClassType> Clicked;

        /// <summary>감옥 수 (왼쪽부터 순서).</summary>
        public int Count => _slots.Length;

        public float SelectHoldSeconds => _selectHoldSeconds;

        /// <summary>꺼 두면 마우스로 고르지 못한다 (이야기 연출 중).</summary>
        public bool InputEnabled { get; set; } = true;

        public ClassType ClassAt(int index) => _slots[index].Class;

        public Jail JailAt(int index) => _slots[index].Jail;

        /// <summary>감옥에 세운 캐릭터 (없으면 null). 이야기 연출이 고른 뒤 움직인다.</summary>
        public Transform HeroAt(int index) => index >= 0 && index < _heroes.Length ? _heroes[index] : null;

        private void Start()
        {
            if (_camera == null)
            {
                _camera = Camera.main;
            }

            _heroes = new Transform[_slots.Length];
            _heroHome = new Vector3[_slots.Length];
            for (int i = 0; i < _slots.Length; i++)
            {
                Slot slot = _slots[i];
                GameObject prefab = _classPrefabs != null ? _classPrefabs.Get(slot.Class) : null;
                if (prefab != null && slot.Jail != null)
                {
                    GameObject hero = CutsceneUtility.SpawnVisual(prefab, slot.Jail.CellPoint, "Hero_" + slot.Class, false);
                    // 창살 바로 뒤에 세워 얼굴이 보이게 한다 (CellPoint 앞쪽 = 창살 쪽)
                    hero.transform.localPosition += Vector3.forward * _heroForward;
                    _heroes[i] = hero.transform;
                    _heroHome[i] = hero.transform.localPosition;
                }

                if (slot.Spot != null)
                {
                    slot.Spot.intensity = _idleIntensity;
                }

                AddPickArea(slot.Jail);
            }
        }

        // 감옥의 상호작용 트리거는 게임 속처럼 문 앞 봉인석 둘레로 옮겨진다 (Jail, 11/27). 고르기는 감옥 앞 전체를 눌러도 되게
        // 마우스 광선용 트리거를 따로 단다 (감옥 기준: 앞 = +X)
        private void AddPickArea(Jail jail)
        {
            if (jail == null)
            {
                return;
            }

            var area = new GameObject("PickArea") { layer = LayerMask.NameToLayer("Interactable") };
            area.transform.SetParent(jail.transform, false);
            area.transform.localPosition = PickAreaCenter;
            BoxCollider box = area.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = PickAreaSize;
        }

        /// <summary>고른 감옥을 연다. 나머지는 조명을 끈다 (이야기 연출이 없을 때).</summary>
        public void PlaySelect(ClassType classType)
        {
            Choose(classType);
            DimOthers();
            if (_selected >= 0 && _slots[_selected].Jail != null)
            {
                _slots[_selected].Jail.OpenForCutscene();
            }
        }

        /// <summary>고른 감옥 조명만 밝힌다. 나머지는 DimOthers를 부를 때까지 그대로 둔다.</summary>
        public void Choose(ClassType classType)
        {
            _selected = IndexOf(classType);
        }

        public void DimOthers()
        {
            _dimOthers = true;
        }

        private void Update()
        {
            if (_selected < 0)
            {
                if (InputEnabled)
                {
                    UpdatePointer();
                }
                else if (_hovered >= 0)
                {
                    _hovered = -1;
                    Hovered?.Invoke(null);
                }

                UpdateHeroes();
            }

            UpdateLights();
        }

        // 가리킨 캐릭터가 창살 쪽으로 한 걸음 나온다
        private void UpdateHeroes()
        {
            float follow = 1f - Mathf.Exp(-Time.unscaledDeltaTime * LightFollow);
            for (int i = 0; i < _heroes.Length; i++)
            {
                if (_heroes[i] != null)
                {
                    Vector3 target = _heroHome[i] + Vector3.forward * (i == _hovered ? _hoverStep : 0f);
                    _heroes[i].localPosition = Vector3.Lerp(_heroes[i].localPosition, target, follow);
                }
            }
        }

        private void UpdatePointer()
        {
            int pointed = Pick();
            int lit = pointed;
            if (lit != _hovered)
            {
                _hovered = lit;
                Hovered?.Invoke(lit >= 0 ? _slots[lit].Class : (ClassType?)null);
            }

            Mouse mouse = Mouse.current;
            if (pointed >= 0 && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Clicked?.Invoke(_slots[pointed].Class);
            }
        }

        // 마우스 아래 감옥 (감옥 InteractArea 트리거를 맞힌다).
        // UI(확인 판·버튼) 위에서는 감옥을 고르지 않는다: 확인 판 버튼을 누를 때 뒤의 가운데 감옥까지 눌리던 문제
        private int Pick()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || _camera == null)
            {
                return -1;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return -1;
            }

            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, RayDistance, _pickMask, QueryTriggerInteraction.Collide))
            {
                return -1;
            }

            Jail jail = hit.collider.GetComponentInParent<Jail>();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Jail == jail)
                {
                    return i;
                }
            }

            return -1;
        }

        private void UpdateLights()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _slots.Length; i++)
            {
                Light spot = _slots[i].Spot;
                if (spot == null)
                {
                    continue;
                }

                float target = _selected >= 0
                    ? (i == _selected ? _selectedIntensity : _dimOthers ? _dimmedIntensity : _idleIntensity)
                    : (i == _hovered ? _hoverIntensity : _idleIntensity);
                spot.intensity = Mathf.Lerp(spot.intensity, target, dt * LightFollow);
            }
        }

        public int IndexOf(ClassType classType)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Class == classType)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
