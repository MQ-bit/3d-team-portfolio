# 상태 효과(버프·디버프·CC)와 연출 연결 안내

`StatusReceiver`가 이제 **버프·디버프·CC를 모두** 받고, 효과마다 **연출(VFX)이 자동으로 붙도록** 바뀌었다.
기존 코드(`new StatusEffect(StatusType.X, ...)`, `Has`, `StatusChanged`, `MoveSpeedMultiplier`)는 **그대로 동작한다.** 고치지 않아도 컴파일되고 동작도 같다.
수신기 기본 사용법은 [StatusReceiver.md](StatusReceiver.md)를 본다.

## 한눈에 보기

```
거는 쪽 (스킬·특성·적 공격·핑)
   │  Apply(new StatusEffect(StatusDef 에셋, 시간, 출처, ...))
   ▼
StatusReceiver ── 겹침·만료·사망/풀 반환 시 해제
   │  EffectsChanged (걸림·풀림·세기 변경)
   ▼
StatusVfxPresenter ── StatusDef 에셋에 연결된 연출을 켜고 끈다 (수신기가 스스로 붙인다. 프리팹 수정 불필요)
```

- **효과 하나 = `StatusDef` 에셋 하나.** 효과의 분류(버프·디버프·CC), 겹침 규칙, 연출이 이 에셋에 들어 있다.
- **수치는 넣지 않는다.** 시간·배율·세기는 거는 쪽이 자기 SO(`SkillData`, `EnemyData`, `PingBuffData` 등)에서 읽어 넘긴다.
- **종류(`StatusType`) 없이도 버프를 만들 수 있다.** `Enums.cs`를 고칠 필요가 없다.

## 새 효과 만들기 (3단계)

### 1. `StatusDef` 에셋 만들기

`Assets/06.ScriptableObjects/Status/`에서 우클릭 → **Create → BoneBreaker → Status Def**. 이름은 `Status_<분류>_<이름>` (예: `Status_Buff_Haste`).

| 필드 | 설명 |
|---|---|
| Category | `Buff` / `Debuff` / `CC`. **Buff는 상태 이상 면역(광폭화·난사 등 `IStatusFilter`)에 막히지 않는다.** |
| Has Type / Type | 켜면 기존 상태 종류로도 동작한다 (`Has(StatusType.Slow)`, 이동 둔화, `StatusChanged`). 순수 버프는 끈다. |
| Stacking | `KeepLongest`: 같은 출처면 남은 시간이 긴 쪽 (기존 규칙). `Overwrite`: 나중 것으로 덮어쓴다 (단계가 바뀌는 효과). |
| Loop Vfx | 걸려 있는 동안 유지하는 연출 프리팹 |
| Anchor | 일반 파티클을 붙일 자리: `Feet` / `Center` / `Head`. **프리팹 루트의 위치(y)는 그 자리에서 띄우는 높이로 더해진다.** |
| Apply Vfx / Remove Vfx | 걸리는 순간·풀리는 순간 한 번 띄우는 연출 (사망·비활성화로 풀릴 때는 띄우지 않는다) |
| Tint With Owner Color | 파티클 시작 색에 캐릭터의 직업 색(`IStatusVfxTint`)을 곱한다 |

### 2. 거는 코드

```csharp
[SerializeField] private StatusDef _hasteStatus;   // 인스펙터에서 에셋 연결

if (target.TryGetComponent(out IStatusReceiver status))
{
    // 시간 5초, 출처 = 건 쪽. 0초면 Remove 할 때까지 유지 (출처가 죽거나 꺼지면 함께 풀림)
    status.Apply(new StatusEffect(_hasteStatus, 5f, gameObject));

    // 종류가 Slow인 디버프: magnitude가 이동속도 배율이다 (기존과 같다)
    status.Apply(new StatusEffect(_freezeStatus, 2f, gameObject, magnitude: 0.6f, sourceSkill: skill));

    // 중첩에 따라 진해지는 연출: intensity 0~1 (수치에는 쓰이지 않는다)
    status.Apply(new StatusEffect(_rageStatus, 0f, gameObject, intensity: stacks / (float)maxStacks));
}
```

### 3. 푸는 코드 / 확인

```csharp
status.Remove(_hasteStatus, gameObject);   // 이 출처가 건 것만 (출처를 비우면 전부)
bool isHasted = status.Has(_hasteStatus);
```

`IStatusReceiver` 변수로 부른다. (`Has(StatusDef)`·`Remove(StatusDef)`는 인터페이스 기본 구현이라, 테스트 더미처럼 StatusDef를 모르는 수신기에서는 아무것도 하지 않는다.)

## 연출 프리팹 만들기

**일반 파티클 (대부분은 이걸로 충분)**: 반복 재생(Looping) 파티클 프리팹을 `Loop Vfx`에 넣으면 끝이다. Presenter가 `Anchor` 자리에 캐릭터의 자식으로 붙이고, 풀리면 방출을 멈춘 뒤 지운다.

**직접 제어가 필요하면 (몸 크기 맞추기, 재질 바꾸기, 세기 반영)**: 프리팹 **루트**에 `IStatusVfx`를 구현한 컴포넌트를 붙인다.

```csharp
public sealed class MyStatusVfx : MonoBehaviour, IStatusVfx
{
    public void Begin(in StatusVfxContext context)
    {
        // context.Target: 효과가 걸린 캐릭터, context.Tint: 직업 색, context.Intensity: 처음 세기
        transform.SetParent(context.Target, false);
    }

    public void SetIntensity(float intensity) { }   // 같은 효과가 여러 개면 가장 센 값

    public void End(bool immediate)
    {
        if (immediate) { Destroy(gameObject); return; }   // 대상이 꺼짐·풀 반환
        // 서서히 사그라든 뒤 Destroy
    }
}
```

예시: `ElectricShockBuff`(몸 크기에 맞춰 감기), `MagicPoisonMark`(몸 중심에 붙이기), `TraitSpeedAura`(따라다니며 세기 반영), `SteelSkinVfx`(재질만 바꾸기).

## 바뀐 동작 규칙

- **같은 효과 판단**: 같은 `StatusDef` + 같은 출처(`Source`, `SourceSkill`). 같은 종류(예: Slow)라도 `StatusDef`가 다르면 따로 남는다. `MoveSpeedMultiplier`는 지금처럼 가장 느린 Slow 하나만 쓴다.
- **필터가 여러 개면 모두 물어본다.** 하나라도 거부하면 받지 않는다. 예전에는 첫 번째 필터 하나만 물었다.
- **버프는 필터를 거치지 않는다.**
- **연출은 효과당 하나만 보인다.** 여러 출처에서 걸려도 하나만 보이고, 세기는 가장 센 값을 쓴다.
- **종류만으로 건 상태에도 기본 연출이 붙는다.** `Resources/StatusVfxLibrary` 에셋에 종류별 기본 효과가 있다. 같은 종류를 `StatusDef`로 건 효과가 있으면 기본 연출은 숨긴다.
- `StatusChanged`는 종류가 있는 효과만 알린다. 버프까지 보려면 `StatusReceiver.EffectsChanged`를 구독하고 `CopyActive(list)`로 목록을 읽는다 (버프 아이콘 UI 등).

## 지금 연결된 효과

| 에셋 | 분류 | 연출 | 거는 곳 |
|---|---|---|---|
| `Status_CC_Knockdown` | CC (Knockdown) | 걸릴 때 `VFX_Status_Knockdown` | 기본 연출 (종류만으로 건 넘어짐 전부) |
| `Status_CC_Grabbed` | CC (Grabbed) | `VFX_Status_Grabbed` | 기본 연출 |
| `Status_CC_Stagger` | CC (Stagger) | `VFX_Common_Stagger` | 기본 연출 |
| `Status_Debuff_Slow` | 디버프 (Slow) | `VFX_Status_Slow` | 기본 연출 |
| `Status_Debuff_Marked` | 디버프 (Marked) | `VFX_Status_Marked` | 기본 연출 |
| `Status_Debuff_GravitySlow` | 디버프 (Slow) | 감전 (`VFX_MG_ShockBuff`) | 마법사 우클릭 중력장 |
| `Status_Debuff_MagicPoison` | 디버프 (Marked) | 보라 기운 (`VFX_MG_PoisonMark`) | 마법사 Q 중독의 구슬 |
| `Status_Buff_TraitSpeed` | 버프 | 발밑 반딧불이 (직업 색) | 특성: 추격 본능, 추격자의 증오 |
| `Status_Buff_SteelGuard` | 버프 (Overwrite) | 흑철 재질 (`VFX_Status_Steel`) | 특성: 철갑 구르기 |
| `Status_Buff_Berserk` | 버프 | 없음 (변신 연출은 스킬이 맡음) | 광전사 R 광폭화 |
| `Status_Debuff_CoverSlow` | 디버프 (Slow) | 발밑 금색 고리·볼트 (`VFX_Status_CoverPin`) | 특성: 엄호 사격 (`SlowOnHitTrait._status`) |
| `Status_Debuff_Binding` | 디버프 (Slow) | 발목 보라 족쇄 (`VFX_Status_Binding`) | 특성: 결박의 조각 (`SlowOnHitTrait._status`) |
| `Status_Debuff_CraterSlow` | 디버프 (Slow) | 발밑 붉은 고리·불씨 (`VFX_Status_CraterSlow`) | 특성: 착지 분화구 (`LeapSlamSkill._craterSlowStatus` → `SlowZone`) |
| `Status_Buff_EmpoweredNext` | 버프 | 도끼 손 불씨 + 발밑 고리 (`VFX_Status_EmpoweredHand`, 직업 색) | 특성: 격발하는 투지 (강화된 평타가 나가면 풀림) |
| `Status_Buff_Ambush` | 버프 | 손 마력 충전 + 발밑 고리 (`VFX_Status_AmbushHand`, 직업 색) | 특성: 기습 사격 (강화탄이 나가면 풀림) |
| `Status_Buff_MaxHatred` | 버프 | 양손 금빛 불꽃 + 발밑 고리 (`VFX_Status_MaxHatred`, 직업 색) | 특성: 끓어오르는 증오, 응징 사격 (증오 최대 동안) |

손에 붙는 연출은 `StatusHandVfx`(IStatusVfx)가 `handslot.r`/`handslot.l`에 붙인다. 위에서 보면 손이 몸에 가려지기 쉬워 발밑 고리를 함께 둔다.

> 기본 연출 때문에 **적이 경직·둔화될 때 머리 위·발밑에 연출이 새로 보인다.** 원하지 않으면 `StatusVfxLibrary`에서 그 종류를 빼면 된다.

## 담당자별 변경 방법

공통: **지금 바로 고쳐야 하는 코드는 없다.** 아래는 각자 버프·디버프를 이 구조로 옮길 때의 방법이다. 수치를 적용하는 코드(이동·공격 배율, 피해 수정자)는 지금처럼 각자 코드에 두고, **수명·확인·연출만 상태 효과로 옮긴다.**

### 적 (김호준)

**적 가속 `EnemyHaste` → 상태 효과로**
1. `Status_Buff_Haste` 에셋 생성 (Buff, Has Type 끔). Loop Vfx에는 빙의 연출 프리팹을 넣는다.
2. `PossessionVfx`에 `IStatusVfx` 구현: `Begin` → `Bind(target, 모델 루트)` + `Play()`, `End(false)` → `End()`, `End(true)` → `HideImmediate()`.
   모델 루트는 `context.Target`에서 찾는다 (`EnemyController`에서 꺼내기 등).
3. 혼령이 도착하는 순간(지금 `ShowPossession`을 부르는 곳)에 `status.Apply(new StatusEffect(_hasteStatus, seconds, wizard))`를 건다.
4. `EnemyHaste`에서 연출 필드(`_vfx`, `ShowPossession`, `Clear`의 연출 부분)를 뺀다. 배율·시간 계산은 그대로 둔다.

**특수 공격별로 다른 연출이 필요하면**: 공격마다 종류가 같은 `StatusDef`를 만들어 건다. 예를 들어 Brute 돌진 넘어짐 전용 연출이 필요하면 `Status_CC_ChargeKnockdown`(Knockdown)을 만들고, `ChargeState`에서 `new StatusEffect(def, seconds, self, sourceKind: DamageKind.Skill)`로 건다. `Has(Knockdown)`·`KnockdownState`는 그대로 동작한다.

**확인할 것**: 적 프리팹은 고치지 않았다. `StatusVfxPresenter`는 수신기가 실행 중에 붙인다. 경직·둔화 기본 연출이 적에게 어색하면 알려 달라.

### 동료·핑 (송재현)

**핑 버프 `PingBuffs` → 상태 효과로**
1. 에셋 생성: `Status_Buff_PingMove`(이동 핑 가속), `Status_Buff_PingAvoid`(위험 핑 가속), `Status_Buff_PingDefend`(방어 핑 피해 감소), `Status_Debuff_PingAttack`(공격 핑 받는 피해 증가, 적에게 건다).
2. 발밑 고리(지금 `LineRenderer`로 직접 그림)를 프리팹으로 만들어 각 에셋의 Loop Vfx에 넣는다 (Anchor `Feet`, 핑 색은 프리팹에 직접 둔다).
3. 버프가 켜지는 순간 `Apply(new StatusEffect(def, 0f, pingObject))`, 꺼지는 순간 `Remove(def, pingObject)`. 출처를 핑 오브젝트로 두면 핑이 사라질 때 함께 풀린다.
4. 속도 배율(`SetSpeedScale`, `BuffMultiplier`)과 `IDamageModifier`는 그대로 두고, `_members[].Ring`·`_enemyRings`를 그리던 코드를 뺀다.

**프로토타입**: `ProtoStatusReceiver`는 고칠 필요 없다 (새 메서드는 인터페이스 기본 구현). 연출이 필요하면 `StatusReceiver`로 교체한다.

### 플레이어 (MG)

원본 직업 프리팹에서 아래 항목이 바뀌었다. **Player_Basic 브랜치와 병합할 때 이 줄들을 확인해 달라.**

| 프리팹 | 컴포넌트 | 변경 |
|---|---|---|
| `Berserker.prefab` | `BerserkSkill` | `_berserkStatus` 추가 (`Status_Buff_Berserk`) |
| `Berserker.prefab`, `Rogue.prefab` | `TraitFeedbackPlayer` | `_speedAuraPrefab`, `_steelMaterial` 삭제 (연출이 StatusDef로 옮겨감) |
| `Mage.prefab` | `MageAttack` | `_gravityShockBuff` → `_gravitySlowStatus` (`Status_Debuff_GravitySlow`) |
| `Mage.prefab` | `VenomOrbSkill` | `_markPrefab` → `_poisonStatus` (`Status_Debuff_MagicPoison`) |

- `PlayerMovement`는 아직 `MoveSpeedMultiplier`를 곱하지 않는다 (기존과 같다). 플레이어에게 둔화를 실제로 적용하려면 이 부분이 필요하다.
- 플레이어 쪽에 `IStatusFilter`를 새로 붙이면, 이제 다른 필터(광폭화·난사)와 **함께** 적용된다.

## 바뀐 파일

| 구분 | 파일 |
|---|---|
| 새 공용 코드 | `Common/Status/StatusDef.cs`, `IStatusVfx.cs`, `StatusVfxPresenter.cs`, `StatusVfxLibrary.cs` |
| 공용 코드 수정 (호환 유지) | `Common/StatusEffect.cs`(필드 `Def`·`Intensity`, 생성자 추가), `IStatusReceiver.cs`(기본 구현 메서드 추가), `StatusReceiver.cs`, `IStatusFilter.cs`(주석) |
| 연출 | `ElectricShockBuff`, `MagicPoisonMark`, `TraitSpeedAura` → `IStatusVfx`, 새 `SteelSkinVfx` |
| 효과 이전 | `MageGravityField`, `MagicPoison`, `SpeedAtMaxFuryTrait`, `PursuitHatredTrait`, `GuardAfterDodgeTrait`, `BerserkSkill`, `TraitFeedback(Player)` |
| 에셋 | `06.ScriptableObjects/Status/` (효과 10개 + `Resources/StatusVfxLibrary`), `03.Prefabs/VFX/Common/VFX_Status_Steel.prefab` |

## 아직 안 한 것

- **수치 통합**: 이동·공격 속도, 피해 배율은 아직 각자 코드가 적용한다 (`SetSpeedScale`, `BuffMultiplier`, `HasteMultiplier`, `IDamageModifier`). 다음 단계에서 수신기가 배율을 계산하고 이동 코드 세 곳(`PlayerMovement`, `NavAgentMotor`, `EnemyMotor`)이 그 값만 읽게 하려면, 각 담당자와 합의가 필요하다.
- **버프 아이콘 UI**: `EffectsChanged`·`CopyActive`로 만들 수 있다. 아이콘 필드는 필요할 때 `StatusDef`에 추가한다.
