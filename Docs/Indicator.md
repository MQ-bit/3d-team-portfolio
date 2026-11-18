# 바닥 범위 표시 (GroundIndicator)

적 공격 경고, 동료·플레이어 스킬 범위, 기믹 위험 지역처럼 **바닥에 범위를 그리는 공용 표시**다.
도형은 세 가지다: **직사각형**(시작점·끝점·폭), **원**(중심·반지름), **부채꼴**(꼭짓점·방향·반지름·각도).
코드에서 풀로 꺼내 쓰고, 다 쓰면 반납한다. 프리팹을 만들거나 컴포넌트를 붙일 필요가 없다.

- 스크립트: `Assets/02.Scripts/Indicator/GroundIndicator.cs`, `IndicatorStyle.cs`, `ClassIndicatorStyles.cs`
- 셰이더·머티리얼·질감: `Assets/04.Art/Indicator/` (`Indicator_Ground.shader`, `M_Indicator_Ground.mat`, `T_Indicator_Noise.png`)
- 색 묶음(스타일): `Assets/06.ScriptableObjects/Indicator/IndicatorStyle_*.asset`
- 시연 씬: `Assets/01.Scenes/Test_Indicator.unity`

## 생김새

기존 `TelegraphView`(왼쪽)와 같은 움직임을 새 표시(오른쪽)로 그린 비교. Brute 돌진 경로와 Rogue 착지 원이며, 크기·시간은 `EnemyData`에서 읽었다.

![기존과 비교](Media/IndicatorCompareDemo.gif)

스타일별 예시: 적 부채꼴(빨강), 플레이어 캐릭터는 직업 고유색(마법사 원, 광전사 원, 쌍석궁 직선 조준), 기믹 `FillOver`(주황).

![스타일별 예시](Media/IndicatorShowcaseDemo.gif)

- **거친 테두리 + 어두운 외곽선**: 붓으로 칠한 듯한 손그림 테두리라 동굴 그림체에 어울리고, 밝은 바닥에서도 경계가 읽힌다.
- **돌 균열·얼룩 질감**: 노이즈가 월드에 고정돼 있어 표시가 움직여도 무늬가 미끄러지지 않고 바닥에 칠한 것처럼 보인다.
- **차오름**: 직사각형은 시작점에서 앞으로, 원·부채꼴은 가운데서 바깥으로 차오르고, 앞머리에 밝은 띠가 있다.
- **고정(Locked)**: 방향·지점이 고정되면 차오른 부분이 진하게 깜빡인다 (기존 `TelegraphView`와 같은 규칙).
- **바닥 데칼**: 바닥 높이가 달라도 Z-파이팅이 없다. 비교 GIF의 왼쪽(기존)은 바닥 타일보다 낮게 깔려 타일 틈으로만 보이는 경우가 있는데, 새 표시는 바닥 표면에 바로 투영된다. 위를 보는 면에만 그려서 벽 옆면이나 캐릭터 몸에는 묻지 않는다.

## 사용법

### 1. 스타일을 인스펙터로 받는다

```csharp
using BoneBreaker.Indicators;

[SerializeField] private IndicatorStyle _indicatorStyle;   // IndicatorStyle_Enemy 등을 넣는다
private GroundIndicator _indicator;
```

| 에셋 | 색 | 쓰는 곳 |
|---|---|---|
| `IndicatorStyle_Enemy` | 빨강 | 적 공격 경고 |
| `IndicatorStyle_Berserker` | 버건디 `#8B1E3F` | 광전사의 스킬 범위·조준 |
| `IndicatorStyle_Crossbow` | 금빛 `#FFD159` (쌍석궁 스킬 이펙트와 같은 색) | 쌍석궁의 스킬 범위·조준 |
| `IndicatorStyle_Mage` | 진보라 `#6A0DAD` | 마법사의 스킬 범위·조준 |
| `IndicatorStyle_Gimmick` | 주황 | 함정·기믹 위험 지역 |

**플레이어 캐릭터는 직업 고유색을 쓴다.** 스킬 VFX와 같은 색이라 누구의 범위인지 한눈에 보인다. 플레이어가 조종 중이든 동료(AI)든 같은 직업이면 같은 색이다.

- 한 직업 전용 코드(예: `PlayerSkill/Mage/...`)는 그 직업 스타일 에셋을 바로 받는다.
- 직업을 코드에서 알아내는 공용 코드(동료 스킬, 파티 공용 기능)는 `ClassIndicatorStyles` 에셋을 받아 직업으로 고른다.

```csharp
[SerializeField] private ClassIndicatorStyles _classStyles;   // ClassIndicatorStyles.asset

IndicatorStyle style = _classStyles.Get(member.Class);         // PartyMember.Class, ClassStatsData.ClassType 등
_indicator ??= GroundIndicator.Get(style, member.Object);
```

새 색이 필요하면 `Create > BoneBreaker > Indicator Style`로 에셋을 하나 더 만든다. 머티리얼은 `M_Indicator_Ground`를 넣는다. 직업이 늘어나면 `ClassIndicatorStyles`에 칸을 추가한다.

### 2. 경고 동안 매 프레임 갱신하고, 끝나면 반납한다

상태(State)가 경고 진행도를 갖고 있을 때 쓰는 방식이다. 기존 `TelegraphView.ShowRect/ShowCircle/Hide`와 같은 흐름이다.

```csharp
// 경고 중 (매 프레임)
_indicator ??= GroundIndicator.Get(_indicatorStyle, gameObject);   // owner = 나. 내가 꺼지면 스스로 반납된다
_indicator.Rect(origin, direction, width, length)                  // 모양
          .SetFill(warningProgress)                                // 0~1
          .SetLocked(isDirectionLocked);                           // 고정 뒤 깜빡임

// 경고가 끝나거나 끊겼을 때
GroundIndicator.Release(ref _indicator);                           // 반납하고 참조도 null로 비운다
```

### 3. 한 번 띄우고 잊는다 (FillOver)

정해진 시간 동안 차오른 뒤 스스로 사라지는 경고. 기믹 폭발 지점, 낙석 위치 같은 곳에 쓴다.

```csharp
GroundIndicator.Get(_indicatorStyle).Circle(point, radius).FillOver(warningSeconds);
```

`FillOver(seconds, releaseWhenDone: false)`로 부르면 다 차도 남아 있다. 이때는 직접 `Release`해야 한다.

### 도형

```csharp
indicator.Rect(start, end, width);                        // 시작점·끝점·폭 (차오름: start → end)
indicator.Rect(origin, direction, width, length);         // 시작점·방향·폭·길이
indicator.Circle(center, radius);                         // 중심·반지름
indicator.Sector(apex, direction, radius, angle);         // 꼭짓점·방향·반지름·전체 각도(도). 360이면 원
```

- 위치의 높이(y)는 **바닥 근처면 된다**. 위아래로 `ProjectionHeight`(기본 1.2m)의 절반 안에 있는 바닥에 투영된다. 발밑 위치(`transform.position`)를 그대로 넘기면 된다.
- 방향은 수평으로만 쓴다 (y는 무시).
- 폭·길이·반지름이 0 이하면 숨긴다 (예: 벽까지 거리가 0일 때).

### 그 밖의 호출

| 호출 | 하는 일 |
|---|---|
| `SetFill(0~1)` | 차오른 비율. 0이면 전체 범위만 옅게 보인다 |
| `SetLocked(bool)` | 고정 여부. true가 되는 순간 가장 진하게 시작해서 깜빡인다 |
| `SetColor(color)` / `ResetColor()` | 이 표시만 색을 바꾼다 (투명도는 스타일을 따른다). 예: 동료가 적에게 붙잡혀 편이 바뀐 경우 |
| `IsInUse` | 아직 쓰는 중인지 (owner가 꺼져 자동 반납됐으면 false) |

모든 설정 호출은 자기 자신을 돌려주므로 이어서 쓸 수 있다.

## 지금 있는 표시를 바꾸는 예

`ChargeState.ShowTelegraph()` (Brute 돌진)를 바꾼다면 이렇게 된다. **적 코드 담당자와 협의한 뒤에 바꾼다** (이번 작업에서는 적 코드를 고치지 않았다).

```csharp
// 전
_telegraph.ShowRect(origin, direction, _radius * 2f, length, WarningProgress, IsDirectionLocked);
// ...
_telegraph.Hide();

// 후
_indicator ??= GroundIndicator.Get(_indicatorStyle, _controller.gameObject);
_indicator.Rect(origin, direction, _radius * 2f, length).SetFill(WarningProgress).SetLocked(IsDirectionLocked);
// ...
GroundIndicator.Release(ref _indicator);
```

`PounceState`(Rogue 착지 원)는 `ShowCircle(_center, _catchRadius, WarningProgress, IsLocked)`를 `Circle(_center, _catchRadius).SetFill(WarningProgress).SetLocked(IsLocked)`로 바꾸면 된다.
플레이어 스킬의 파티클 경고(`VFX_Common_Telegraph`, 화살비·포스 웨이브)도 같은 방식으로 바꿀 수 있다.

## 동작과 주의할 점

- **풀링한다.** `Get`은 풀에서 꺼내고 `Release`는 풀로 돌려준다. 반납한 뒤에는 그 참조를 쓰지 않는다. 다른 곳에서 이미 다시 꺼내 쓰고 있을 수 있다. `GroundIndicator.Release(ref _indicator)`를 쓰면 참조도 함께 비워진다.
- **owner를 넘기면 정리를 잊어도 남지 않는다.** owner가 꺼지거나(풀 반환) 파괴되면 다음 프레임에 스스로 반납된다. 상태가 중간에 끊겨 `Release`를 못 부른 경우를 막는다. 그래도 경고가 끝나면 직접 `Release`하는 것이 원칙이다.
- **씬이 바뀌면** 풀(`[GroundIndicators]` 오브젝트)도 함께 사라지고, 다음 `Get`에서 새로 만든다.
- **timeScale을 따른다.** 깜빡임과 `FillOver`는 `Time.deltaTime`을 쓰므로 전술 휠(0.3배)에서 같이 느려진다.
- **크기·시간은 부르는 쪽 데이터에서 읽는다.** 스타일 에셋에는 색·투명도·테두리 같은 연출 값만 있다. 범위 크기와 경고 시간은 `EnemyData`·`SkillData` 등 각자의 데이터에서 읽어 넘긴다.
- **URP 에셋의 Depth Texture가 켜져 있어야 한다.** 화면 깊이로 바닥 위치를 구한다. `PC_RPAsset`은 켜져 있다.
- 위를 보는 면이면 캐릭터 어깨·머리 위처럼 높은 곳도 투영 높이 안에 들어오면 칠해질 수 있다. 투영 높이(스타일의 `Projection Height`)를 너무 크게 잡지 않는다. 계단·경사가 많은 곳에서만 늘린다.

## 질감 조절

`M_Indicator_Ground` 머티리얼에서 모든 스타일에 공통으로 적용된다.

| 값 | 뜻 |
|---|---|
| `Noise Tile (m)` | 얼룩·균열 무늬 한 장의 크기 |
| `Edge Roughness (m)` | 테두리가 울퉁불퉁한 정도. 0이면 매끈한 선 |
| `Crack Strength` | 돌 균열이 보이는 정도 |
| `Inner Fade (m)` | 가장자리에서 안쪽으로 진하기가 옅어지는 거리 |
| `Outline Width (m)` / `Outline Alpha` | 테두리 바깥 어두운 외곽선 |

스타일별(`IndicatorStyle`)로는 색, 전체·차오름·테두리·앞머리 투명도, 고정 깜빡임, 테두리 두께, 투영 높이를 정한다.

## 시연 씬

`Test_Indicator` 씬을 플레이하면 비교 화면(`Demo_Compare`)이 돈다. `Demo_Compare`를 끄고 `Demo_Showcase`를 켜면 스타일별 예시가 돈다. 시연 스크립트는 `Assets/02.Scripts/Indicator/Demo/IndicatorDemo.cs`이고 게임 코드에서는 쓰지 않는다.
