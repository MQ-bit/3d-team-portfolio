# StatusReceiver 안내

적·플레이어·동료가 함께 쓰는 상태 이상 수신기다. 기존 `IStatusReceiver` 계약의 실제 구현이고, 인터페이스·`StatusEffect`·`StatusType`은 바뀌지 않았다.

> 버프·효과별 연출(`StatusDef`, `StatusVfxPresenter`)이 추가됐다. [StatusEffect.md](StatusEffect.md)를 함께 본다.

| 새 파일 | 내용 |
|---|---|
| `Common/StatusReceiver.cs` | 수신기 컴포넌트 (겹침·만료·알림 처리) |
| `Common/IStatusFilter.cs` | 받는 쪽의 거부·내성 규칙 (선택) |

지금 붙어 있는 곳은 `PlayerDummy` 프리팹 3개뿐이다. **적·직업 원본 프리팹에는 아직 없다.**

## 사용법

**붙이기**: 캐릭터 루트(`Health`가 있는 오브젝트)에 `StatusReceiver`를 추가한다. 인스펙터 설정값은 없다.

**걸기 / 풀기 / 확인** — 기존 코드 그대로 `IStatusReceiver`로 쓴다.

```csharp
if (target.TryGetComponent(out IStatusReceiver status))
{
    status.Apply(new StatusEffect(StatusType.Stagger, 0.5f, 0f, caster, skill));   // 0.5초 경직
    status.Apply(new StatusEffect(StatusType.Slow, 3f, 0.75f, caster, skill));     // 3초간 이동속도 75%
    status.Apply(new StatusEffect(StatusType.Grabbed, 0f, 0f, gameObject));        // 0초 = Remove 할 때까지
}

status.Remove(StatusType.Grabbed);
bool isBlocked = status.Has(StatusType.Stagger);
float speed = baseSpeed * status.MoveSpeedMultiplier;
```

**반응하기** — 걸릴 때와 풀릴 때 한 번씩 온다.

```csharp
private void OnEnable()  { _status.StatusChanged += OnStatusChanged; }
private void OnDisable() { _status.StatusChanged -= OnStatusChanged; }

private void OnStatusChanged(StatusType type, bool isOn) { ... }
```

## 동작 규칙

- **겹침**: 종류·건 대상·스킬이 같으면 남은 시간이 긴 쪽만 남는다. 다르면 따로 남는다.
- **Slow**: 여러 개가 걸려도 가장 느린 배율 하나만 적용된다.
- **자동 해제**: 시간이 다 됐을 때, 죽었을 때, 오브젝트가 꺼질 때.
- **무기한 효과(지속시간 0)**: 건 쪽(`Source`)이 죽거나 꺼지면 함께 풀린다.
- **거부**: 죽은 대상과 필터가 거부한 효과는 걸리지 않는다. 이때 `Has`·`TryGet`은 false다.
- 수신기는 **상태를 기록하고 알리기만 한다.** 이동을 멈추거나 모션을 트는 것은 각 캐릭터 코드가 한다.

## 내성·거부가 필요하면 (IStatusFilter)

같은 오브젝트의 컴포넌트가 `IStatusFilter`를 구현하면 `Apply` 때 먼저 물어본다. 없으면 그대로 받는다.

```csharp
public bool Filter(in StatusEffect effect, ref float duration)
{
    if (effect.Type != StatusType.Stagger) return true;
    if (!CanStaggerNow) return false;                                   // 받지 않음
    duration *= 1f - _data.GetStaggerResistance(effect.SourceKind);     // 0이 되면 받지 않음
    return true;
}
```

## 담당자별 수정 요청

### 먼저 확인할 것: 넘어짐·붙잡힘을 푸는 코드가 없다

Brute 돌진(`ChargeState`)은 넘어짐·붙잡힘을 지속시간 0으로 건다. 프로토타입 밖에는 이를 `Remove`하는 코드가 없다. 수신기를 플레이어·동료에 붙이면 **돌진을 맞은 캐릭터는 그 적이 죽을 때까지 풀리지 않는다.** 연타 탈출(`CombatRulesData.MashCount`)이나 시간 해제를 먼저 정해야 한다.

### 적 (김호준)

- `Minion.prefab`에 `StatusReceiver` 추가 (Brute·Rogue는 Variant라 함께 적용).
- `EnemyController.cs:240` TODO(JU12): `StatusChanged(Stagger)`를 받아 `StaggerState`에 들어가고 나온다. `StaggerState`가 `!Has(Stagger)`일 때 끝나게 하면 연장은 수신기가 처리한다.
- `IStatusFilter` 구현: 경직 내성과 `CanStagger`.
- 이 연결 전까지 스킬 경직(도약 강타·화살비)은 적에게 기록만 되고 멈추지는 않는다.

### 플레이어 (MG)

- `Berserker`·`Mage`·`Rogue` 프리팹에 `StatusReceiver` 추가.
- `PlayerMovement`가 `MoveSpeedMultiplier`를 곱하지 않아 둔화가 플레이어에게 적용되지 않는다.
- 경직·넘어짐·붙잡힘 때 행동을 끊고 막는 처리. 회피(`PlayerAnimator.TryDodge`)와 Q/E/R 입력(`PlayerSkill.Update`)은 현재 어떤 상태 이상도 확인하지 않는다.
- 플레이어 Animator에 피격·경직 파라미터가 없다.

### 동료·프로토타입 (송재현)

- `CompanionBrain.UpdateState`가 넘어짐·붙잡힘만 보고 경직은 보지 않는다.
- `Proto_Companion.prefab`의 `ProtoStatusReceiver`를 `StatusReceiver`로 교체. 인터페이스가 같아 호출 코드는 그대로다.

## 아직 없는 것

- 스턴 등 새 상태 종류: `StatusType` 추가는 팀 합의 후에 한다.
- 플레이어·동료 내성 수치: `ClassStatsData`에 필드가 없다.
