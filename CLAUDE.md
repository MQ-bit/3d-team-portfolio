# 팀 공용 Claude 지침 (초안, 팀 합의 전)

Unity 3D 팀 프로젝트다. 이 파일은 **팀 공용 규칙 파일**이고, 아래 규칙은 팀원 모두의 Claude에 적용된다.
개인 규칙과 세션 상태(진행 중인 작업, 메모)는 각자 `CLAUDE.local.md`에 관리한다.

## 작업 범위

- 본인이 맡은 파트의 파일만 수정한다. 담당 파트: (팀 확인 필요)
- 다른 사람이 작업 중인 씬·프리팹·스크립트는 수정하지 않는다.
- 요청 범위 밖의 기능, 옵션, 추상화는 추가하지 않는다.

## 공용 설정 (팀 합의 없이 수정 금지)

- Layer·Tag, `Assets/InputSystem_Actions.inputactions`
- 씬은 직접 고치기보다 프리팹으로 나눠 작업한다.
- `.meta` 파일은 에셋과 함께 커밋하고, 임의로 삭제·재생성하지 않는다.

## 폴더 구조 (`Assets/`)

`01.Scenes`, `02.Scripts`, `03.Prefabs`, `04.Art`, `05.Audio`, `06.ScriptableObjects`, `07.Fonts`, `08.Assets`. 새 파일은 해당 폴더에 둔다.

## Git

- 브랜치: `features/<기능명>`에서 작업하고 `develop`으로 머지한다.
- 커밋 접두어: `feat:`, `fix:`, `chore:`, `asset:`, `docs:` (기존 커밋 기준, 팀 확인 필요)
- 요청 전에는 커밋·푸시하지 않는다.
- 커밋 메시지에 `Co-Authored-By` 트레일러를 넣지 않는다.
