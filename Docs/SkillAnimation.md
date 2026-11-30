# 스킬 모션 사용 규칙 (Q·E·R)

플레이어 애니메이터 컨트롤러는 플레이어 담당자 한 명만 편집한다. 스킬 담당자는 컨트롤러를 열지 않고, 아래 코드와 Override 에셋만 쓴다.

## 1. 모션 재생: `PlayerAnimator`

스킬 코드는 파라미터 이름을 직접 쓰지 않고 `PlayerAnimator`의 메서드만 부른다.

```csharp
PlayerAnimator animator = GetComponent<PlayerAnimator>();

animator.PlaySkill(SkillSlot.Q);          // Q 모션 시작 (SkillSlot.E, SkillSlot.R도 같다)
animator.PlaySkill(SkillSlot.E, 1.5f);    // 재생 속도 1.5배 (시전 시간에 클립을 맞출 때)
animator.CancelSkill();                   // 재생 중인 스킬 모션을 끊는다
bool casting = animator.IsCastingSkill;   // 스킬 모션이 재생 중이거나 방금 요청됨
```

| 메서드 / 속성 | 동작 |
|---|---|
| `PlaySkill(slot, speed = 1)` | Q·E·R이 아닌 슬롯이거나 회피 중이면 무시한다. `speed`는 클립 재생 배율이다. |
| `CancelSkill()` | 재생 중이면 모션을 끊고 Empty로 돌아간다. 재생 중이 아니면 아직 처리되지 않은 요청만 지운다. |
| `IsCastingSkill` | 스킬 모션 재생 중이거나, `PlaySkill`을 부른 직후 한 프레임 동안 true. |

### 시전 시간과 모션 길이
- 시전 시간(선딜·후딜)은 `SkillData`가 정한다. 모션 길이가 다르면 `speed`로 맞춘다: `speed = 클립 길이 / 시전 시간`.
- 모션이 끝나면 컨트롤러가 알아서 Empty로 돌아간다. 끝나는 시점을 코드가 알아야 하면 `IsCastingSkill`이 false가 되는 것을 본다.

## 2. 컨트롤러에 정해 둔 것 (바꾸려면 플레이어 담당자에게 요청)

- 파라미터: 트리거 `SkillQ`, `SkillE`, `SkillR`, `SkillCancel`, 실수 `SkillSpeed`(기본 1). 이름은 바뀌지 않는다.
- `Skill` 레이어는 전신을 덮어쓴다. 시전 중에는 평타·강공격 모션이 가려진다.
- 레이어 순서: 하체·사격 레이어 < `Skill` < `FullBody`(회피). 회피 모션이 스킬 모션 위에 덮인다.
- 회피를 시작하면 스킬 모션은 끊긴다(`CancelSkill`이 자동으로 불린다).
- 시전 중에는 `BerserkerAttack`·`RogueAttack`이 평타·강공격 입력을 받지 않는다. 다른 직업도 `IsCastingSkill`로 같은 규칙을 걸면 된다.
- 유지형·차지형처럼 상태를 더 나눠야 하는 스킬은 상태(Windup/Loop/End)와 전환이 새로 필요하다. 이 경우도 요청해서 추가한다.

## 3. 실제 클립 끼우기: Override 에셋

각 직업의 원본 컨트롤러는 그대로 두고, 아래 Override 에셋의 placeholder 클립을 실제 스킬 클립으로 바꾼다.

| 직업 | Override 에셋 |
|---|---|
| 광전사 | `Assets/04.Art/Berserker/Berserker_Override.overrideController` |
| 로그(석궁) | `Assets/04.Art/Rogue/Rogue_Override.overrideController` |

- 인스펙터에서 `Skill_Q_Placeholder`, `Skill_E_Placeholder`, `Skill_R_Placeholder` 행의 Override 칸에 실제 클립을 넣는다.
- placeholder는 `Assets/04.Art/Skills/`에 있고, 광전사 대기 모션의 복사본이다. 슬롯마다 다른 에셋이라 슬롯별로 따로 교체된다.
- 프리팹(`Berserker.prefab`, `Rogue.prefab`)은 이미 이 Override를 쓴다. 프리팹의 Animator 컨트롤러 칸은 건드리지 않는다.
- 새 직업(마법사 등)은 플레이어 담당자가 같은 구조(`Skill` 레이어, 파라미터, Override)를 만들어 준다.

## 4. 쿨타임 규칙

- **쿨타임은 시전을 시작한 순간부터 센다.** 시전 시작 시점에 `ISkillCooldowns.StartCooldown(slot)`을 부른다.
- 회피나 피격으로 스킬이 끊겨도 쿨타임은 그대로 흐른다. 끊겼다고 쿨타임을 되돌리거나 다시 시작하지 않는다. 우클릭 강공격이 같은 방식이다.
- 스킬이 끊겼을 때 판정·이펙트·대기 중인 효과를 멈추는 것은 스킬 코드의 몫이다. 모션만 컨트롤러가 끊는다.
  - 회피로 끊겼는지는 `PlayerAnimator.IsDodging`으로 볼 수 있다.

## 5. 알아둘 점

- `IsCastingSkill`은 모션 기준이다. 시전이 끝난 뒤에도 장판·투사체 같은 효과는 남을 수 있고, 그것은 이 값과 무관하다.
- 스킬을 쓰기 직전에 시작된 평타의 대기 중인 볼트·타격은 그대로 나간다(막는 것은 입력뿐이다). 이전 행동을 확실히 끊어야 하는 스킬이 있으면 요청한다.
