using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 선택 씬의 이야기 연출 (11/27, 옛 Opening 씬을 대신한다). 오프닝과 직업 선택이 같은 무대에서 이어진다.
    /// 이야기는 컨셉 기획서 2장: 오래전 던전 깊은 곳에 악당 셋이 각각 따로 봉인되었고, 봉인실을 청소하던 해골 경비병이
    /// 실수로 봉인을 깨뜨려 그중 하나가 깨어난다. 깨어난 악당은 던전 곳곳에 갇힌 동료를 풀어 주며 함께 탈출한다.
    /// 무대(ClassSelectStageBuilder)는 서로 떨어진 봉인실 셋을 어둠 속에 부채꼴로 띄워, 던전 곳곳의 방을 한 화면에 모아 본 것처럼 보인다.
    /// - 도입 (게임을 켜고 처음 올 때만): 검은 화면 자막 → 봉인실을 하나씩 비춘다 (방 사이는 검게 끊는다). 마지막 방 앞을
    ///   청소하러 온 경비병이 지나간다 → 카메라가 세 방이 다 보이는 자리로 물러나고 "누구의 감옥을 청소할까?"가 뜬다.
    ///   재도전(결과 화면 → 직업 선택)에서는 도입 없이 바로 고른다.
    /// - 봉인 풀림 (고른 뒤, ClassSelectScreen이 PlayEscape를 부른다): 경비병이 고른 방에 들어와 봉인석을 닦다가 깨뜨린다 →
    ///   창살이 오르고 악당이 걸어 나오며, 경비병은 놀라 도망친다 → 던전으로.
    /// 마우스 버튼(패드 A)을 누르고 있으면 2배속으로 흐른다 (오프닝·엔딩 CutscenePlayer와 같은 입력, 11/28 송재현).
    /// 11/28: Esc를 누르면 건너뛰기 확인 창(UI_SkipConfirm)을 띄우고 그동안 멈춘다. [확인]이면 검게 가린 뒤 건너뛴다. 자막은 인스펙터에서 고친다. 시간·위치는 모두 연출 값이다.
    /// 위치는 감옥 기준 좌표로 적는다: 앞(창살 쪽, 카메라 쪽) = +X, 옆 = ±Z. 감옥 상자는 ±2.5, 방 바닥은 그 앞 2.5 ~ 6.5.
    /// </summary>
    public class ClassSelectStory : MonoBehaviour
    {
        [Serializable]
        public struct Line
        {
            [TextArea] public string Text;
            public float Start;
            public float Duration;
        }

        private struct Shot
        {
            public int Room;        // 감옥 번호 (왼쪽부터 0·1·2)
            public float Start;
            public float End;
            public Vector3 From;    // 카메라 위치 (감옥 기준)
            public Vector3 To;
            public Vector3 Look;    // 바라보는 곳 (감옥 기준)
        }

        // ── 도입 시간표 (초, 연출 값) ──
        private const float IntroFadeInStart = 2.6f;    // 첫 자막이 검은 화면에 떠 있다가 밝아지기 시작
        private const float IntroFadeIn = 1.2f;
        private const float CutDip = 0.35f;             // 방과 방 사이를 검게 끊는 반 길이
        private const float GuardCrossStart = 10.9f;    // 마지막 방 앞을 경비병이 지나간다
        private const float GuardCrossEnd = 14.0f;
        private const float PullBackStart = 13.4f;      // 세 방이 다 보이는 자리로 물러난다
        private const float IntroCameraEnd = 15.6f;
        private const float IntroSeconds = 16.1f;
        private const float ClearFadeSeconds = 0.3f;
        private const float SkipFadeSeconds = 0.3f;
        private const float SpeedArmDelay = 0.5f;       // 시작 직후 입력은 배속으로 치지 않는다 (직업을 고른 그 클릭이 바로 배속이 되지 않게)
        private const float FastSpeed = 2f;

        private static readonly Shot[] IntroShots =
        {
            new Shot { Room = 0, Start = 0f, End = 6.6f, From = new Vector3(8.6f, 2.4f, -1.4f), To = new Vector3(7.2f, 2.0f, -0.7f), Look = new Vector3(1.2f, 1.25f, 0f) },
            new Shot { Room = 2, Start = 6.6f, End = 10.6f, From = new Vector3(8.2f, 2.0f, -1.6f), To = new Vector3(7.0f, 1.8f, -0.8f), Look = new Vector3(1.2f, 1.25f, 0f) },
            new Shot { Room = 1, Start = 10.6f, End = PullBackStart, From = new Vector3(12.6f, 3.1f, 0.6f), To = new Vector3(11.8f, 2.9f, 0.3f), Look = new Vector3(2.5f, 1.1f, 0f) },
        };

        // ── 봉인 풀림 시간표 (경비병이 칸 앞에 도착한 때부터) ──
        private const float EscapeCameraIn = 1.2f;
        private const float GuardWalkSpeed = 2.0f;      // m/s
        private const float GuardMinWalk = 1.2f;
        private const float WipeSeconds = 1.3f;         // Interact 클립 한 번 (봉인석을 닦는 동작)
        private const float BumpTime = 1.9f;            // 닦다가 봉인석을 건드림
        private const float BreakTime = 2.2f;           // 봉인석이 깨짐
        private const float FlinchTime = 2.35f;
        private const float FleeTime = 3.0f;
        private const float HeroStepTime = 3.1f;
        private const float HeroStepSeconds = 0.8f;
        private const float DimOthersTime = 3.6f;
        private const float PushInStart = 4.0f;
        private const float PushInSeconds = 4.0f;
        private const float EscapeFadeOutStart = 8.4f;
        private const float EscapeEnd = 9.1f;

        // ── 위치 (감옥 기준, 연출 값) ──
        // 경비병 동선 (감옥 기준). 방 양옆은 벽이라 열린 앞쪽으로만 드나든다 (벽을 뚫지 않게)
        // 경비병은 봉인석 뒤(봉인석과 문 사이)에 서서 카메라 쪽을 보며 닦는다 → 카메라에서 봉인석과 경비병 얼굴이 함께 보인다
        private static readonly Vector3 GuardAtCell = JailSeal.StoneLocal + new Vector3(-0.6f, 0f, 0.75f);
        private static readonly Vector3[] GuardEnterPath = { new(8.4f, 0f, 4.4f), new(6.3f, 0f, 1.0f), new(4.1f, 0f, 0.3f), GuardAtCell };   // 오른쪽 앞 어둠 → 방 입구 → 봉인석 뒤
        private static readonly Vector3[] GuardExitPath = { GuardAtCell, new(4.3f, 0f, -0.5f), new(6.3f, 0f, -1.3f), new(9.0f, 0f, -5.0f) }; // 봉인석 뒤 → 방 입구 → 왼쪽 앞 어둠
        private static readonly Vector3[] GuardCrossPath = { new(7.8f, 0f, 5.2f), new(7.8f, 0f, -5.2f) };               // 도입: 방 앞(벽 밖)을 가로질러 지나간다
        private static readonly Vector3 CloseCamera = new(8.9f, 2.4f, 1.3f);
        private static readonly Vector3 CloseLook = new(2.6f, 1.05f, -0.6f);
        private static readonly Vector3 PushCamera = new(7.0f, 1.9f, 0.4f);
        private static readonly Vector3 PushLook = new(2.2f, 1.15f, 0f);
        private const float HeroStepOut = 2.5f;          // 창살이 오른 뒤 걸어 나오는 자리 (CellPoint 앞쪽 거리)
        private const float BumpShake = 0.04f;
        private const float BreakShake = 0.12f;

        private static bool _introSeen;

        [SerializeField] private ClassSelectStage _stage;
        [SerializeField] private ClassSelectScreen _screen;
        [SerializeField] private Camera _camera;

        [Header("해골 경비병")]
        [Tooltip("움직이는 경비병 (위치·방향을 이 코드가 정한다)")]
        [SerializeField] private Transform _guard;
        [Tooltip("경비병 모델의 Animator (동작 클립을 직접 재생한다)")]
        [SerializeField] private Animator _guardAnimator;
        [SerializeField] private AnimationClip _guardWalk;
        [SerializeField] private AnimationClip _guardIdle;
        [Tooltip("봉인석을 닦는 동작")]
        [SerializeField] private AnimationClip _guardWipe;
        [SerializeField] private AnimationClip _guardFlinch;
        [SerializeField] private AnimationClip _guardRun;

        [Header("자막")]
        [SerializeField]
        private Line[] _introLines =
        {
            new Line { Text = "오래전, 악당 셋이 던전 깊은 곳에 각각 따로 봉인되었다.", Start = 0.5f, Duration = 5.6f },
            new Line { Text = "서로 멀리 떨어진 봉인실을,\n해골 군단은 긴 세월 동안 지켜 왔다.", Start = 6.9f, Duration = 3.5f },
            new Line { Text = "그리고 오늘, 해골 경비병 하나가\n봉인실 청소를 맡았다.", Start = 10.9f, Duration = 4.2f },
        };
        [Tooltip("봉인 풀림 자막. Start는 경비병이 칸 앞에 도착한 때부터 센다")]
        [SerializeField]
        private Line[] _escapeLines =
        {
            new Line { Text = "그 순간, 경비병이 실수로 봉인을 깨뜨렸다.", Start = 2.1f, Duration = 2.6f },
            new Line { Text = "봉인에서 풀려난 악당 하나.\n던전 곳곳에 갇힌 나머지 둘을 찾아 풀어 주고, 함께 이곳을 빠져나가라.", Start = 4.9f, Duration = 3.6f },
        };

        private Image _black;
        private Text _caption;
        private CanvasGroup _captionGroup;
        private Transform _cameraRig;
        private PlayableGraph _guardGraph;
        private float _shake;
        private bool _escaping;
        private bool _skip;
        private float _speedArmedAt;
        private float _speed = 1f;

        /// <summary>도입이 끝나 고를 수 있는지.</summary>
        public bool Ready { get; private set; }

        /// <summary>
        /// 다음에 직업 선택에 오면 도입을 다시 보여 준다. 타이틀에서 [시작]을 누를 때 부른다 (11/29 송재현: 시연 중 새로 앉은 사람도
        /// 이야기를 처음부터 보게). 결과 화면의 다시 하기·재선택은 같은 사람이라 도입 없이 바로 고른다.
        /// </summary>
        public static void ReplayIntro()
        {
            _introSeen = false;
        }

        // 플레이 모드에 들어갈 때마다 다시 처음부터 도입을 보여 준다 (도메인 다시 불러오기를 끈 설정)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _introSeen = false;
        }

        private void Awake()
        {
            if (_camera == null)
            {
                _camera = Camera.main;
            }

            BuildCaptionCanvas();
            WrapCamera();
            SoundEventBridge.SetSceneMusic(SoundId.BGM_ClassSelect);
        }

        private void Start()
        {
            if (_introSeen || _camera == null)
            {
                FinishIntro();
                return;
            }

            _introSeen = true;
            StartCoroutine(PlayIntro());
        }

        private void OnDestroy()
        {
            SoundEventBridge.ClearSceneMusic(SoundId.BGM_ClassSelect);
            StopGuard();
        }

        private void Update()
        {
            // 연출 중에만, 누르고 있는 동안 2배속. 경비병 애니메이션 그래프도 같은 배속으로 돈다
            bool playing = (!Ready || _escaping) && !_skip;
            if (playing && UI_SkipConfirm.Poll())
            {
                _skip = true;   // 확인 창에서 [확인]: 도는 연출이 검게 가린 뒤 건너뛴다
            }

            // 확인 창이 떠 있는 동안은 멈춘다
            _speed = playing && UI_SkipConfirm.IsOpen ? 0f
                : playing && Time.unscaledTime >= _speedArmedAt && CutscenePlayer.AnyHeld() && !UI_SkipConfirm.JustClosed ? FastSpeed : 1f;
            UI_SpeedBadge.Report(_speed > 1f);   // 배속 중 표시 (11/28 송재현)
            if (_guardGraph.IsValid() && _guardGraph.GetRootPlayableCount() > 0)
            {
                _guardGraph.GetRootPlayable(0).SetSpeed(_speed);
            }
        }

        private void LateUpdate()
        {
            if (_cameraRig == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _shake *= Mathf.Exp(-dt * 2.8f);
            float t = Time.unscaledTime * 22f;
            float x = Mathf.PerlinNoise(t, 0.3f) * 2f - 1f;
            float y = Mathf.PerlinNoise(0.7f, t) * 2f - 1f;
            _camera.transform.localPosition = new Vector3(x, y, 0f) * _shake;
            _camera.transform.localRotation = Quaternion.Euler(0f, 0f, x * _shake * 6f);
        }

        private Transform Room(int index)
        {
            Jail jail = index >= 0 && index < _stage.Count ? _stage.JailAt(index) : null;
            return jail != null ? jail.transform : transform;
        }

        // ──────────────────────────────── 도입

        private IEnumerator PlayIntro()
        {
            Ready = false;
            _speedArmedAt = Time.unscaledTime + SpeedArmDelay;
            _stage.InputEnabled = false;
            _screen.SetOverlayVisible(false, true);
            _black.color = Color.black;
            var selectPose = new Pose(_cameraRig.position, _cameraRig.rotation);
            Transform crossRoom = Room(IntroShots[^1].Room);
            bool guardOn = false;
            float time = 0f;
            while (time < IntroSeconds)
            {
                if (_skip)
                {
                    yield return SkipFade();
                    if (guardOn)
                    {
                        HideGuard();
                    }

                    break;
                }

                time += Time.unscaledDeltaTime * _speed;

                // 검은 화면 → 밝아짐, 방과 방 사이는 잠깐 검게 끊는다
                float black = 1f - Mathf.Clamp01((time - IntroFadeInStart) / IntroFadeIn);
                for (int i = 1; i < IntroShots.Length; i++)
                {
                    black = Mathf.Max(black, 1f - Mathf.Clamp01(Mathf.Abs(time - IntroShots[i].Start) / CutDip));
                }

                _black.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, black));
                UpdateCaption(_introLines, time);
                _cameraRig.SetPositionAndRotation(IntroCameraAt(time, selectPose, out Quaternion rotation), rotation);

                // 마지막 방 앞을 경비병이 지나가며 봉인실을 힐끗 본다 (오른쪽 → 왼쪽)
                if (_guard != null && time >= GuardCrossStart && time < GuardCrossEnd)
                {
                    if (!guardOn)
                    {
                        guardOn = true;
                        _guard.gameObject.SetActive(true);
                        PlayGuard(_guardWalk);
                    }

                    float walk = Mathf.InverseLerp(GuardCrossStart, GuardCrossEnd, time);
                    Vector3 position = Along(crossRoom, GuardCrossPath, walk, out Vector3 heading);
                    float glance = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.35f, 0.65f, walk)) * Mathf.PI) * 70f;
                    _guard.SetPositionAndRotation(position, Quaternion.LookRotation(heading) * Quaternion.Euler(0f, glance, 0f));
                }
                else if (guardOn && time >= GuardCrossEnd)
                {
                    guardOn = false;
                    HideGuard();
                }

                yield return null;
            }

            _cameraRig.SetPositionAndRotation(selectPose.position, selectPose.rotation);
            FinishIntro();
            float clear = 0f;
            while (clear < 1f && _black.color.a > 0f)
            {
                clear += Time.unscaledDeltaTime / ClearFadeSeconds;
                _black.color = new Color(0f, 0f, 0f, Mathf.Min(_black.color.a, 1f - clear));
                yield return null;
            }
        }

        // 고를 수 있는 상태: 글자를 띄운다. 경비병은 고른 방에 들어올 때까지 숨긴다
        private void FinishIntro()
        {
            _skip = false;
            Ready = true;
            _stage.InputEnabled = true;
            _screen.SetOverlayVisible(true, false);
            SetCaption(null, 0f);
            _black.color = Color.clear;
            HideGuard();
        }

        private Vector3 IntroCameraAt(float time, Pose selectPose, out Quaternion rotation)
        {
            Shot last = IntroShots[^1];
            for (int i = 0; i < IntroShots.Length; i++)
            {
                Shot shot = IntroShots[i];
                if (time < shot.End || (i == IntroShots.Length - 1 && time < PullBackStart))
                {
                    Transform room = Room(shot.Room);
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(shot.Start, shot.End, time));
                    Vector3 position = room.TransformPoint(Vector3.Lerp(shot.From, shot.To, t));
                    rotation = Quaternion.LookRotation(room.TransformPoint(shot.Look) - position);
                    return position;
                }
            }

            // 마지막 방에서 세 방이 다 보이는 자리(씬에 둔 카메라 위치)로 물러난다
            Transform lastRoom = Room(last.Room);
            Vector3 fromPosition = lastRoom.TransformPoint(last.To);
            var fromRotation = Quaternion.LookRotation(lastRoom.TransformPoint(last.Look) - fromPosition);
            float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PullBackStart, IntroCameraEnd, time));
            rotation = Quaternion.Slerp(fromRotation, selectPose.rotation, back);
            return Vector3.Lerp(fromPosition, selectPose.position, back);
        }

        private void HideGuard()
        {
            StopGuard();
            if (_guard != null)
            {
                _guard.gameObject.SetActive(false);
            }
        }

        private void PlayGuard(AnimationClip clip)
        {
            if (_guardAnimator == null || clip == null)
            {
                return;
            }

            StopGuard();
            AnimationPlayableUtilities.PlayClip(_guardAnimator, clip, out _guardGraph);
            _guardGraph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
        }

        private void StopGuard()
        {
            if (_guardGraph.IsValid())
            {
                _guardGraph.Destroy();
            }
        }

        // ──────────────────────────────── 봉인 풀림

        /// <summary>경비병이 고른 방에 들어와 봉인석을 실수로 깨뜨리고, 악당이 걸어 나온다. 끝나면 돌아온다.</summary>
        public IEnumerator PlayEscape(ClassType classType)
        {
            _escaping = true;
            _skip = false;
            _speedArmedAt = Time.unscaledTime + SpeedArmDelay;
            _stage.InputEnabled = false;
            _screen.SetOverlayVisible(false, false);
            int chosen = _stage.IndexOf(classType);
            _stage.Choose(classType);

            Jail jail = chosen >= 0 ? _stage.JailAt(chosen) : null;
            Transform room = Room(chosen);
            var wide = new Pose(_cameraRig.position, _cameraRig.rotation);
            Vector3 closePosition = room.TransformPoint(CloseCamera);
            var closeRotation = Quaternion.LookRotation(room.TransformPoint(CloseLook) - closePosition);
            Vector3 pushPosition = room.TransformPoint(PushCamera);
            var pushRotation = Quaternion.LookRotation(room.TransformPoint(PushLook) - pushPosition);

            Transform hero = chosen >= 0 ? _stage.HeroAt(chosen) : null;
            Vector3 heroFrom = hero != null ? hero.localPosition : Vector3.zero;
            float walkSeconds = Mathf.Max(GuardMinWalk, PathLength(GuardEnterPath) / GuardWalkSpeed);
            float fleeSeconds = PathLength(GuardExitPath) / (GuardWalkSpeed * 2.2f);
            if (_guard != null)
            {
                _guard.gameObject.SetActive(true);
                Vector3 start = Along(room, GuardEnterPath, 0f, out Vector3 heading);
                _guard.SetPositionAndRotation(start, Quaternion.LookRotation(heading));
            }

            PlayGuard(_guardWalk);
            int stage = 0;   // 0 걷기, 1 닦기, 2 두 번째 닦기, 3 건드림, 4 깨짐, 5 움찔, 6 도망, 7 다른 방 어두움
            float heroStepAt = -1f;   // 악당이 걸어 나오기 시작한 때 (경비병 도착 기준, 창살이 열린 뒤)
            float time = 0f;
            float end = walkSeconds + EscapeEnd;
            while (time < end)
            {
                if (_skip)
                {
                    yield return SkipFade();
                    yield break;
                }

                time += Time.unscaledDeltaTime * _speed;
                float local = time - walkSeconds;   // 경비병이 칸 앞에 도착한 뒤 흐른 시간

                // 카메라: 고른 방으로 다가가고, 악당이 나온 뒤 천천히 밀고 들어간다
                float inT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / EscapeCameraIn));
                float pushT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((local - PushInStart) / PushInSeconds));
                var position = Vector3.Lerp(Vector3.Lerp(wide.position, closePosition, inT), pushPosition, pushT);
                var rotation = Quaternion.Slerp(Quaternion.Slerp(wide.rotation, closeRotation, inT), pushRotation, pushT);
                _cameraRig.SetPositionAndRotation(position, rotation);

                UpdateEscapeGuard(time, local, walkSeconds, fleeSeconds, room, ref stage, jail);

                // 창살이 지나갈 만큼 오른 뒤에 악당이 걸어 나온다 (11/29: 시간표만 보면 창살이 오르기 전에 나왔다.
                // 창살은 실제 시간으로 오르고 이 연출은 2배속이 되므로 감옥의 길 열림을 기다린다)
                if (heroStepAt < 0f && local >= HeroStepTime && (jail == null || jail.IsPathOpen))
                {
                    heroStepAt = local;
                }

                if (hero != null && heroStepAt >= 0f)
                {
                    float step = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((local - heroStepAt) / HeroStepSeconds));
                    hero.localPosition = Vector3.Lerp(heroFrom, new Vector3(heroFrom.x, heroFrom.y, HeroStepOut), step);
                }

                if (stage == 6 && local >= DimOthersTime)
                {
                    stage = 7;
                    _stage.DimOthers();
                }

                UpdateCaption(_escapeLines, local);
                float fadeOut = Mathf.InverseLerp(EscapeFadeOutStart, EscapeEnd, local);
                _black.color = new Color(0f, 0f, 0f, fadeOut);
                yield return null;
            }
        }

        private void UpdateEscapeGuard(float time, float local, float walkSeconds, float fleeSeconds, Transform room, ref int stage, Jail jail)
        {
            if (_guard == null)
            {
                return;
            }

            if (local < 0f)
            {
                // 오른쪽 앞 어둠에서 방 입구로 들어와 창살 앞으로 걸어간다
                Vector3 position = Along(room, GuardEnterPath, Mathf.Clamp01(time / walkSeconds), out Vector3 heading);
                _guard.SetPositionAndRotation(position, Quaternion.Slerp(_guard.rotation, Quaternion.LookRotation(heading), Time.unscaledDeltaTime * _speed * 8f));
                return;
            }

            if (local < FleeTime)
            {
                // 봉인석을 보고 닦는다
                Vector3 toStone = room.TransformPoint(JailSeal.StoneLocal) - _guard.position;
                toStone.y = 0f;
                var faceCell = Quaternion.LookRotation(toStone);
                _guard.rotation = Quaternion.Slerp(_guard.rotation, faceCell, Time.unscaledDeltaTime * _speed * 8f);
            }

            if (stage == 0)
            {
                stage = 1;
                PlayGuard(_guardWipe);
            }

            if (stage == 1 && local >= WipeSeconds)
            {
                stage = 2;
                PlayGuard(_guardWipe);
            }

            if (stage == 2 && local >= BumpTime)
            {
                stage = 3;
                _shake = Mathf.Max(_shake, BumpShake);
            }

            if (stage == 3 && local >= BreakTime)
            {
                stage = 4;
                _shake = Mathf.Max(_shake, BreakShake);
                if (jail != null)
                {
                    jail.OpenForCutscene();   // 봉인이 풀리고 창살이 오른다
                }
            }

            if (stage == 4 && local >= FlinchTime)
            {
                stage = 5;
                PlayGuard(_guardFlinch);
            }

            if (stage == 5 && local >= FleeTime)
            {
                stage = 6;
                PlayGuard(_guardRun);
            }

            if (local >= FleeTime)
            {
                // 놀라 방 입구로 뛰쳐나가 왼쪽 앞 어둠으로 도망친다
                float flee = Mathf.Clamp01((local - FleeTime) / fleeSeconds);
                Vector3 position = Along(room, GuardExitPath, flee, out Vector3 heading);
                _guard.SetPositionAndRotation(position, Quaternion.Slerp(_guard.rotation, Quaternion.LookRotation(heading), Time.unscaledDeltaTime * _speed * 10f));
                if (flee >= 1f && _guard.gameObject.activeSelf)
                {
                    HideGuard();
                }
            }
        }

        // 꺾인 길(감옥 기준 점들)을 길이 비율 t(0~1)만큼 간 자리 (월드)와 그 구간의 진행 방향. 모퉁이 앞에서 미리 돌기 시작한다
        private static Vector3 Along(Transform room, Vector3[] path, float t, out Vector3 heading)
        {
            float target = Mathf.Clamp01(t) * PathLength(path);
            for (int i = 0; i < path.Length - 1; i++)
            {
                float segment = Vector3.Distance(path[i], path[i + 1]);
                if (target <= segment || i == path.Length - 2)
                {
                    float k = segment > 0f ? Mathf.Clamp01(target / segment) : 1f;
                    Vector3 dir = (path[i + 1] - path[i]).normalized;
                    if (i < path.Length - 2 && k > 0.7f)
                    {
                        dir = Vector3.Slerp(dir, (path[i + 2] - path[i + 1]).normalized, (k - 0.7f) / 0.3f * 0.5f);
                    }

                    heading = room.TransformDirection(dir);
                    heading.y = 0f;
                    if (heading.sqrMagnitude < 1e-4f)
                    {
                        heading = room.forward;
                    }

                    return room.TransformPoint(Vector3.Lerp(path[i], path[i + 1], k));
                }

                target -= segment;
            }

            heading = room.forward;
            return room.TransformPoint(path[^1]);
        }

        private static float PathLength(Vector3[] path)
        {
            float length = 0f;
            for (int i = 0; i < path.Length - 1; i++)
            {
                length += Vector3.Distance(path[i], path[i + 1]);
            }

            return length;
        }

        // ──────────────────────────────── 화면

        // 건너뛸 때 검게 가린다
        private IEnumerator SkipFade()
        {
            float start = _black.color.a;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / SkipFadeSeconds;
                _black.color = new Color(0f, 0f, 0f, Mathf.Lerp(start, 1f, t));
                yield return null;
            }
        }

        private void UpdateCaption(Line[] lines, float time)
        {
            foreach (Line line in lines)
            {
                float local = time - line.Start;
                if (local >= 0f && local <= line.Duration)
                {
                    // 0.6초 동안 떠오르고 0.6초 동안 사라진다
                    float alpha = Mathf.Min(Mathf.Clamp01(local / 0.6f), Mathf.Clamp01((line.Duration - local) / 0.6f));
                    SetCaption(line.Text, alpha);
                    return;
                }
            }

            SetCaption(null, 0f);
        }

        private void SetCaption(string text, float alpha)
        {
            if (_caption == null)
            {
                return;
            }

            if (text != null)
            {
                _caption.text = text;
            }

            _captionGroup.alpha = alpha;
        }

        // 자막·검은 화면은 직업 선택 글자보다 위에 그리는 따로 된 캔버스에 만든다
        private void BuildCaptionCanvas()
        {
            Canvas canvas = UIKit.CreateCanvas("StoryCanvas", transform, 50, out CanvasGroup group);
            group.blocksRaycasts = false;
            group.interactable = false;
            var root = (RectTransform)canvas.transform;

            _black = UIKit.CreateImage("Black", root, null, Color.clear);
            UIKit.Stretch(_black.rectTransform);

            Image band = UIKit.CreateShadeBand("CaptionShade", root, false, 230f);
            _captionGroup = band.gameObject.AddComponent<CanvasGroup>();
            _captionGroup.alpha = 0f;

            UIThemeData theme = UIKit.Theme;
            _caption = UIKit.CreateText("Caption", band.rectTransform, string.Empty, theme.HeadingSize - 6, theme.Text);
            _caption.lineSpacing = 1.25f;
            _caption.gameObject.AddComponent<Outline>().effectColor = theme.TitleOutline;
            UIKit.Place(_caption.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1600f, 160f));
        }

        // 카메라 흔들림을 위해 카메라를 빈 부모(리그) 아래로 넣는다. 연출은 리그를 움직이고, 흔들림은 카메라 자신이 받는다
        private void WrapCamera()
        {
            if (_camera == null)
            {
                return;
            }

            Transform cameraTransform = _camera.transform;
            _cameraRig = new GameObject("CameraRig").transform;
            _cameraRig.SetPositionAndRotation(cameraTransform.position, cameraTransform.rotation);
            _cameraRig.SetParent(cameraTransform.parent, true);
            cameraTransform.SetParent(_cameraRig, true);
            cameraTransform.localPosition = Vector3.zero;
            cameraTransform.localRotation = Quaternion.identity;
        }
    }
}
