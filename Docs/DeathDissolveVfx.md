# 적 사망 디졸브 연출 (VFX_DeathDissolve)

적이 죽을 때 몸이 아래에서 위로 **검게 타들어 가며 사라지고**, 몸에서 **검은 재와 어두운 불씨**가 날리는 연출이다.
적 코드·프리팹·재질을 고치지 않고, 프리팹 하나를 적에게 붙여 재생하면 된다.

- 프리팹: `Assets/03.Prefabs/VFX/Common/VFX_DeathDissolve.prefab`
- 스크립트: `Assets/02.Scripts/GameFeel/DeathDissolveVfx.cs`
- 셰이더: `Assets/04.Art/VFX/Shaders/VFX_DissolveBurn.shader`

## 사용법

죽는 순간에 **적의 자식으로** 프리팹을 만들면 끝이다. 켜지는 즉시 부모(적)의 모든 렌더러를 찾아 태운다.

### 방법 1. 코드 한 줄

```csharp
[SerializeField] private DeathDissolveVfx _deathVfx;   // 인스펙터에 VFX_DeathDissolve 프리팹을 넣는다

// 적이 죽을 때 (예: Health.Died 이벤트, DeadState.Enter 등)
DeathDissolveVfx.Play(_deathVfx, enemy.gameObject);

// 사망 연출 시간이 다르면 세 번째 인자로 타는 시간을 넘긴다 (초)
DeathDissolveVfx.Play(_deathVfx, enemy.gameObject, 1.5f);
```

### 방법 2. Instantiate

```csharp
Instantiate(deathVfxPrefab, enemy.transform);   // 반드시 적의 자식으로
```

### 이벤트에 걸어 두는 예 (적 코드를 건드리지 않을 때)

```csharp
health.Died += () => DeathDissolveVfx.Play(_deathVfx, health.gameObject);
```

## 동작과 주의할 점

- **원래 재질은 바꾸지 않는다.** 렌더러마다 디졸브 재질 사본을 잠깐 끼웠다가, 적이 꺼질 때(풀 반환·파괴) 원래 재질로 돌려놓고 스스로 지워진다. **풀링되는 적에 그대로 써도 다시 나올 때 멀쩡하다.**
- **적이 꺼지기 전에 다 타야 한다.** 기본 타는 시간은 0.9초다. 지금 적의 사망 연출(`EnemyBehaviour._deathSeconds`)이 1초라 맞춰 두었다. 사망 연출이 길어지거나 짧아지면 `Play`의 세 번째 인자나 프리팹의 `Duration`을 그보다 조금 짧게 맞춘다. 다 타기 전에 적이 꺼지면 그 자리에서 원래대로 돌아가고 사라진다.
- **뼈 조각(BoneScatter)도 같이 탄다.** 연출 도중에 새로 켜지는 렌더러도 매 프레임 찾아 태운다. 사망 순간 뼈 조각으로 흩어지는 적도 조각이 타들어 간다.
- **재·불씨는 적이 꺼져도 끊기지 않는다.** 입자는 월드에 따로 남겨 두었다가 몇 초 뒤 지워진다.
- **태우지 않는 부위:** 이름에 `Eyes`가 들어간 렌더러(눈 발광)는 기본으로 빼 둔다. 프리팹의 `Skip Names`에서 바꿀 수 있다.
- 원래 재질의 색 텍스처(`_BaseMap`/`_MainTex`)와 색(`_BaseColor`/`_Color`)만 옮겨 그린다. 노멀맵·금속성 같은 세부 표현은 타는 동안 단순한 조명으로 보인다.

## 조절할 수 있는 값

프리팹 `VFX_DeathDissolve`의 `DeathDissolveVfx` 컴포넌트:

| 값 | 기본 | 설명 |
|---|---|---|
| Duration | 0.9 | 다 타서 사라지는 시간(초) |
| Delay | 0 | 타기 시작하기 전 기다리는 시간(초). 쓰러지는 모습을 먼저 보여 줄 때 |
| Curve | EaseInOut | 시간에 따른 타는 속도 |
| Ash / Embers Per Second | 90 / 60 | 초당 재·불씨 수 |
| Skip Names | Eyes | 태우지 않을 렌더러 이름 |

재질 `M_VFX_DissolveBurn`:

| 값 | 설명 |
|---|---|
| Char Color / Char Width | 경계 안쪽 그을림 색과 폭 |
| Edge Color / Edge Width | 경계 끝 불씨 색(HDR)과 폭 |
| Height Weight | 높이 순서와 노이즈의 비율 (1에 가까울수록 아래→위로 고르게 탄다) |
| Burn From Top | 켜면 위→아래로 탄다 |
| Noise Scale | 탄 자국 무늬의 크기 |

## 확인한 것

`Test_PlayerSkill`에서 미니언 3마리를 `Health.Died`에 걸어 죽였다. 뼈 조각으로 흩어지며 검게 타들어 가고 재·불씨가 날렸다. 풀로 돌아간 뒤 렌더러 재질이 모두 원래 재질과 같았고, 다시 꺼냈을 때 정상으로 보였다. 콘솔 오류 없음.
