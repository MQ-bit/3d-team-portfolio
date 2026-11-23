# 팀 공용 Claude 지침

Unity 3D 팀 프로젝트다. 이 파일은 **팀 공용 규칙 파일**이고, 아래 규칙은 팀원 모두의 Claude에 적용된다.
개인 규칙과 세션 상태(진행 중인 작업, 메모)는 각자 `CLAUDE.local.md`에 관리한다.
사용자가 요청하면 진행 중인 작업과 메모를 `CLAUDE.local.md`에 기록한다. 파일이 없으면 만든다.

## 작업 범위

- 본인이 맡은 파트의 파일만 수정한다. 담당 파트: (팀 확인 필요)
- 다른 사람이 작업 중인 씬·프리팹·스크립트는 수정하지 않는다.
- 요청 범위 밖의 기능, 옵션, 추상화는 추가하지 않는다.

## 공용 설정 (팀 합의 없이 수정 금지)

- Layer·Tag
- 씬은 직접 고치기보다 프리팹으로 나눠 작업한다.
- `.meta` 파일은 에셋과 함께 커밋하고, 임의로 삭제·재생성하지 않는다.

## 폴더 구조 (`Assets/`)

`01.Scenes`, `02.Scripts`, `03.Prefabs`, `04.Art`, `05.Audio`, `06.ScriptableObjects`, `07.Fonts`, `08.Assets`. 새 파일은 해당 폴더에 둔다.

## 데이터 (ScriptableObject)

- 게임플레이 수치(피해, 거리, 시간, 속도, 쿨타임 등)는 코드에 상수나 인스펙터 기본값으로 박지 않고 `06.ScriptableObjects`의 에셋에서 읽는다. 요청한 기능이 쓰는 수치만 추가한다. 기획서에 없는 가안도 에셋에 넣고 가안이라고 표시한다.
- 직업 수치는 `ClassStatsData`, 스킬 수치는 `SkillData`(`Get("키", rank)`), 적 수치는 `EnemyData`에서 읽는다. 맞는 ScriptableObject(SO)가 이미 있으면 새로 만들지 않는다. 키 이름은 `Stat` 상수를 먼저 쓰고, 없을 때만 문자열 키를 추가한다.
- 런타임에 SO 값을 바꾸지 않는다. 임시 보정은 배율·수정자로 다룬다.
- 공용 SO 클래스(`Common/Data`)에 필드를 추가하거나 이름을 바꿔야 하면 직접 고치지 말고 팀에 먼저 요청한다. 필드 이름을 바꾸면 에셋에 저장된 값이 사라진다.
- 코드에 남겨도 되는 것은 물리 판정 여유값, 애니메이션 클립 길이, 연출 파라미터뿐이다.

## 레이어 기반 탐색 (Physics 쿼리)

- 프로젝트에 만들어 둔 레이어: `Player`, `Companion`, `Enemy`, `Breakable`, `Interactable`, `Environment`, `Projectile`, `Ground`, `Debris`. 새 레이어를 만들거나 이름을 바꾸는 것은 팀 합의 후에 한다.
- 대상 탐색(Overlap·Cast·Raycast)에는 `~0`(모든 레이어)을 쓰지 않고 위 레이어로 만든 마스크를 지정한다. 마스크는 `[SerializeField] LayerMask`로 받거나 `LayerMask.GetMask("레이어 이름")`을 Awake에서 한 번 만들어 둔다. 레이어 번호를 숫자로 쓰지 않는다.
- 용도별 마스크: 공격 대상 후보는 `Enemy`·`Player`·`Companion`·`Breakable`, 상호작용은 `Interactable`, 지형·벽 판정은 `Ground`·`Environment`. 투사체가 대상과 벽을 함께 검사하는 등 여러 용도가 필요한 쿼리는 해당 마스크의 합집합을 사용한다.
- 레이어는 실제 콜라이더가 붙은 GameObject 기준으로 확인한다. 루트의 레이어만 확인하지 않는다. 파괴와 상호작용처럼 여러 용도를 가진 오브젝트는 용도별 자식 콜라이더 등으로 레이어 배정 방식을 명확히 한다.
- 여러 결과를 받는 쿼리는 `NonAlloc`과 재사용 버퍼를 쓰고 반환된 개수만큼만 순회한다. 개수가 버퍼 길이와 같으면 누락됐을 수 있으니 확장 후 재조회하거나(매 프레임 확장하지 않는다), 상한과 누락 대응을 `shortcut:` 주석으로 적는다. 결과는 거리순이 아니므로 가까운 대상은 거리를 비교해 고른다.
- 단일 충돌 판정은 `Raycast(..., out hit)` 등, 존재 여부만 필요하면 `CheckSphere` 등 할당 없는 API를 쓴다.
- 쿼리에는 `QueryTriggerInteraction`을 명시한다. 지형·벽 판정은 `Ignore`, 트리거까지 찾아야 하는 상호작용 탐색은 `Collide`(일반 콜라이더도 함께 잡힌다)를 쓴다. 공격 판정은 대상 히트박스 구성에 맞춘다.
- 이 규칙은 새로 쓰는 코드부터 적용한다. 현재 대부분의 프리팹이 `Default` 레이어라서, 레이어 배정이 끝나기 전에는 기존 `~0` 쿼리를 마스크로 바꾸지 않는다. 새 코드는 마스크를 `[SerializeField] LayerMask`로 받아 두고, 배정 전에는 `Everything`으로 두었다가 배정 후 좁힌다.

### 레이어를 쓸 때와 다른 방법을 쓸 때

- 레이어는 공간 안의 후보를 줄이는 용도다. 피아 구분은 `Team`으로 한다. 동료 합류, 붙잡힘처럼 상황에 따라 편이 바뀌는 대상은 레이어로 따라갈 수 없으니, 레이어로 후보를 줄인 뒤 `Team`·`IDamageable`로 한 번 더 확인한다.
- 기능 구분은 인터페이스로 한다. 맞을 수 있는지는 `IDamageable`, 상호작용할 수 있는지는 `IInteractable`로 확인한다. 같은 GameObject에서는 `TryGetComponent`, 자식 콜라이더 구조에서는 `GetComponentInParent`나 명시적인 소유자 참조를 쓴다. 한 대상의 콜라이더가 여럿 잡히면 대상 기준으로 중복 제거한다. 레이어·태그·이름으로 기능을 구분하지 않는다.
- 이미 관리 중인 대상은 물리 쿼리로 다시 찾지 않는다. 파티원, 활성 적 목록, 풀에 있는 오브젝트는 `Party`·`EnemyPool` 같은 목록을 직접 돈다. 시야·차폐·실제 접촉 판정이 필요하면 아는 대상에도 물리 쿼리를 쓸 수 있다.
- 고정적인 물리 충돌 관계는 Physics의 레이어 충돌 매트릭스로 정한다. 공용 설정이라 팀 합의 후에 바꾼다. 상황에 따라 바뀌는 피아 관계는 `Team`으로 판단한다. Cast로 판정하는 투사체는 쿼리 마스크와 `Team` 필터를 따로 적용한다. 개별 콜라이더 충돌 무시(`Physics.IgnoreCollision`)는 풀링·비활성화 뒤에도 유지되는지 확인한 뒤에 쓴다.
- 태그 비교(`CompareTag`), `GameObject.Find`, 프레임마다 `FindObjectsByType`는 쓰지 않는다. 태그는 지금 비어 있어서 새로 쓰지 않는다.

## Git

- 브랜치: `develop`에서 `<종류>/<설명>` 브랜치를 만들어 작업하고 `develop`으로 머지한다. 종류는 작업 성격에 맞춰 고른다: 기능 `features/`, 버그 수정 `fix/`, 설정·잡무 `chore/`, 문서 `docs/`, 에셋 `asset/`, 구조 개선 `refactor/` 등 (아래 커밋 type과 같은 이름. 기능만 기존 브랜치에 맞춰 `features/`). 예: `features/SoundManager`, `fix/dungeon-nav-path`
- 커밋 제목: `type: 한국어 설명 (작업ID)`, 마침표 없음, 본문 1줄 이상 (`.husky/commit-msg` 훅이 검사). type: `feat`, `fix`, `asset`, `refactor`, `style`, `perf`, `test`, `docs`, `chore`, `build`, `ci`, `design`, `revert`
- 머지 충돌이 나면 임의로 해결하지 않는다. 충돌 파일과 원인을 사용자에게 알리고, 팀과 논의한 뒤 수정한다.
- 요청 전에는 커밋·푸시하지 않는다.
- 커밋 메시지에 `Co-Authored-By` 트레일러를 넣지 않는다.
