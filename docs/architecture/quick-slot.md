# 퀵슬롯(라디얼 휠) 구현

> 상태: **2026-12-13 전면 개편 구현.** 맨손 + 아이템 5칸, 보유 기반 채우기·끌어 옮기기, 대걸레·나무 드라이버 삭제.
> 같은 날 사용자 요청으로 **하단 상시 슬롯바를 뺐다** — 휠을 닫으면 획득 알림 말고는 퀵슬롯 UI 가 없다.
> 게임 규칙의 권위는 [퀵슬롯 시스템 기획서](../project/quick-slot-system.md)다. 이전(1.0, 고정 칸·자리표시자 원) 구현 기록은 git 이력에 있다.

## 1. 구성 요소

| 대상 | 파일 |
| --- | --- |
| 입력(Tab) 액션 | `Assets/InputSystem_Actions.inputactions` — `Player/QuickSlot`(휠 안 끌기는 `Player/Attack` 재사용) |
| 입력 노출·휠 잠금 | `Gameplay/Player/PlayerInputReader.cs`, `PlayerInputPolicy.cs`(`CanGrabInWheel`) |
| 항목 정의(이름·분류·조작 한 줄·아이콘·종류) | `Gameplay/Player/QuickSlotItemDefinition.cs` |
| 카탈로그(카탈로그 번호 = 장착 RPC 인자) | `Gameplay/Player/QuickSlotLoadout.cs` |
| 아이템 5칸 배치(채우기·예약·옮기기·저장 키) | `Gameplay/Player/QuickSlotInventory.cs` (순수 C#) |
| 칸 배치 보관(씬 너머) | `Core/Player/IQuickSlotLayoutStore.cs` — `BootstrapInstaller` 가 등록 |
| 각도→칸 순수 계산 | `Gameplay/Player/QuickSlotSelection.cs` |
| UI 수치 | `Gameplay/Player/QuickSlotUiSettings.cs` |
| 보유 판정·장착 검증 | `PlayerCleaningController.IsSlotOwned`/`EquipSlot`, `PlayerFurnitureDriverController.HasDriver`/`EquipSlot` |
| 런타임 HUD(휠·획득 알림) | `UI/QuickSlotWheelUi.cs`, 도형은 `UI/HudUiFactory.cs` |
| 아이콘 | `Assets/Sprite/QuickSlot_icon/ICON_QuickSlot_*.png` (흰 실루엣, 256px, 밉맵) |
| 테스트 | `Tests/EditMode/QuickSlotTests.cs`, `Tests/PlayMode/QuickSlotHudRenderTests.cs`·`HudPresentationFlowTests.cs`·`FurnitureDisassemblyFlowTests.cs` |

## 2. 입력 — 휠 잠금과 휠 안 끌기

메뉴·사망·굴착·휠 잠금은 독립적으로 유지하며, 겹치면 **메뉴·복구 &gt; 사망·관전 &gt; 굴착 &gt; 휠** 순으로 이긴다.
`PlayerInputPolicy`가 우선순위와 허용 입력을 정하고 `PlayerInputReader`가 액션을 읽는다.

| 잠금 | 메서드 | 살아 있는 입력 |
| --- | --- | --- |
| 일시정지 메뉴·복구 | `SetGameplayInputLocked` / `StageRecoveryGate.Restoring` | 생존·관전 조작 없음 |
| 사망 | `SetDeathInputLocked` | 관전 이동·상승/하강·모드/대상 전환 |
| 굴착 | `SetSkillInputMode` | 시전 중 `Burrow`·`Headlamp`, 매몰 중 `Look`·`Move` 추가 |
| 퀵슬롯 휠 | `SetWheelInputLocked` | `Move`·`Crouch`·`Sprint`·`QuickSlot`·`Headlamp` + **휠 안 끌기(좌클릭)** |

- `RawLookDelta`는 어떤 잠금 중에도 0이 되지 않는다 — 휠 포인터 누적에 쓴다.
- **휠 안 끌기**: `WheelGrabHeld`/`WheelGrabPressedThisFrame`/`WheelGrabReleasedThisFrame`은 정책 모드가 `Wheel`일 때만 `Player/Attack`
  액션을 읽는다(`CanGrabInWheel`). 같은 순간 일반 `AttackPressedThisFrame`은 휠 잠금으로 막혀 있어 밀치기·배트 스윙과 겹치지 않는다.
- ⚠️ `ClearBlockedInputs()`(메뉴·굴착 공용)와 `ClearWheelBlockedInputs()`(휠 전용)는 다르다. 휠 잠금에 전자를 쓰면 이동이 막힌다.

## 3. 칸 모델

### 3.1 카탈로그와 칸

`QuickSlotLoadout_Default.asset`은 **카탈로그**다 — 0 맨손(`IsBareHands`) · 1 멀티 드라이버 · 2 라이터 · 3 야구 배트. 카탈로그 번호가
`EquipSlot(index)`/`RequestEquipRpc(index)`의 인자이고 서버는 이 번호로 종류·보유를 검증한다(이전과 같은 경로). 화면 칸 번호와는 별개다.

화면은 **휠 칸 0~5** 를 쓴다: 0 = 맨손(카탈로그 `BareHandsIndex`), 1~5 = `QuickSlotInventory` 의 아이템 칸 0~4.

### 3.2 `QuickSlotInventory`

| 동작 | 규칙 |
| --- | --- |
| `Sync(owned, added)` | 가진 아이템(맨손 제외) 중 칸이 없는 것을 첫 빈 칸에 넣는다. 빈 칸이 없으면 지금 갖지 않은 아이템의 **예약** 자리를 쓴다. 넣은 칸을 `added` 에 담는다 |
| 예약 | 칸에 놓인 아이템은 보유가 끊겨도 지우지 않는다 — 화면에는 빈 칸으로 보이고, 다시 가지면 같은 자리에 나온다. 스폰 직후 복제 대기 같은 잠깐의 거짓 "없음"에 배치가 날아가지 않게 한다 |
| `Move(from, to)` | 아이템 칸끼리 옮긴다. 대상이 차 있으면 맞바꾼다. 빈 칸·제자리·범위 밖은 거절 |
| `ToIds`/`Restore` | 아이템 고유 키(`QuickSlotItemDefinition.Id`) 배열로 저장·복원. 모르는 키(예: 삭제된 `mop`)·중복은 빈 칸 |

### 3.3 보유 판정

`PlayerCleaningController.IsSlotOwned(catalog)` — 맨손 항상, 드라이버 `PlayerFurnitureDriverController.HasDriver`, 라이터 `PlayerLighter.IsOwned`,
배트 `PlayerShoveController.HasBat`. 셋 다 서버 쓰기·전원 읽기 `NetworkVariable`이며 서버가 스폰 때 판 사이 장비(`MemberGear`)로 정하고,
드릴카 선반에서 꺼내면(`PlayerInteractor.RequestTakeShelfItemRpc`) 즉시 켠다. `_hasDriver` 는 2026-12-13 에 새로 생겼다 — 이전에는 나무 드라이버가
늘 있어서 드라이버 보유를 따로 볼 필요가 없었다. 드라이버 장착은 클라이언트(`EquipSlot`)와 서버(`RequestEquipRpc`) 모두 `HasDriver` 를 확인한다.

### 3.4 판 사이 장비 — 나무 드라이버 삭제

`DriverTier` 는 `None = 0`, `Iron = 1` 이다(0 은 예전 `Wood` 자리 — 로비 데이터 값은 그대로). `MemberGear.Starting` 은 `(None, 0, 라이터 없음)`이고
드라이버가 없으면 생성자가 내구도를 0 으로 맞춘다. 드라이버 없이 `TrySaveDriverDurability` 를 부르면 바꿀 것이 없으니 변경 알림 없이 성공으로 본다.
상점 서비스가 없는 테스트 픽스처(`PlayerGearSource.NoShopFallback`)는 도구를 시험할 수 있게 철제 드라이버·라이터를 가진 채 시작한다.

## 4. `QuickSlotWheelUi`

### 4.1 흐름

```
[Closed] ── QuickSlotPressedThisFrame && CanOpen ──▶ [Open]
   ▲                                                   │ 매 프레임: 조건 깨짐 → Close(선택·끌기 버림)
   │                                                   │ 포인터 누적 → Resolve(6칸) → 가리킴
   │                                                   │ WheelGrabPressed(아이템 칸) → 끌기 시작 / Released → CompleteDrag(Move)
   └── Close ◀── QuickSlotReleased: 끌기 중이면 CompleteDrag, 아니면 Confirm(휠 칸) ┘
```

- 매 프레임 `GatherModel()` 이 로컬 플레이어에서 카탈로그별 보유·장착 카탈로그 번호·드라이버 내구도·라이터 연료를 읽고 `QuickSlotInventory.Sync` 를 돌린다.
  로컬 플레이어가 없으면 모델을 건드리지 않는다(빈 목록으로 배치를 지우지 않는다). 새로 넣은 칸이 있으면 배치를 저장하고 휠 칸 튀어 오름·NEW·획득 알림을 띄운다.
- `CanOpen`/`CanRemainOpen` — `!IsGameplayInputLocked && !IsSkillInputLocked && 생존 && !Mouth.IsDragging`(QS-9).
- `Confirm(휠 칸)` → `CatalogIndexAt` → `EquipCatalogItem(카탈로그)` — 청소·드라이버 컨트롤러 양쪽에 `EquipSlot` 을 전달한다(드라이버 이외를 골라도
  전달해야 이전 드라이버 장착이 서버에 남지 않는다). 빈 칸·데드존은 무시. UI 는 RPC 를 소유하지 않는다.
- `Close` 는 NEW 표시를 지운다(휠을 열어 봤다). `OnDisable` 은 열려 있던 휠 잠금을 푼다.
- 칸 배치는 `IQuickSlotLayoutStore`(Bootstrap 등록, 메모리)에 아이템 키 배열로 저장한다. 스테이지 씬마다 HUD 가 새로 생겨도 배치가 이어진다.
  서비스가 없는 테스트에서는 HUD 자체 메모리 저장소를 쓴다.

### 4.2 시각 구성

런타임 Canvas(ScreenSpaceOverlay, `sortingOrder = 150`). 도형은 모두 `HudUiFactory` 가 SDF 로 만들고 `OnDestroy` 에서 해제한다(아이템 아이콘은 외부 에셋이라 해제하지 않는다).

**휠** (`Wheel` → `Content`, 열고 닫을 때 0.14초 크기 0.9→1·알파 페이드)

- `DimOverlay` — 가장자리가 짙은 타원 비네트(QS-8, 로컬 디밍만).
- `Wedge_0..5` — 칸마다 휠 전체 크기 부채꼴 도형(`CreateWheelWedgeSprite`: 채움·테두리·발광 3장 공유)을 `Shape` 에서 −i×60° 회전한다.
  일정한 폭(7px)의 틈과 둥근 모서리. 아이콘·번호·장착 점·NEW 배지는 회전하지 않는다. 가리킨 칸은 바깥으로 12px 튀어나오고 호박색 채움·테두리·발광,
  든 칸은 호박색 테두리와 안쪽 점. 빈 칸은 점선 원(`CreateDashedRingSprite`). 끄는 원본 칸 아이콘은 흐려진다.
- `CenterPanel` — 원판 위에 분류(호박색)·이름(최대 26px, 자동 맞춤)·상태(내구도/연료 % + 막대)·조작 한 줄, 든 장비면 "장착 중" 알약. 텍스트는 입력이 바뀔 때만 다시 쓴다.
- `PointerArrow` — 바깥 궤도 위 호박색 삼각형이 포인터 방향을 가리킨다(데드존 안에서는 숨김). `DragGhost` — 끄는 아이템 아이콘이 포인터 방향을 따라간다.
- `Header`(장비 · 보유 n/5), `Footer`(키캡 [TAB] 놓아서 장착 · [좌클릭] 끌어서 칸 옮기기).

**획득 알림** (`PickupToast`, 우하단 앵커, 여백 `ToastMargin` 32·28px — HP·용량 카드와 같은 하단 기준선)

- 새 장비를 얻으면 "새 장비 획득 · 이름 → n번 칸" 카드가 3초(`PickupToastSeconds`) 뜨고 0.2초 미끄러져 들어와 0.35초에 사라진다.
- 하단 상시 슬롯바(`Hotbar`)는 2026-12-13 사용자 요청으로 뺐다. 휠이 닫혀 있으면 이 카드 말고는 퀵슬롯 UI 가 없다.

수치(반지름·틈·팝·아이콘 크기·감도·데드존·강조색·디밍·연출 시간·알림 여백·폰트 크기·텍스처 해상도)는 `QuickSlotUiSettings_Default.asset` 에 있다.

## 5. 씬·에셋 배선

| 대상 | 경로 | 비고 |
| --- | --- | --- |
| 설정 | `Assets/Settings/Gameplay/QuickSlotUiSettings_Default.asset` | |
| 카탈로그 | `Assets/Settings/Gameplay/QuickSlotLoadout_Default.asset` | 0 맨손 · 1 드라이버 · 2 라이터 · 3 배트 |
| 항목 | `QuickSlotItem_BareHands`(옛 `Placeholder2`, guid 유지) · `_Driver` · `_Lighter` · `_Bat` | `QuickSlotItem_Mop`·`_Placeholder1` 은 2026-12-13 삭제 |
| 아이콘 | `Assets/Sprite/QuickSlot_icon/` | 항목 `_icon` 에 연결 |
| HUD 컴포넌트 | `Tutorial`·`Stage1`·`Stage2`·`ProtoTypeGame`·`DinoTest` 씬의 기존 `QuickSlotWheelUi` | 직렬화 필드(`_uiSettings`·`_loadout`)가 그대로라 씬은 바꾸지 않았다 |
| 칸 배치 보관 | `BootstrapInstaller` → `IQuickSlotLayoutStore` | |

## 6. 검증

2026-12-13: 컴파일 오류 0. `QuickSlotHudRenderTests` 가 기본 에셋으로 시작(휠 닫힘 — 우하단 빈 화면, 맨손만 든 휠)·획득 알림·휠 가리킴
(아이템/빈 칸/맨손)·끌기·옮긴 뒤 휠을 1920×1080 으로 렌더하고(`GH_QUICKSLOT_RENDER_DIR` 로 PNG 저장) 눈으로 확인했다. 칸 배치·보유·장착 거절은 EditMode `QuickSlotTests` 와
PlayMode `FurnitureDisassemblyFlowTests` 가 고정한다. 결과 수치는 [roadmap.md §0](../project/roadmap.md) 에 적는다.
**실제 에디터 Play 조작감(Tab·마우스·끌기)과 Steam 2인은 미확인.**

---

관련: [../project/quick-slot-system.md](../project/quick-slot-system.md) · [player-controller.md](player-controller.md) ·
[pause-menu.md](pause-menu.md)(입력 잠금 선례) · [../conventions/code-style.md](../conventions/code-style.md)

최종 갱신: 2026-12-13 (하단 슬롯바 삭제. 전면 개편 — 휠 6칸·칸 배치·드라이버 보유·나무 드라이버/대걸레 삭제)
