# 로드맵 & 태스크 보드

> 에이전트는 작업 시작 시 여기서 대상 태스크를 확인하고, 완료 시 상태를 갱신한다.
> 상태: `대기` → `진행중` → `완료` / `보류`

---

## 0. 시스템별 현재 상태

**타이틀 · 일반 로비 미니멀 개편(2026-12-14, 구현·자동/렌더 검증, 실기 호버 체감·다른 화면비·Steam 2PC 미검증):** 같은 날 만든 런칭 UI 첫 개편본(둥근 카드·금테 배지·SDF 엠블럼·민트/앰버/남색·부유 입자·패럴랙스·`작전 브리핑` 패널)을 보고 사용자가 "미친 클로드디자인… AI 티 안 나게, 최대한 미니멀리즘, 이상한 색감 빼"라고 요청해 `Title.unity`·`Lobby.unity` 를 무채색 한 단 레이아웃으로 다시 짰다. 타이틀은 `GHOST`/`HUNTER` 두 줄 + 상자 없는 글자 메뉴(가리키면 짙은 띠) + 하단 Steam 상태 한 줄 + 평면 `방 참가` 창, 로비는 `대기실` → 방 코드 → 구분선 대원 목록(첫 글자 아바타·밝기로 상태) → 흰 주 버튼 → 시작 조건. `MenuScreenAtmosphere`·`MenuButtonPolish` 에서 입자·엠블럼·둥근 패널·배경 움직임·테두리/강조 막대 코드를 지웠고, 리니어 색 공간 때문에 암막은 눈에 보이는 밝기 배율로, 보조 면은 불투명 회색으로 정했다. 검증: 검증 복제본 전체 EditMode **844/844**(`TitleLobbyUiWiringTests` 에 무채색·그림자 없음 검사 추가), PlayMode `MenuScreenRenderTests` 4/4(신규, 타이틀 메인·호버·방 참가·로비 복귀 / 로비 방장·게스트·준비 후 PNG) + `TitleLobbyFlowTests` 2/2, 렌더 PNG 를 직접 보고 암막·버튼 면을 다듬었다. 에디터 실플레이 호버/효과음 체감·16:10 등 다른 화면비·실제 Steam 초대/코드 합류는 확인 필요. 

**인게임 로비 카지노 — 룰렛 · 경마 추가(2026-12-13, 구현·자동/렌더 검증, 실기 조작감·Steam 2PC 미검증):** 사용자 요청("카지노에 룰렛하고, 경마 만들자. 바로 런칭 가능하게 퀄리티있게 · 클로드디자인 사절")으로 서쪽 장식 룰렛 테이블 2대를 **유럽식 싱글 제로 룰렛**(레이아웃 157개 위치 직접 클릭 · 3D 회전 휠·공 · 좌석 3석 · 스핀 요청 → 12초 마감 → 서버 추첨 → 공 안착 정산)으로 바꾸고, 북동쪽(블랙잭 1번 테이블 뒤)에 **미니어처 경마 기계**(6두 · 단승/연승/쌍승 고정 배당 · 관절 갤럽 말 · 선두 추적 중계 카메라 · 벽면 토트보드 · 베팅석 4석)를 신설했다. HUD 는 블랙잭과 같은 잉크·키캡 문법이고 별도 웹풍 패널은 만들지 않았다. 규칙·수치는 표준 규칙과 기존 슬롯·블랙잭 환수율 수준(룰렛 97.3% · 경마 마진 5%)에 맞춘 초기값이며 `CasinoSettings_Default.asset` 이 최종 권위다. 검증(2026-12-14): 검증 복제본 컴파일 오류 0, 전체 EditMode **840/840**(신규 `CasinoRouletteRaceRulesTests` 12건 — 157개 위치 배당·환수율 36/37, 레이아웃 히트 테스트, 출전표 확률·마진, 착순 추첨 빈도, 레이스 곡선 단조·결정성, 트랙 1.5바퀴 결승, 텍스처, 설정, 씬 배치·겹침), PlayMode `CasinoRouletteRaceFlowTests` 3/3(룰렛 칩 배치·되돌리기·회수·한도·스핀·정산·재베팅·이탈 환불 / 경마 마권·취소·출발 준비·결승·정산·다음 경주 / 착석 중 밀치기 강제 이탈·환불) + 기존 `CasinoFlowTests` 4/4 통과, 1인칭 착석 렌더 PNG(룰렛 베팅·휠 근접·결과, 경마 전경·중계·결과)를 직접 보고 카메라·HUD 겹침을 다듬었다. 에디터 실플레이 조작감·사운드 체감·Steam 2PC 다인 동시 착석·원격 동기화는 확인 필요. → [stage-system.md §1.1.1](stage-system.md)

**하단 퀵슬롯 슬롯바 삭제 · 드릴카 선반 플레이어 크기 교체 · 진열품 외곽선/라벨(2026-12-13, 구현·자동/렌더 검증, 실기·Steam 2PC 미검증):** 사용자 요청("아래 퀵슬롯 띄워진 거 없애고, 선반이 너무 커 — 유저 크기에 맞게 줄여 아이템을 볼 수 있게, 아이템이 잘 안 보이니 외곽선이든 좋은 효과든")으로 ① 우하단 상시 슬롯바를 뺐다 — 휠을 닫으면 새 장비 획득 알림 말고는 퀵슬롯 UI 가 없다(quick-slot-system.md 2.1). ② 모델 선반 `DrillCar_Shelf`(5단·높이 약 3.4m·길이 6.1m, 진열 칸이 바닥에서 약 1.8m 라 눈높이 1.2m 위)를 프리팹에서 끄고 같은 왼쪽 벽에 플레이어 크기 `DrillCar_ItemShelf`(3단, 높이 1.34m·길이 2.4m, 진열 칸 0.80m, 발광 띠, `SM_DrillCar_ItemShelf.asset`)를 세웠다. ③ 진열 상자마다 호박색 외곽선(숨쉬듯)·조준 품목 흰 굵은 외곽선·앞면 아이콘 라벨(unlit, 촛대 아이콘 신규)·약한 자체 발광을 넣고 상자를 약 1.2배 키웠다(`DrillCarShelfSettings_Default.asset`). 진열 상자 메시 감기가 뒤집혀 안팎이 반전돼 그려지던 버그도 고쳤다(레이캐스트로 확인). 검증: 전체 **EditMode 828/828**(세 씬 선반 배치·크기 검사 포함), 전체 **PlayMode 244/246**(실패 2건 = 기존 Stage2 드레스룸 통로 막힘), `DrillCarShelfRenderTests`·`QuickSlotHudRenderTests` 렌더 PNG 육안 확인. 실제 에디터 화면·Steam 2인 미확인 → [stage-system.md](stage-system.md) 드릴카 표 · [quick-slot-system.md](quick-slot-system.md).

**퀵슬롯 전면 개편 — 맨손 + 아이템 5칸·보유 기반 채우기·끌어 옮기기·하단 슬롯바, 대걸레·나무 드라이버 삭제(2026-12-13, 구현·자동/렌더 검증, 실기·Steam 2PC 미검증):** 사용자 요청("Tab 장비 UI 가 프로토타입 같고 아이템이 있는지 없는지 판단이 안 된다 — 시중 게임처럼, 맨손만 남기고 5칸 슬롯에 아이템을 먹으면 차게")과 결정(QS-11~16: 칸은 사용자가 고를 수 있게 / 대걸레·나무 드라이버 삭제 / 청소는 이번엔 대걸레만 빼기 / Tab 휠 + 하단 슬롯바 상시)으로 구현했다. 휠은 둥근 부채꼴 6칸(12시 맨손 + 시계 방향 1~5) — 가진 장비만 칸에 차고 빈 칸은 점선, 가리킨 칸은 호박색으로 튀어나오며 가운데 패널에 분류·이름·내구도/연료·조작 한 줄을 보여 준다. 휠이 열린 동안 **좌클릭으로 끌어 다른 칸에 놓으면 옮기기/맞바꾸기**(`QuickSlotInventory`, 배치는 Bootstrap `IQuickSlotLayoutStore` 로 판 사이 유지). 새 장비를 얻으면 첫 빈 칸에 들어가며 슬롯바 칸 튀어 오름·NEW·"새 장비 획득 → n번 칸" 알림. 우하단 상시 슬롯바(TAB 키캡 + 맨손 + 5칸, 든 칸 강조·떠오름, 드라이버 내구도·라이터 연료 막대). 아이콘 4종(맨손·드라이버·라이터·배트) PNG 제작(`Assets/Sprite/QuickSlot_icon/`). 시작 장비는 맨손뿐 — `DriverTier.Wood` → `None`, `PlayerFurnitureDriverController.HasDriver` 신설(클라·서버 장착 검증). 튜토리얼 카드에서 청소 단계를 뺐다(청소 코드·얼룩·진행도 HUD 는 남음, 청소 처리 `TBD`). 검증: 컴파일 오류 0, 전체 **EditMode 828/828**, 전체 **PlayMode 243/245**(실패 2건 = 기존 Stage2 드레스룸 통로 막힘 (−10.47, 0.05, 1.02), [stage2.md](stage2.md) 기록과 같은 지점), `QuickSlotHudRenderTests` 렌더 PNG 육안 확인. `NetProtocolVersion` 17→18. 실제 에디터 조작감(Tab·끌기)·Steam 2인 미확인 → [quick-slot-system.md](quick-slot-system.md) · [architecture/quick-slot.md](../architecture/quick-slot.md).

**미구현 목록 일괄 구현 — 드릴카 짐칸·재물 내구도·시체 입 운반·밀치기 대상 확장·귀신별 공격 조건 틀(2026-12-11, 구현·자동 검증, 실기·Steam 2PC 미검증):** 사용자 결정 4건(실내 짐칸만 정산 / 귀신은 잠깐 기절 + 밀림 / 가치 = 원가 × 내구도% / 공격 조건·다람쥐는 틀만·나중에)으로 구현했다. ① **드릴카 1.6배**(임포트 1.26 → 2.016 — "약 2배" 제안을 Stage2 땅 한계로 1.6배로 조정), **반출 구역 = 실내 짐칸**, 실내 모델 선반을 **차 밖 왼쪽 짐칸**으로 이동·180° 회전, Tutorial·Stage1·Stage2 차 위치·조립 영역·배터리 팩·Stage2 실내 스폰 재배치, 선반 꺼내기 '드릴카 안' 조건 제거, `TutorialHud` 문구 수정 → [stage-system.md §2.1](stage-system.md). ② **재물 내구도** — 귀중품 내구도 추가, 가구·귀중품 정산·탐지 가치 = 원가 × 내구도%, 밀쳐지거나 귀신에게 맞아 억지로 뱉으면 −10 [TEMP] (TH-Q9·TH-Q11 해소) → [theft-system.md](theft-system.md). ③ **시체 입 운반** — F 로 물어 숨기고 R 로 뱉어 부활 소환진까지(DT-10 해소, `PlayerVisuals._corpseCarrier`) → [death-system.md](death-system.md). ④ **밀치기 대상 확장** — 어택 중 귀신(맨손 1.5m·1.5초 / 배트 3m·3초 기절, 재기절 대기 5초), 바닥 가구 밀어 치우기. **도박하는 다람쥐 NPC 는 미구현**(NPC·동작 미정). ⑤ **귀신별 공격 조건 틀** — 설정 `AttackTriggerMode`(공통/공통+특수/특수만) + 귀신별 판정 함수(아직 전부 '없음', G-15) → [ghost-system.md](ghost-system.md). `NetProtocolVersion` 16 → **17**. 검증: 컴파일 오류 0, 전체 **EditMode 815/815**, 전체 **PlayMode 242 중 238** → 수정 후 재실행에서 새 테스트(시체 운반·억지 뱉기 내구도·귀신 기절·특수 조건만·선반 밖 꺼내기) 통과. 남은 실패 **`InGameLobbyFlowTests` Stage2 드레스룸 통로 2건**(옷장이 미닫이문 앞을 막음, 테스트 주석의 기존 '확인 필요')은 드릴카 프리팹·씬·FBX 를 변경 전으로 되돌린 복제본에서도 같은 자리에서 실패해 이번 드릴카 변경과 무관함을 확인했다(코드 변경과의 무관함은 따로 검증하지 않음). Tutorial 드릴카 렌더(바깥 선반·실내 짐칸 페인트)를 PNG 로 육안 확인. **큰 가구를 실제로 끌고 램프 오르기·게임 화면 체감·Steam 2PC 미검증.**

**죽음 시스템 0.2 / 정신력 → HP 시스템 개편 구현(2026-11-29, 구현·자동 검증 완료, 실기·Steam 2PC 미검증):** 사용자 결정(`DT-1~DT-6`)에 따라 기존 정신력 시스템을 [death-system.md](death-system.md) **0.2**의 **HP 시스템**으로 개편·구현했다(`DEATH-7`). 기존 `SanityNetworkState`/`SanitySystemSettings` 클래스·GUID와 `NetworkVariable` 2개(`_sanity`=HP 0~100, `_isAlive`=생존)를 유지해 프로토콜 변경 없이 전환했고, `GhostAttackTier`(약한 −20 / 일반 −35 / 강한 −50 / 치명적 −75)·`SanityState.ApplyAttackDamage`(판정 ID 중복 방지·애니메이션 중 면역·공격 종료 후 3초 무적 — HP 감소 한정, `ServerGhostHit` 입 재물 1개 뱉기 유지)·`ServerHeal`(최대 100·`Dead` 불가)을 구현했다. 귀신 매핑(기본·베이스 어택 일반 −35, 목격 은신처·침대·땅굴 강한 −50, 박치기 돌진 치명적 −75, 인커 명령 위반 약한 −20, 눈 맞춤·문 글씨 0 피해, 어택 조건은 팀 평균 HP + 청소 40% 임시 유지), 부활 HP(정상 100 / 폐급 50 + 3초 보호 통합), 도둑질 반출 회복·테두리 제거(`+ n$`만 유지), 좌측 하단 개인 HP 바 `HealthHud`(`Player.prefab`, 로컬 생존 중에만 표시) 추가, 4인 월드 모니터(`SanityHudUI`/`SanityWorldMonitor`)·카메라 노이즈(`SanityCameraNoise`/`PP_SanityCameraNoise`)·테스트베드(`SanityWitnessProp`/`SanityTestbed`)·디버프 플래그·시체/귀신/현상 목격 감소를 프리팹·6개 씬에서 제거했다. 검증: 컴파일 오류 0·신규 경고 0, 전체 **EditMode 775/775**, 관련 **PlayMode 94/94**(`DeathSystemFlowTests` 8·`GhostDinoChargeFlowTests` 9·`GhostInkerFlowTests` 11·`GhostAiExperimentFlowTests` 24·`GhostAttackRulesFlowTests` 11·`TheftFlowTests` 2·`RevivalRoomFlowTests` 2·`VoiceFlowTests` 6·`MouthCarryFlowTests` 16·`DinoTestSceneFlowTests` 3·`InGameLobbyFlowTests` Tutorial→Stage1 2) 통과. 에디터 실화면(`HealthHud` 배치·연출)·피격/무적 체감·Steam 2PC는 미검증, 잔여 미결정 `DT-8~DT-10` → [death-system.md §11·§12](death-system.md#11-기존-정신력-시스템-개편에-따른-미결정-목록), [architecture/death-system.md](../architecture/death-system.md).

**인게임 로비 카지노 — 3D 인월드 슬롯머신 · 블랙잭 · 극한 도파민 연출 구현(2026-11-28, 구현·자동/렌더 검증, 실기·Steam 다인 미검증):** 사용자 요청으로 별도 팝업 UI 대신 **실제 3D 카지노 홀 내부에서 `E` 로 직접 참여·착석**하는 슬롯머신 16대(빨강 Classic 8 · 파랑 VIP 8)와 블랙잭 테이블 2대(실제 의자 4좌석 동시 착석)를 본게임 품질로 구현했다(서쪽 룰렛 2대는 장식 유지). 씬 `NetworkObject` 없이 `CasinoLobbyManager` 가 NGO `CustomMessagingManager` 명명 메시지(`gh_casino_*`)로 Local UTP·Steam P2P 모두에서 서버 권위로 판정하고 `IStageShopService.ServerTryAdjustBalance` 로 팀 공동 자금을 원자적 가감한다. `E` 참여 시 플레이어 몸체가 실제 스툴·의자에 앉고 1인칭 시점이 3D 기기·벨벳 펠트로 부드럽게 이동하며, 우클릭 드래그로 주변 동료를 둘러보고 좌클릭으로 3D 레버·전면 데크 버튼 6종·펠트 위 3D 베팅 칩을 직접 조작한다. 슬롯은 7심볼·황금 두더지 WILD·체리 2개 보너스·3릴 서스펜스·Classic 77× / VIP 100×(RTP ~97~98%), 블랙잭은 6덱 슈·3:2 BJ·딜러 S17·더블·스플릿·인슈어런스 2:1·레이트 서렌더를 지원한다. `CasinoArtGenerator`(SDF 52장 카드·7심볼·릴 스트립·D형 벨벳 펠트 매트·칩)·`CasinoSoundBank`(20종 DSP 효과음 — 서브베이스·심박·사이렌·캐시버스트·카드슬랩 포함)·`CasinoJuiceDirector`(런타임 글로벌 URP `Volume` priority 50 블룸/색수차/렌즈왜곡/비네트/색보정 + 서스펜스 심박 FOV 줌인 + 당첨 시 실제 180° 화면 뒤집기/배럴롤·로컬 히트프리즈)·`CasinoJuiceOverlay`(대각선 RGB 크로마틱 슬래시 컷인·콘페티·4면 스트로브)·`CasinoWorldDisplays`·화면 가림 없는 하단 초슬림 도크(`CasinoSlotUi`·`CasinoBlackjackUi`·`CasinoHudController`, `sortingOrder 80`)를 구축했고 모든 수치는 `CasinoSettings_Default.asset`(F2 튜닝 연동)에 배치했다. 검증: 컴파일 오류·신규 경고 0, 전체 **EditMode 781/781**(`CasinoRulesTests` 8·`InGameLobbyStructureTests` 3 포함), 관련 **PlayMode 13/13**(`CasinoFlowTests` 3·`PlayerNameTagFlowTests`·상점 흐름) 통과, 실제 1인칭 착석·서스펜스·잭팟 반전 렌더 PNG 육안 확인. 실제 에디터 조작감·사운드/연출 체감·Steam 2인 다인 접속은 미검증 → [stage-system.md §1.1.1](stage-system.md).

**입 운반·도둑질 콘셉트 전환(2026-11-27, 구현·자동 검증, 실기·Steam 2인 미검증):** 「도둑질 시스템 기획서」 1.1(F 물기·R 뱉기)을 [theft-system.md](theft-system.md)로 옮기고 구현했다. 사용자 결정: 이삿짐 센터 → **도둑질**, 가구·귀중품 모두 재물, 좌클릭 가구 잡기·차징 투척·2인 부양 운반·시체 잡기·두더지 도구 **삭제**, 좌클릭은 **한 번 클릭 밀치기**만, 헤드라이트 F→**G**, 개발 가구 리셋 R→**F5**, 재물 용량·무게는 **크기로 자동 계산**([TEMP]). `PlayerMouth`(입 안 `NetworkList`·끄는 가구·감속)·`FurnitureGrabTarget` 상태 Idle/InMouth/Dragged·서버 끌림 물리·귀중품 입 안/놓임/정산 RPC·반출 정산(잔액·정신력·"+ n$")·우하단 안내·중앙 하단 용량 게이지. 가구 프리팹·씬 91개에서 `FurnitureHoverMotor`·`FurnitureLauncher`·`ChargeGaugeUI`·도구 컴포넌트 제거. 검증: 컴파일 성공, **EditMode 767/767**, **PlayMode 214/217** — 실패 3건은 변경과 무관: `InGameLobbyFlowTests` Stage2 2건이 드레스룸 통로 기존 막힘 지점(−10.47, 0.05, 1.02, [stage2.md](stage2.md)), `DinoTestSceneFlowTests` 원 도망 1건은 재실행 통과(간헐). 새 `MouthCarryRulesTests`·`MouthCarryFlowTests`·바뀐 `TheftFlowTests`·`LiftPrefabFlowTests` 통과. 볼 부풂 연출 없음(모델에 볼 없음, TH-Q13), 물기·뱉기 애니메이션 없음, 실제 조작감·Steam 2인 미확인 → [architecture/theft-system.md](../architecture/theft-system.md). **같은 날 사용자 결정 — 입에 넣을지 끌지는 가구마다 직접 지정:** 가구 프리팹 `FurnitureGrabTarget` 에 운반 방식(Auto/Mouth/Drag)·용량·무게·가치 칸, 지정 없으면 크기로 자동(현재 63종 중 29종 입·34종 끌기, [theft-system.md §5.1](theft-system.md)). 검증: EditMode 769/769, 관련 PlayMode 72/72 통과. **이어서 사용자 요청("입과 가구가 떨어진 채 초능력처럼 끌려온다"):** 끌기를 용수철 당김에서 문 점을 입에 매다는 관절(`ConfigurableJoint`, 회전 자유)로 바꾸고, 클라이언트는 화면에서 문 점을 운반자 입에 맞춰 그린다. 검증: EditMode 769/769, PlayMode 72/72(문 점–입 거리 0.2m 안, 물러나는 내내 0.5m 안). **2026-11-28 사용자 요청("벽을 끼고 멀어지면 자동으로 뱉어지지 않고, 시야 살짝 아래에서 끌리며 가구 물리 효과가 플레이어에게도 가도록"):** 거리 벌어짐 자동 해제와 클라이언트 가짜 위치 스냅을 없애고, 입 고정점을 눈높이 아래 0.24m·앞 0.38m(자세 연동)로 옮겼다. 서버 `ConfigurableJoint` 를 회전하지 않는 월드 축 고정점(`MouthAnchor_{id}`)에 달아 수직 상한을 중력 미만(`6m/s²`)으로 낮추고, `PlayerMotor` 에 양방향 구속(`DragTether`)을 붙여 벽 걸림 구속·외부 충격 운동량 전달·난간 낙하/점프/상승 연동을 구현했다(새 `NetworkVariable`·RPC 없음). 검증: 컴파일 성공, 전체 **EditMode 773/773**, 관련 **PlayMode**(`MouthCarryFlowTests` 11/11 — 벽 걸림 미해제·구속·충격 끌림·난간 낙하 끌림·끌기 중 외곽선 끔 포함, `TheftFlowTests`·`LiftPrefabFlowTests`·`LiftFlowTests`·`FurnitureCollisionFlowTests`·`LiftRideSmoothnessTests` 26/26). 실제 조작감·시야 체감·Steam 2인 원격 지연 화면은 미확인.

**인게임 로비 카지노 맵(2026-11-21, 구현·자동 검증, 원본 에디터 화면 미확인):** 사용자 요청으로 회색 박스 대기 장소를 로우폴리 카지노 홀(20×14m)로 바꿨다 — 붉은 문양 카펫·러너, 빨강/금 기둥 6, 룰렛 2·블랙잭 2 테이블과 의자 16, 슬롯머신 16(빨강/파랑)·스툴, 샹들리에·펜던트 등, 간판(CASINO·CASHIER·SLOTS·ROULETTE·BLACKJACK·GOOD LUCK), 실시간 라이트 16·Bloom 볼륨. 상점·출발 단말기는 캐셔 카운터가 되었고 동작은 그대로다. 메시 14·프리팹 11·재질 30종을 직접 생성(`Assets/Mesh|Prefabs|Materials/Casino`). **도박 규칙은 `TBD`**(테이블·슬롯은 장식). 검증: 전체 EditMode 795/795(신규 `InGameLobbyStructureTests` 3건 포함), PlayMode `InGameLobbyFlowTests` 8/10(실패 2건 = 기존 Stage2 드레스룸 통로 막힘, 같은 지점), 검증 복제본 배치 렌더 PNG로 화면 확인. 원본 에디터 화면·Steam 다인은 확인 필요 → [stage-system.md §1.1.1](stage-system.md).

**Stage2 2층·지붕·리프트·문 정비(2026-11-16, 구현·자동 검증, 화면 미검증):** 사용자 보고(리프트가 멀리 있음·2층 가구가 떠 있음·문이 안 열림)를 고쳤다. SH3D 숨김 레벨 2 때문에 없던 2층 바닥(2.80m)·외벽·천장/지붕·1층 평지붕과 파라펫을 넣고, 떠 있던 탁상 조명 밑 협탁·10cm 뜬 난간·지붕을 뚫던 샹들리에를 고쳤다. 리프트는 2층 동쪽 리프트 입구 앞(맨 위 발판 = 2층 바닥, `LiftSettings_Stage2` 2.56m), 원본 여닫이문 7곳은 원본 문짝을 쓴 상호작용 문 프리팹 3종, 의식 방 양개문은 아치형. 원본 OBJ `isReadable`(빌드 귀신 NavMesh). EditMode 792/792, 관련 PlayMode 29/31(실패 2건 = 기존 드레스룸 통로 막힘, 그 경로만 빼면 10/10 — 귀신 2층 경로 포함). **드레스룸 앞 침실 옷장 2개는 정적 메시라 치울 수 없다 — 조정 여부 사용자 확인 대기** → [stage2.md](stage2.md).

**Stage2 원본 배치 갱신(2026-11-15, 구현·구조 검증, 통로 확인 필요):** 새 SH3D·`map` OBJ의 메시 1,791개와 재질 371개를 연결하고 기존 반출 가구 18개를 새 원본 위치·치수로 갱신했다. 컴파일 성공·Stage2 구조 검사 5/5 통과. 새 침실 옷장 2개가 드레스룸 미닫이문 앞을 막아 Local Host 흐름 2건은 통과 검사에서 실패한다. 원본 위치를 유지했으며 조정 여부는 사용자 확인 대기 → [stage2.md](stage2.md).

**도둑질 시스템 구현(2026-11-12, 구현·자동 검증, 실기 미검증):** 「도둑질 시스템 기획서」 1.0을 [theft-system.md](theft-system.md)로 옮기고 구현했다 — 귀중품 조준 → 우하단 "E 훔치기" → 서버 판정(생존·거리·소멸, 동시 입력은 먼저 온 쪽) → 공동 잔액 즉시 가산(사망·실종에도 유지)·정신력 금액표 회복·"+ n$"(`#54d6ad`)·회복 테두리 2초(`#c2fcf3`, URP 전용 패스) → Result에 훔친 금액 별도 표시. 가격은 $2·3·5·10(사용자 확정). 배치 미정이라 Tutorial·Stage1에 [TEMP] 4개씩, 외형·폰트·애니메이션 임시 → [architecture/theft-system.md](../architecture/theft-system.md), §1.9.

**Stage2 씬 연결(2026-11-09, 구현·자동 검증 완료):** Stage1 정산 → 인게임 로비 → Stage2. 원본 OBJ 맵·드릴카 실내 4인 스폰·청소·기본 귀신·부활·배터리·HUD를 구성하고 원본 이동 가구 **18개 모두를 반출 목표**로 연결했다(사용자 확정). 스케일 1 문·실내 출입·잡기·포장·정산 1/18 보존 확인. 컴파일 성공, 전체 EditMode 735/735·최종 관련 72/72·PlayMode 10/10 및 정산 추가 2/2 통과. 기존 obsolete 경고 1종·NGO 씬 핸들 오류와 실제 화면/Steam 다인 확인은 남아 있다 → [stage2.md](stage2.md).

**반출 구역 중앙 심볼(2026-11-09, 구현·자동 렌더 검증):** 주황 페인트 중앙에 흰 **소파·아래 화살표·받침선**을 추가해 가구를 내려놓는 위치를 표시한다.
구역 크기에 맞춘 바닥 메시로 표시하고 심볼은 맥동하지 않는다. 컴파일 성공·관련 EditMode 7/7·PlayMode 렌더 1/1 통과(실패·스킵 0),
원거리·근거리·위에서 본 PNG 확인. 실제 Tutorial·Stage1 플레이 중 시인성은 확인 필요 → [stage-system.md §2.1](stage-system.md).

**가구 흡착 장비 시각화(2026-11-09, 구현·자동 검증):** FPS 레퍼런스 기반의 기본 장비를 현재 두더지 Player에 배선했다.
내 화면에는 1인칭 장비, 다른 사람·관전·Scene 뷰에는 오른손의 3인칭 장비를 표시한다.
평소 소등, 서버가 승인한 가구 잡기(1인 차징·2인 운반) 동안 연두색 발광, 해제·사망·굴착 시 소등/숨김.
기존 홀더 복제를 읽는 표현 전용 컴포넌트라 잡기 규칙·네트워크 프로토콜 변경 없음.
컴파일 성공·관련 PlayMode 9/9 통과, 자동 렌더 캡처 확인. Steam 2인 접속과 실기 조작감은 확인 필요 → [player-controller.md](../architecture/player-controller.md).

**명령(인커) 귀신 — "말을 거는 귀신"(2026-11-14, 구현·자동 검증, 화면 미검증):** 원문 0.1을 [ghost-inker.md](ghost-inker.md)에 올리고 구현했다.
`GhostInkerSettings : GhostPrototypeSettings`·`Ghost_Inker` — 어택이 아닐 때 10초마다 현상 1(문틈 응시 20%·최대 3회: 문이 20° 열리고 인형이 내밀어 보다가 눈 맞춤 −5, 문 쾅, 문에 "I SEE YOU" 발견 −3)·
현상 2(벽 글씨 30%·최대 2회: 벽에 "DON'T TURN AROUND"/"DON'T JUMP" 를 4초 쓰고 목을 돌려 응시) 확률 판정. 글씨를 본 사람이 닦기 전에 어기면 −10·갑툭튀·글씨 삭제, 대걸레 6번이면 해제.
**Stage1 은 시작 때 기본·인커 무작위**, Hub(Tab) 귀신 섹션에서 종류를 골라 **교체**(기존 귀신 제거 후 스폰)·인커 현상 즉시 실행. 원문에 없는 IK-1~18 은 임시 해석(§8) — 결정 대기.
`NetProtocolVersion` 11→12. 새 EditMode `GhostInkerTests` 20건·PlayMode `GhostInkerFlowTests` 7건 → [ghost-prototype.md](../architecture/ghost-prototype.md) "명령(인커) 귀신".
2026-11-16 사용자 요청: 현상 2 **귀신 모습 없앰** — 글씨만 허공이 쓰듯 저절로 써지고 다 쓰면 끝(목 돌리기·응시·소멸 삭제), **갑툭튀가 어두운 집에서도 보이게** 발광 + 얼굴 앞 점광원·벽 앞 거리 보정,
**어택 천장등을 빨간 불 → 형광등(6500K)** 으로, 깜빡임은 대부분 켜져 있다가 짧게 끊기게. 자동 검증 결과는 [ghost-prototype.md](../architecture/ghost-prototype.md). 실제 Stage1 화면은 미확인.

**박치기 돌진 벽 스침 수정(2026-11-09, 구현·자동 검증, 화면 미검증):** 사용자 보고("돌진이 직선이 아니다")를 시험장에서 재현 — 비스듬한 벽을 스치면 앞으로 82% 가서
막힘 판정(80%)을 통과하고 벽을 타고 휘었다. "옆으로 15% 넘게 밀리면 충돌"을 더해 그 자리에서 끝낸다(수정 전 회귀 테스트 실패 확인: 옆 2.18m).
F1 HUD 귀신 상태에 `Dino Charge` 줄(단계·경과) 추가. 같은 날 사용자 결정으로 **Tutorial 귀신을 '뒤돌아보지마'에서 박치기로** 바꾸고(추격 규칙은 원래대로, 추격을 돌진 거리 잡기로 바꾸는 안은 되돌림)
**기본 귀신과 박치기를 분리해 상속으로 고정**했다([ADR-0024](../architecture/decisions/ADR-0024-ghost-type-settings-inheritance.md)) — `GhostDinoSettings : GhostPrototypeSettings`,
`_Tutorial` 에셋이 박치기 타입, **`_Default`(Stage1·ProtoTypeGame)는 기본 귀신으로 박치기를 하지 않는다**. DinoTest 시험장은 `Ghost_Tutorial` 을 쓴다. F2 튜닝 창은 상속 필드까지 보인다 → [ghost-dino.md](ghost-dino.md).

**박치기 시험장 씬 DinoTest(2026-11-09, 구현·자동 검증, 화면 미검증):** 사용자 요청으로 개발 전용 씬을 추가했다(SceneId 8, `IsStage`, SceneNameSO·Build Settings 등록 — 사용자 확인).
F1 HUD "Host → 박치기 시험장 (Local)". 정면 벽·25° 벽·의자·낮은 상자·식탁·소파·복도+닫힌 문. 씬 NetworkObject 6개 해시는 임시 에디터 스크립트(배치 모드)로 확정하고 스크립트는 지웠다(ADR-0020).
`DinoTestSceneFlowTests` 1/1(실제 흐름으로 열기·어택 강제·4.3m 돌진→스턴) 통과 → [ghost-dino.md](ghost-dino.md), [overview.md §4](../architecture/overview.md).

**드릴카 선반 지급(2026-11-09, 구현, 화면·Steam 다인 미검증):** 사용자 요청("아이템이 개인한테 바로 들어오는 걸 고쳐, 상점에서 사면 드릴카 선반에
차곡차곡 쌓이고 E 상호작용으로 꺼내게")으로 상점 구매가 플레이어를 고르지 않고 팀 공동 **선반 재고**에 쌓인다. 스테이지 드릴카 선반에 품목별 상자가
쌓이고, 상자에서 E 를 누르면 누른 사람에게 바로 지급(사용자 확정: 바닥 드랍 없음·촛대 포함·남은 재고는 다음 판 유지·이미 가진 품목도 꺼냄 = 새것 교체).
촛불은 팀 재고에서 **개인 보유**로 바뀌어 의식에서 꽂는 사람 것을 쓴다. `NetProtocolVersion` 10→11. 검증: 컴파일 오류 0, EditMode 67/67(`InGameLobbyTests` 등)·PlayMode 16/16(`InGameLobbyFlowTests` — 실제 Tutorial 드릴카에서 꺼내기 RPC로 라이터·촛대 지급, 선반 상자 감소, 빈 선반 거절) 통과. **선반 상자의 실제 크기·위치 육안 확인, 2인·Steam 실기는 미검증** →
[stage-system.md §2.2](stage-system.md).

**리프트 탑승 떨림(2026-11-06, 수정·자동 검증, 화면 미검증):** 올라갈 때 화면이 달달 떨리던 원인은 ① 탑승자가 물리 스텝(50Hz)마다 뛰는 발판 콜라이더를
밟는데 변위는 보간된 화면 위치로 재고 접지 중력과 한 `Move`에 합쳐 발이 스킨 폭을 넘을 때만 62~75mm씩 튀어 올랐고(내릴 때도 계단식),
② 발판 높이를 프레임 시간으로 진행해 물리 스텝이 읽는 증가량이 들쭉날쭉했다. → 높이 진행·`MovePosition` 을 `FixedUpdate` 로, 탑승 변위는 물리 자세 기준 별도
`Move`(`PlatformCarry.Move`) + 눈에 보간 보정(`VisualOffset`). 측정(60·144fps): 보이는 높이 프레임 변위 편차 218%→0%, 짐 높이 변동 55mm→0.
회귀 `LiftRideSmoothnessTests`. 상세 [lift-system.md §4.2·§6](../architecture/lift-system.md).

**잡기 사거리·거부 후 조준 고정 버그(2026-11-06, 수정·자동 검증, 화면·2인 미검증):** "가구·리프트가 간헐적으로 안 잡힌다"의 원인은 둘이었다.
① 서버 잡기 검사가 플레이어 발~가구 **피벗** 거리(2.4m)라, 표면은 2m 안인데 피벗이 먼 큰 가구(침대·책상 45~62%, 리프트 57%, 소파·선반 34%)를
서 있는 자리에 따라 조용히 거부했다 → 조준 원점~**콜라이더 표면** 기준(`FurnitureGrabTarget.DistanceToSurface`)으로 바꿨다.
② 거부된 뒤 0.5초 안에 떼면 `FurnitureTargeter` 가 거부된 가구에 묶여 다음 가구도 못 잡았다 → `GrabController.ReleaseGrab` 이 풀어 준다.
회귀 테스트 `GrabReachRuleTests`·`GrabReachFlowTests`(수정 전 코드에서 두 흐름 테스트 실패 확인). 상세: throw-system.md §2(삭제됨 — 던지기 개편 예정).

**리프트(2026-11-06, 구현·자동 검증, 화면 미검증):** 기획서 「리프트 시스템」 1.0(최유민)을 [lift-system.md](lift-system.md)로 옮기고 구현했다 —
상승·하강 버튼(우클릭)·층 높이 정지 포인트·이동 중 입력 무시·막히면 그 자리에서 종료(다음 입력은 가장 가까운 정지 포인트)·1인 좌클릭으로
하부 본체를 수평으로만 밀기(2인 잡기·부양·회전 금지)·발판 위 플레이어/짐 탑승. 프리팹 `Lift`·`LiftSettings`·`FurnitureDefinition_Lift`를 만들고
**Tutorial(발코니 앞, 3.57m)·Stage1(2층 남쪽 외벽 개구부 앞, 3m)** 에 배치했다. 맵을 임의로 고친 곳(Tutorial 앞쪽 난간 일부, Stage1 외벽·방 벽 개구부)이 있다 → LF-Q2.
원문의 버튼 입력 서술("던지기"/"우클릭")이 어긋나 우클릭으로 임시 구현(LF-Q1). **실제 화면·조작감·2인 접속은 미검증** →
[architecture/lift-system.md §7](../architecture/lift-system.md).

**시체 가구 규칙(2026-11-03, 구현·자동 검증 완료):** 사용자 요청("사람 시체 되면 가구처럼 밀치고 잡을 수 있게, 가구 판정 느낌으로")으로
시체를 가구와 같은 `Furniture` 레이어·잡기·던지기 규칙으로 바꿨다. 혼자 누르고 있다 떼면 차지만큼 발사, 둘이 누르면 두 손잡이로 들어 옮기고(휠 회전,
열린 문 통과), 조준 윤곽선·차지 게이지가 가구와 같다. 이전의 짧은 클릭 고정 충격량·0.3초 홀드 운반과 전용 시체 설정 5개는 없앴다.
`PlayerVisuals`가 잡기 상태를 복제하고 시체 RPC 4개로 바뀌어 `NetProtocolVersion` 8→9. 컴파일 오류 0, 전체 EditMode **616/616**·PlayMode **185/185** 통과.
**2인 실입력·클라이언트 체감·스킨 메시 윤곽선 모양은 미검증**, 시체 질량(1kg)이 가구보다 가벼운 점은 플레이 테스트 대기 →
[death-system.md](../architecture/death-system.md), throw-system.md §7(삭제됨 — 던지기 개편 예정).

**분해 가능 가구 목표 집계(2026-11-03, 구현·자동 검증):** 사용자 확정으로 Stage1 시작 때 집 안의 분해 가능 가구(침대·옷장·선반·식탁) 중
N개(임시 2, MD-3)를 무작위로 목표 가구로 지정하고, 짐더미·온전한 모양 모두 반출 구역에 들어오면 완료로 센다.
정산·청소 진행도·화물칸 짐·탐지 마커·호스트 이전 복구에 반영. Stage1 실기 미확인 →
[furniture-multidriver.md §2.9](../architecture/furniture-multidriver.md), FM-IMPL-6.

**스태미나(2026-11-03, 구현·자동 검증 완료):** 달리기가 스태미나를 쓰고, 바닥나면 탈진해 달릴 수
없으며, 지치면 이동 속도가 점점 줄고 헐떡인다. UI는 화면 아래 가운데 흰색 바. 모든 수치는 `StaminaSettings` 에셋에 있고
F2 튜닝 창에서 실시간 조정된다(수치는 전부 임시값). 새 `NetworkVariable`·RPC 없음(소유자 로컬). EditMode 14건·PlayMode 4건·프리팹 배선 1건 추가,
스태미나 브랜치 단독 실행 기준 전체 **613/613**·**175/175** 통과(실패·스킵 0). **헐떡임 소리 파일이 없어 `BreathCue` 는 비어 있다**(연결하면 재생). 실제 조작감·
바 모양·소리 체감과 2인 접속은 미검증 → [player-controller.md "스태미나"](../architecture/player-controller.md).

**리팩토링 6단계 — 씬·정산 흐름 정리(2026-11-03, 구현·자동 검증 완료):** `SceneTransitionOperations`로
로컬/NGO 작업·공통 이벤트 대기/해제·입력 잠금/복원을, `StageSettlementHistory`로 이력·중복 방지·게시 대기열과
1초 재시도를 분리했다. 기존 전환 순서·서버 권위·디스폰/재스폰·기본 보상·정산/복구 형식은 유지했다.
EditMode 9건·PlayMode 4건 추가. 컴파일 오류·경고 0, 전체 **597/597**·**171/171** 통과(실패·스킵 0).
보호 파일 425개 보존. 계획한 0~6단계의 구현·자동 검증을 마쳤다. 누적 런타임 **47,927→40,911줄(7,016줄 감소)**,
테스트 포함 **61,825→55,711줄(6,114줄 감소)**. 실제 화면/조작감·Steam 다인과 기존 NGO 씬 핸들 오류
**SF-FIX-1은 남아 있다** → [overview.md §5.2](../architecture/overview.md#52-씬-전환과-정산-이력-2026-11-03), [testing.md](../workflow/testing.md).

**리팩토링 5단계 — 귀신 감지·이동 구조 정리(2026-11-02, 구현·자동 검증 완료):** `GhostPerception`에
시야·시야선·이동 소리·본체 목격을, `GhostNavigation`에 NavMesh·경로·이동·걸림 감지·해제를 모았다.
기본/단서 추격의 타깃 선정과 후보/이동 경로 계산을 각각 통합했다. 상태 기계·튜닝 값·RPC 2개·서버 권위·
직렬화·복구 형식·은신 규칙은 유지했다. PlayMode 21건 추가, 소스 메서드 이름/순서 검사 1건은 같은 틱의
굴착 노출 경합 실행 검사로 대체했다. 전체 EditMode **588/588**·PlayMode **167/167** 통과(실패·스킵 0),
C# 오류·경고 0. 보호 파일 425개 보존. 실제 Stage1 이동 체감·연출·Steam 2PC는 미검증.
6단계 결과는 위 현재 기록을 따른다 → [ghost-prototype.md](../architecture/ghost-prototype.md), [testing.md](../workflow/testing.md).

**리팩토링 4단계 — 입력·행동 정리(2026-11-02, 구현·자동 검증 완료):** `PlayerInputPolicy`로 메뉴·복구 →
사망·관전 → 굴착 → 휠 우선순위와 허용 입력을 모으고 `PlayerInputReader`의 중복 갱신을 통합했다.
`GrabController`의 시체 클릭/운반·플레이어 밀치기 로컬 상태를 `CorpseInteraction`·`PlayerShoveInteraction`으로
분리했다. 기존 가구 처리·RPC 10개·서버 검증·직렬화 필드와 조작은 유지하고 시체 진단 로그는 제거했다.
입력·시체·밀치기 PlayMode 13건 추가, 소스 분기 모양에 묶인 EditMode 2건은 실제 입력 검사로 대체했다.
컴파일 오류·경고 0, 전체 EditMode **589/589**·PlayMode **146/146** 통과(실패·스킵 0).
보호 에셋/설정 425개 해시 보존. 실제 조작감·Steam 2PC 미검증. 5단계 결과는 위 현재 기록을 따른다 →
[player-controller.md](../architecture/player-controller.md), throw-system.md(삭제됨 — 던지기 개편 예정), [testing.md](../workflow/testing.md).

**리팩토링 3단계 — 상점 계산 통합(2026-11-02, 구현·자동 검증 완료):** 구매·수리의 잔액·촛불·장비 변경을
`StageShopRules.TryPurchase`·`TryRepair`로 공통화했다. Steam·Local 경로는 같은 계산을 사용하며 기존 참가자 검사·
저장·전송·변경 알림과 가격·권한·데이터 형식을 유지한다. 거래 결과·거절 시 상태 보존 EditMode 20건과 실제 Local 거래
PlayMode 1건 추가. 변경 전 관련 EditMode 10/10·PlayMode 5/5, 변경 후 전체 컴파일·EditMode **591/591**·PlayMode
**133/133** 통과(실패·스킵 0). Steam 2PC 상점 실기는 미검증. 4단계 진행 결과는 위 현재 기록을 따른다 → [steam.md](../architecture/steam.md), [testing.md](../workflow/testing.md).
검증 중 드러난 기존 CS0108 경고 3건은 private 자원 해제 함수 이름만 정리해 해소했다(최종 컴파일 오류·경고 0).

**리팩토링 0~2단계(2026-11-02, 구현·자동 검증 완료):** 기준선 컴파일 통과·EditMode 578/580(기존 실패 2)·PlayMode 122/122 확보.
기존 실패는 실제 입력·굴착 추적/포획 흐름 검사로 대체했다. ADR-0020 기준으로 남아 있던 일회성 Editor 코드 11개(6,679줄)와
생성기 테스트를 `.meta`와 함께 삭제하고, 가구 물리 검증은 저장된 프리팹·실제 스폰 검사로 이관했다.
HUD 5개의 Canvas·도형 생성/해제를 `HudUiFactory`, 원형 표시부를 `RadialGaugeView`로 공통화했다.
자체 스크립트 **47,927 → 40,838줄(7,089줄 감소)**, 테스트 포함 **61,825 → 54,658줄**.
변경 후 컴파일·EditMode **571/571**·PlayMode **132/132** 통과(실패·스킵 0).
씬·프리팹·설정 등 보호 파일 425개 해시·기존 HUD 직렬화 필드/GUID 보존. 실제 HUD 육안·Steam 2PC는 미검증.
상점 3단계·입력/행동 4단계·귀신 5단계·씬/정산 6단계는 위 기록을 따른다. 합의한 정리 범위의 구현·자동 검증은 완료했고 실기는 별도다 → [testing.md](../workflow/testing.md), [overview.md §5.1](../architecture/overview.md#51-hud-생성과-자원-수명-2026-11-02).

**귀신 공통 기획 원문 0.3(2026-11-01, 문서만):** 자연 진정 40초·조기 종료 60초 이내·청소 40~50% 일회성 강제 어택(이전 "필수 전제" 결정과 충돌)·쉬움 난이도 사망 시 어택 종료·튜토리얼 시야 축소를 [ghost-system.md](ghost-system.md)에 반영. 자연 진정 40초·조기 종료 60초 이내·Tutorial 시야 7.5m는 **코드·에셋·EditMode 테스트까지 반영**(EditMode 580건 중 578 통과, 실패 2건은 기존 MoleSkillWiringTests). 청소 40~50% 일회성(G-22)·난이도별 사망 종료(G-23)·비활동/활동(G-25)은 결정 대기 → M8-GS-1e.

**베이스 귀신(2026-11-01):** Tutorial 귀신을 "베이직 귀신"에서 **베이스 귀신**(임시 이름)으로 바꾸고 '뒤돌아보지마' 기믹(어택 중 시선 정지·정지 면역 5초·이동 ×1.5·거리 구간별 공격 시선 조건)을 반영했다. 사용자 결정: 바라봄 = 귀신이 화면에 렌더링될 때, 적용은 Tutorial 한정, 붉은 원뿔 유지. **Tutorial 설정 에셋에서만 구현**, 컴파일·EditMode 통과, 실플레이·다인·연출은 미검증. 남은 임시 해석 BG-2·5·6·7·8 → [ghost-base.md](ghost-base.md), [ghost-prototype.md](../architecture/ghost-prototype.md).

**귀신 공통 기획서 미구현 항목 구현(2026-11-07, 사용자 요청 "구현 안된거 있으면 구현해"):** 원문 0.3·0.4 중 문서가 미구현·충돌로 적어 둔 것을 임시 해석으로 구현했다 — 청소 40%를 처음 넘으면 정신력과 무관하게 한 번 어택(일회성, 정신력 어택의 40% 전제는 유지, G-22)·팀 정신력 0~30이면 어택 시간이 지나도 계속 어택(G-9)·`GhostDifficulty`(Default 보통·Tutorial 쉬움)와 쉬움의 사망 시 어택 종료·박치기 돌진 속도 난이도별(G-23)·어택이 시작될 때 플레이어가 7m 밖이면 7m 근처로 스폰(G-30)·말소리 크기에 따른 소음 반응(입력 레벨 보고 RPC, G-27④)·Default 고위험 탐지 20m/140° 임시 수치(G-18). 전부 설정으로 켜고 끈다. `NetProtocolVersion` 9→10. **난이도 선택 UI·추격 속도 조정·실제 Stage1 체감·실제 마이크 클라이언트 왕복은 미검증/미정** → [ghost-system.md](ghost-system.md) §12.3·§13, [ghost-prototype.md](../architecture/ghost-prototype.md).

**박치기 공룡 귀신(2026-11-07):** 어택 중 추격 8초 → 돌진 준비 2초(앞 1.3초 방향 추적·뒤 0.7초 고정) → 돌진(첫 충돌까지, 7m/s) → 스턴 5초를 반복하는 기믹을 구현했다. 가구와 부딪히면 ⌊돌진 거리×5⌋(최소 1) 내구도가 줄고(FD-7의 돌진 예외), 플레이어와 부딪히면 즉사, 벽·닫힌 문은 돌진만 끝난다. 어택 시간이 돌진 준비·돌진 중에 끝나면 돌진 뒤 스턴 없이 종료. **`_Default` 에셋(Stage1·ProtoTypeGame)에 켰고** F2 로 끌 수 있다. 컴파일·EditMode 14건·실제 컨트롤러 PlayMode 7건 통과, **실제 Stage1 돌진 장면·예고 연출(몸 조명만)·다인·난이도별 속도는 미검증**, 임시 해석·미결정 BD-1~15 → [ghost-dino.md](ghost-dino.md), [ghost-prototype.md](../architecture/ghost-prototype.md).

**Tutorial 원룸 게임플레이(2026-10-02):** 202호 한 방으로 확정. 분홍 얼룩 5후보/3개·빨간 고정 4개,
랜덤 소품 4종 각 1개·고정 위치 반출 가구 6개(선반 포함), 욕실 고정, 베이스 귀신 1명(뒤돌아보지마 기믹, 2026-11-01 구현)·매 판 3종 현상 반복,
키캡/루시우 내구도 안내와 청소·반출 퀘스트 배선. 2~4명·쉬움·5~8분/10분 이내는 설계 목표이며 강제 종료 없음.
관련 EditMode 35/35·PlayMode 43/43 통과. 전체 EditMode 399건 중 397 통과(기존 MoleSkillWiringTests 실패 2건).\nLocal Host 배치·실제 CharacterController 계단/입구 이동·책 후보 4곳 안착·발사/청소/반출 안내·다음 Stage1 흐름 확인. 가구별 가격·다인 플레이 시간/체감·Steam 확인 필요 → [tutorial-stage.md](tutorial-stage.md).

**Tutorial 첫 스테이지 최초 검증(2026-10-02):** 모텔 텍스처 268개·URP 재질 156개, 스케일 1 프리팹, Stage1 밤 조명 참조, 앞쪽 드릴카 배치 완료.
일반 로비/Local Host → InGameLobby(드릴카 상점) → Tutorial → 종료·전멸 후 Result → InGameLobby → Stage1. 정산 없는 ESC 이탈은 Tutorial 재시도.
컴파일·Tutorial 구조 검사 4/4·Local Host 흐름 3/3 통과. 전체 EditMode 394건 중 392 통과. 남은 2건은 이번 변경과 무관한 MoleSkillWiringTests 소스 검사(일시정지 잠금 순서·귀신 굴착 노출)다.
Unity 렌더 캡처로 외형/암흑/발광 확인. 후속 원룸 작업에서 계단/202호 입구 이동 확인. 드릴카 램프 입력·Steam 2PC는 확인 필요 → [tutorial-stage.md](tutorial-stage.md), [ADR-0021](../architecture/decisions/ADR-0021-tutorial-first-stage.md).

**귀신 AI 실험(2026-09-30):** 단서 추적·수색 점수화·짧은 예측·가구 충돌 조사·공포 간격 조절을
F2 개별/전체 토글로 추가. 기본 에셋 ON, 전체 OFF면 기존 AI로 비교. Unity 컴파일 통과,
EditMode 65/65·PlayMode 16/16 통과. 실제 Stage1 체감·Steam 다인 검증은 대기 →
[실험 문서](ghost-ai-experiments.md).

> 2026-09-28 CLAUDE.md 에서 옮겼다. CLAUDE.md 는 매 요청마다 컨텍스트에 실리므로 진행 상황은 여기에 둔다.
> 시스템 상태가 바뀌면 CLAUDE.md 가 아니라 이 절을 갱신한다.

**에디터 설치·생성 도구 삭제(2026-09-28, [ADR-0020](../architecture/decisions/ADR-0020-remove-one-off-editor-setup-tools.md)).**
`GhostHunter > … 설치`/`… 생성`/`… 검증` 메뉴 36개와 맵 생성기(`HousePrototypeBuilder`)를 지웠다. 저장된 씬·프리팹이 원본이다.
이 문서와 다른 문서의 메뉴 실행 기록은 당시 기록이다. 검증용 복제 프로젝트 EditMode 312건 중 308 통과 — 실패 4건은
복제본 긴 경로의 Burst 오류 2건과 커밋 전 `PlayerInputReader`·`GhostPrototypeController` 변경에 걸린 소스 검사 2건(이 작업과 무관).

**아키텍처 정비 — 마무리 단계.** 씬 구조·서비스 수명·8개 asmdef 레이어·테스트 어셈블리·
가구/문 프리팹화(굽기까지 완료, 커밋 `015f874`)가 끝났다. 남은 것은 로비 정책(MIG-11, 결정 대기)이다 → §2

**다음 큰 작업 — 맵 생성 v0.4.** Type·Count·생성/실패 처리·B/C 비교·작업량 검증을 반영했고,
MAP-1 오른쪽 그레이박스 1차 생성까지 완료됐고, B/C 비교용 실내·계단·가구 생성기(MAP-15) 코드도 추가됐다.
B/C 메뉴 실행·씬 저장까지 완료했고(2026-09-06), 같은 날개 안 방-방 사이 여백을 없애는
재설계도 반영했다(방+홀 비율 68.5~83.0%). 수동 체감 확인 후 MAP-2로 진행한다. 착수 전
§1.2 MAP 과 [map-generation.md §2·§12](../architecture/map-generation.md)를 읽는다.
B안(`PlanBFurnitureSpawnSetup` — 가구 풀·후보·서버 생성기·앞마당 시작 위치)은 코드 구현·C# 빌드·Unity 메뉴 실행·
씬/설정 저장 완료, Unity Test Runner·Host/Client Play 검증 대기.

| 시스템 | 상태 |
| --- | --- |
| 일반 로비·인게임 로비·상점·스테이지 전환 | 세션 유지, 전환마다 플레이어 재스폰, 인게임 로비 ⇄ 스테이지는 이전 씬 먼저 언로드([ADR-0018](../architecture/decisions/ADR-0018-persistent-session-in-game-lobby.md)). 코드·설치 도구 반영(2026-09-28), 게스트·Steam 다인 미검증. 세션은 InGameLobby에서 열리고 첫 출발은 **Tutorial**, 정산 뒤 출발은 **Stage1**(B안·드릴카 안전 구역·조립 영역·정신력 UI·귀신·청소·부활 의식), 구 Game 은 **ProtoTypeGame**([ADR-0019](../architecture/decisions/ADR-0019-stage1-scene-split.md)) — 에디터 메뉴 실행·Stage1 진입 확인(ST-9) |
| 드릴카(모델) | Stage1 에 모델 프리팹 고정 배치(2026-09-29) — 임포트 1.26배(2026-10-04 1.4배 확대, 이전 0.9배), 텍스처 연결, 실내 = 안전 구역, 정신력 현황판 실내 앞벽, **반출 구역·조립 영역은 둘 다 차체 오른쪽(+X) 옆 땅(2026-10-04 후속 요청, Stage1·Tutorial), 반출 구역은 바닥에 칠한 주황(#C65A20) 페인트·흰(#FFFFFF) 외곽선·주황 조명으로 꾸밈(`FurnitureDeliveryZoneView`, 2026-11-03 초록 빛기둥에서 변경), 목표 가구는 구역 안 85%·1초 유지·내려놓은 상태일 때 포장되어 반출(`FurnitureDeliveryTracker`)**. DC-ZONE-1 컴파일·관련 EditMode 7/7(오른쪽 위치·지면·차체/장애물/서로 겹침) 통과, Host/Client 실기·귀신 NavMesh 재굽기 미검증 → [stage-system.md §2.1](stage-system.md) |
| 귀신(모델) | 2026-09-30 — `Ghost_Prototype` 본체 캡슐을 `Mesh/Ghost/Ghost.fbx`(천 귀신 스킨 메시)로 교체. 임포트 2배(높이 약 1.52m, 0.2m 부양), Y +90°로 정면 맞춤, 재질 `M_Ghost`(Lit 반투명 + 발광 텍스처, 어둠에선 윤곽만). 보는 사람 정신력이 낮을수록 선명(알파 0.3→0.9, 피어별 연출). EditMode 380개 중 378 통과(기존 소스 검사 실패 2건), 에디터·Host/Client 실기 외형 미검증 → [ghost-prototype.md §4](../architecture/ghost-prototype.md) |
| 부활 의식 | 2026-09-30 — Stage1 에 방 하나를 무작위로 **의식 방**으로 비우고(가구·얼룩 없음) 가운데 마법진·둘레 촛대 5개, 촛대에 E 로 촛불 꽂기(팀 재고 소모)·타이밍 점화·귀신 문 열기/방 이탈/점화 중 이동 시 초기화·정상/폐급(98%)/저주(2%) 판정·3초 보호. 폐급 효과는 키 반대·저주 이동만. **2026-10-04 방 비우기 수정(RV-FIX-1): 작업 가구를 보존할 수 있는 방을 미리 검증하고 제외 해제 금지·고정 얼룩 제외 적용. 컴파일·EditMode 28/28·PlayMode 7/7(Stage1 로컬 Host 진입 포함) 통과.** Host/Client 실기 미검증 → [revival-system.md](revival-system.md) |
| 상점·경제 | 2026-09-29 — 시작 $25·판마다 $50, 철제 드라이버 $35·철제 라이터 $10(플레이어별)·촛대 세트 $25(공동, 보유만), 철제 드라이버 수리(2당 $1·올림). 드라이버 내구도·라이터 보유는 Steam 로비 데이터로 판 사이 유지. 자동 테스트 통과, Steam 다인 실기 미검증 → [stage-system.md §2.2](stage-system.md) |
| 청소·대걸레·얼룩 | 화면 좌측 상단 청소 진행도 HUD(2026-09-29) — 얼룩 닦기·물품 반출 두 줄을 따로 표시. 합산 진행도·승패 연결(D-14)은 미정 유지 → [cleaning-system.md §2.1](../architecture/cleaning-system.md) |
| 플레이어 캐릭터 모델·애니메이션 | 모델·Animator·Player 프리팹 배선은 저장된 에셋이 원본(설치 메뉴는 ADR-0020으로 삭제). Humanoid 리타깃, 웅크리기·엎드리기 애니메이션 없음 |
| 가구 내구도·충돌 파손 | 기획 0.4(2026-09-16). 내구도 0에서 가구를 파괴하지 않는다(FD-10 재확정) — 파괴는 `FurnitureDefinition.DestroyAtZeroDurability` 스위치로 보존(기본 꺼짐). 조립 완성품은 0을 포함한 부품 내구도 평균. Unity 실행·Host/Client 검증 대기 |
| 플레이어 스킬(탐지·굴착) | 초안. 미결정 15건(MS-1~15) |
| 2인 가구 운반 | 2026-10-04 — 조준점 중간 순간 추종을 **두 손잡이 운반**(각자 잡은 점을 들고, 두 사람 위치로 방향이 돈다)·속도 서보로 교체, 운반 중 마찰 낮추기·문틀 끼임 보조·두 홀더/열린 문짝 충돌 끄기. EditMode·PlayMode(문틀 물리 시뮬레이션 5개) 통과, 실제 2인 접속 체감 미검증 → throw-system.md §3(삭제됨 — 던지기 개편 예정) |
| 플레이어 밀치기(맨손) | 2026-11-01 — 좌클릭 누름 차징·뗌 밀치기(가구 투척과 같은 조작), 조준선에서 가장 가까운 것이 2m 안의 살아 있는 플레이어일 때만. 서버가 시작 시각으로 차지를 재고 거리·쿨다운을 검증해 속도를 정하고, 대상 소유자가 `CharacterController` 에 넉백으로 더한다(ADR-0008 연장). 코드·EditMode 테스트 추가, **실제 2인 접속 체감·연출(모션·소리·화면)·튜닝값 미검증** → throw-system.md §6(삭제됨 — 던지기 개편 예정) |
| 헤드라이트(손전등 0.1 → 기본 장착 헤드라이트) | **2026-10-29 드릴카 자동 충전 폐지 → 배터리 팩(E 홀드, 초당 10→30%p, 공유 잔량 200%)로 충전([headlamp-system.md §8](headlamp-system.md)). 자동 테스트 통과, 실제 화면·Host/Client 미검증. 미결정 BP-1~4·HL-4.** 코드·Player 프리팹 배선(2026-09-28). F키 토글·배터리 0.3/s(2026-10-29 원문 복원)·드릴카 충전 5/s·15 이하 깜빡임·배터리 UI(드릴카 충전 중에만 표시 2026-10-29, `ICON_HeadLight_on/off` 아이콘 2026-10-04)·땅굴/은신 규칙 연결(정신력 어둠 노출은 2026-10-29 삭제). 효과음 3종(on/off/broken) 2026-11-01 연결(귀로 확인 전), 화면 밝기·그림자·Host/Client 미검증, 임시 선택 HL-1 → [headlamp-system.md](headlamp-system.md) |
| 일시정지 메뉴·나가기·연결 끊김 | 구현됨. 수동 검증·선행 검증 D-1 대기 |
| 설정 창 | 2026-10-03 — Title·ESC 메뉴 공용 창(오디오·마이크·조작·화면). 전체/음성/플레이어별 음량, 마이크 켜기·송신 방식·입력 레벨 막대·Steam 음성 설정, 감도·상하 반전, 화면 모드·해상도·수직 동기화·프레임 제한. EditMode 408건 중 406 통과(기존 MoleSkillWiringTests 2건), 외형·실기 미검증. 효과음·환경음 음량 슬라이더는 2026-10-29 추가(오디오 탭), 밝기는 다음 후보. **같은 날 2차:** 마이크 캡처를 Unity Microphone + Opus(Concentus)로 교체(ADR-0022) — 입력 장치·게인·노이즈 게이트(기본 켬)·내 목소리 듣기를 게임 안에서. EditMode 416건 중 414 통과(같은 기존 2건)·PlayMode 94/94. 실제 마이크·Steam 2PC 미검증, **맥 빌드 전 마이크 권한 문구 필요** → [settings-menu.md](../architecture/settings-menu.md) |
| 퀵슬롯(라디얼 휠) | **2026-12-13 전면 개편** — 맨손 + 아이템 5칸, 보유 기반 채우기·끌어 옮기기(하단 상시 슬롯바는 같은 날 뺌). 대걸레·나무 드라이버 삭제. 실기 조작감 미확인 |
| 가구 분해·조립(멀티 드라이버) | **2026-10-29 기획서 1.3 — 분해 = 큰 가구 → 포장된 짐더미 1개(무게·명칭·내구도 유지·크기만 축소, 조립 없이 드릴카 적재). 조립은 짐더미 기준 재정의 대기(MD-14), 크기 비율 잠정(MD-15), FM-IMPL-5.** FM-IMPL-1~3 구현·씬 설치. 기획서 1.1(2026-09-13): 우클릭을 끝까지 누르고 있어야 완료, 중앙 원형 게이지 HUD 구현. 분해 부품이 풀 보관 위치로 되돌아가던 버그 수정. EditMode 235개·PlayMode 32개 통과, 실제 Game Local Host에서 유지 완료·뗌 취소·부품 착지 확인. 조립 영역 트리거가 지면에서 1.5m 떠 있어 조립이 시작될 수 없던 문제를 2026-09-17 수정(코드만) — Game 씬에서 `GhostHunter > 가구용 멀티 드라이버 조립 영역 재배치`를 실행해야 반영된다. 기획서 1.2(2026-09-27, 코드만): 영역 안 아무 재료나 조준해 조립, 못 하면 "재료가 부족합니다" 등 이유 문구, 완성 가구는 재료로 안 셈. 조립 영역을 게임 화면에 상태 색으로 표시(`FurnitureAssemblyZoneView`) — Game 씬에서 `가구용 멀티 드라이버 행동 UI 설치` 실행 필요. 손목 애니메이션·실루엣 렌더링·원격 Host/Client·조립 검증 남음. **2026-11-01 사용 효과음 4종 연결**(사용 중 3초/9초·중단·완료, 귀로 확인 전). **2026-11-03 기획서 1.4:** 분해 가능 가구 N개를 목표 가구로 집계(짐더미·온전한 모양 모두 반출 인정, FM-IMPL-6). MD-3(N 수치)·4·6·13 TBD 유지 |
| 마이크·근접 음성 채팅 | **2026-10-03 캡처를 Steam Voice → Unity Microphone + Opus 로 교체(ADR-0022, VC-1·VC-19 변경)** — 설정 창 마이크 탭. 기획 0.5. 코드·배선 구현 완료, 자동 검증 통과(2026-09-17 재검증: EditMode 302/302 · PlayMode 57/57). **2026-10-04 사용자 최종 요청: XZ 원형 최대 25m만 유지, 원래 역거리 감쇠 복원(Dmin 1.5m·Dfade 7m·k 0.9), 서버 중계 27m**·벽 가림(레이 3개+로우패스, 원래 배율 0.32)·\|ΔY\| 2.6m 층 차단. Steam Voice 캡처(VC-1) · 기본 오픈 마이크(VC-3) — 2026-09-27 VAD 송신 게이트 제거(소리를 거르지 않고 전부 송신, VAD는 "말하는 중" 표시 전용)·끊김 원인이던 스트리밍 클립 재생을 `OnAudioFilterRead`로 교체 · 가구 제외 마스크(VC-6) 확정, 정책 VC-8·10·13·16 승인, UI 1차(VC-11) 구현. 남은 것은 실기 수동 검증(마이크·Steam 2PC·4인 대역폭·macOS)과 플레이테스트로 정할 수치(VC-4·7·21) |
| 3D 사운드(효과음·환경음) | 2026-10-29 — `IAudioService`(AudioSource 풀·거리 컬링·벽 가림·큐별 쿨다운/동시 수·버스 음량, `BootstrapInstaller` 등록), 큐·라이브러리·설정은 SO(`Assets/Settings/Audio/`), 서버 충돌 → `NetworkSoundEmitter` RPC → 각 접속자 로컬 재생(`FurnitureImpactSound`), 환경음 `AmbientSoundSource`. 가구 프리팹 64개에 연결·설정 창 효과음/환경음 슬라이더 연결(2026-10-29). **2026-11-01 라이터 효과음 5종 연결**(장착·해제·파손·점화 시작·점화 완료, 첫 `SoundCue` 에셋). 그 외 오디오 에셋 없음, 귀로 확인·Host/Client 실기 미검증 → [audio-system.md](../architecture/audio-system.md) |
| 맵·방 프리셋·스폰·작업 대상 가구 | 기획서 v0.4 반영. Type·Count·B/C 비교·작업량 검증, 기존 도면·MAP-15 기록 포함. 미결정은 map-generation.md §12(MG-1~23). Stage1 집은 벽·천장·지붕을 마감하고 천장등 36개를 Hub 에서 조절(MAP-20, 2026-09-28). Stage1 하늘·조명은 밤 + 암흑(천장등 기본 꺼짐·환경광 형체만 보이는 수준·검은 안개 0.025·하늘 반사 0.25(사용자 튜닝값), map-generation §10.1.6 "암흑") — EditMode 33/33 통과, 육안 확인 대기 |

---

## 1. 마일스톤

### 스테이지 시스템 (2026-09-27 규칙 확정)

기준: [스테이지 시스템 기획서](stage-system.md). 보상 금액·치료비는 추후 밸런싱이며, 이번 범위는 현재 방의 정산 이력까지만 저장한다.

| # | 작업 | 상태 |
| --- | --- | --- |
| ST-11 | Stage2 원본 OBJ 씬·필수 서비스·가구 18개 잡기/반출·Stage1 다음 출발 | **구현·자동 검증 완료(2026-11-09)** — 전체 EditMode 735/735, 목표 확정 후 관련 72/72·PlayMode 10/10·정산 추가 2/2. 실제 밤 화면·2인 운반·Steam 2PC 확인 대기 → [stage2.md](stage2.md) |
| ST-12 | Stage2 새 SH3D·map 원본의 구조·가구 배치 갱신 | **구현·구조 검증(2026-11-15)** — 컴파일·구조 5/5. 원본 옷장 배치가 드레스룸 통로를 막아 Local Host 흐름 2건 실패, 원본 유지/위치 조정 확인 대기 → [stage2.md](stage2.md) |
| ST-13 | Stage2 2층 구조·지붕·리프트 배치·여닫이문 상호작용화 | **구현·자동 검증(2026-11-16)** — EditMode 792/792, 관련 PlayMode 29/31(드레스룸 통로 2건은 ST-12와 같은 원인). 밤 화면·조작감·Steam 2PC 확인 대기 → [stage2.md](stage2.md) |
| ST-14 | 인게임 로비를 로우폴리 카지노 맵으로 개편(메시·프리팹·재질·조명 직접 제작, 도박 기능 제외) | **구현·자동 검증(2026-11-21)** — EditMode 795/795, PlayMode 8/10(기존 Stage2 드레스룸 실패 2건), 배치 렌더 확인. 도박 규칙(`TBD`)·원본 에디터 화면·Steam 다인 확인 대기 → [stage-system.md §1.1.1](stage-system.md) |
| ST-1 | 2명 이상·게스트 전원 준비 시 시작 | 코드 반영, Unity·Steam 수동 검증 대기 |
| ST-2 | 로비 전원 음성 채널 | 코드 반영, Steam 2PC 청감 검증 대기 |
| ST-3 | 시작 후 초대·방 코드·Steam 로비 중도 참가 차단 | 로비 참가 닫기·진입 검증 코드 반영, Steam 2PC 검증 대기 |
| ST-4 | 로딩·진행 중 무작위 호스트 이전과 상태 복구 | 스냅샷 배포·최신 복제본 선출·NGO 재호스트·주요 상태 복원 코드 반영, C# 빌드 통과. Steam 2~4인 실기 검증·직전 변경 커밋 확인·일시적 상태 전수 복구 대기 → [ADR-0017](../architecture/decisions/ADR-0017-host-migration.md) |
| ST-5 | 드릴카 종료 버튼·실종자 판정·정산 수치와 방 안 이력 | 코드·Steam 로비 정산 이력 게시 반영, Unity·Steam 수동 검증 대기 |
| ST-6 | ESC `스테이지 나가기`·개인 `타이틀로` | 스테이지 나가기 코드 반영, 호스트 개인 이탈은 ST-4 대기 |
| ST-8 | 일반 로비 / 인게임 로비 분리 — 세션 유지, 인게임 로비 ⇄ 스테이지, 상점 이동(방장 전용), 인게임 로비부터 참가 차단 | **코드·설치 도구 반영(2026-09-28)** — Local Host 전 흐름 자동 검증. 에디터 메뉴 `GhostHunter > 인게임 로비 씬 생성` 실행·게스트 동기화·Steam 다인 검증 대기 → [ADR-0018](../architecture/decisions/ADR-0018-persistent-session-in-game-lobby.md) |
| ST-9 | Game → ProtoTypeGame 이름 변경, 스테이지 씬 Stage1 신설·인게임 로비 출발 연동(B안·드릴카 안전 구역·조립 영역·정신력 UI 이전) | **코드·설치 도구 반영(2026-09-28)** — 검증용 복제 프로젝트에서 도구 실행·EditMode·PlayMode(인게임 로비 ⇄ Stage1) 자동 검증. 원본 에디터에서 메뉴 실행·Local Host Stage1 진입 확인 완료. 드릴카 종료·정산·게스트·Steam 다인 검증 대기. 귀신·청소 이전은 미정 → [ADR-0019](../architecture/decisions/ADR-0019-stage1-scene-split.md) |
| ST-7 | 비정상 종료의 공동 아이템 복구 | 임시 공동 상점·선반 코드 반영. Temp 아이템은 사용자 결정에 따라 구매·보유만 가능하므로 현 단계에서 소비/복구 대상 없음. |
| SHOP-FIX-1 | 상점 구매·수리 중 플레이어 목록 순회 예외 수정 | **구현·자동 검증 완료(2026-10-05)** — UI 전용 목록 재사용·원본 변경과 순회 분리. Unity 컴파일·상점 EditMode 10/10·로비 PlayMode 5/5 통과(구매·수리·잔액·장비 확인). 실제 IMGUI 버튼 클릭·Steam 다인은 확인 필요 → [stage-system.md §2.2](stage-system.md#22-상점경제-2026-09-29-사용자-확정) |
| ST-10 | F2 튜닝 창에서 현재 공동 잔액 표시·조절 | **구현·자동 검증 완료(2026-10-05)** — 호스트만 숫자 입력/적용·±$1, 실제 상점 반영·재고/장비 보존. Unity 컴파일·EditMode 10/10·PlayMode 12/12 통과. 실제 F2 화면·Steam 다인은 확인 필요 → [stage-system.md §2.2](stage-system.md#22-상점경제-2026-09-29-사용자-확정) |

### Tutorial 원룸 (2026-10-02 사용자 요청)

| # | 작업 | 상태 |
| --- | --- | --- |
| TU-1 | 모텔 텍스처·Tutorial 씬·Stage1 조명·앞 드릴카·첫 게임/다음 Stage1 흐름 | **구현 완료** — 씬/프리팹 저장·컴파일·Local Host 종료/전멸 전환 확인 |
| TU-2 | 202호 도면 배치·얼룩/소품 랜덤·고정 위치 반출 가구·귀신 3종 현상·키캡/퀘스트 | **구현 완료** — 관련 PlayMode 43/43·EditMode 35/35. Steam 2~4인과 시간/난이도 실기 확인 필요, 가구별 가격 미정 → [tutorial-stage.md](tutorial-stage.md) |
| TU-3 | 베이스 귀신 '뒤돌아보지마' 기믹 구현 — 어택 중 시선 정지·정지 면역·가속·거리 구간별 공격 시선 조건 | **구현(2026-11-01, Tutorial 한정)** — `GhostGazeFreeze`·화면 렌더링 바라봄 보고 RPC·포획 거리 판정. 상태 기계 EditMode 10건 통과. **실플레이·Steam 다인 미검증, 정지 연출(BG-3)·호스트 이전 복원 미구현** → [ghost-base.md](ghost-base.md), [ghost-prototype.md](../architecture/ghost-prototype.md) |
| TU-4 | 박치기 공룡 귀신 — 어택 중 추격→돌진 준비→돌진→스턴 반복, 가구 내구도 피해(FD-7 예외)·어택 종료 유예 | **구현(2026-11-07, Stage1·ProtoTypeGame)** — `GhostDinoCharge`·컨트롤러 partial·`FurnitureNetworkPhysics.ServerApplyDirectDamage`. EditMode 14건·PlayMode 7건 통과. **실제 Stage1 플레이·예고 연출(BD-2)·난이도별 속도(BD-1)·호스트 이전 복원 미검증** → [ghost-dino.md](ghost-dino.md) |

### 씬 전환 오류 (2026-10-04 사용자 로그)

| # | 작업 | 상태 |
| --- | --- | --- |
| SF-FIX-3 | 스테이지 종료 후 정산 화면의 플레이어 낙하 수정 | **구현·자동 검증 완료(2026-10-05)** — 수정 전 낙하 재현. 로딩·정산 중 이동/중력 정지·수직 속도 초기화, Result 카메라 월드 렌더링 제외. Unity 컴파일·EditMode 38/38·PlayMode 8/8 통과(정산 위치 유지·플레이어/세션 보존·정상 종료/전멸·복귀 후 중력 재개). 실제 화면·Steam 다인은 확인 필요 → [stage-system.md §6](stage-system.md#6-정산) |
| SF-FIX-1 | 첫 인게임 로비 출발의 NGO 씬 핸들 연결 누락 오류 수정 | 원인 확인·미수정 — `Failed to remove InGameLobby scene handles`. 자동 씬 전환 검사가 오류 로그를 무시하므로 통과와 별개로 남음. 원격 게스트 영향 확인 필요 → [ADR-0018 검증 주의](../architecture/decisions/ADR-0018-persistent-session-in-game-lobby.md#검증-주의-2026-10-04) |
| SF-FIX-2 | Local Tutorial 종료 확인창 클릭·실내 판정과 정산 복귀 수정 | **구현·자동 검증 완료** — 새 Input System 클릭 처리, 실제 바닥에 맞춘 SafeZone 하단 보정. Unity 컴파일·관련 EditMode 21/21·PlayMode 4/4 통과. 실제 사용자 화면·Steam 다인은 확인 필요, SF-FIX-1은 별도 미해결 → [Tutorial 검증](tutorial-stage.md#검증) |

### 드릴카 구역 배치 (2026-10-04 사용자 요청)

| # | 작업 | 상태 |
| --- | --- | --- |
| DC-ZONE-2 | 반출 구역 중앙에 가구를 내려놓는 의미의 흰 심볼 추가 | 완료(2026-11-09, 자동 렌더 검증) — 소파·아래 화살표·받침선, 기존 주황 페인트 위 표시. 컴파일 성공·관련 EditMode 7/7·PlayMode 1/1 통과, PNG 확인. 실제 플레이 시인성은 확인 필요 → [stage-system.md §2.1](stage-system.md) |
| DC-ZONE-1 | 형광으로 표시되는 설치(조립)·반출 구역을 둘 다 드릴카 기준 오른쪽으로 이동(Stage1·Tutorial) | 완료 — 차 로컬 +X 옆에 앞뒤 배치(조립 (5.5, 0, −3), 반출 (5.5, 1.25, 3)), 형광 표시와 판정 구역 함께 이동. 컴파일·관련 EditMode 7/7 통과(지면·차체/장애물/서로 겹침 없음). 게임 화면 실기 미확인 |

### 부활 의식 방 수정 (2026-10-04 사용자 요청)

| # | 작업 | 상태 |
| --- | --- | --- |
| RV-VIS-1 | 마법진과 촛대 위치·바닥 마감 높이를 맞춰 표시 누락 방지 | 구현·자동 검증 완료(2026-10-05) — 촛대 원에서 마법진 크기 계산, 꼭짓점 원 확대, RoomFloor 윗면에 표시물 배치. 관련 EditMode 4/4·PlayMode 3/3(실제 렌더 1 포함) 통과. Steam 다인 실기 미검증 → [revival-system.md](revival-system.md) |
| RV-FIX-1 | 가구 배치 수량을 보존할 수 있는 의식 방 선택, 방 제외 해제 금지, 고정 가구·얼룩 제거 후 의식 배치 | 코드·자동 검증 완료 — 기존 문제 3개 실패 재현 후 통과, 컴파일·EditMode 28/28·PlayMode 7/7. 실제 Stage1 로컬 Host에서 작업 가구 16개 유지·의식 방 가구/얼룩 없음·촛대 5개 확인. 원격 Host/Client 실기 미검증 |

### 청소 프로토타입 (2026-09-12 사용자 요청)

| # | 작업 | 상태 |
| --- | --- | --- |
| CL-1 | 퀵슬롯 대걸레 장착·좌클릭 얼룩 제거·B안 랜덤 얼룩·F1 HUD 초기화 | **구현·설치 완료** — Local Host 입력·청소·재배치 확인. 자동 검증은 [구현 문서](../architecture/cleaning-system.md). 얼룩 상세 룰·가구 완료·진행도는 미정 유지, Steam 2PC 검증 대기 |

| # | 마일스톤 | 목표 | 완료 기준 | 상태 |
| --- | --- | --- | --- | --- |
| M0~M6 | 프로토타입 | 던지기 메커닉 검증 | 아래 §3 | **완료** (실기 검증 항목 제외) |
| **MIG** | **아키텍처 정비** | 본 프로젝트 구조로 이관 | §2 전 항목 | **거의 완료** — MIG-11(결정 대기) 외 전부 |
| M7 | 가구 간 물리 + 정리 | 연쇄 충돌이 두 클라이언트에서 자연스럽게 | §3 M7 | 대기 |
| **MAP** | **맵 생성 v0.4** | B안 다층 구조 + Room Preset·Spawn Point·Target Furniture Type/Count | [map-generation.md](../architecture/map-generation.md) §9·§10.2 검증 통과 | **진행 중** — B안 선택·랜덤 가구 1차 설치 완료(MAP-19), Unity Test Runner·Host/Client·정식 작업 판정·체감 검증 대기 (아래 §1.2) |
| M8 | **게임 설계** | 루프·승패·유령 세부 규칙 확정 | [gdd.md §1·§2](gdd.md) TBD 해소 + [ghost-system.md §13](ghost-system.md) 잔여 결정 | **부분 진행 — 귀신 공통 규칙 기획 확정, 유령 P1 + 정신력 코어 구현. 루프·승패 미정** |
| M9 | 실기 검증 | Steam 2PC 전 경로 통과 | [PB-08](../workflow/playbooks.md) 전항 | 대기 |
| M10 | 게임플레이 완성 | 승패 조건까지 동작 | 매치 시작→종료 완주 | 대기 |
| M11 | 폴리싱 & 빌드 | 배포 가능 상태 | Windows·macOS 빌드 + 성능 목표 | 대기 |

> **M8이 병목이다.** 2026-08-30 [귀신 시스템 기획서](ghost-system.md)로 귀신 공통 규칙(상태·정신력 구간·어택 판정·탐지·추격·예외)은 확정됐다. 남은 병목은 **게임 루프와 승패 조건(D-4)** 이며, 그것이 없으면 `Result` 씬과 정식 라운드 구조를 완성할 수 없다.

> **지금 사용자에게 필요한 것** (2026-08-23)
> 1. D-2 / D-3 결정 → MIG-11 마무리
> 2. D-4 / D-11 / D-12 최종 결정 → M8 기획 완료 (D-10 은 귀신 시스템 기획서로 해결됨)
> 3. 필요 시 F1 HUD에서 귀신 P1을 반복 플레이 테스트하고 임시 수치를 조정
> 4. (2026-08-31 추가) D-13 / D-14 결정 → 두더지 스킬 구현 착수 가능
>    ([mole-skill-system.md](mole-skill-system.md) 초안의 MS-1~15)
> 5. (2026-09-04 갱신) **일시정지 메뉴 구현 완료.** 자동 테스트는 통과했다.
>    사용자가 해 줄 일: **① 에디터에서 직접 플레이해 §10.4~§10.5 수동 검증**,
>    **② 선행 검증 D-1**(클라이언트 씬 동기화 모드 — §5 백로그. 참이면 게스트 경로가 무너진다)
>    → [pause-menu.md §10](../architecture/pause-menu.md)
> 6. (과거 기록, 2026-09-05) **맵 생성 기획서 v0.3 반영 + 결정 4건 완료.** D-17·D-18·D-19·D-20 해결 —
>    규모 20×16m ×2층 + 다락 14×10m / `MapScale` 1.0 / 소형 오브젝트 미리 배치 / 라운드별 개별 매치.
>    층별 도면 3장도 실측값으로 반영했다. **MAP-1 그레이박스는 지금 착수할 수 있다.**
>    사용자가 해 줄 일: **① 씬 재생성 승인**(생성 도구 재실행은 `Game` 씬을 새로 만든다),
>    ② D-21 오픈 보이드 처리 방침 → [map-generation.md §12](../architecture/map-generation.md) · 위 §1.2 MAP 보드
> 7. (2026-09-12 현재) **B안 선택·랜덤 가구 1차 코드 완료.** Game 씬에서 B안 가구 랜덤 배치 설치/검증 메뉴를
>    실행한 뒤 Bootstrap Local Host·Host/Client로 확인한다. 전체 씬 재생성은 필요 없다 → [설치 절차 §10.1.3](../architecture/map-generation.md).

### 1.1 M8 귀신·정신력 통합 TODO

> 2026-08-24 전체 검토에서 확인한 후속 작업이다. 현재 P1 코어의 결함과 정식 게임플레이
> 연결 대기 항목을 함께 추적하되, 기획 결정이 필요한 작업은 D-10~D-12 확정 전에 구현하지 않는다.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| M8-GS-1a | 귀신 프로토타입의 모의 정신력을 제거하고, 귀신 HUD가 `ISanityTeamService`의 팀 평균 판정값을 그대로 읽게 한다. | — | ✅ 완료 (2026-08-24) |
| M8-GS-1b | 그 팀 평균으로 귀신 상태·이벤트·어택 조건을 **판정**한다. | — (D-10 해결) | ✅ **완료 (2026-08-30)** — 팀 평균 80/60 구간으로 상태 전이, 10초 §7.3 확률 판정, 어택 30~90초, 자연 진정 30초, 강제 진정 10초 → [ghost-prototype.md](../architecture/ghost-prototype.md) |
| M8-GS-1c | [귀신 공통 시스템 원문 0.2](ghost-system.md)를 구현에 반영한다: 활동 시작, 0~30 어택 100%, 일반/고위험 지속시간, 자연 진정으로의 아이템 강제 종료, 10초 수색, 0.2초·1m 타깃 선정과 최단 경로 이동, 활동 중 본체 목격 정신력 감소, 경고·어택 조명. | G-9 고위험 종료·G-17 목격 기준·G-18 탐지 강화 수치, Unity PlayMode 검증 | **부분 구현 — 코드·에셋·실제 청소 진행도·자동 스폰 연결. 중간 .NET 빌드 통과, 최신 빌드는 병행 `GrabController.cs` 오류로 실패. 런타임 검증 대기(2026-09-27)** → [ghost-prototype.md](../architecture/ghost-prototype.md) |
| M8-GS-1d | 귀신 AI 실험 요소 적용과 개별/전체 런타임 토글 | 정식 채택·수치는 플레이 확인 후 결정 | **구현·자동 검증 통과 (2026-09-30)** — EditMode 65/65·PlayMode 16/16, 실제 체감 미검증 → [ghost-ai-experiments.md](ghost-ai-experiments.md) |
| M8-GS-1e | [귀신 공통 시스템 원문 0.3](ghost-system.md)을 구현에 반영한다: 자연 진정 40초, 조기 종료 60초 이내, 청소 40~50% 일회성 강제 어택, 쉬움 난이도 사망 시 어택 종료, 튜토리얼 시야 축소. | G-22 청소 전제 충돌 · G-23 난이도 정의 · G-24 시야 수치 확정 · G-25 비활동/활동 | **부분 구현(2026-11-01)** — 자연 진정 40초·조기 종료 60초·Tutorial 시야 7.5m 반영. 청소 40~50% 일회성·쉬움 사망 종료는 대기 → [ghost-system.md §12.3](ghost-system.md) |
| M8-GS-1f | [귀신 공통 시스템 원문 0.4](ghost-system.md) "귀신 움직이는 로직"(§9.6)을 구현에 반영한다: 어택 중 소리 조사(작은 물건 내려놓기·대형 가구 운반), 층 활동량 가산 배회, 0.5초 훑기. | G-27 소음 거리·음성 / G-28 활동량 정의 / G-29 적용 상태 / G-30 7m 스폰 | **부분 구현(2026-11-06, [TEMP] 수치)** — `Noise Reaction` 토글, EditMode 677/677·PlayMode 212/212. 7m 스폰·음성 소음 미구현, 가구 훑기 실제 체감 미검증 → [ghost-prototype.md](../architecture/ghost-prototype.md) |
| M8-GS-2 | 9종 초자연현상 중 무엇을 `귀신 이벤트 목격`으로 처리할지 정의하고, 서버 가시 판정에서 `ServerApplyGhostEventWitnessed()`를 호출한다. 단순 근접은 현재 감소 조건이 아니다. | [G-6](ghost-system.md) | ✅ **완료 (2026-08-31)** — 사용자 확정: 종류 불문 목격 시 전부 적용, 감소량 10→**15**. `GhostPrototypeController.ServerCheckPhenomenonWitnessed`(거리 12m·각도 70°·가림)가 현상 발생마다 판정해 `ServerApplyGhostEventWitnessed()` 호출 → [ghost-prototype.md §4](../architecture/ghost-prototype.md) |
| M8-GS-3 | 시체 목격·정신력 아이템·귀중품 발견·사망·스테이지 생명주기를 정신력 서버 API에 연결한다. | 관련 시스템 구현 | **부분 — 헤드라이트·드릴카 어둠 노출 연결(2026-09-28)은 2026-10-29 어둠 감소 삭제로 제거.** 귀중품·돈 발견 증가 API `ServerApplyValuableFound`·금액표는 구현(호출부 = 귀중품 획득 시스템, 추후). 시체·아이템·스테이지 생명주기 대기 |
| M8-GS-11 | **정신력 원문 0.4 반영 (2026-10-29, 사용자 확정):** 귀신 이벤트 15→5, 시체 20→10, 어둠 감소 삭제(판정 체인·스냅샷 필드·F1 버튼 제거), 귀중품 증가표·API, 모니터는 월드 P1~P4 유지. | 귀중품 획득 시스템(추후) | ✅ **코드·문서 반영.** 후속 확정(2026-10-29): 금액 체계는 표 4종뿐, 증가는 개인에게만, 이벤트·본체 목격 합산(−10)은 의도, 헤드라이트는 시야 확보용, 모니터 레퍼런스 이미지 저장. 컴파일 통과, 정신력 EditMode 통과. Unity 에디터·Host 실기 미확인 → [sanity-system.md](sanity-system.md) §4·§6.2 |
| M8-GS-4a | 정신력 20 이하 카메라 테두리 노이즈를 URP Volume 연출로 연결한다. | — | ✅ 완료 (2026-08-24) — **2026-08-31 재검증**: `AssetDatabase.AddObjectToAsset` 누락으로 비네트·필름그레인·색수차가 실제로는 저장되지 않고 있었다(2026-08-24 당시엔 인스펙터에서만 보이다 사라지는 버그). 굴착 스킬 연출 작업 중 발견해 수정 완료 → [mole-skill-system.md §8](mole-skill-system.md) |
| M8-GS-4b | 10 이하 속삭임, 5 이하 숨소리·심장 소리를 실제 SFX 재생으로 연결한다. | 오디오 에셋 | 대기 |
| M8-GS-5 | 정신력 0에서 새 시체 목격 시 값이 변하지 않았는데도 감소 성공으로 보고하는 `SanityState.WitnessCorpse()` 반환값과 F1 메시지를 수정하고 회귀 테스트를 추가한다. | — | 대기 |
| M8-GS-6 | 원격 클라이언트 F1 HUD가 스폰된 귀신을 찾지 못하고 남은 상태 시간을 0초로 표시하는 문제를 수정한다. | — | ✅ **해결 (2026-08-30)** — 재구현에서 귀신 F1 조작을 Host 전용으로 두어(`IGhostDebug.CanControl` = `IsServer`) 원격이 귀신을 조회하지 않는다. 원격은 복제된 `GhostPhase` 로 연출만 재생한다 |
| M8-GS-7 | 귀신 스폰·탐지·추격·공격, 정신력 복제·팀 평균·HUD 갱신, 귀신 이벤트→정신력→HUD 흐름의 PlayMode 통합 테스트를 추가한다. | M8-GS-1~6 | 대기 — 상태 기계·시야 기하는 EditMode 로 검증됨(93건). 스폰·탐지·추격의 PlayMode 통합 테스트가 남음 |
| M8-GS-8 | Steam 2PC에서 귀신·정신력 상태와 개인/팀 HUD 동기화를 검증한다. | M8-GS-7, M9 환경 | 대기 |
| M8-GS-9 | Unity Editor 재시작 후 Local Host 기본 UDP 7777 점유가 재발하는지 확인하고, 재발하면 `UnityTransport` 종료 수명주기를 진단한다. | — | 대기 |
| M8-GS-10 | 스폰된 귀신을 Scene 뷰에서 식별할 수 있도록 전용 레이어와 Gizmo 표식을 둔다. | — | ✅ **완료 (2026-08-30)** — `GhostPrototype` 레이어(10)·파란 Scene Gizmo 추가, 플레이어 카메라 culling mask는 변경하지 않음 |


### 1.2 MAP 맵 생성 v0.4 TODO

> 2026-09-05 v0.3 반영 작업에 **v0.4(2026-09-12 수령)**의 Target Type·Count·조건별 재처리·
> B/C 비교·작업량 검증을 추가한 보드다 → [맵 생성 시스템 기획서](../architecture/map-generation.md).
> **현재 제작 기준은 B안(2026-09-12 사용자 선택, MG-20 해결).** MAP-15의 저장된 B안 실내를
> 기반으로 MAP-19 랜덤 가구를 구현한다. MAP-1은 A안의 기존 그레이박스 기록으로 보존한다.
>
> ⚠️ 전체 `GhostHunter > 프로토타입 게임 생성`은 `Game` 씬을 **처음부터 다시 만든다**(CLAUDE.md §3).
> MAP-1은 기존 두 집을 보존하는 전용 메뉴 `GhostHunter > 맵 v0.3 그레이박스 오른쪽에 추가`로 분리했다.
>
> **추가 도면:** [HousePlanB·C 비교·층별 치수](../architecture/map-generation.md#house-plan-bc)를 참고한다.
> 파일명과 이미지 내부 B/C 제목이 반대다. B안은 `HousePlanC.png`, 30×24m ×2층 + 다락 20×14m다.
> MAP-19 설치 메뉴가 B안 가구 풀·후보·앞마당 시작 위치를 연결한다. 기존 맵·C안은 보존한다.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| MAP-16 | **맵 기획서 v0.4 문서 동기화** — Target Furniture Type·Count, 생성 순서·실패 처리·B/C 비교·작업량 검증을 반영하고 GDD·문서 안내를 맞춘다 | 사용자 제공 v0.4 원문 | **완료 (2026-09-12)** — 원문 표 53행·생성 순서·검증 항목 19개 대조, 로컬 링크·이미지 참조·diff 검사 통과. 문서만 수정 |
| MAP-19 | **B안 선택 + 가구 랜덤 배치 첫 구현** — 후보·씬 풀·서버 배치·탐지 대상·설정·B안 시작 위치·설치/검증 메뉴·테스트 | **B안 선택 확정 (2026-09-12, 사용자)** | **1차 설치 완료** — 풀 16개·안전 후보 91개·앞마당 시작 위치를 Game 씬에 저장하고 설치 내부 seed 0~15 검증 통과. C# 빌드 경고 0·오류 0, standalone NUnit 계획 테스트 13/13. Unity Test Runner·Host/Client 미실행 → [설치 절차 §10.1.3](../architecture/map-generation.md) |
| MAP-20 | **Stage1 집 마감·천장등** — 벽을 천장까지(실내 2.8·외벽 3.0m), 문 위 인방, 2층 테두리·다락 지붕, 층별 천장 패널, 계단 구멍 난간, 방·홀 천장등 36개 + Hub(Tab) "조명" 섹션(층·방 스위치·밝기·그림자·해·환경광). 후속: 방 출입구 23곳에 `Door_1.0m`(새 프리팹) 문 | 사용자 요청(2026-09-28) | **씬·코드 반영 (2026-09-28)** — 검증용 복제본 EditMode 320건 중 318 통과(새 `Stage1StructureTests` 6/6, 실패 2건은 손대지 않은 `MoleSkillWiringTests` 소스 검사). 에디터 Play 육안·Host/Client 미확인. 다락 게스트룸 문이 계단 구멍으로 열리는 문제는 사용자 결정 대기. **후속(2026-09-28)** — 밤 하늘 + 사용자 요청 "밝기 최대한 낮춰"로 천장등 0.3·패널 0.15·달 0.01·씬 환경광 밤값(배율 ×1)·하늘 노출 0.006 까지 내렸다(값만 바꿈, 육안 확인 대기) → [map-generation.md §10.1.6](../architecture/map-generation.md) |
| MAP-1 | **그레이박스 제작** — 20×16m 2개 층 + 14×10m 다락을 빈 상자로 세우고 크기·동선만 본다 | ✅ MG-2 · ✅ MG-3 | **1차 생성 완료 / 체감 검증 대기 (2026-09-05)** — `Game/House_01_V03_Graybox_Right`, 방 7+8+6=21. 기존 두 집 오른쪽 실제 외곽 3m. 계단·오픈 보이드는 TBD 표식만 유지 |
| MAP-2 | **B안 다층 게임 배선 통합** — MAP-15의 층별 그룹·슬래브·여백 정리 좌표를 사용. 기존 단층 생성기를 A안으로 다시 만드는 작업은 현재 제작 경로에서 대체 | MAP-15 · ✅ MG-20 | **부분 구현** — 구조 저장 완료, 랜덤 가구·시작 위치는 MAP-19. 귀신·은신처 등 전체 게임 배선은 후속 |
| MAP-3 | **B안 계단 A·B 확정·검증** — 기존 임시 경사 계단 4개를 기반으로 폭·층고·경사·계단참 검증. A안 도면의 폭 2.2m는 B안 최종값이 아님 | MG-7 | **TEMP 구조 저장 / 최종 수치·Play 대기** |
| MAP-4 | **Room Slot 카테고리화** — `RoomSlotAssigner` 가 카테고리별 풀에서 뽑도록. 현재는 침실 전용 단일 풀 | MAP-2 | 대기 |
| MAP-5 | **카테고리별 프리셋 제작** — 동일 카테고리의 House 전체 슬롯 수 이상 필요(2층 침실 4칸만 보면 최소 4종, 현재 3종). B안 여백 정리 실내에 맞추며 최종 제작 수량은 MG-13 | MG-13 · ✅ MG-20 | 대기 |
| MAP-6 | **Spawn Point 시스템** — 후보 타입·크기·허용 풀 + 타입별 수량 선택. 사전 배치 풀에서 선택한 가구만 이동 | ✅ MG-14 · MG-9 | **부분 구현(MAP-19)** — 데이터·계획·서버 코드, B안 Floor 설치 도구. Desk/Sofa/Wall 소품 배선과 기존 프리셋 전환은 대기 |
| MAP-7 | **이전 Work Room 선정 범위 확인** — v0.4에 방 선정 단계·6~8개 방·20~25개 기준이 없음. 별도 방 제한을 유지하는지 확인 | MG-6 | **보류** — 최신 작업량 구현은 MAP-17의 Type·Count 기준 |
| MAP-8 | **이동·운반 경로 검증** — 문·계단·필수 이동 경로 차단 금지, 운반 가능 위치, 모든 Target Furniture의 반출 지점 도달 가능 여부. 실패 시 §8에 맞춰 재선정·재배치 | **MG-11**(판정 방법) · MG-12(재시도 상한) | 대기 |
| MAP-9 | **스페셜 공간 해금** — 다락·지하실 잠금 + 열쇠. 다락 도면에 **비밀 보관실**(2.4×1.8m)이 있다 | MG-15 · MG-17 · MG-18(지하 도면 없음) | 대기 |
| MAP-10 | **라운드별 맵** — 원룸 / 작은 2층집 / 대저택 / 인형공장. **라운드마다 개별 매치**(매치 1 = 맵 1) | ✅ MG-4 · **D-4**(게임 루프) | 대기 |
| MAP-11 | **귀신 AI 층간 이동** — 배회 목적지를 NavMesh 에서 뽑아 모든 층이 후보, 전용 NavMesh 반경 0.25m 로 1.0m 문틀 통과, 층 인식 도착·걸림 복구·수색 배회·경로 방향 문 열기 | MAP-2 · MAP-3 | **구현 (2026-09-28) · 수정 (2026-09-29)** — Stage1 계단 4개가 경사 콜라이더 끝 0.24m 틈 때문에 NavMesh 에서 위층과 끊겨 있던 것을 `Stair_Top_Lip_Collider` 로 메움(`Stage1GhostNavigationTests` 로 실제 씬 검증). 배회에 순찰 기억(안 간 곳·다른 층 우선)·도착 시 두리번·닫힌 문 너머 목적지 제외·열린 문짝 비충돌 추가(`GhostRoamMemoryTests`). Host 플레이 확인 대기 → [ghost-prototype.md §3·§6](../architecture/ghost-prototype.md) |
| MAP-13 | **오픈 보이드** — 2층 갤러리 홀 한가운데가 1층으로 뚫려 있다. 난간·낙하·층간 시야/소리 판정 | D-21 | 대기 — **다층 설계의 핵심** |
| MAP-12 | **굴착 도약 높이 재검증** — 기준이 "2층을 바로 올라갈 정도"인데 현재 4m 는 단층 기준 임시값이다 | MAP-2 | 대기 → [mole-skill-system.md §5.4](mole-skill-system.md) |
| MAP-14 | **HousePlanB·C 도면 컨텍스트 반영** — 파일명/도면 제목 대응, 층별 치수·배치 비교, 미확정 항목과 이미지 인덱스 연결 | 도면 2장 수령 | **완료 (2026-09-05)** — 도면 직접 대조, 관련 링크 11건 유효·diff 검사 통과. 문서 작업이며 규모 변경·씬 생성은 별도 |
| MAP-15 | **B·C 대저택 실내 프로토타입** — 기존 Game 씬에 `House_Prototype_PlanB/C`를 덧붙이고 도면 치수 방·실내 벽·현관·창문·임시 조명·실제 계단 A/B·난간·기존 Furniture 프리팹을 배치. 앞마당·연결 바닥, 상부 계단 개구부·가구/벽/문/계단 통로 검증과 NGO 해시 갱신 포함 | MAP-14 · 기존 `House_01`/원본/그레이박스 보존 | **메뉴 실행·씬 저장 완료 (2026-09-06)** — 원본 도면 방 치수가 만든 여백(층당 36~53%)을 없애는 재설계도 함께 반영해 방+홀 비율 68.5~83.0%. 수동 Play·최종 계단 수치(MG-7)는 대기. B안 채택(MG-20)은 2026-09-12 MAP-19에서 해결 → [map-generation.md §2](../architecture/map-generation.md#house-plan-bc) |
| MAP-17 | **Target Furniture 선정·배치·검증** — Type/Count·방 분산·수량 충족·조건별 재처리 | MG-10 · MG-12 · MG-21~23 · D-14 | **부분 구현(MAP-19)** — 임시 4종 16개 추가 풀·안전 후보 91개·선정·충돌/중복 검사·대상 복제 설치 완료. 정식 작업 판정·반출·보충 정책·Host/Client 검증 대기 |
| MAP-18 | **v0.4 레벨·작업량 플레이 검증** — B안 도주 공간, 2~3인 통행, 가구 운반, 이동 시간·귀신 조우·Type/Count/총량·플레이타임. 필요 시 C안 비교 | 레벨: MAP-15 / 작업량: MAP-19·MG-21 | **대기** — B안 채택 자체는 완료(MG-20). 체감·작업량 검증과 구분 |

### 1.3 MS 두더지 스킬 TODO

> 2026-09-05 [두더지 스킬 기획서 1.0](mole-skill-system.md) 반영 + 사용자 확정 3건에서 나온 작업이다.
> **MS-A~C 는 결정이 끝났고, MS-D·MS-F도 코드 스캐폴드까지 구현됐다.** 작업 시스템(D-14)은
> 여전히 실제 대상 판정을 막고 있으므로 탐지는 `DetectionTargetMarker` 기반으로만 연결했다.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| ~~MS-A~~ | ~~`ProjectWiringTests` 의 `Player/Burrow` R키 단언을 T로~~ | ✅ D-22 | ✅ **완료 (2026-09-05)** — `Player_굴착_액션은_T키에_바인딩되어_있다`. E(Interact 충돌)·R(거쳐 간 값)이 남아 있지 않은지도 함께 단언. **선재 red 해소** |
| ~~MS-G~~ | ~~개발 HUD 에서 스킬 수치를 직접 조절~~ | — | ✅ **완료 (2026-09-05)** — Hub `Tab` 에 `두더지 스킬` 섹션. 상태·강제 조작(`IMoleSkillDebug`) + `MoleBurrowSettings` 값 줄(`TuningHud.DrawInline`) |
| ~~MS-B~~ | ~~굴착 중 조작 전부 잠금~~ | ✅ D-24 | ✅ **완료 (2026-09-05)** — `PlayerInputReader.SetSkillInputLocked` 신설. 일시정지 잠금과 독립이고 겹치면 메뉴가 이긴다. `Look`·`Burrow` 만 허용, `CrouchHeld` 는 동결. 시전 시작에 걸고 정상 종료·취소·디스폰 세 경로에서 푼다 → [mole-skill-system.md §5.5.1](mole-skill-system.md) |
| ~~MS-C~~ | ~~감지 상태에서 시전하면 땅속에서도 감지~~ | ✅ D-23 | ✅ **완료 (2026-09-05)** — `BurrowExposureTracker`(순수) + `GhostPrototypeController.EvaluateBurrowExposure`. 매몰 시작 순간에 한 번 판정하고 그 굴착 내내 유지, **탐지·포획 양쪽** 적용. **`TryCatch` 가 굴착을 안 봐서 안전하게 숨은 플레이어가 수색 중 잡히던 틈새도 함께 수정** → [mole-skill-system.md §5.2.1](mole-skill-system.md) |
| MS-D | **공통 스킬 UI** — 우측 상단 원형 게이지(시전 `#78c664` / 쿨타임 `#FFFFFF`, 배경 `#595959` 70%) | ✅ 없음 | **코드 구현 (2026-09-05)** — `MoleSkillHud` + `IMoleSkillStatus`로 탐지·굴착 동시 표시, 아이콘 4종·색·배경·링 감소와 탐지 시전 중 로컬 파란빛 오버레이를 연결했다. `Game` 씬·`Player` 프리팹·아이콘 배선은 정적 확인됐고 수동 Play 검증 대기. ⚠️ 탐지 아이콘 파일명에 `ICON_` 뒤 **공백**이 있다 → [mole-skill-system §6.3](mole-skill-system.md) |
| MS-E | **중복 시전 방지** — §3.4 판정 2를 명시적으로 둘 것인가 | — | **사실상 성립** — 상태 머신이 `Idle` 일 때만 시전을 받고 매몰 중 재입력은 §5.3대로 즉시 종료다. 명시 판정은 굴착 플로우차트가 오면 정리 → [mole-skill-system.md §3.4](mole-skill-system.md) |
| MS-F | **탐지 스킬 전체** — `Player/Detect`(Q), 5초 표시, 쿨타임 10초, 색 구분 표시 | **D-14**(청소·이사 작업 시스템)의 실제 대상 판정 | **부분 구현 (2026-09-05)** — Q 입력·판정 3개·시전/활성/쿨타임·색상별 활성 마커·로컬 표시·시전 파란빛 오버레이를 연결했다. **벽 투시는 없다**(`ZTest LEqual`, 2026-09-05 확정 번복). 손·레이저 포인터 애니메이션은 MS-14, 작업 시스템의 판정은 MS-5로 남고, 수동 Play 검증 대기 |

### 1.4 QS 퀵슬롯(라디얼 휠) TODO

> 2026-09-12 [퀵슬롯 시스템 기획서](quick-slot-system.md) — QS-1~10 더미 스캐폴드.
> **2026-12-13 2.0 전면 개편(QS-11~16)** — 맨손 + 아이템 5칸, 보유 기반 채우기·끌어 옮기기, 대걸레·나무 드라이버 삭제. 2.1 하단 상시 슬롯바 삭제.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| QS-실제 인벤토리 | 아이템 소지·칸 배치·서버 검증 | — | **완료(2026-12-13)** — 보유는 판 사이 장비(`MemberGear`) + 서버 `NetworkVariable`, 칸 배치는 로컬(`QuickSlotInventory`). 버리기·바닥 줍기는 없음 |
| QS-확정 RPC | 휠 확정을 서버 장착 요청으로 | — | **완료** — 플레이어 컴포넌트의 `RequestEquipRpc`(카탈로그 번호) 경유, UI 는 RPC 를 갖지 않는다 |
| QS-사망 게이팅 | 휠 열림/유지 조건에 생존 판정, 사망 시 선택 취소 | SP-IMPL-1 | **완료** |
| QS-아이콘 | 실제 아이콘 에셋 | — | **완료(2026-12-13)** — `Assets/Sprite/QuickSlot_icon/` 4종 |
| QS-청소 | 대걸레 삭제 후 청소 시스템 처리 | 사용자 결정 | **`TBD`** — 얼룩·인커 글씨를 닦을 수단이 없다(QS-14) |
| QS-수동 검증 | Bootstrap → F1 → Local → Host 로 Tab 홀드·가리킴·끌어 옮기기·확정·획득 알림 확인 | — | **미수행** — 렌더 PNG·자동 테스트만 |
---

### 1.5 SP 사망 후 관전 TODO

> 2026-09-12 사용자 요청: 사망 시 특수능력 사용 불가 + 맵을 통과하는 자유시점 + 생존 플레이어 시점 관전.
> 규칙은 [관전 시스템 기획서](spectator-system.md), 작업 지시는 [구현 프롬프트](../workflow/spectator-implementation-prompt.md)를 따른다.
> **SP-1~SP-4 확정, SP-IMPL-1~3 코드 구현 완료(2026-09-12).** 승패·시체 생성과 분리해 진행한다.
> Host/Client Play 수동 검증(SP-IMPL-4)이 남아 있다.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| SP-DOC | 사망·관전 요구와 기존 코드 차이 기록, 관련 기획서 연결, 구현 프롬프트 작성 | 사용자 요청 | **완료 (2026-09-12, 문서만)** — 추가 링크·코드 경로·diff 검사 통과. 미정 세부 규칙은 §5에 유지 |
| SP-DECIDE | §5 SP-1~SP-4 미결정 사항 사용자 확정 | SP-DOC | **완료 (2026-09-12)** — 제안대로 확정. [spectator-system.md §5](spectator-system.md#5-결정-사항-2026-09-12-사용자-확정) 참고 |
| SP-IMPL-1 | 사망 시 생존 조작·특수능력 차단, 진행 중 상태 정리, 문·가구 서버 요청 생존 검증, 퀵슬롯 사망 게이팅 | SP-DECIDE | **완료 (2026-09-12)** — `PlayerInputReader.SetDeathInputLocked`(메뉴 다음 최우선), `GrabController`/`DoorInteractable` 서버 생존 검사, `FurnitureGrabTarget.ServerForceRelease` 자동 호출, `QuickSlotWheelUi.CanOpen` 게이팅. EditMode 통과, Play 미검증 |
| SP-IMPL-2 | 충돌·중력 없는 로컬 자유 카메라, 수평·수직 이동, 모드 전환 입력 | SP-DECIDE | **완료 (2026-09-12)** — `SpectatorController`(신규) 자유비행. Play 미검증 |
| SP-IMPL-3 | 생존자 1인칭 추종, 상하 시선 동기화, 대상 선택·사망·이탈 처리 | SP-DECIDE | **완료 (2026-09-12)** — `PlayerLook.Pitch`/`PlayerMotor.CameraLocalHeight` 복제 + `SpectatorTargetSelector`. Play 미검증 |
| SP-IMPL-4 | 메뉴·굴착·휠 잠금 충돌, 서버 디버그 부활·리셋·디스폰 복구, 카메라/리스너·멀티플레이 검증 | SP-IMPL-1~3 | **대기 — Host/Client Play 수동 검증 필요** (spectator-system.md §6 AC-1~9 ★ 항목) |

### 1.5.1 DEATH 죽음 시스템 TODO

> [기획서](death-system.md)와 [구현 기록](../architecture/death-system.md)을 따른다.
> 기존 Player 외형·짧은 클릭 밀기·길게 누르기 운반·전멸 Result 사망자 집계는 사용자 확인 사항이다.

| # | 작업 | 상태 |
| --- | --- | --- |
| DEATH-1 | 사망 카메라 연출, 시체 생성·서버 물리·목격·부활/디스폰 정리 | **코드 구현, Unity Play 검증 대기** |
| DEATH-2 | 짧은 좌클릭 밀기, 두 명 이상 길게 눌러 운반 | **코드 구현, Host/Client Play 검증 대기** |
| DEATH-3 | 서버 전멸 확정, 부활 차단, Result 사망자 수·로비 이동 후 세션 정리 | **코드 구현, 씬 전환 Play 검증 대기** |
| DEATH-4 | `DeathSystemFlowTests` 실행 및 Host/Client 카메라·음성·시체 검증 | **코드·컴파일 확인, Unity Play 및 Host/Client 실기 검증 대기** — Result·Lobby 전원 음성 채널 구현 |
| DEATH-5 | 1인당 치료비 금액, 개별 귀신 이벤트 사망 조건, 정식 외형·애니메이션 | **기획·에셋 결정 대기** (`DT-5·DT-9`) |
| DEATH-6 | **죽음 시스템 0.2(HP 시스템) 반영 및 정신력 개편 문서 동기화** — `death-system.md` 0.2 반영, 연동 기획서·구현 문서·GDD·인덱스 갱신, 미결정 `DT-1~DT-10` 정리 | **완료 (2026-11-28, 문서만 · 코드 미구현)** |
| DEATH-7 | **정신력 → HP 시스템 코드 개편** — 서버 권위 HP(0~100)·귀신 공격 4단계 피해·중복 피해 방지/3초 무적·`ServerHeal`·`HealthHud`·부활 HP(100/50)·모니터/노이즈/테스트베드/반출회복 제거 | **구현·자동 검증 완료 (2026-11-29)** — EditMode 775/775 · 관련 PlayMode 94/94 통과. 실화면·체감·Steam 2PC 미검증, 잔여 `DT-8~DT-10` → [death-system.md §11·§12](death-system.md#11-기존-정신력-시스템-개편에-따른-미결정-목록) |

---

### 1.6 FM 가구용 멀티 드라이버 TODO

> 2026-09-12 [가구용 멀티 드라이버 기획서](furniture-multidriver-system.md) 1.0 저장소 반영 +
> MD-1·2·5·9·10·11·12 사용자 확정 + **FM-IMPL-1~3 코드·씬 구현 완료(2026-09-12).**
> 구현 상세는 [architecture/furniture-multidriver.md](../architecture/furniture-multidriver.md).
> FM-IMPL-4(연출)와 수동 검증이 남아 있다.
> **2026-09-13 수정·검증:** 퀵슬롯 장착 연결과 원본 홀더 정리를 수정했다. 실제 Game Local Host
> 입력으로 침대 분해 완료. 원격·조립·연출은 남아 있다.
> **2026-09-13 기획서 1.1:** 우클릭을 끝까지 누르고 있어야 완료·중앙 원형 게이지 HUD 구현. 실제 씬
> 검증 중 발견한 "분해 부품이 풀 보관 위치로 되돌아가 낙하" 버그 수정. EditMode 235개·PlayMode 32개 통과.
> **2026-10-29 기획서 1.3(사용자 요청):** 분해 결과가 작은 가구 여러 개 → **포장된 짐더미 1개**(무게·명칭·내구도 유지, 크기만 축소,
> 조립 없이 드릴카 적재)로 바뀌었다. 코드로 만든 짐더미 메시·`FurnitureBundle` 구현(FM-IMPL-5). **조립은 부품이 없어져 입력이 닿지 않으며
> 짐더미 기준 재정의를 기다린다(MD-14).**

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| FM-DECIDE | MD-1·2·5·9·10·11·12 사용자 확정 | 기획서 1.0 반영 | **완료 (2026-09-12)** — [furniture-multidriver-system.md §8](furniture-multidriver-system.md) |
| FM-IMPL-1 | 분해 가능 가구·부품 SO, 드라이버 장착 경로, 우클릭 액션 신설 | FM-DECIDE | **완료 (2026-09-12)** — `FurnitureDriverCatalog`·`FurnitureDisassemblyRecipe`·`FurnitureDriverSettings`, 퀵슬롯 1번 슬롯, `Player/UseDriver` 입력 액션 |
| FM-IMPL-2 | 분해 요청·행동 시간·중단·서버 실행(가구 제거·부품 배치·내구도 상속) | FM-IMPL-1 | **완료 (2026-09-12)** — `PlayerFurnitureDriverController.RequestDisassembleRpc`, `FurnitureDriverPoolItem` 씬 풀 재배치(ADR-0009 준수) |
| FM-IMPL-3 | 조립 영역 점유 관리, 조립 성립 순수 판정, 실루엣 상태 복제, 서버 조립 실행 | FM-IMPL-2 | **완료 (2026-09-12)** — `FurnitureAssemblyZone` + `FurnitureAssemblyRules`(EditMode 19개 테스트). 실루엣 **시각화는 FM-IMPL-4로 이월** |
| FM-IMPL-5 | **가구 분해 = 짐더미 1개(기획서 1.3)** — `FurnitureBundle`(큰 가구 오브젝트의 짐더미 형태 전환)·`FurnitureBundleMesh`(크기로부터 코드 생성하는 메시)·`FurnitureBundleSettings`, 8개 큰 가구 프리팹 배선, 복구 스냅샷 `Bundled` | FM-IMPL-2 | **구현·자동 테스트 완료 (2026-10-29)** — [구현 §2.8](../architecture/furniture-multidriver.md). 게임 화면 외형·Host/Client 실기 미확인. 조립 재정의 **MD-14 대기**, 짐더미 크기 비율 **MD-15 잠정** |
| FM-IMPL-6 | **분해 가능 가구 목표 집계(기획서 1.4)** — `FurnitureSpawnController` 지정(집 안·의식 방 제외·설정 개수), `FurnitureDriverPoolItem` 목표/반출 플래그·반출 처리·탐지 마커·복구, `CountWorkTargets` 집계 통합, Stage1 집 루트 배선 | FM-IMPL-5 | **구현·자동 테스트 완료 (2026-11-03)** — [구현 §2.9](../architecture/furniture-multidriver.md). N 확정(MD-3)·Stage1 실기 남음 |
| FM-IMPL-4 | 행동 시간 UI(1.1: 중앙 원형 게이지), 실패 흔들림·문구, 손목 애니메이션, 3색 실루엣 렌더링 | FM-IMPL-3 | **진행중 (2026-09-13)** — 기획서 1.1 수정(우클릭 유지·중앙 원형 게이지)과 함께 `FurnitureDriverActionHud`·`UseDriverHeld` 취소 구현, Game `PrototypeUI` 설치·저장. 손목 애니메이션·3색 실루엣 렌더링 미착수 |
| FM-TEST | PlayMode 서버 거절·홀더 정리 자동 테스트 | FM-IMPL-2~3 | **진행중 (2026-09-13)** — `FurnitureDisassemblyFlowTests` 17개(1.1 우클릭 뗌 취소·원형 게이지 진행/실패 표시 3개 추가). 전체 PlayMode 32/32 통과. 부품 위치 버그는 PlayMode로 재현하지 못해 실제 씬으로 확인. 사망·원격·조립 검증 남음 |
| FM-검증 | Host/Client 수동 분해·조립, Steam 2PC 복제 확인 | FM-IMPL-1~4 | **진행중 (2026-09-13)** — 실제 Game Local Host 가상 입력: 침대 분해·내구도 100→95, 1.1 우클릭 유지 완료·뗌 취소·"분해 실패" 게이지, 부품 위치 수정 후 부품이 침대 앞 1.2m 이내에 착지. 사람 수동 플레이·원격·Steam 2PC 미수행 → [검증 상세](../architecture/furniture-multidriver.md#5-검증-상태) |
| FM-레벨배치 | 식탁·선반 2종을 `House_01/PhysicsFurniture`에 실제 배치(맵 v0.4 일반 가구 배치와 연동) | 맵 v0.4 진행 | **미착수** — 현재 라이브 인스턴스 0개라 분해 대상 없음 |

### 1.7 FD 가구 내구도 TODO

> 2026-09-15 사용자 요청으로 [가구 내구도 시스템 기획서](furniture-durability-system.md) 0.1 초안 작성.
> 멀티 드라이버 MD-6(가구 내구도 증감 원인·0일 때 결과)을 이 기획서로 이관했다.
> **같은 날 0.2:** 모든 가구(FD-1)·가구끼리 양쪽 감소(FD-6)·플레이어/귀신 충돌 제외(FD-7)·
> 0이면 사라짐(FD-10, "일단") 확정. **0.3:** 수직 상대 속도·초기값·F1/R 복구 승인, 코드 구현·Unity 검증 대기.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| FD-DECIDE-구조 | FD-1·3·6·7·10 사용자 확정 — 대상 범위, 충돌 속도 정의, 가구끼리·플레이어 충돌, **0 도달 결과** | 기획서 0.1 | **완료 (2026-09-15)** — FD-1·3·6·7·10 확정 |
| FD-DECIDE-수치 | FD-2·4·5·8·12 — 공식·`v_min`·`k`·무게 계수·상한·운반 중 적용·판정 창/보호 시간 | 기획서 0.1 | **초기값 승인 (2026-09-15)** — 제안값으로 시작, 플레이테스트 튜닝 대기 |
| FD-IMPL-1 | 모든 가구에 서버 권위 내구도 값, 충돌 속도 판정·감소량 순수 함수, 배치 직후 보호 시간, SO 설정 | FD-DECIDE-구조 | **진행중 (2026-09-15)** — 코드·테스트 추가, C# 빌드 통과. Unity 실행·Host/Client 검증 대기 |
| FD-IMPL-2 | 0 도달 처리(FD-10), F1 개발 HUD 확인·초기화 | FD-IMPL-1 | **진행중 (2026-09-15)** — 코드·테스트 추가, C# 빌드 통과. Unity 실행·Host/Client 검증 대기 |
| FD-TEST | 공식 EditMode, 충돌·보호 시간·복제 PlayMode(기획서 §6 AC-1~12) | FD-IMPL-1 | **진행중 (2026-09-15)** — 코드·테스트 추가, C# 빌드 통과. Unity 실행·Host/Client 검증 대기 |

### 1.8 LF 리프트 TODO

> 2026-11-06 사용자 요청: 「리프트 시스템 기획서」 1.0 문서화·구현, Tutorial·Stage1 배치. 규칙은 [lift-system.md](lift-system.md).

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| LF-DOC | 기획서·구현 문서·인덱스·라우팅 | — | **완료 (2026-11-06)** |
| LF-IMPL-1 | `LiftController`(서버 발판 구동·막힘 판정)·`LiftStopRules`·`LiftMotion`·`LiftSettings`·`LiftButton`·`LiftPlatform` | LF-DOC | **완료 (2026-11-06)** |
| LF-IMPL-2 | 본체 밀기 — `FurnitureDefinition` 홀더 수·수평 발사·속도 배율, 회전 고정, 바퀴 마찰 | LF-IMPL-1 | **완료 (2026-11-06)** |
| LF-IMPL-3 | 우클릭 버튼 입력(`PlayerInteractor`)·안내 문구·플레이어 탑승(`PlatformCarry`) | LF-IMPL-1 | **완료 (2026-11-06)** |
| LF-ASSET | 프리팹 `Lift`·메시·머티리얼·설정 SO·네트워크 프리팹 등록 | LF-IMPL-1 | **완료 (2026-11-06)** — 외형은 박스 임시, 아트·소리 없음 |
| LF-MAP | Tutorial·Stage1 배치와 필요한 개구부(난간·외벽) | LF-ASSET | **완료 (2026-11-06)** — 개구부는 임시(LF-Q2), 에디터 육안 확인 대기 |
| LF-TEST | EditMode(정지 규칙·이동 계산·배선)·PlayMode(승강·막힘·짐·검증·실제 프리팹) | LF-IMPL-1 | **완료 (2026-11-06)** → [architecture/lift-system.md §7](../architecture/lift-system.md) |
| LF-검증 | 에디터에서 화면·조작감 확인, Host+Client 2인, 호스트 이전, 귀신 NavMesh | LF-MAP | **대기** |
| LF-DECIDE | LF-Q1(버튼 입력)·LF-Q2(개구부)·LF-Q3~5 기획자 확정 | — | **대기** |

### 1.9 TH 도둑질(귀중품 훔치기) TODO

> 2026-11-12 사용자 요청: 「도둑질 시스템 기획서」 1.0(최유민, 2026-11-02)과 UI 예시 이미지 4장 문서화. 규칙은 [theft-system.md](theft-system.md).
> 정신력 쪽 §1.1 M8-GS-3의 "귀중품 발견" 연결이 이 시스템을 기다린다.

| # | TODO | 선행 조건 | 상태 |
| --- | --- | --- | --- |
| TH-DOC | 기획서·예시 이미지·인덱스·라우팅·정신력 문서 링크 | — | **완료 (2026-11-12)** |
| TH-DECIDE | TH-Q1(가격 체계)·TH-Q2(돈의 행방)·TH-Q3(훔친 뒤 상태)·TH-Q4(숨김 기믹·배치, 레벨 디자인 문서)·TH-Q5~9 기획자 확정 | — | **부분 (2026-11-12)** — Q1 확정($2·3·5·10만), Q2 확정(즉시 가산·사망/실종에도 유지·Result 별도 표시), Q3 확정(소멸·동시 입력 서버 판단), Q4 배치 아직. Q5~9 대기 |
| TH-IMPL | 귀중품(`Valuable`)·스테이지 상태(`StageTheftService`)·서버 판정(`PlayerTheft`, 소멸·동시 입력·거리·생존)·`ServerApplyValuableFound` 호출·공동 잔액 즉시 가산(`ServerAddStolenMoney`)·정산 `StolenMoney`·호스트 이전 스냅샷 | TH-Q1 | **완료 (2026-11-12)** — EditMode `TheftSystemTests`·PlayMode `TheftFlowTests`(실제 Tutorial 세션) 통과 |
| TH-UI | "E 훔치기" 우측 하단 안내·"+ n$"(`#54d6ad`) — `TheftHud` | TH-IMPL | **구현 (2026-11-12)** — 원문 치수·색. Noto Sans KR Bold 폰트 에셋·글자 크기·표시 시간은 [TEMP](TH-Q5·Q7) |
| TH-FX | 정신력 회복 테두리 2초(`#c2fcf3`) — URP 전용 포스트프로세싱 패스 `TheftRecoveryGlowFeature`(PC·Mobile 렌더러) | — | **구현 (2026-11-12)** — 렌더 테스트 통과. 밝기 곡선·폭·세기 [TEMP](TH-Q6) |
| TH-MAP | 귀중품 숨김 기믹·가구·배치 | TH-Q4(레벨 디자인 문서) | **임시 배치 (2026-11-12)** — Tutorial·Stage1 `Valuables_TEMP` 4개씩(사용자 요청). 정식 배치 대기 |
| TH-검증 | 에디터 화면(안내·가격·테두리 체감), Host+Client 2인, Steam 방 잔액 반영, 호스트 이전 | — | **대기** |

## 2. 현재 스프린트 — MIG: 아키텍처 정비

2026-08-19 결정으로 씬 아키텍처·어셈블리 구조·의존성 획득 방식이 바뀌었다.
관련 ADR: [0003](../architecture/decisions/ADR-0003-service-locator.md)
· [0004](../architecture/decisions/ADR-0004-multi-scene-additive.md)
· [0005](../architecture/decisions/ADR-0005-unitask-async.md)
· [0007](../architecture/decisions/ADR-0007-flat-assets-layout.md)
· [0009](../architecture/decisions/ADR-0009-scene-placed-level-objects.md)

### 2.1 순서 (의존 관계)

```
[완료] MIG-0 문서 · MIG-9 Steamworks · MIG-4 UniTask · MIG-8 RPC · MIG-1 Core · MIG-2 씬 재편 · MIG-3 리그 흡수
                                    │
                                    ▼
                                      [완료] MIG-5 asmdef 분리 ──▶ [완료] MIG-7 테스트
                                                   │
                       [완료] MIG-6 프리팹화 ──────┘ (독립이었음)
```

> **D-1 해결(2026-08-20).** `Bootstrap` 씬에는 Facepunch 와 UTP 를 **둘 다** 둔다.
> 릴리스 보호는 `TransportModeBuildGuard` 가 맡는다 → [ADR-0011](../architecture/decisions/ADR-0011-local-transport-path.md)

**MIG-4(UniTask)를 MIG-1보다 먼저 했다.** Core 인프라(`SceneFlowController`·`Services`)를 새로 쓸 때
이미 UniTask가 있어야 두 번 쓰지 않는다.

### 2.2 태스크

| # | 태스크 | 산출물 | 선행 | 상태 |
| --- | --- | --- | --- | --- |
| MIG-0 | 문서 트리 재편 + ADR 작성 | `docs/**` | — | **완료 (2026-08-19)** |
| MIG-9 | **`Steamworks` 격리** — UI 3파일에서 제거 | `Core/Steam/ISteamLobbyService.cs` 외 | — | **완료 (2026-08-19)** |
| MIG-4 | **UniTask 전환** — `async void` 6건, 코루틴 2건 | `manifest.json`, asmdef + 6파일 | — | **완료 (2026-08-20)** — 컴파일 검증됨 |
| MIG-1 | Core 인프라 — `Services`, `SceneInstaller`, `ISceneFlow`, `SceneReference`/`SceneNameSO`, `SceneFlowController` | `Scripts/{Core,Data,Systems}`, `Settings/Scenes/SceneNameSO.asset` | MIG-4 ✅ | **완료 (2026-08-20)** — MIG-2/3 플레이 경로에서 런타임 검증됨 |
| MIG-2 | **씬 재편** — `Bootstrap`·`Result` 신규, `MainMenu`→`Title`, `Prototype`→`Game`, 호출부를 `ISceneFlow`로 이관 | `Assets/Scenes/**` | MIG-1 ✅ | **완료 (2026-08-20)** — 플레이 검증됨 |
| MIG-3 | `NetworkRig` 프리팹 언팩 + `NetworkRigBootstrap` 제거, `static Instance` 6건 → `Services` | `Bootstrap.unity`, `ConnectionManager` 외 | MIG-2 ✅ | **완료 (2026-08-20)** — Local Host 플레이 검증됨 |
| MIG-5 | **asmdef 레이어 분리** + 폴더 이동 | asmdef 8개 | MIG-3 ✅ | **완료 (2026-08-20)** — 8개 DLL 컴파일·Bootstrap 배선 검증됨 |
| MIG-6 | 가구·문 프리팹화 + 생성 도구 전환 | `Assets/Prefabs/{Furniture,Map}/**`, `HousePrototypeBuilder` | MIG-2 ✅ | **완료 (2026-08-31)** — 코드 2026-08-21, 실제 굽기는 커밋 `015f874` (가구 33종·문 3종, `Game.unity` 에 `PrefabInstance` 108건) |
| MIG-7 | 테스트 어셈블리 + 스모크 테스트 이관 | `Assets/Tests/**` | MIG-5 ✅ | **완료 (2026-08-21)** — EditMode 21 통과·3 건너뜀, PlayMode 12 통과 |
| MIG-8 | 레거시 RPC 속성 → `[Rpc(SendTo.…)]` | `GrabController` 3 · `FurnitureLauncher` 1 · `PlayerNetworkSpawn` 1 | — | **완료 (2026-08-20)** — 컴파일 검증됨 |
| MIG-11 | 로비 정책 반영 — `gh_game` 키, 가시성, 난입, 접속 승인 검증 | `SteamLobbyManager`, `ConnectionManager` | [ADR-0012](../architecture/decisions/ADR-0012-room-code-and-lobby-visibility.md) 확정 | **부분 완료 (2026-08-21)** — `gh_game` 키·스폰 점유 검사 완료. 가시성·난입·접속 승인은 **D-2/D-3 결정 대기** |
| MIG-12 | 브랜치 규약 적용 — `Feature/Prototype` → kebab-case | git | — | **완료 (2026-08-21)** — 로컬 완료, 원격 반영은 push 필요 |

### 2.3 결정 대기 (에이전트가 진행할 수 없는 것)

| # | 항목 | 막히는 태스크 |
| --- | --- | --- |
| D-2 | 로비 가시성 (Public vs FriendsOnly) | [ADR-0012](../architecture/decisions/ADR-0012-room-code-and-lobby-visibility.md) §3 → MIG-11 |
| D-3 | 난입 허용 여부 | [ADR-0012](../architecture/decisions/ADR-0012-room-code-and-lobby-visibility.md) §4 → MIG-11 |
| D-4 | 게임 루프·승패 조건 | [gdd.md §2](gdd.md) → M8 전체 |
| ~~D-5~~ | ~~유령의 정체 (플레이어/AI)~~ | ✅ 해결 — 적대 AI 시스템 (2026-08-23) |
| D-9 (부분 해결, 2026-11-29) | **HP 시스템 잔여 미결정(`DT-8~DT-10`)** — 회복 수단·회복량(`DT-8`), 1인당 치료비 단가(`DT-9`), 시체 이동 규칙 재확인(`DT-10`). `DT-1~DT-6`은 2026-11-29 확정·구현 완료 | [death-system.md §11](death-system.md#11-기존-정신력-시스템-개편에-따른-미결정-목록) → `DEATH-5` |
| D-10 | 어택 타임의 발동·종료 세부 규칙 | **부분 해결** — 원문 0.2의 정신력별 확률·일반 60초·고위험 90초·자연 진정 30초는 반영. 청소 조건 결합(G-1), 조기 종료 회복 기준·0~30 종료 충돌(G-9), 판정 주기(G-20) 대기 → [ghost-system.md](ghost-system.md) |
| D-11 | 시야 거리·각도, 다중 플레이어 타깃 선정·변경 규칙 | **타깃 선정 해결** — 원문 0.2의 0.2초·최근접·1m 변경 기준 확정. 원뿔 시야 거리·각도(G-3)는 대기. 이동 소리 탐지는 과거 저장소판 규칙 → [ghost-system.md §8·§9](ghost-system.md) |
| D-12 | 청소·이사 작업 중 귀신 출현·어택 처리 | [ghost-system.md §13 G-11](ghost-system.md) → M8 예외 처리 |
| D-13 | 두 스킬이 재사용 대기를 **공유하는지 독립인지** (MS-3 잔여) | **수치는 둘 다 10초로 확정** (탐지=플로우차트 / 굴착=사용자 2026-09-05). 수치가 같아 실질 차이는 "굴착 쿨타임 동안 탐지도 막히는가" 하나다 → [mole-skill-system.md §3.3](mole-skill-system.md) |
| ~~D-22~~ | ~~굴착의 최종 입력 키 (MS-16)~~ | ✅ **해결 (2026-09-05)** — **T.** 기획서의 E는 `Interact`(문 여닫기) 충돌로 채택하지 않는다. 바인딩은 이미 T이므로 **테스트의 R 단언만 고치면 red 해소** → [mole-skill-system.md §3.5](mole-skill-system.md) |
| ~~D-23~~ | ~~굴착 은신이 깨지는 예외 (MS-17)~~ | ✅ **해결 (2026-09-05)** — **채택.** 귀신에게 이미 감지된 상태에서 시전하면 땅속에서도 감지된다. 굴착은 "들키기 전에 미리 숨는" 스킬이 된다 → [mole-skill-system.md §5.2.1](mole-skill-system.md) |
| ~~D-24~~ | ~~굴착 중 조작 제한 범위 (MS-18)~~ | ✅ **해결 (2026-09-05)** — **전부 제한.** 시야 회전과 스킬 키(T) 재입력만 허용 → [mole-skill-system.md §5.5.1](mole-skill-system.md) |
| D-14 | **청소·이사 작업 시스템** — 대걸레·좌클릭·랜덤 얼룩·HUD 초기화는 CL-1로 구현. **정식 얼룩 규칙·개별 가구 대상·반출 완료·진행도는 미정 유지**(MG-22) → [cleaning-system.md](cleaning-system.md) | 얼룩 탐지 마커는 연결됨. 정식 작업 판정(MS-5), 귀신 40% 트리거(G-1), 게임 루프(D-4), MAP-17 대기 |
| ~~D-15~~ | ~~일시정지 메뉴·연결 끊김 처리의 미결정 13건~~ | **대부분 해결 (2026-09-04, 사용자 확정 11건)** — 전부 잠금·경고 없음·해소안 A·전원 종료·게스트 로비 유지·설정 stub·종료 확인 대화상자·끊김 모달+확인 버튼·문구 통일·`Result` 미경유·호스트 종료 동일 정리 → [pause-menu-system.md §9](pause-menu-system.md) |
| ~~D-16~~ | ~~일시정지 메뉴 잔여 4건 (PM-10·12·14·15)~~ | ✅ 해결 (2026-09-04) — 메뉴 표시 없음 · **홀드 중 열면 발사** · `Title` 로비 복귀 진입점 · 열기 제한 없음 → [pause-menu-system.md §9](pause-menu-system.md) |
| ~~D-17~~ | ~~맵 규모~~ | ✅ **B안으로 갱신 (2026-09-12)** — **30×24m ×2층 + 다락 20×14m**, 기존 여백 정리 실내 사용. A안 20×16m·슬롯 4.2×4.0m 결정은 과거 기록으로 보존 → [MG-20](../architecture/map-generation.md) |
| ~~D-18~~ | ~~v0.3 층별 도면 3장~~ | ✅ **해결 (2026-09-05)** — `docs/images/house1~3floor.png` 수령, 층별 실측값을 [map-generation.md §2](../architecture/map-generation.md) 에 표로 반영 |
| ~~D-19~~ | ~~소형 오브젝트 생성 방식~~ | ✅ **해결 (2026-09-05)** — **후보 지점에 미리 배치.** 런타임 스폰 없음 → [ADR-0009](../architecture/decisions/ADR-0009-scene-placed-level-objects.md) 유지 |
| ~~D-20~~ | ~~라운드 구성~~ | ✅ **해결 (2026-09-05)** — **라운드마다 개별 매치.** 매치 하나 = 맵 하나 |
| D-21 | **오픈 보이드 처리** — 2층 갤러리 홀 한가운데가 1층 중앙 홀로 뚫려 있다. 던진 가구가 층을 넘어 떨어지고 시야·소리도 층을 넘는다 | [MG-16](../architecture/map-generation.md) → MAP-2·MAP-11 |

---

## 3. 완료된 마일스톤 (프로토타입)

<details>
<summary>M0 — 프로젝트 정지 작업</summary>

- [x] `Assets/Scripts/` 하위 폴더 생성
- [x] `GhostHunter.Runtime` / `GhostHunter.Editor` asmdef 생성 → **MIG-5에서 8개로 분리 완료**
- [x] Project Settings에 레이어 추가: `Player`, `Furniture`
- [x] 바닥·벽·스폰 포인트 배치
- [x] `Assets/Scripts/Temp.cs` 삭제
- [x] 프로젝트 설정: Company Name `GhostHunter`
- [x] 씬 분리 — MIG-2에서 `Bootstrap`/`Title`/`Lobby`/`Game`/`Result` 로 재편 완료
</details>

<details>
<summary>M1 — 1인칭 이동 (싱글)</summary>

- [x] `PlayerMoveSettings` ScriptableObject
- [x] `PlayerInputReader` — Input System 액션 바인딩
- [x] `PlayerLook` — 요/피치, 피치 클램프, 커서 잠금 + Esc 토글
- [x] `PlayerMotor` — CharacterController 이동/중력/점프 (`Update`)
- [x] `Player` 프리팹 조립

→ [../architecture/player-controller.md](../architecture/player-controller.md)
</details>

<details>
<summary>M2 — 멀티플레이 접속 (UTP 로컬)</summary>

- [x] NGO 2.13.1 + UTP 2.7.3
- [x] `NetworkManager` 세팅 — `Bootstrap/NetworkRig` 씬 오브젝트
- [x] `ConnectionManager` — Host/Join, 트랜스포트 스위칭
- [x] 임시 접속 UI — `ConnectionHud` (F1)
- [x] `ClientNetworkTransform` (소유자 권위)
- [x] `Player` 프리팹에 `NetworkObject` + 스폰 등록
- [x] 로컬/원격 구분 — 카메라·입력은 소유자만 활성
- [ ] **실제 2인 접속 확인** (빌드 + 에디터, 127.0.0.1) → M9
</details>

<details>
<summary>M3 — Steam 연결</summary>

- [x] FacepunchTransport 임베드 + 패치 5건 → [ADR-0006](../architecture/decisions/ADR-0006-facepunch-transport-embed.md)
- [x] `steam_appid.txt` (480) 배치
- [x] `SteamLobbyManager` — Init / RunCallbacks / Shutdown
- [x] 로비 생성·6자리 코드 참가·친구 초대 콜백
- [x] 로비 4인 확장, 준비/시작 흐름
- [x] 빌드 지문 검사 (`gh_net_fingerprint`)
- [x] macOS / Apple Silicon 네이티브 지원
- [ ] **실제 Steam 접속 확인** — PC 2대 또는 Steam 계정 2개 필요 → M9
- [ ] 트랜스포트 스위치 실기 확인 → M9
</details>

<details>
<summary>M4 — 가구 + 타겟팅</summary>

- [x] House_01 맵 가구 25개를 씬 배치 `NetworkObject`로 전환
- [x] 클라이언트 kinematic 처리
- [x] `FurnitureResetter` — 호스트가 `R`로 초기 위치 복구
- [x] `Outline` 셰이더 + `FurnitureOutline`
- [x] `FurnitureTargeter` — 카메라 레이캐스트 타겟팅
- [x] `CrosshairUI`
- [x] 프리팹 에셋화 → **MIG-6** (가구 33종 · 문 3종)

→ [../architecture/furniture-physics.md](../architecture/furniture-physics.md)
</details>

<details>
<summary>M5 — 던지기 (1인) · M6 — 2인 흡착</summary>

- [x] `FurnitureThrowSettings` ScriptableObject
- [x] `FurnitureGrabTarget` — 홀더 슬롯, 상태 NetworkVariable, 서버 검증
- [x] `GrabController` — 홀드 입력, Grab/Release/UpdateAim RPC
- [x] `FurnitureHoverMotor` — 2인 동시 입력에서만 스프링 부양
- [x] `FurnitureLauncher` — 속도 변화 + 20°~70° 발사각 보정
- [x] `Launched` 상태와 재흡착 잠금
- [x] `ChargeGaugeUI`
- [x] 홀더 2슬롯, 목표점 중점, 방향 평균, heavy 배수, 해제 정책 토글
- [x] 홀더 상태별 윤곽선 색
- [ ] **원격 접속에서 파라미터 재튜닝** → M9 이후. 현재 값은 로컬 기준

자동 런타임 스모크 테스트에서 Local Host, 1인/2인 경로를 확인했다.
**손맛 최종 판정은 원격 수동 플레이테스트가 필요하다** → [ADR-0010](../architecture/decisions/ADR-0010-server-authoritative-furniture-physics.md)
</details>

<details>
<summary>맵 생성 (M4 병행)</summary>

- [x] `House_01` 생성 도구 + 검증 (`HousePrototypeBuilder`)
- [x] 문 5개 + `DoorInteractable` (E 상호작용)
- [x] 방 프리셋 A·B·C + `RoomSlotAssigner` 중복 없는 2개 선택
- [x] 도면 배율 비교용 집 (`House_01_OriginalScale_Right`)
- [ ] 콘텐츠 배치 시스템 (Content Spawn Point) — 미구현

→ [../architecture/map-generation.md](../architecture/map-generation.md)
</details>

---

## 4. M7 — 가구 간 물리 + 정리

> 완료 기준: 던진 가구가 다른 가구를 쳐서 연쇄로 밀려나는 게 두 클라이언트에서 자연스럽게 보인다.

- [ ] 가구 여러 개 배치 후 연쇄 충돌 확인
- [ ] Continuous Dynamic 충돌 검증 (벽 관통 없는지)
- [ ] 네트워크 대역폭 확인 (Network Profiler)
- [ ] 튜닝 결과를 [gdd.md §7](gdd.md) · throw-system(삭제됨 — 던지기 개편 예정) · [furniture-physics](../architecture/furniture-physics.md) 수치에 반영

---

## 5. 백로그

| 태스크 | 이유 | 우선순위 |
| --- | --- | --- |
| **클라이언트 씬 동기화 모드 확인** — 코드가 `SetClientSynchronizationMode` 를 호출하지 않아 NGO 기본값 `Single` 로 동작한다. [networking.md §3.5](../architecture/networking.md)의 "Additive" 서술과 어긋나고, Single 이면 게스트 동기화 시 **`Bootstrap` 이 언로드**될 수 있다 | 게스트의 서비스·씬 전환 전부가 여기에 걸린다. Local 2인(UTP)으로 재현 가능 → [pause-menu.md §5.5·§10.1](../architecture/pause-menu.md) | **높음 — 일시정지 메뉴 선행** |
| ~~일시정지 메뉴 · 연결 끊김 처리 구현~~ | — | ✅ **완료 (2026-09-04)** — 수동 검증만 남음 → [pause-menu.md §10](../architecture/pause-menu.md) |
| Steam App ID 발급 후 480 교체 | 480은 개발 전용 공용 ID | 출시 전 필수 |
| `Assets/TutorialInfo/`, `Readme.asset`, `SampleScene` 정리 | Unity 템플릿 잔재 | 낮음 |
| 빌드 자동화 스크립트 (`Scripts/Editor/BuildPipeline`) | 반복 빌드 비용 절감 | 낮음 |
| CI (batchmode 테스트) | MIG-7 이후 | 낮음 |
| Steam 업적·통계 연동 | 출시 요건 검토 후 | 미정 |
| ~~오디오 시스템~~ | — | ✅ 3D 효과음·환경음 기반 구현(2026-10-29, [audio-system.md](../architecture/audio-system.md)). 남은 것: 오디오 에셋·큐 제작(에셋 제공 대기), GDD §9 |

---

## 6. 완료 이력

[roadmap-history.md](roadmap-history.md)로 옮겼다(2026-09-28). 태스크를 완료하면 그 문서 표 **맨 위**에 한 줄 추가한다.

---

최종 갱신: 2026-11-28 (죽음 시스템 0.2 · 정신력 → HP 개편 문서 반영, `DEATH-6·7` 추가 및 `D-9` 재개. 코드 미구현.)

이전 갱신: 2026-09-28 (§6 완료 이력·이전 갱신 기록을 [roadmap-history.md](roadmap-history.md)로 분리. 직전: §0 에디터 설치·생성 도구 삭제 — ADR-0020.)

### 근접 음성 (2026-09-17 사용자 요청)

| # | 작업 | 상태 |
| --- | --- | --- |
| VC-IMPL-1 | Steam Voice 근접 음성·VAD·서버 중계·HUD·가짜 마이크·검증 | 진행중 |
| VC-TUNE-1 | 근접 음성 거리별 100/90/70/50/20% 곡선·벽 배율 조정(2026-10-04 사용자 요청) | 사용자 요청으로 철회 — 최대 거리만 25m로 유지하고 원래 배율 복원(VC-TUNE-3). 벽은 기존 0.32 유지 |
| VC-TUNE-2 | 같은 정규화 음량 곡선을 유지하며 최대 가청 거리 10→25m 확대(2026-10-04 사용자 요청) | 당시 코드·자동 검증 완료 — EditMode 음성 58/58·PlayMode 음성 9/9. 최대 25m는 유지하고 음량 곡선은 후속 VC-TUNE-3에서 원래 감쇠로 복원 |
| VC-TUNE-3 | 최대 25m만 유지하고 원래 역거리·가장자리 페이드 배율 복원(2026-10-04 사용자 요청) | 코드·자동 검증 완료 — Dmin 1.5m·Dfade 7m·k 0.9 복원, 컴파일 통과·EditMode 음성 59/59·PlayMode 음성 9/9. 실제 마이크·Steam 2PC 청감 미검증 |
