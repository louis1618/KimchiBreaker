# Kimchi Breaker

4인 1인칭 김장 파티 게임. Unity 6000.6.8f1, Windows 64-bit, P2P 호스트(Netcode for GameObjects + Unity Relay).

이 저장소에는 **예찬 담당 범위**(네트워크, 방 관리, 플레이어 컨트롤, 카메라, 게임 진행 루프)가 구현되어 있다.
남현 담당 콘텐츠(김장 재료, 스킬 효과, 추첨 연출, 정식 UI/아트/사운드)가 들어올 자리는 임시 구현과 연결 지점으로 비워 두었다.

---

## 1. 시작하기

1. Unity Hub 에서 **Unity 6000.6.8f1** 설치. 모듈은 **Windows Build Support (Mono)** 를 함께 선택한다.
2. 이 저장소를 받아 Unity Hub → Add → 저장소 폴더 선택.
3. 처음 열 때 패키지를 받느라 몇 분 걸린다. 콘솔에 빨간 오류가 없어야 정상이다.
4. 메뉴 **Kimchi Breaker → 프로젝트 점검** 을 눌러 "문제 없음" 이 나오는지 확인한다.
5. Play 를 누른다. 어떤 씬을 열어 두었든 항상 `Main` 씬에서 시작한다.

### 혼자 테스트하기
에디터와 개발 빌드에서는 1명으로도 게임을 시작할 수 있다.
메인 메뉴 → **직접 연결 방 열기** → 대기실에서 **게임 시작**.

### 여러 명 테스트하기 (한 PC)
1. **Window → Multiplayer → Multiplayer Play Mode** 에서 가상 플레이어(Player 2~4)를 켠다.
2. Play 를 누르면 창이 여러 개 뜬다.
3. 한 창에서 **직접 연결 방 열기**, 나머지 창에서 주소 `127.0.0.1` 로 **IP로 참가**.

### 다른 PC 와 테스트하기 (온라인)
온라인 방(방 코드, 공개 방 목록)은 Unity 의 중계 서버(Relay)와 방 목록 서비스(Lobby)를 쓰므로 한 번 설정이 필요하다.
연결 전에는 메인 메뉴의 온라인 버튼이 꺼져 있고 안내 문구가 보인다.

1. Unity Hub 와 에디터에 Unity 계정으로 로그인되어 있는지 확인한다.
2. **Edit → Project Settings → Services** 에서 조직(Organization)을 고르고 **Create project ID**(처음) 또는 기존 프로젝트를 골라 연결한다.
3. [Unity Cloud 대시보드](https://cloud.unity.com) → 해당 프로젝트 → **Multiplayer** 에서 **Relay** 와 **Lobby** 를 사용하도록 켠다(4인 규모는 무료 범위).
4. 연결하면 `ProjectSettings/ProjectSettings.asset` 의 `cloudProjectId` 가 채워진다. **이 파일을 커밋해서** 팀원도 같은 프로젝트 ID 를 쓰게 한다.
   팀원은 같은 조직에 초대해 두면 에디터에서 설정을 확인/변경할 수 있다.
5. 메인 메뉴 → **공개 방 만들기** 또는 **비공개 방 만들기** → 대기실에 표시되는 방 코드를 친구에게 알려 준다.

> 같은 공유기 안이라면 개발 빌드의 "같은 네트워크 허용" + IP 참가로도 테스트할 수 있다(Windows 방화벽에서 포트 7777 허용 필요).

### 조작
| 키 | 동작 |
|---|---|
| 마우스 | 시점 |
| W A S D | 이동 (라운드 진행 중에만) |
| 좌클릭 | 재료 때리기 |
| E / 우클릭 | 액티브 스킬 (라운드당 1회) |
| Esc | 일시 메뉴 (나가기, 방장은 게임 중단) |
| A D / ← → , Enter | 캐릭터 선택 화면에서 넘기기, 고르기 (Esc 는 돌아가기) |

### 빌드
메뉴 **Kimchi Breaker → Windows 빌드 (개발용 / 배포용)**. 결과는 `Builds/` 폴더.
배포용 빌드에서는 IP 직접 연결이 숨겨지고 온라인 방만 쓸 수 있다.

---

## 2. 게임 흐름

```
로딩 → 메인 메뉴 → 대기실 ─(방장 시작)→ 라운드 시작 연출(탑뷰→1인칭) → 라운드 진행(타이머)
      ↑                 ↑                                                        │
      │                 └──── 피날레(방장이 대기실 복귀) ←─ 목표 승수 달성 ←──┐    ▼
      └── 방 나가기                                                        결과 ← 추첨 ← 정산
                                                               (미달 시 다음 라운드 시작 연출로)
```

- 단계와 타이머는 **호스트만** 결정하고 모든 클라이언트에 같은 상태를 보낸다(`MatchSnapshot`).
- 라운드 승자: 김치를 가장 많이 모은 사람. 동점이면 그 개수에 먼저 도달한 사람.
- 추첨: 김치 1개 = 번호표 1장. 호스트가 암호학적 난수로 1장을 뽑고, 당첨자는 다음 라운드 1판 동안 스킬을 받는다.
- 정산(5초)·추첨(9초)·결과는 무대 연출로 보여 준다(11장 참고). 당첨 발표는 추첨 시간의 55% 시점.
- 진행 중 인원이 최소 인원(정식 2명)보다 적어지면 대기실로 돌아간다.

---

## 3. 폴더 구조

```
Assets/KimchiBreaker/
  Scripts/Core/       게임 규칙(엔진 무관 순수 C#). 상태 머신, 검증기, 난수, 닉네임 정리 등
  Scripts/Runtime/
    App/              GameBootstrap (시작점, 로딩 화면)
    Net/              NetworkSession(방/연결), MatchNetwork(진행 동기화), PlayerAvatar(플레이어)
    Gameplay/         IKimchiHittable(타격 대상 인터페이스), 임시 연습 재료와 스포너
    Presentation/     카메라 연출, 경기장, 임시 UI, 임시 캐릭터 모양
  Scripts/Editor/     에디터 메뉴(점검, 빌드)
  Resources/KimchiBreaker/Net/   네트워크 프리팹
  Scenes/Main.unity   유일한 씬
  Tests/EditMode/     규칙 테스트(Unity Test Runner 와 dotnet test 양쪽에서 실행)
Tools/                에디터 없이 쓰는 검증/생성 도구
```

---

## 4. 남현 님 작업 연결 가이드

모든 판정은 **서버(호스트)에서만** 한다. 클라이언트는 요청만 보내고, 결과는 동기화된 값으로 받는다.

### 4.1 김장 재료 (임시 `PracticeIngredient` 대체)
- 재료 프리팹에 `NetworkObject` + 재료 스크립트(`NetworkBehaviour`, `IKimchiHittable` 구현)를 붙인다.
- 물리로 굴러야 하면 `Rigidbody` + `NetworkTransform` + `NetworkRigidbody` 를 함께 붙인다(현재 연습 재료와 같은 구성).
- 플레이어가 클릭하면 서버가 거리/시야각/클릭 빈도를 검증한 뒤 `ServerApplyHit(in HitContext)` 를 호출한다.
  `HitContext` 에 때린 사람, 맞은 지점, 방향, 때린 사람의 스킬이 들어 있다.
- 막타로 완성되면 서버 코드에서 `MatchNetwork.Instance.ServerAwardKimchi(clientId, 개수)` 를 호출한다(황금 배추는 2~3).
- 숨김 HP 는 서버에만 두고, 클라이언트에는 진행도(예: `NetworkVariable<byte>`)만 보내 색을 바꾼다.
- 새 네트워크 프리팹은 `Resources/KimchiBreaker/Net/` 에 넣고 `NetworkPrefabCatalog` 의 목록에 경로를 추가한다.
- 스포너는 `PracticeIngredientSpawner` 를 대체하면 된다. 서버에서만 돌고, `MatchNetwork` 가 라운드 단계에 맞춰 호출한다.

### 4.2 스킬 효과
- 현재 장착 스킬: `MatchNetwork.Instance.Snapshot` 의 각 `PlayerSlot.Skill` (모든 피어), 서버는 `ServerGetSkill(clientId)`.
- 액티브 스킬 발동: 플레이어가 E/우클릭 → 서버가 검증(라운드 중, 보유, 1회) → 모든 피어에서
  `MatchNetwork.Instance.SkillActivated` 이벤트 발생(누가, 어떤 스킬, 조준 지점). 효과는 여기에 연결한다.
- 패시브 스킬(불꽃 고무장갑 등)은 서버의 타격 처리에서 `HitContext.AttackerSkill` 을 보고 적용한다.

### 4.3 화면/연출
- 단계 변화: `MatchNetwork.Instance.PhaseChanged` (이전, 새 단계).
- 표시할 데이터: `MatchNetwork.Instance.Snapshot` (단계, 남은 시간, 플레이어별 김치/번호표/승수/스킬, 당첨 번호 등).
  남은 시간은 `Snapshot.GetRemainingSeconds(MatchNetwork.Instance.ServerNow)`.
- 방 상태/오류 문구: `NetworkSession.Instance` (Status, LastError, RoomCode).
- 즉시 타격 피드백(효과음, 파티클): `PlayerAvatar.LocalHitPerformed` (내 클릭 즉시), 다른 사람 손동작은 `PlayerAvatar.HitAnimationPlayed`.
- 정산/추첨 무대(`LotteryStage`): 카메라가 볼 지점·흔들림은 `LotteryStage.Focus/Zoom/Shake`, 발표 시점은 `LotteryStage.IsRevealed(스냅숏, 시각)`.
  효과음을 붙일 때도 이 값을 쓰면 화면과 소리가 맞는다.
- UI(`GameUI`), 캐릭터(`AvatarVisuals`), 경기장(`ArenaBuilder`), 무대(`LotteryStage`)는 통째로 교체해도 네트워크 동작에 영향이 없다.

---

## 5. 보안/안정성 설계

- **호스트 권한**: 점수, 타이머, 막타, 추첨, 승패는 호스트만 결정한다. 클라이언트는 NetworkVariable 을 쓸 수 없다.
- **요청 검증**: 클라이언트 → 서버 RPC 는 모두 보낸 사람(위조 불가) 확인, 단계/권한/값 범위 확인을 거친다.
  서버 → 클라이언트 RPC 는 서버만 호출할 수 있게 막았다.
- **이동 검증**: 플레이어 위치는 서버가 속도·범위·단계를 검사해 인정한 값만 다른 사람에게 보낸다. 순간이동/속도 조작은 되돌려진다.
- **타격 검증**: 서버가 서버 기준 위치에서 거리와 시야각을 다시 계산한다.
- **요청 빈도 제한**: 요청 종류별 토큰 버킷. 비정상 요청이 쌓이면 자동으로 내보낸다.
- **접속 승인**: 접속 데이터 크기/형식, 게임 버전, 인원, 진행 중 여부를 확인한다. 거절 사유는 정해진 코드로만 보낸다.
- **닉네임**: 제어 문자, 보이지 않는 문자, 결합 문자, 태그 기호를 제거하고 길이를 제한한다(서버와 화면 양쪽).
- **통신**: 온라인 방은 Relay + DTLS 암호화. IP 직접 연결은 개발 빌드에서만 열린다.
- **예외 격리**: 화면/연출 쪽 코드에서 예외가 나도 네트워크 처리는 계속되도록 이벤트 호출을 보호했다.

호스트 자신의 부정행위는 P2P 호스트 구조상 막을 수 없다(호스트가 곧 서버). 공개 대회 수준의 공정성이 필요해지면 전용 서버로 옮겨야 한다.

---

## 6. 검증 도구 (에디터 없이 실행)

```bash
# 게임 규칙 테스트 161개 (.NET 8 SDK 필요)
dotnet test Tools/CoreTests

# 프로젝트 전체 컴파일 검사 (패키지 포함, Unity 에디터 설치 경로 필요)
python3 Tools/CompileCheck/compile_check.py --editor "<Unity 설치 경로>/Editor"

# Netcode 코드 생성(RPC/NetworkVariable) 검사 — Unity 에서만 보이는 오류를 미리 잡는다
python3 Tools/ILPPCheck/run_ilpp_check.py --editor "<Unity 설치 경로>/Editor"

# .meta / 네트워크 프리팹 / Main 씬 다시 생성 (Unity 에서 프리팹을 직접 고치기 시작했다면 --skip-content)
python3 Tools/AssetGen/generate_assets.py
```

Unity 안에서는 **Window → General → Test Runner → EditMode** 에서 같은 규칙 테스트를 돌릴 수 있다.

---

## 7. 캐릭터

플레이어 캐릭터 6명 + 추첨 NPC 김치전사. 원본은 `Art/Characters/Source/`(GLB, 표정 텍스처, 미리보기 `index.html`).

| 번호 | id | 이름 |
|---|---|---|
| 0 | granny | 김장 할머니 |
| 1 | visor | 부녀회장 아줌마 |
| 2 | uncle | 난닝구 삼촌 |
| 3 | soldier | 휴가 나온 군인 아들 |
| 4 | hoodie | 끌려온 중2 손주 |
| 5 | curler | 구루프 며느리 |
| NPC | warrior | 김치전사 (추첨 단계에만 등장) |

- **선택**: 방에 들어가면 캐릭터 선택 화면이 자동으로 열린다(대기실의 "캐릭터 고르기"로 다시 열 수 있다).
  가운데 무대에 캐릭터가 크게 서 있고, 좌우 화살표(또는 A/D, 방향키)로 한 명씩 넘기며 Enter/버튼으로 고른다. 마우스로 끌면 돌려 볼 수 있다.
  이미 다른 사람이 고른 캐릭터는 "OO 님이 골랐어요" 로 표시되고 고를 수 없다. 고르면 캐릭터가 환호한다.
  한 사람당 한 캐릭터(먼저 고른 사람 우선), 처음에는 자리 번호와 같은 캐릭터가 정해진다.
  서버가 대기실 단계/목록 범위/중복을 검사한다. 번호는 네트워크로 오가므로 목록 순서를 바꾸지 말 것(새 캐릭터는 뒤에 추가).
- **동작**: 이미 동기화되는 값만 보고 각 PC 가 같은 규칙으로 움직인다(캐릭터 연출용 추가 통신 없음).
  걷기/대기 = 이동 속도, 때리기(좌우 번갈아) = 타격 신호, 고개 = 시선 각도, 환호 = 라운드/최종 승자, 재채기 = 고춧가루 스킬.
- **표정**: 얼굴 텍스처(4x2 아틀라스)의 오프셋으로 바꾼다. 기본/웃음/화남/놀람/집중/신남/재채기/눈감음.
- **1인칭**: 내 캐릭터는 그림자만 남기고 고무장갑 손만 보인다. 카메라 높이는 캐릭터 키와 무관하게 같다(공정성).
- **안전장치**: 모델/동작이 빠져 있으면 경고를 남기고 기본 도형으로 대신한다. 모델 방향과 크기는 실행 시 한 번 측정해 바로잡는다.
- **가져오기 설정**: `CharacterImportSettings` 가 자동으로 적용한다(Generic 뼈대, 반복 동작, 얼굴 텍스처 Point 필터).
  처음 열면 캐릭터 FBX/PNG 의 `.meta` 에 설정이 기록되므로 **그 변경을 커밋**한다.
- **원본을 고쳤을 때**: Blender 4.x 가 있으면 `python3 Tools/CharacterImport/convert_all.py` 로 다시 변환·검증한다.

## 8. 남현 님 브랜치와의 통합 상태

`integration/characters` 는 `feature/gameplay-art` 위에 네트워크 작업을 합친 브랜치다.

- 게임의 시작 씬은 `Assets/KimchiBreaker/Scenes/Main.unity`(빌드 목록 첫 번째)이고, 네트워크 판정 흐름은 여기서 돈다.
- 남현 님의 씬(InGame, Draw, Result 등), 모델, 스크립트는 **하나도 지우지 않았고 그대로 들어 있다**.
  네트워크 Main 씬이 처음에는 기본 도형만 쓰고 있었을 뿐이며, 지금은 모델을 Main 씬에도 연결했다(10장).
- 아직 남은 연결: 남현 님 재료 판정 로직 → `IKimchiHittable`(현재는 배추 모델을 입힌 연습 재료), 스킬 효과 → `SkillActivated`.
- 프로젝트 설정 충돌은 남현 님 쪽 값을 유지했고, 네트워크 패키지와 백그라운드 실행만 추가했다.

## 9. 화면(UI)

UI Toolkit 으로 만든 "김장 B급 코믹" 테마. 핑크 김장포대 · 고춧가루 빨강 · 배추 연두 · 옹기 갈색 · 양은대야 은색, 두꺼운 외곽선과 눌리는 입체 버튼.

| 파일 | 역할 |
|---|---|
| `Assets/KimchiBreaker/Resources/KimchiBreaker/UI/GameUI.uxml` | 모든 화면의 구조(로딩, 메뉴, 진행 중, 대기실, HUD, 시작 카운트다운, 정산/결과, 추첨, 피날레, 일시 메뉴, 알림) |
| `.../UI/KimchiUI.uss` | 스타일(색은 맨 위 `:root` 변수에서 한 번에 바꿀 수 있다) |
| `.../UI/KimchiTheme.tss` | Unity 기본 런타임 테마 |
| `.../UI/Fonts/` | Black Han Sans(제목/숫자), Jua(본문). 둘 다 SIL OFL 무료 글꼴, 라이선스 파일 동봉 |
| `Scripts/Runtime/Presentation/GameUI.cs` | 화면 전환과 데이터 연결. 게임 로직은 `NetworkSession`/`MatchNetwork` 공개 API 로만 호출 |

- 버튼은 키보드 포커스를 받지 않는다(게임 중 스페이스/엔터로 버튼이 눌리지 않게).
- 이름표는 다른 플레이어 머리 위에 따라다니고, 김치를 얻으면 "+1 김치!" 와 점수칩이 튀어 오른다.
- **에디터 없이 디자인 확인**: `python3 Tools/UIPreview/preview.py --out <폴더>` 가 같은 UXML/USS 를 브라우저로 그려
  화면별 스크린샷을 만든다(Playwright 필요, 근사 미리보기). 좌석/칩처럼 반복되는 구조는 `Tools/UIPreview/build_uxml.py` 로 생성한다.

## 10. 남현 님 모델 연결 (ArtCatalog)

남현 님 모델은 원래 위치(`Assets/3d_models`, `Assets/Prefabs`)에 그대로 두고, `Resources/KimchiBreaker/ArtCatalog.asset` 이 참조만 한다.
네트워크 Main 씬은 이 목록을 보고 **보이는 부분(메시/재질)만 복제**한다. 남현 님 스크립트·콜라이더는 복제하지 않으므로 판정은 그대로 서버가 한다.

| 모델 | 쓰이는 곳 | 없을 때 |
|---|---|---|
| `KimjangMat` (김장매트) | 경기장 바닥/테두리. 판정용 벽은 보이지 않게 남겨 둔다 | 기본 도형 매트 |
| `NapaCabbage` (배추) | 연습 재료 겉모습. 양념이 묻을수록 빨갛게, 황금 배추는 금빛 | 공 모양 |
| `SkillJar` (장독대) | 정산/추첨 무대의 장독대 | 둥근 항아리 도형 |
| `RubberGloveHands` (고무장갑) | 1인칭 손. 클릭하면 남현 님 `LocalRubberGloveHands.PlaySwing` 으로 휘두른다 | 캐릭터 기본 장갑 |

- `ArtCatalog.asset` 은 `python3 Tools/AssetGen/generate_assets.py --art-only` 로 다시 만든다(모델 GUID 를 읽어 연결).
- 고무장갑은 `Assets/Scripts`(Assembly-CSharp)에 있어서 `Assets/Scripts/Integration/RubberGloveHandsBridge.cs` 가 시작할 때 연결해 준다.
- 남현 님 `LocalRubberGloveHands.cs` 는 한 줄만 바꿨다: 외부에서 `PlaySwing` 을 부르는 방식일 때 카메라 경고를 띄우지 않게.
- 모델 크기와 방향은 실행 시 메시 크기를 재서 맞추므로, 원본 모델을 고쳐도 코드는 바꿀 필요가 없다.

## 11. 정산 · 김치전사 추첨 무대

모든 움직임은 "단계 시작 후 지난 시간"과 이미 동기화된 스냅숏만으로 계산한다. 추가 통신이 없고, 중간에 들어와도 그 순간 장면부터 보인다.

1. **정산(5초)**: 매트 가운데서 장독대가 통통 튀며 솟아오른다. 각 자리에서 좌석 색 번호표가 포물선을 그리며 장독대로 쏙쏙(김치 1개 = 1장),
   들어갈 때마다 장독대가 출렁이고 안의 김치가 차오른다. 화면 위에는 "정산! 김치 1개 = 번호표 1장", 아래에는 라운드 승자.
2. **추첨(9초)**: 경기장 조명이 어두워지고 장독대에 스포트라이트. 김치전사가 하늘에서 쿵! 떨어지고(먼지, 화면 흔들림) 포즈를 잡은 뒤
   장독대를 휘휘 섞는다(번호표가 안에서 소용돌이, 점점 세게 흔들림, "두근두근..."). 55% 시점에 황금 번호표를 번쩍 뽑아 올리고
   반짝이 + 당첨자 색 꽃가루가 터지며 당첨자 자리에 조명. 화면에는 당첨 번호표와 다음 라운드 스킬 카드가 올라온다.
   플레이어 캐릭터도 반응한다(발표 전 집중, 당첨자는 환호, 나머지는 깜짝).
3. **결과**: 황금 번호표가 당첨자에게 날아가고, 김치전사는 웅크렸다가 하늘로 점프해 퇴장, 장독대는 바닥으로 들어가며 조명이 돌아온다.

- 카메라는 내 자리 뒤 어깨 너머로 빠졌다가(`CameraDirector`) 결과 화면에서 다시 1인칭으로 돌아온다. 김치전사는 각 PC 에서 내 쪽을 바라본다.
- 단계 시간은 `MatchSettings`(`SettlementSeconds` 5, `LotterySeconds` 9)에서 바꾼다. 연출은 시간에 맞춰 자동으로 늘어나거나 줄어든다.
