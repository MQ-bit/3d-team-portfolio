# 빙의 유령 연출 (GhostFade · SoftPuff)

어둠 마법사 같은 적이 **해골 혼령을 날려 미니언에게 빙의시키는** 연출에 쓰는 셰이더와 재질이다.
유령은 반투명하고 아래쪽이 흐려진다. 빙의된 미니언 눈에는 차가운 청록 불이 붙고, 끝날 때 유령은 안개로 흩어지며 사라진다.

![빙의 데모](Media/DarkMagePossessDemo.gif)

> 위 GIF는 셰이더 확인용 렌더 데모다. **아직 실행용 스크립트·프리팹은 없다.** 적 담당자가 아래 재질을 적 프리팹·파티클에 붙여 조립한다.

## 파일

| 종류 | 경로 | 용도 |
|---|---|---|
| 셰이더 | `Assets/04.Art/VFX/Shaders/VFX_GhostFade.shader` (`BoneBreaker/VFX/GhostFade`) | 유령 몸. 캐릭터 메시를 반투명하게, 테두리는 밝게, 아래는 흐리게 |
| 셰이더 | `Assets/04.Art/VFX/Shaders/VFX_SoftPuff.shader` (`BoneBreaker/VFX/SoftPuff`) | 안개·연기·불꽃 입자. 텍스처 없이 부드러운 덩어리를 그린다 |
| 재질 | `Assets/04.Art/VFX/Materials/M_VFX_Possess_Ghost.mat` | 유령 몸 (GhostFade) |
| 재질 | `M_VFX_Possess_Fog.mat` | 유령 발밑 안개, 사라질 때 흩어지는 안개 (덮는 연기) |
| 재질 | `M_VFX_Possess_DarkSmoke.mat` | 시전자 둘레 검은 연기 (덮는 연기) |
| 재질 | `M_VFX_Possess_SpiritGlow.mat` | 날아가는 혼령 꼬리, 흩어질 때 빛 (더해지는 빛) |
| 재질 | `M_VFX_Possess_EyeFire.mat` / `M_VFX_Possess_EyeFireCore.mat` | 눈 불꽃 바깥 / 하얀 심지 (더해지는 빛) |

색은 모두 디멘터 참고 색감(거의 검은 청회색 몸 + 청록 테두리)에 맞췄다. 색을 바꿀 때는 **재질을 복제해서** 쓴다. 공용 재질 원본은 바꾸지 않는다.

## 1. 유령 몸 (GhostFade)

같은 캐릭터 모델을 하나 더 두고 렌더러 재질을 모두 `M_VFX_Possess_Ghost`로 바꾸면 유령이 된다.

```csharp
[SerializeField] private GameObject _ghostModel;   // 미니언 모델(FBX) 사본. 애니메이터가 있으면 같은 애니메이션을 재생해도 된다
[SerializeField] private Material _ghostMaterial;  // M_VFX_Possess_Ghost

private Material _ghostInstance;

void SetupGhost()
{
    _ghostInstance = new Material(_ghostMaterial);   // 투명도를 바꿀 것이므로 사본을 쓴다
    foreach (Renderer r in _ghostModel.GetComponentsInChildren<Renderer>(true))
    {
        if (r.name.Contains("Eyes")) { r.enabled = false; continue; }   // 원래 눈은 끈다
        Material[] mats = new Material[r.sharedMaterials.Length];
        for (int i = 0; i < mats.Length; i++) mats[i] = _ghostInstance;
        r.sharedMaterials = mats;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}

void OnDestroy() => Destroy(_ghostInstance);
```

- SkinnedMeshRenderer에 그대로 써도 된다(확인함). 유령이 애니메이션을 따라 움직인다.
- 데모에서는 유령을 미니언 **등 뒤 0.5m, 위 0.55m**에 두고 1.12배로 키웠다. 앞으로 12° 기울이고 위아래로 살짝 흔들었다.
- 그림자를 끈다. 반투명이라 그림자가 생기면 어색하다.

### 재질 값

| 속성 | 데모 값 | 설명 |
|---|---|---|
| `_Color` | (0.015, 0.028, 0.034) | 몸 안쪽 색. 거의 검정 |
| `_RimColor` (HDR) | (0.51, 0.93, 1.09) | 테두리 빛 |
| `_RimPower` | 2.0 | 클수록 테두리가 얇아진다 |
| `_Alpha` | 0.9 | 전체 투명도. **0이면 안 보인다** (나타남·사라짐에 쓴다) |
| `_FadeLow` / `_FadeHigh` | 0.15 / 0.95 | 모델 원점(발밑)에서 잰 높이(m). Low 아래는 안 보이고 High 위는 다 보인다 |
| `_NoiseScale` / `_FlowSpeed` | 3.2 / 0.8 | 몸이 연기처럼 일렁이는 크기와 속도 |

- 높이는 **모델 루트(SkinnedMeshRenderer의 Root Bone) 위치를 기준으로** 잰다. 미니언은 루트가 발밑이라 위 값이 맞다. 루트가 허리에 있는 모델은 두 값을 그만큼 낮춘다.

## 2. 안개·불꽃 입자 (SoftPuff)

Particle System의 Renderer → Material에 SoftPuff 재질을 넣으면 된다. 텍스처는 필요 없다.

- 최종 색 = 재질 `_Color` × 파티클 색. **투명도와 밝기는 파티클의 Start Color · Color over Lifetime으로 조절한다.**
- 모든 입자가 같은 모양이므로 **Start Rotation을 0~360° 랜덤**으로 두어 모양을 섞는다.
- Simulation Space는 World로 둔다. 적이 움직여도 안개가 뒤에 남는다.
- 덮는 연기(`Fog`, `DarkSmoke`)와 빛(`SpiritGlow`, `EyeFire`)을 겹치면 연기 속에서 빛이 비치는 느낌이 난다.

### 데모 기준 설정

| 연출 | 재질 | 크기 | 수명 | 알파 | 움직임 |
|---|---|---|---|---|---|
| 유령 발밑 안개 | Fog | 0.8 | 계속 | 0.28 | 유령 발밑 반지름 0.45m를 천천히 돈다 |
| 사라질 때 흩어짐 | Fog + SpiritGlow | 0.35~0.65 → 2배로 커짐 | 0.9~1.5초 | 0.32 (빛 0.35, 앞쪽 45%만) | 유령 몸 표면에서 바깥 0.4~1.0m/s, 위로 0.35~0.85m/s |
| 혼령 꼬리 | DarkSmoke 계열 + SpiritGlow | 0.35~0.9 | 0.7초 | 0.55 / 0.45 | 혼령을 따라가며 위로 살짝 흩어진다 |
| 눈 불꽃 | EyeFire + EyeFireCore | 0.2 (심지 0.09) | 0.45초 | 0.85 → 0 | 눈에서 위로 0.42m 올라가며 작아진다 |
| 시전 중 지팡이 끝 | EyeFire + EyeFireCore | 0.15 → 0.7 | 계속 | 모일수록 진하게 | 그 자리 |

- **흩어짐**: Shape를 **Skinned Mesh Renderer**(유령 몸)로 두면 몸 표면에서 입자가 나온다. Emission은 Burst 한 번(유령 하나당 약 100개)이면 된다. 같은 순간에 `_Alpha`를 1.3초 동안 0으로, `_FadeLow`·`_FadeHigh`를 1.6m씩 올리면 아래부터 흐려지며 안개로 풀린다.
- **눈 불꽃**: 미니언 눈 위치에 붙인다(모델의 `Eyes` 메시 위치, 머리 뼈 `head`의 자식으로 두면 따라간다). 빙의 순간 0.3초 정도 크기를 2.5배로 키웠다가 줄이면 불이 확 붙는 느낌이 난다. 불꽃 판이 두개골에 파묻혀 잘리면 카메라 쪽으로 0.2m쯤 앞으로 뺀다. 원래 눈 재질도 밝은 색으로 바꾸면 더 잘 보인다.

## 3. 데모 타임라인 (참고)

| 시간(초) | 내용 |
|---|---|
| 0.5 ~ 2.0 | 마법사가 지팡이를 들고 원을 그린다. 지팡이 끝에 빛이 모이고 둘레에 검은 연기가 감긴다 |
| 2.0 | 해골 혼령 5개가 0.1초 간격으로 날아간다 (비행 0.75초, 위로 휘는 곡선) |
| 도착 | 유령이 0.6m 위에서 0.45초 동안 내려앉으며 0.4초에 걸쳐 나타난다. 0.15초 뒤 눈에 불이 붙는다 |
| 4.7 | 유령이 1.3초 동안 안개로 흩어지며 사라진다. 눈 불은 남는다(빙의 유지) |

위 시간·거리는 연출 가안이다. 실제 빙의 시간·범위 같은 게임플레이 수치는 적 `EnemyData`에서 읽는다.

## 주의

- 두 셰이더 모두 URP 전용이다.
- GhostFade는 깊이를 쓰는 반투명이다(몸이 한 겹만 보인다). 유령 뒤 다른 반투명 효과가 가려질 수 있다.
- SoftPuff는 깊이를 쓰지 않는다. 입자가 많이 겹치면 과하게 진해지니 알파를 낮게 시작한다.
