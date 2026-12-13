# GhostHunter 문서 인덱스

이 폴더는 **에이전트와 사람이 공유하는 단일 진실 원천(SSOT)** 이다.
루트의 [CLAUDE.md](../CLAUDE.md) / [AGENTS.md](../AGENTS.md)가 이 인덱스를 통해 컨텍스트를 로드한다.

> **2026-08-19 개편.** `01~09` 번호 문서 체계를 카테고리 트리로 재편했다.
> 프로토타입에서 본 프로젝트로 승격하면서 규약·프로세스 층(`conventions/`, `workflow/`, ADR)을 새로 얹었다.
> 마이그레이션 진행 상황은 [project/roadmap.md §2](project/roadmap.md).

---

## 1. 문서 맵

```
docs/
├── README.md                       ← 지금 이 파일 (인덱스 & 규칙)
├── project/                        무엇을 만드는가
│   ├── overview.md                 프로젝트 개요·목표·범위
│   ├── gdd.md                      게임 디자인 문서
│   ├── sanity-system.md            (개편 완료 · 역사 기록) 과거 정신력 시스템 — 2026-11-29 `death-system.md` HP 시스템으로 전환됨
│   ├── ghost-system.md             귀신 공통 상태·정신력 연동·어택·탐지·추격 규칙
│   ├── ghost-base.md               베이스 귀신(튜토리얼) — '뒤돌아보지마' 기믹·공격 시선 조건·미결정, Tutorial 한정 구현
│   ├── ghost-dino.md               박치기 공룡 귀신 — 추격·돌진 준비·돌진·스턴 사이클, 가구 내구도 피해(FD-7 예외), 어택 종료 예외·미결정
│   ├── ghost-inker.md              명령(인커) 귀신 — 명령 글씨(닦기·위반 시 정신력 10%·갑툭튀)·초자연현상 2종(문틈 응시·벽 글씨 쓰기), 원문 0.1·Stage1 랜덤 스폰 구현(임시 해석)
│   ├── ghost-ai-experiments.md     귀신 AI 실험 토글·단서 기억·수색·예측·가구 소음·공포 간격·검증
│   ├── mole-skill-system.md        두더지 스킬(탐지·굴착) 공통 규칙·판정·쿨타임·UI — 저장소 반영 1.2
│   ├── headlamp-system.md          기본 장착 헤드라이트(원문 "손전등" 0.1) — F키·배터리·드릴카 충전·충전 UI·효과음
│   ├── lift-system.md              리프트(승강 발판) — 상승·하강 버튼·정지 포인트·막힘·본체 밀기, 원문 1.0(2026-11-02)·Tutorial/Stage1 배치
│   ├── theft-system.md             도둑질·입 운반 — F 물기·R 뱉기·끌기·용량 게이지·반출 정산, 원문 1.1(2026-11-26)·구현(2026-11-27)
│   ├── pause-menu-system.md        일시정지 메뉴·호스트 연결 끊김 규칙 — 구현됨, 수동 검증 대기
│   ├── quick-slot-system.md        퀵슬롯 규칙·맨손 + 아이템 5칸·채우기·끌어 옮기기
│   ├── cleaning-system.md          랜덤 얼룩·진행도(대걸레 삭제로 닦기 수단 TBD)
│   ├── furniture-multidriver-system.md  가구 분해·조립 아이템 — 1.3(2026-10-29) 분해 = 큰 가구 → 짐더미 1개, 조립은 MD-14 재정의 대기
│   ├── furniture-durability-system.md   가구 내구도 — 수직 상대 속도·초기값·복구 승인, 코드 구현·Unity 검증 대기
│   ├── death-system.md           HP 0~100·공격 4단계 피해·회복·3초 무적·죽음 판정·연출·시체·치료비·전멸 — **기획 0.2 구현 완료(2026-11-29)**
│   ├── revival-system.md         부활 의식 — 소환진·촛불 5개·타이밍 점화·폐급 두더지
│   ├── stage-system.md           스테이지 시작·종료·정산·호스트 이전 — 기획 1.0과 2026-09-27 확정 사항
│   ├── stage2.md                 Stage1 다음 씬 — 원본 OBJ 맵·물리 가구·필수 배선·검증
│   ├── spectator-system.md         사망 후 능력 제한·자유시점·생존자 관전 — 코드 구현, Play 검증 대기
│   ├── voice-chat-system.md        근접 음성 채팅(마이크) — 25m XZ 역거리 감쇠·벽 가림·층 차단, 기획 0.5 (선행 결정 4건 확정)
│   ├── roadmap.md                  마일스톤 & 태스크 보드
│   └── roadmap-history.md          완료 이력 — 완료 시 맨 위에 추가만, 작업 시작 시 읽지 않는다
├── architecture/                   어떻게 구성되는가
│   ├── overview.md                 폴더·어셈블리·씬·런타임 구조
│   ├── networking.md               Netcode for GameObjects 규약
│   ├── steam.md                    Steam 연동 (Facepunch.Steamworks)
│   ├── player-controller.md        1인칭 이동·시점·문 상호작용
│   ├── furniture-physics.md        가구 오브젝트·물리·아웃라인
│   ├── ghost-prototype.md           귀신 P1 상태·탐지·추격·HUD 스폰
│   ├── sanity-system.md             정신력 네트워크·집계·연동 API
│   ├── map-generation.md           맵 생성 시스템 v0.4 (House / Floor / Room Preset / Spawn Point / Target Furniture Type·Count)
│   ├── map-generation-history.md   맵 생성 과거 기록(삭제된 생성기·A안 배율·v0.3 비교) — 현재 규칙 아님
│   ├── pause-menu.md                일시정지 메뉴·연결 끊김 배선·권위·검증 — 구현됨, 수동 검증 대기
│   ├── quick-slot.md                퀵슬롯 휠 구현 — 입력 잠금·칸 배치·장착 전달
│   ├── headlamp.md                  헤드라이트 권위·복제·땅굴/은신 판정·조명 배치
│   ├── lift-system.md               리프트 구현 — 발판 분리 구동·막힘 판정·플레이어 탑승·본체 밀기(가구 정의 확장)·씬 배치 기록
│   ├── theft-system.md              입 운반 구현 — PlayerMouth·FurnitureGrabTarget 상태·서버 끌림 물리·귀중품 RPC·반출 정산·회복 테두리
│   ├── cleaning-system.md           서버 얼룩 상태·청소 검증·씬 풀·설치/검증
│   ├── furniture-multidriver.md     분해(짐더미 형태 전환 `FurnitureBundle`·코드 생성 메시)·조립 서버 판정·씬 풀 재배치·행동 시간 HUD — 손목 애니메이션·실루엣 렌더링 미구현
│   ├── death-system.md              사망 연출·시체 물리·전멸 결과 데이터 흐름
│   └── decisions/                  ADR (기술 결정 기록)
├── conventions/                    어떻게 쓰는가
│   ├── code-style.md               C# / Unity 코딩 규약
│   ├── unity-assets.md             씬·프리팹·SO·네이밍 규약
│   └── git.md                      브랜치·커밋·PR 규약
└── workflow/                       어떻게 일하는가
    ├── development-loop.md         작업 절차 & 완료 기준(DoD)
    ├── testing.md                  테스트 전략 & 실행법
    ├── spectator-implementation-prompt.md 사망 후 관전 구현 모델용 작업 지시
    ├── furniture-multidriver-implementation-prompt.md 가구 분해·조립 구현 모델용 작업 지시
    └── playbooks.md                반복 작업 레시피
```

## 2. 문서별 요약

| 문서 | 답하는 질문 | 갱신 트리거 |
| --- | --- | --- |
| [project/overview.md](project/overview.md) | 이 게임은 무엇이고 어디까지 만드는가 | 범위·플랫폼·목표 변경 |
| [project/gdd.md](project/gdd.md) | 규칙, 루프, 시스템, 밸런스는 | 게임 디자인 결정 |
| [project/sanity-system.md](project/sanity-system.md) | (개편 예정) 현행 개인·팀 정신력은 어떻게 계산·증감·표현되는가 | 정신력 → HP 개편(death-system.md) 진행·정리 |
| [project/ghost-system.md](project/ghost-system.md) | 귀신은 어떤 상태를 가지고 언제 어택하는가 | 귀신 공통 규칙·수치·판정 변경 |
| [project/ghost-base.md](project/ghost-base.md) | 튜토리얼 귀신은 시선에 어떻게 멈추고 언제 공격하는가 | 베이스 귀신 규칙·수치·적용 스테이지 변경 |
| [project/ghost-dino.md](project/ghost-dino.md) | 박치기 귀신은 언제 돌진을 준비하고 무엇에 부딪히면 어떻게 되는가 | 박치기 규칙·수치·적용 스테이지·충돌 처리 변경 |
| [project/ghost-inker.md](project/ghost-inker.md) | 인커는 어떤 명령 글씨를 언제 남기고, 닦거나 어기면 어떻게 되는가 | 명령 글씨 규칙·현상 2종 수치·IK-1~18 확정 |
| [project/mole-skill-system.md](project/mole-skill-system.md) | 플레이어는 어떤 스킬을 언제 쓰고 어떻게 끝나는가 | 스킬 규칙·수치·연출 변경 |
| [project/headlamp-system.md](project/headlamp-system.md) | 헤드라이트는 언제 켜지고 배터리는 어떻게 줄고 차는가 | 헤드라이트 규칙·수치·UI·효과음 변경 |
| [project/lift-system.md](project/lift-system.md) | 리프트는 어떻게 오르내리고, 막히면 어디서 서며, 본체는 어떻게 미는가 | 리프트 규칙·치수·배치·버튼 입력(LF-Q1) 변경 |
| [project/theft-system.md](project/theft-system.md) | 재물(가구·귀중품)을 어떻게 물고 뱉어 옮기고, 반출하면 어떤 돈·정신력·UI 변화가 생기는가 | 도둑질·입 운반 규칙·UI 규격·[TEMP] 값·미결정(TH-Q1~15) |
| [project/pause-menu-system.md](project/pause-menu-system.md) | 매치를 어떻게 떠나고, 끊기면 무엇을 보는가 | 일시정지 메뉴·나가기·끊김 규칙 변경 |
| [project/quick-slot-system.md](project/quick-slot-system.md) | 퀵슬롯 휠은 언제 열리고 무엇을 담는가 | 퀵슬롯 규칙·슬롯 구성 변경 |
| [project/furniture-multidriver-system.md](project/furniture-multidriver-system.md) | 큰 가구를 어떻게 분해해서 옮기고 다시 조립하는가 | 분해(짐더미)·조립 규칙, 아이템 내구도 |
| [project/furniture-durability-system.md](project/furniture-durability-system.md) | 가구 내구도는 언제 얼마나 깎이고 0이 되면 어떻게 되는가 | 충돌 파손 규칙·수치·0 도달 결과(FD-1~12) 확정 |
| [project/death-system.md](project/death-system.md) | HP(0~100)·피격 피해량·회복·3초 무적과 사망·시체·치료비·전멸을 어떻게 처리하는가 | HP·사망·시체·전멸·치료비·정신력 개편(DT-1~10) 변경 |
| [project/revival-system.md](project/revival-system.md) | 시체를 소환진에 놓고 촛불 5개를 점화해 어떻게 부활하고 폐급이 되는가 | 부활 의식·촛불·폐급 규칙 변경 |
| [project/stage-system.md](project/stage-system.md) | 한 판을 어떻게 시작·종료·정산하고 호스트 이탈 후 이어 가는가 | 시작·종료·정산·세션 이전 규칙 변경 |
| [project/stage2.md](project/stage2.md) | Stage2 원본 맵·가구·드릴카·청소·귀신·부활의 배선과 검증 | Stage2 씬·가구 배치 변경 |
| [architecture/death-system.md](architecture/death-system.md) | 임시 시체와 전멸 결과를 어떻게 동기화하는가 | 죽음 구현·검증 변경 |
| [project/spectator-system.md](project/spectator-system.md) | 사망 후 무엇을 할 수 있고 두 관전 모드는 어떻게 전환하는가 | 사망·관전 규칙 확정 및 구현 |
| [project/voice-chat-system.md](project/voice-chat-system.md) | 마이크 음성이 거리·벽·층에 따라 어떻게 들리는가 | 음성 감쇠·가림·전송 규칙(VC-1~20) 확정 및 구현 |
| [workflow/spectator-implementation-prompt.md](workflow/spectator-implementation-prompt.md) | 구현 모델에 관전 기능 작업을 어떻게 지시하는가 | 관전 기획·구현 전제 변경 |
| [workflow/furniture-multidriver-implementation-prompt.md](workflow/furniture-multidriver-implementation-prompt.md) | 구현 모델에 가구 분해·조립 작업을 어떻게 지시하는가 | 멀티 드라이버 기획·MD 확정·선례 구현 변경 |
| [project/roadmap.md](project/roadmap.md) | 지금 무엇을 하고 있고 다음은 무엇인가 | 태스크 시작/완료 시 |
| [architecture/overview.md](architecture/overview.md) | 코드와 에셋은 어디에 어떻게 놓이는가 | 폴더·어셈블리·씬 추가 |
| [architecture/networking.md](architecture/networking.md) | 무엇을 서버가 정하고 무엇을 동기화하는가 | 네트워크 객체·RPC 추가 |
| [architecture/steam.md](architecture/steam.md) | Steam 초기화·로비·연결은 어떻게 하는가 | Steam 연동 코드 변경 |
| [architecture/player-controller.md](architecture/player-controller.md) | 1인칭 이동·시점·입력은 | 컨트롤러·입력 매핑 변경 |
| [architecture/furniture-physics.md](architecture/furniture-physics.md) | 던져지는 대상은 어떻게 생겼는가 | 가구 물리·아웃라인 변경 |
| [architecture/sanity-system.md](architecture/sanity-system.md) | 정신력은 어디서 확정·복제·집계되는가 | 정신력 코드·배선·연동 변경 |
| [architecture/map-generation.md](architecture/map-generation.md) | 집·층·방·스폰 포인트·작업 대상 가구의 종류와 개수는 어떻게 정하는가 — [HousePlanB·C 도면 비교](architecture/map-generation.md#house-plan-bc) | 맵 생성 규칙 변경, 기획서 개정·도면 추가 |
| [architecture/pause-menu.md](architecture/pause-menu.md) | 메뉴·끊김 처리는 어떤 서비스를 거치고 무엇을 검증하는가 | 세션 종료 경로·메뉴 배선 변경 |
| [architecture/quick-slot.md](architecture/quick-slot.md) | 퀵슬롯 휠의 입력 잠금·선택 계산·UI는 어떻게 구성되는가 | 퀵슬롯 배선·잠금 규칙 변경 |
| [architecture/headlamp.md](architecture/headlamp.md) | 헤드라이트 상태는 누가 정하고 귀신 판정에 어떻게 들어가는가 | 헤드라이트 코드·배선·판정 변경 |
| [architecture/lift-system.md](architecture/lift-system.md) | 리프트 상태는 누가 정하고, 발판·탑승·막힘은 어떻게 구현되며, 씬 어디에 놓였는가 | 리프트 코드·프리팹·배치·검증 변경 |
| [architecture/theft-system.md](architecture/theft-system.md) | 물기·뱉기·끌기는 누가 확정하고 어떻게 복제되며, 반출 정산·테두리는 어떻게 연결되는가 | 입 운반·정산 구현 변경 |
| [architecture/decisions/](architecture/decisions/README.md) | 왜 이렇게 골랐는가 | 되돌리기 비싼 선택 발생 시 |
| [conventions/code-style.md](conventions/code-style.md) | C# 코드를 어떻게 쓰는가 | 규약 합의 변경 |
| [conventions/unity-assets.md](conventions/unity-assets.md) | 에셋 이름·구조·설정은 | 에셋 파이프라인 변경 |
| [conventions/git.md](conventions/git.md) | 커밋·브랜치·PR은 | 협업 방식 변경 |
| [workflow/development-loop.md](workflow/development-loop.md) | 작업은 어떤 순서로, 언제 끝나는가 | 프로세스 변경 |
| [workflow/testing.md](workflow/testing.md) | 무엇을 어떻게 테스트하는가 | 테스트 전략 변경 |
| [workflow/playbooks.md](workflow/playbooks.md) | 이 작업 유형의 표준 절차는 | 반복 패턴 발견 시 |

## 3. 문서 작성 규칙 (에이전트가 읽기 좋은 문서)

1. **선언형으로 쓴다.** "~하는 것이 좋다" 대신 **MUST / SHOULD / MUST NOT**을 쓴다.
2. **한 문서는 한 관심사만** 다룬다. 길어지면 쪼개고 인덱스를 갱신한다.
3. **미확정은 `TBD`로 명시**한다. 빈칸이나 그럴듯한 추측으로 채우지 않는다.
   - `TBD` 항목은 에이전트가 임의로 확정하지 않는다 → 사용자에게 질문.
   - 설계상 열려 있는 선택지는 `> **미결정:**` 블록으로 남긴다. **무엇을 모르는지가 정보다.**
4. **예시는 실제 코드 경로**로 쓴다. 가상의 파일명을 쓰지 않는다.
5. **중복 금지.** 같은 사실은 한 문서에만 두고 나머지는 링크한다.
6. **설계가 바뀌면 코드와 같은 커밋에서 문서를 고친다.** "나중에 정리"는 안 한다.
7. 수치(힘·거리·시간)는 문서에 "초기값"으로 적되, 최종 권위는 `ScriptableObject` 설정 에셋에 있다.
8. 문서 하단에 `최종 갱신` 날짜를 남긴다.

## 4. 상태

| 문서 | 상태 |
| --- | --- |
| project/overview.md | 🟡 본게임 범위 반영 — 정신력 코어 구현, 게임 루프·승패와 귀신 원문 0.3의 잔여 규칙 TBD |
| project/gdd.md | 🟡 던지기·정신력 방향과 귀신 원문 0.3 요약 반영, 승패·루프·귀신 세부 충돌 TBD |
| project/sanity-system.md | ⚪ **HP 시스템으로 개편 완료(2026-11-29).** 본문은 과거 정신력 1.1 역사 기록이며, 현행 HP 규칙은 `project/death-system.md`, 구현은 `architecture/death-system.md` |
| project/ghost-system.md | 🟡 **2026-11-07 임시 해석 구현** — 청소 40% 일회성 강제 어택(G-22)·0~30 계속 어택(G-9)·`GhostDifficulty`·쉬움 사망 종료(G-23)·어택 시작 7m 스폰(G-30)·말소리 소음(G-27④)·고위험 탐지 임시 수치(G-18). 컴파일·EditMode·PlayMode 통과, 실제 Stage1 체감·음성 클라이언트 왕복·난이도 선택 UI 미검증. 손민지 원문 **0.4** 반영(2026-11-06) — 귀신 움직이는 로직(소리 조사·층 활동량·소음 7단계·플레이어 없을 때 7m 스폰, §9.6, 수치 G-27~30 대기). 소리 조사·층 활동량은 [TEMP] 구현, 7m 스폰·음성 소음은 미구현. 이전 0.3(2026-11-01) — 자연 진정 40초·조기 종료 60초 이내·청소 40~50% 일회성 강제 어택·쉬움 난이도 사망 시 종료·튜토리얼 시야 축소. 자연 진정·조기 종료·Tutorial 시야는 코드 반영, 청소 일회성·난이도 사망 종료는 §12.3에 차이 기록·G-22~26 결정 대기 |
| project/ghost-dino.md | 🟡 **구현(2026-11-07, Stage1·ProtoTypeGame `_Default` 에셋에 켬)** — 사이클 상태 기계 EditMode 14건·실제 컨트롤러 PlayMode 7건 통과. 실제 Stage1 돌진 장면·예고 연출(몸 조명만)·다인·난이도별 속도 미검증, 임시 해석·미결정 BD-1~15 확인 대기 |
| project/ghost-inker.md | 🟡 **구현(2026-11-14, 임시 해석)** — Stage1 시작 때 기본·인커 무작위, Hub(Tab)에서 귀신 종류 교체·인커 현상 즉시 실행. 원문에 없는 IK-1~18 은 §8 임시 해석으로 구현, 결정 대기. 자동 검증 통과, 실제 Stage1 화면·다인·합성음 미검증 |
| project/ghost-base.md | 🟡 **Tutorial 한정 구현(2026-11-01)** — 컴파일·상태 기계 EditMode 통과, 실플레이·다인·정지 연출 미검증. 정지 유발 범위·속도 대상·해제 사유 등 임시 해석 BG-2·5·6·7·8 확인 대기 |
| project/mole-skill-system.md | 🟢 **굴착: 기획서 1.0 규칙 구현 완료** (2026-09-05) — 키 T · 유지 5초 · 쿨타임 10초 · 조작 전부 잠금 · 감지 상태 매몰 시 은신 무효. 🟡 **탐지·공통 UI 코드 스캐폴드 + 시전 파란빛 오버레이 부분 구현** — Q·활성 판정·5초·10초·색상별 활성 마커·탐지/굴착 동시 게이지. **벽 투시는 없다**(시야에 보이는 표면만, 2026-09-05 확정). `Game` 씬·`Player` 프리팹·아이콘 배선은 정적 확인됐고 수동 Play 검증 대기, 손·레이저 포인터 애니메이션과 작업 시스템의 실제 대상 정의는 MS-14·MS-5. 마지막 완료 복제 batchmode EditMode **165/172**(탐지 신규 전부 통과 — 상태 머신 float 오차 버그 1건을 잡아 수정), 최신 재시도는 Licensing/오프라인 Git 패키지 단계에서 테스트 XML 전에 차단. 실패 1·skip 6은 복제 환경의 에셋 임포트 문제 |
| project/theft-system.md | 🟡 **원문 1.1 반영·구현(2026-11-27).** 도둑질 콘셉트·입 운반·좌클릭 잡기 제거 확정. 재물 배치(TH-Q4)·볼 연출(TH-Q13)·재물별 수치(TH-Q14) 등 대기 |
| project/lift-system.md | 🟡 **원문 1.0 반영·구현(2026-11-06).** 버튼 입력 원문 불일치 LF-Q1은 우클릭 임시, 속도·밀기 세기 등 LF-6~12 임시값. Tutorial·Stage1 임시 개구부(LF-Q2) 레벨 확정 대기 |
| project/pause-menu-system.md | 🟢 **규칙 확정 + 구현 완료.** PM-1~15 전부 확정. 설정 화면 **내용**(PM-6)만 설정 시스템 기획서로 이월 / 수동 검증 대기 |
| project/quick-slot-system.md | 🟢 **2.0 전면 개편(2026-12-13).** 맨손 + 아이템 5칸·아이콘(하단 슬롯바는 뺌). 청소 처리 `TBD`, 실기 미확인 |
| project/cleaning-system.md | 🟡 **랜덤 얼룩·HUD 초기화 구현. 2026-12-13 대걸레 삭제 — 닦기 수단 `TBD`.** 정식 얼룩 규칙·진행도는 미정 |
| project/furniture-multidriver-system.md | 🟡 **1.1(2026-09-13) — 우클릭 유지·중앙 원형 게이지로 수정·구현.** MD-1·2·5·9·10·11·12 확정, FM-IMPL-1~3 + FM-IMPL-4 행동 UI 구현. 손목 애니메이션·실루엣 렌더링·원격 검증 남음. MD-3·4·6·13 여전히 TBD, 설명 이미지 2장 저장 대기 |
| project/furniture-durability-system.md | 🟡 **0.3(2026-09-15).** 수직 상대 속도·초기값·F1/R 복구 승인. 코드·테스트 추가, C# 빌드 통과. Unity 실행·Host/Client 검증 대기. 제품 연출·정산 보류 |
| project/death-system.md | 🟡 **기획 0.2 구현·자동 검증 완료(2026-11-29)** — HP 0~100·공격 4단계(−20/−35/−50/−75)·3초 무적·`HealthHud`·부활 HP(100/50)·모니터/노이즈/테스트베드/반출회복 제거. EditMode 775/775 · 관련 PlayMode 94/94 통과. 실화면·Steam 2PC 미검증, 잔여 `DT-8~DT-10` 대기 |
| project/spectator-system.md | 🟡 **사망 후 특수능력 제한 + 자유시점/생존자 관전 코드 구현.** 죽음 연출 연결, Host/Client Play 검증 대기 |
| project/roadmap.md | 🟢 M0~M7 + 마이그레이션 보드, M8 기획 부분 진행 |
| architecture/overview.md | 🟢 씬·서비스·스크립트 레이어와 asmdef 구조 반영됨 |
| architecture/networking.md | 🟢 규약 확정 |
| architecture/steam.md | 🟢 구현·패치 완료 / 2PC 실기 검증 대기 |
| architecture/player-controller.md | 🟢 구현됨 |
| architecture/furniture-physics.md | 🟢 구현됨 |
| architecture/ghost-prototype.md | 🟡 원문 0.2 기반 상태·실제 청소 진행도·NavMesh 경로·목격·연출 코드 반영 / 고위험 수치·Unity PlayMode 검증 TBD |
| architecture/sanity-system.md | ⚪ 2026-11-29 HP 시스템 개편 완료 — 현행 구현·검증은 `architecture/death-system.md` (본문은 과거 정신력 1.1 기록) |
| architecture/map-generation.md | 🟡 **B안 선택 + 가구 랜덤 배치 1차 구현(2026-09-12, MAP-19).** 임시 4종 16개 설정·서버 재배치·대상 복제·B안 앞마당 시작 위치를 설치했다. 풀 16개·안전 후보 91개 저장 및 설치 내부 seed 0~15 검증 완료. C# 빌드 경고 0·오류 0, 순수 계획 테스트 13/13 통과. **Unity Test Runner·Host/Client Play 검증 대기**. 정식 작업량·운반 완료·계단 세부·열쇠는 TBD → [설치 절차 §10.1.3](architecture/map-generation.md), [ADR-0013](architecture/decisions/ADR-0013-plan-b-random-furniture.md) |
| architecture/lift-system.md | 🟡 **코드·프리팹·Tutorial/Stage1 배치 구현(2026-11-06).** EditMode·PlayMode 자동 검증 통과(§7). **화면 배치·조작감·클라이언트·호스트 이전 미검증** |
| architecture/theft-system.md | 🟡 **구현(2026-11-27).** 자동 검증 결과는 roadmap §0. 볼 연출·애니메이션 없음, 실기·Steam 2인 미검증 |
| architecture/pause-menu.md | 🟢 **구현됨.** EditMode 141/142·PlayMode 12/12 통과 / **수동 검증(§10.4~10.6)과 선행 검증 D-1(클라이언트 씬 동기화 모드) 미수행** |
| architecture/quick-slot.md | 🟢 **2026-12-13 개편 구현.** 휠 6칸·획득 알림·칸 배치 저장·드라이버 보유 검증 |
| architecture/cleaning-system.md | 🟡 **씬·프리팹 설치/저장 및 Local Host 입력 검증 완료.** 자동 검증 결과·Steam 2PC 잔여 기록 |
| architecture/furniture-multidriver.md | 🟡 **FM-IMPL-1~3 + 행동 시간 HUD(1.1) 구현·씬 설치, 부품 위치 버그 수정(2026-09-13).** EditMode 235/235·PlayMode 32/32, 실제 Local Host 유지 완료·뗌 취소·부품 착지 확인. 원격 Host/Client·조립·손목 애니메이션·실루엣 렌더링 미수행. 식탁·선반 2종은 라이브 배치 인스턴스 0개 |
| architecture/decisions/ | 🟡 ADR-0001~0011·0013 확정 / ADR-0012 Proposed |
| conventions/* | 🟢 규약 확정 |
| workflow/* (그 외) | 🟢 규약 확정 |

---

최종 갱신: 2026-12-13 (퀵슬롯 2.0 개편·대걸레 삭제 반영). 이전: 2026-11-29 (죽음 0.2 / 정신력 → HP 시스템 개편 `DEATH-7` 구현·자동 검증 완료 반영 — EditMode 775/775 · 관련 PlayMode 94/94 통과.)

이전 갱신: 2026-11-28 (죽음 시스템 기획서 0.2 반영 및 기존 정신력 → HP 개편 예고 — 문서만.)

이전 갱신: 2026-11-14 (명령(인커) 귀신 기획서 project/ghost-inker.md 추가·구현 — 인덱스·상태 반영.)

이전 갱신: 2026-11-06 (리프트 시스템 기획·구현 문서 추가 — 인덱스·라우팅·상태 반영.)

이전 갱신: 2026-09-27 (죽음 시스템 코드·구현 문서·검증 상태 연결.)

이전 갱신: 2026-09-12 (가구용 멀티 드라이버 MD-1·2·5·9·10·11·12 확정 + FM-IMPL-1~3 구현·씬 설치
반영, 신규 architecture/furniture-multidriver.md 라우팅 추가. 같은 날 사망 후 관전 기획서·구현
프롬프트 라우팅 추가, 퀵슬롯 더미 스캐폴드 문서와 맵 v0.4·B안 선택·MAP-19 랜덤 가구 코드·검증/설치
안내·ADR-0013 반영.)

- [근접 음성 구현·검증](architecture/voice-chat.md) — Steam Voice/NGO, VAD, 거리·가림, 설치와 수동 검증.
