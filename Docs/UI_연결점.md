# UI 연결점 안내

플레이어 쪽이 만들어 둔, UI가 읽는 값과 이벤트다. UI는 **읽기만** 한다. 화면 모양·배치·연출·화면 좌표 계산은 UI 담당 몫이다.

| UI | 읽을 곳 |
|---|---|
| 상호작용 안내 (F 키 표시와 진행 게이지) | `PlayerInteraction` |
| 구출 아이콘과 화면 밖 방향 표시 | `RescueTargets` |
| 연타 안내 UI (화면 가운데 키 표시와 게이지) | `PlayerGrabEscape` |

## 공통

- **조종 중인 캐릭터**는 `PartyControl.Controlled`로 얻고, 바뀌면(Tab) `PartyControl.ControlledChanged` 이벤트가 온다. 이벤트로 다시 연결하면 폴링이 필요 없다.
- 시간은 `Time.unscaledDeltaTime`을 쓴다. 슬로모션 중에도 같은 속도로 보인다.
- 숨기는 조건은 아래 값이 비는 것으로 알 수 있다. 별도로 죽음·넘어짐을 검사하지 않아도 된다.
- 키 글자는 UI가 고정으로 쓴다: 상호작용 `F`, 연타 `Space` (키 재할당 기능이 없다).

## 1. 상호작용 안내

조종 캐릭터의 `PlayerInteraction`을 읽는다. 매 프레임 읽으면 된다.

| 값 | 의미 |
|---|---|
| `CurrentTarget` | 지금 F를 누르면 상호작용할 대상. **null이면 안내를 숨긴다** |
| `Prompt` | 안내 문구 ("구출", "일으키기" 등). 대상이 바뀌면 문구도 바뀐다 |
| `HoldSeconds` | 길게 눌러야 하는 시간. 0이면 한 번 누르기 |
| `HoldProgress` | 길게 누르는 진행도 0~1. 누르기 시작하면 오르고, 떼면 0 |
| `TargetTransform` | 대상 위치. 머리 위에 띄울 때 쓴다 (위쪽 높이는 UI가 더한다) |

```csharp
PlayerInteraction interaction = PartyControl.Controlled.GetComponent<PlayerInteraction>();
bool show = interaction.CurrentTarget != null;
if (show)
{
    label.text = interaction.Prompt;
    gauge.gameObject.SetActive(interaction.HoldSeconds > 0f && interaction.HoldProgress > 0f);
    gauge.fillAmount = interaction.HoldProgress;
    // 위치: interaction.TargetTransform.position
}
```

- 죽음·넘어짐·붙잡힘·AI 조종 중에는 `CurrentTarget`이 null이다.
- 길게 누르는 대상: 막힌 벽(`GimmickWall`, `CombatRules`의 `_wallHoldSeconds` 3초). 탈출구 레버는 `GimmickData`의 `_escapeLeverHoldSeconds`가 0이라 지금은 한 번 누르기다.
- 구현: `UI/UI_InteractionPrompt` (스스로 생기는 화면 덮개 캔버스. 대상의 Interactable 트리거 위에 [F] 키·문구·링 게이지를 띄운다).

## 2. 구출 아이콘과 화면 밖 방향

`RescueTargets`는 "지금 구출이 필요한 곳"의 목록이다.

| 값 | 의미 |
|---|---|
| `RescueTargets.All` | 구출이 필요한 곳들 (`IReadOnlyList<RescueTarget>`) |
| `RescueTargets.Changed` | 목록 구성이 바뀔 때 한 번 (생김, 사라짐, 종류 변경). 바뀐 뒤 최대 0.1초 안에 온다 |
| `RescueTarget.Anchor` | 아이콘 기준 위치(`Transform`). 머리 위 높이는 UI가 더한다 |
| `RescueTarget.Kind` | `Grabbed`: 적에게 붙잡힌 동료, `Jailed`: 감옥에 갇힌 동료 |
| `RescueTarget.Member` | 붙잡힌 동료의 오브젝트. 감옥은 아직 파티원이 아니라 null |

```csharp
void OnEnable()  { RescueTargets.Changed += Refresh; Refresh(); }
void OnDisable() { RescueTargets.Changed -= Refresh; }

void Refresh()
{
    foreach (RescueTarget target in RescueTargets.All)
    {
        // 종류에 따라 아이콘을 나눈다: target.Kind
        // 위치: target.Anchor.position + Vector3.up * 머리 높이
    }
}
// 화면 좌표와 화면 밖 방향은 Update에서 Camera.WorldToScreenPoint로 계산한다.
```

- 조종 중인 캐릭터와 죽은 동료는 들어가지 않는다. 감옥이 열리면(구출되면) 목록에서 빠진다.
- **넘어진 동료는 넣지 않는다.** Brute 돌진 넘어짐은 2초 뒤 저절로 일어나고 구출 지점도 없다.
- 감옥 목록은 1초마다 씬을 다시 훑어 갱신한다(감옥이 몇 개 안 된다). 새로 생긴 감옥은 최대 1초 뒤 반영된다.
- 한계: 감옥이 멀리 있거나 시야 밖이어도 목록에는 들어 있다. 몇 개를 어떻게 보여 줄지는 UI가 정한다.

## 3. 연타 안내

붙잡힌 캐릭터가 조종 중이면 Space를 연타해 스스로 풀린다(필요한 횟수는 지금 10). 조종 캐릭터의 `PlayerGrabEscape`를 읽는다.

| 값 | 의미 |
|---|---|
| `IsActive` | 지금 연타해야 하는 상태인가. **true일 때만 UI를 켠다** |
| `Count` | 누른 횟수 |
| `RequiredCount` | 필요한 횟수 |
| `Progress` | `Count / RequiredCount` (0~1) |
| `ActiveChanged(bool)` | 연타해야 하는 상태가 되거나 끝날 때 |
| `Changed(count, required)` | 누를 때마다, 그리고 0으로 돌아갈 때 (게이지와 누름 반응 연출용) |

```csharp
PlayerGrabEscape escape = PartyControl.Controlled.GetComponent<PlayerGrabEscape>();
escape.ActiveChanged += active => root.SetActive(active);
escape.Changed += (count, required) => gauge.fillAmount = (float)count / required;
```

- 조종 중이 아닌 동료가 붙잡힌 경우, 이 캐릭터는 `IsActive`가 false다(동료는 F 구출로 풀린다).
- 풀리면 `Changed(0, 필요횟수)`가 오고 `ActiveChanged(false)`가 온다.
- 캐릭터가 바뀌면(Tab) 이벤트를 새 조종 캐릭터에 다시 연결해야 한다.

## 직접 확인하는 법

`Assets/01.Scenes/Test_PlayerReaction.unity`를 열고 Play한다.

- `B`: 조종 중인 캐릭터를 붙잡힘 상태로 만든다. Space를 연타하면 횟수가 오르고 화면에 `Space 연타 n/10`이 나온다.
- Tab으로 다른 캐릭터로 바꾼 뒤 `B`를 누르면(또는 동료를 붙잡히게 하면) 화면의 "구출 대상" 줄에 올라온다.
- "상호작용" 줄은 가까이 있는 상호작용 대상의 문구·위치·진행도를 보여 준다.
- 화면의 이 줄들은 위 값들을 그대로 찍는 것이다. UI가 읽는 값이 이 줄과 같으면 연결이 맞다.

## 아직 없는 것

- 카메라 연출(연타·구출 시), 구출 아이콘의 그래픽.
- 이 값들은 UI가 읽는 용도로만 공개한다. 값을 바꾸거나 입력을 대신 넣는 API는 없다.
