# 처음 플레이 조작 안내 (UI_Tutorial)

처음 플레이할 때 한 번만, HUD 위에 조작 키와 화면 구성을 설명하는 팝업을 차례로 띄운다. 따로 화면을 만들지 않고 HUD 캔버스 위에 띄운다.

![안내 시안](Media/TutorialPopupPreview.gif)

## 구성

| 파일 | 역할 |
|---|---|
| `Assets/02.Scripts/UI/UI_Tutorial.cs` | 팝업 표시, 진행, 일시정지, 본 기록 저장 |
| `Assets/02.Scripts/UI/TutorialData.cs` | 단계 목록 SO (제목, 설명, 키, 밝힐 대상, 팝업 위치) |
| `Assets/06.ScriptableObjects/UI/TutorialData.asset` | 실제 안내 내용 12단계 |
| `Assets/03.Prefabs/UI/HUD_Canvas.prefab` | `Tutorial` 자식 오브젝트에 `UI_Tutorial`이 붙어 있다 |

## 동작

- 씬이 열리고 카메라가 플레이어 쪽으로 다 따라온 뒤 연다. 안내 중에는 `TimeControl`로 게임을 멈춘다.
- 단계마다 화면을 어둡게 하고 설명하는 HUD만 밝게 남겨 금색 테두리를 두른다.
- **클릭 또는 Enter**: 다음 단계. **Esc**: 건너뛰기. Space는 회피 키라 쓰지 않는다.
- 끝까지 보거나 건너뛰면 `PlayerPrefs`의 `Tutorial.Seen`에 기록하고, 다음 플레이부터는 나오지 않는다.
- 팝업은 HUD_Canvas 아래 정렬 순서만 올린(90) 하위 캔버스에 코드로 만든다. 경험치 바(15)·부순 뼈(20)보다 위, 결과 화면(100)보다 아래다.

## 내용 고치기

`TutorialData.asset`에서 단계를 고친다. 대상(`Target`)은 아래 중에서 고른다.

| Target | 밝히는 곳 |
|---|---|
| `None` | 없음 (화면 전체를 어둡게 하고 팝업만) |
| `Player` | 조종 중인 캐릭터 |
| `Health` | 체력 바 (`UI_PlayerHealth`) |
| `BoneCounter` | 부순 뼈 숫자 (`BoneCounter`) |
| `ExpBar` | 레벨·경험치 바 (`ExpBarOverlay`) |
| `MiniMap` | 미니맵 (`MinimapView`) |
| `Party` | 동료 칸 (`UI_Party`) |
| `SkillQER` / `SkillDodge` / `SkillMouse` | 스킬 칸 Q·E·R / Space / 좌·우클릭 (`UI_SkillSlot.Slot`) |

대상을 찾지 못하면(예: 미니맵이 없는 씬) 그 단계는 팝업만 가운데에 띄운다.

내용을 크게 바꿔서 이미 본 사람에게도 다시 보여 주려면 `Seen Key`를 새 이름으로 바꾼다.

## 다시 보기 (테스트)

Play 중 Hierarchy에서 `HUD_Canvas/Tutorial`의 `UI_Tutorial` 컴포넌트 메뉴(⋮)에서 **안내 본 기록 지우기**를 누르고 Play를 다시 시작한다.

## 알려진 한계

- HUD_Canvas 프리팹을 쓰는 테스트 씬(Test_PlayerSkill 등)에서도 처음 한 번은 나온다. Esc로 넘기면 된다.
- `PlayerDeviceInput`은 게임이 멈춘 동안에도 키·마우스를 읽는다. 안내를 넘기는 클릭이 멈춘 동안 공격 입력으로 들어가 쌓이는지는 아직 확인하지 못했다. 쌓인다면 멈춘 동안(`TimeControl.IsPaused`) 입력을 비우는 처리를 입력 담당 쪽에 요청한다 (결과 화면도 같은 상황이다).
