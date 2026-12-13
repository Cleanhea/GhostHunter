# 도둑질 시스템 구현 — 입 운반

> 기획: [project/theft-system.md](../project/theft-system.md) (원문 1.1, 2026-11-26 · 사용자 결정 2026-11-27)
> 구현: 2026-11-27 (`feature/mouth-carry`). 1.0 의 E 훔치기(2026-11-12)를 대체했다. 원문에 없는 값은 설정 에셋에 **[TEMP]** 로 표시했다.

## 1. 한눈에

```
[소유자] PlayerMouth.Update ── 조준선 레이캐스트 → 재물(가구 FurnitureGrabTarget / 귀중품 Valuable)
            │  LootRules.DecideBite(크기, 사용 용량, 100, 끄는 중?) → Prompt → TheftHud "F 입에 넣기"/"입 안 공간 부족"
            │ F                                   │ R (누름 1개, 누르고 있으면 2초마다 1개)
            ▼                                     ▼
       BiteRpc(종류, id, 눈, 시선) ──→ [서버]   SpitRpc(눈, 시선) ──→ [서버] ServerSpitOne
            ServerTryBite                         ├ 끄는 중이면 그것부터 놓는다(FurnitureGrabTarget.ServerReleaseDrag)
            ├ 생존·장비·사거리(표면 2m×1.2)        └ 아니면 입 안 무작위 1개 Eject
            ├ Swallow: 가구 ServerEnterMouth(숨김)       가구: 눈앞에 꺼내 앞·위 속도(ServerSpitOut)
            │          귀중품 PlayerTheft.ServerTakeValuable       귀중품: 1m 앞 바닥 → PlayerTheft.ServerDropValuable
            │          → _contents(NetworkList<MouthItem>)              └ 반출 구역 안이면 정산(ServerPayout)
            ├ Drag:    가구 ServerBeginDrag(조준 표면 점) → _draggedId
            └ NoSpace: BiteRejectedRpc(Owner) → 안내 1초 고정
가구 반출: FurnitureDeliveryTracker 포장 확정 → PlayerTheft.ServerPayoutTo(마지막 운반자, 가구 가치)
정산: ServerPayout → 공동 잔액 +n · 이번 판 합계 +n · 정신력 금액표 · StealConfirmedRpc(Owner) "+ n$"·테두리
```

## 2. 구성 요소

| 파일 | 역할 |
| --- | --- |
| `Gameplay/Loot/MouthCarrySettings.cs` + `Settings/Gameplay/MouthCarrySettings_Default.asset` | 물기·뱉기·끌기·자동 계산·밀치기(속도·쿨다운·이펙트 크기·카메라 펀치·효과음 크기/선택 `SoundCue`) 값. **GUID는 옛 `FurnitureThrowSettings` 것을 이어받았다** — 가구 프리팹 84개와 Player 프리팹이 그대로 참조한다 |
| `Gameplay/Loot/LootRules.cs` | 순수 규칙: 물기 판정 표(끌기 지정이면 크기와 상관없이 끌기), 지정 값 > 자동 값 합치기(`ResolveFurniture`), 무게 감속, 볼 단계, 부피 → 용량, 질량 → 무게, 용량 → 가구 가격, 콜라이더 정의로 부피 재기. `LootKind`·`BiteDecision`·`MouthItem`(NetworkList 항목, memcpy 직렬화)·`LootMetrics` |
| `Gameplay/Loot/PlayerMouth.cs` | Player 프리팹. 소유자 조준·안내·F/R 입력, 서버 물기·뱉기·끌기 기록·피격/사망 처리, 눈높이 연동 입 고정점(`MouthOffset`·`MouthAnchor`), 이동 속도 배율(`SpeedModifierSource.MouthLoad`), `PlayerMouthVisuals` 연출 소유·갱신 |
| `Gameplay/Loot/MoleMouthMeshBuilder.cs` + `PlayerMouthVisuals.cs` + `MouthCarryEffectRunner.cs` | 입 운반 연출 풀세트(새 RPC·NetworkVariable·프리팹 수정 없이 기존 복제 상태 전이만 관찰): 1인칭 두더지 주둥이·앞니 3D 뷰모델(`Mole_BaseColor.png` 팔레트 5서브메시, 예비 벌림→콱 깨물기→문 점 추적·장력 떨림·뱉기), 3인칭 휴머노이드 본(`Spine`/`Chest`/`Neck`/`Head`/`UpperArm`) 고개 숙여 물기 프로시저럴 포즈, 3D 물기 임팩트·뱉기 퍼프·바닥 마찰 끌림 먼지·자동 반출 포장 버스트, 합성 PCM 효과음(물기·삼키기·뱉기·놓기·자동 반출·바닥 드르륵 루프 마찰음, 선택 `SoundCue` 덮어쓰기) |
| `Gameplay/Player/DragTether.cs` | `PlayerMotor` 가 소유하는 양방향 끌기 구속(ADR-0008 연장, 새 네트워크 상태 없음). 끌고 있는 가구의 실제 문 점 위치·속도·질량비를 읽어 벽 걸림 구속·외부 충격 운동량 전달·난간 낙하/점프/상승 수직 구속을 적용한다 |
| `Gameplay/Furniture/FurnitureGrabTarget.cs` | 가구 쪽 상태 `Idle`/`InMouth`/`Dragged` + 운반자 + 반출 설정(`_deliverable`, 리프트 본체 제외) + 독립 배치 가구 반출/제외 복제(`_deliveryFlags`) + 탐지 마커 자동 동기화. **가구마다 지정하는 운반 방식(`LootCarryMode` Auto/Mouth/Drag)·용량·무게·가치** 칸과 그 결과(`Metrics`, `LootRules.ResolveFurniture`), 숨김(물리 컴포넌트에 반영), **서버 월드 축 끌림 관절**(자동 해제 없음), 끄는 동안 운반자 몸과 충돌 끄기. 클래스명은 프리팹 GUID 때문에 그대로 |
| `Gameplay/Furniture/FurnitureNetworkPhysics.cs` | `IsInMouth` 면 보관과 같이 숨기고 콜라이더·물리·귀신 경로 장애물을 끈다(`IsAvailable` false) |
| `Gameplay/Theft/Valuable.cs` | 귀중품. 상태 `IsInMouth`/`IsDelivered`, `PlaceAt`(뱉은 자리), `Metrics`. 번호는 **처음** 위치로 정해 옮겨진 뒤에도 같다. 2026-12-11 내구도 `Durability`(서버 원본, `ApplyDamage`)·`CurrentValue`(원가 × 내구도%) — 클라이언트는 뱉어 놓일 때 `ValuablePlacedRpc`·`SyncValuablesRpc` 의 내구도 인자로 맞춘다(탐지 가치 표시용) |
| `Gameplay/Theft/StageTheftService.cs` | 씬 하나의 귀중품 상태: 입 안 번호, 옮겨진 자리, 정산된 번호, 이번 판 반출 금액 |
| `Gameplay/Theft/PlayerTheft.cs` | 귀중품 상태 RPC 전파(입 안·놓임·정산), 늦은 접속 동기화(`SyncValuablesRpc`), 반출 정산(`ServerPayout`·`ServerPayoutTo`) |
| `Gameplay/Map/FurnitureDeliveryTracker.cs` | 반출 구역 포장 판정(바닥 `Idle`은 구역 안 85%·정지 1초, **물고 끄는 `Dragged`는 내려놓지 않아도 구역 안 85%·속력 무관 `0.2초` 뒤 자동 반출·입 해제**, 입 안 `InMouth`는 뱉어야 포장)을 랜덤 풀(`RandomFurnitureItem`)·분해 가능 큰 가구(`FurnitureDriverPoolItem`)·독립 배치 가구(`FurnitureGrabTarget`) 3종 전체에 적용하고 확정 시 가구 가치를 정산한다 |
| `Gameplay/Interaction/PlayerShoveController.cs` | 좌클릭 한 번 밀치기(차징 없음). 2026-12-11 대상 확장 — 플레이어가 아니면 `ServerTryShoveObject`: 귀신은 `GhostPrototypeController.ServerApplyShove`(밀림·기절, 어택 중 보일 때만), 바닥 `Idle` 가구는 서버 `Rigidbody.AddForce(VelocityChange)`. 거리는 눈높이 → 대상 충돌체 표면 | + 상점 야구 배트 보유·장착 복제(`_hasBat`, `_batEquipped`)·홈런 넉백·스윙 동기화(`RequestBatSwingRpc`/`NotifyBatSwingRpc`). 성공하면 대상 `PlayerMouth.ServerSpitFromHit` + `NotifyShoveImpactRpc`(`ClientsAndHost`, `Unreliable`)로 3D 이펙트·3인칭 반동·1인칭 카메라 펀치·HUD 피드백 전파. **GUID는 옛 `GrabController` 것** |
| `Gameplay/Interaction/PlayerBatVisuals.cs` + `BaseballBatMeshBuilder.cs` | 클래식 목재 야구 배트 4서브메시(`Assets/Mesh/Tools/SM_BaseballBat.asset` · `Assets/Materials/Tools/M_BaseballBat_*` + `T_BaseballBat_Wood.png`)의 1인칭 뷰모델(오른손 거치·호흡/걷기 스웨이·3단계 홈런 스윙)과 3인칭 월드 모델(장착 시 오른손 준비 자세+스윙, 비장착 보유 시 등 뒤 대각선 패용) 관리 |
| `Gameplay/Interaction/PlayerShoveImpactEffect.cs` | 밀치기·배트 타격 순간의 3D 월드 연출(이중 충격파 링 · 전방 풍압 줄기 8갈래 · 중심 플래시 · 먼지 퍼프 6개 · 순간 점광원 · 3D 합성 타격/배트 크랙/배트 스윙 풍압 효과음 또는 선택 `SoundCue`) 풀링 러너. 항상 포함 셰이더(`Sprites/Default`) + 절차 메시/텍스처/PCM 클립으로 동작해 프리팹/씬 배선 없이 인게임 로비·전 스테이지·빌드에서 동일하게 표시 |
| `UI/TheftHud.cs` | 우측 하단 안내, 중앙 하단 용량 게이지, "+ n$", 밀치기 타격감 HUD(가해자 중앙 X 히트마커 · 피해자 방향성 화면 테두리 플래시), 회복 테두리 셰이더 값 |
| `UI/TheftRecoveryGlowFeature.cs` + `Shaders/TheftRecoveryGlow.shader` | 회복 테두리 포스트프로세싱(1.0 그대로, §5) |

없앤 것(2026-11-27): `FurnitureHoverMotor`·`FurnitureLauncher`(가구 프리팹·씬에서 컴포넌트까지 제거), `FurnitureCarrySession`·`FurnitureHeldControl`·
`FurnitureSqueezeAssist`·`FurnitureClearanceProbe`·`FurnitureVirtualPartner`·`FurnitureRotateMode`, `CorpseInteraction`·`PlayerShoveInteraction`,
`ChargeGaugeUI`(씬 7개), 두더지 도구 `PlayerGrabToolVisuals`·`GrabToolView`·`GrabToolVisualSettings`·`GrabTool.prefab`·`Mesh/GrabTool`·`M_GrabTool_*`,
입력 액션 `RotateFurniture`·`RotateFurnitureMode`, `PlayerVisuals` 의 시체 잡기·윤곽선.

## 3. 권위와 동기화

- **서버 권위.** 소유자는 (종류, id, 눈, 시선)만 보낸다. 서버가 생존, 걸레·드라이버 장착 여부, 눈~플레이어 3m 이내, 눈~재물 표면 ≤ 2m×1.2,
  재물 상태(물 수 있음)를 다시 보고 `LootRules` 로 판정한다. 동시에 물면 RPC 처리 순서상 먼저 온 요청만 통과한다(TH-Q3).
- **입 안 목록**은 `NetworkList<MouthItem>`(종류·id·용량·무게·가치)이고 **끄는 가구**는 `NetworkVariable<ulong>`·무게 1바이트다. 모든 피어가 읽어
  게이지·볼 단계·이동 속도(소유자 권위 이동, ADR-0008)를 같은 값으로 계산한다.
- **가구**: 상태·운반자·문 점(`_gripLocal`)이 복제된다. 입 안이면 모든 피어에서 렌더러·콜라이더를 끄고 서버 강체는 키네마틱이 된다. 위치는 물었던 자리에 그대로 두고,
  뱉을 때 `NetworkTransform.Teleport` 로 눈앞에 꺼낸다. **끌기는 서버 관절(ADR-0010)과 소유자 구속(`DragTether`, ADR-0008 연장)의 양방향 결합이다.**
  서버에서는 운반자 입(눈높이 아래 0.22m·앞 0.34m, 자세 연동)을 따라 `MovePosition` 하는 회전 없는 키네마틱 고정점(스테이지 씬의 숨은 `MouthAnchor_{id}`) 쪽에 `ConfigurableJoint` 를 달아 문 점을 붙인다 — 고정점이 회전하지 않으므로 가구가 기울거나 뒤집혀도 구동 축이 항상 월드 수평/수직으로 유지된다. 수평 구동(`300/s²`, 감쇠비 0.9, 최대 `25m/s²`)과 중력보다 작은 수직 구동(최대 `6m/s²`)·자유 회전 덕분에 바닥에서는 문 끝만 들려 나머지 끝이 끌리고, 지지 없는 난간 밖에서는 가구가 중력으로 떨어진다. 회전 고정 몸(리프트)은 수직 구동을 0으로 둔다. **거리 벌어짐에 의한 자동 해제는 없으며**, 반출 구역에 85% 이상 들어가 `0.2초` 유지되면 자동 반출되며 입에서 풀린다.
  클라이언트 가짜 `LateUpdate` 스냅은 없애고 모든 피어가 서버 `NetworkTransform` 의 실제 가구 위치를 본다. 소유자의 `PlayerMotor.TickMovement` 는 매 프레임 `DragTether` 로 문 점의 실제 위치·속도(서버는 `GetPointVelocity`, 원격 클라이언트는 보간 위치 차분 + RTT 리드 보정)·질량비를 읽어, 여유(0.08m) 밖에서는 질량비에 비례해 플레이어를 가구 쪽으로 당기고 최대 수평 거리(0.25m) 밖으로 못 벗어나게 묶으며, 외부 충격·관성 운동량과 낙하/상승/점프 수직 구속을 전달한다. 소유자의 `PlayerLook`은 물기 턱 런지(`PlayMouthBitePunch`)·뱉기/해제 반동(`PlayMouthSpitPunch`)·끄는 중 힘주기 스웨이/장력 떨림(`SetMouthDragMotion`)을 가산 오프셋으로 재생하고, `PlayerMouthVisuals`가 1인칭 두더지 주둥이·앞니 3D 뷰모델과 3인칭 고개 숙여 물기 자세, `MouthCarryEffectRunner`의 3D 이펙트·바닥 먼지·효과음을 함께 구동한다. 새 `NetworkVariable`·RPC 는 없다. `FurnitureOutline` 은 물고 끄는 동안(조준선이 닿아도) 외곽선 하이라이트를 끈다.
- **귀중품**: 네트워크 오브젝트가 아니다(1.0 과 같은 이유 — 씬 배치 `NetworkObject` 해시 절차 회피). 서버가 상태를 확정하고 `PlayerTheft` 가
  `NotServer` RPC 로 알린다. 물리 몸이 없어 뱉으면 서버가 착지점(1m 앞에서 아래로 레이캐스트)을 정해 모두에게 보낸다.
- **늦게 붙은 피어**: `PlayerTheft.OnNetworkSpawn`(서버)이 그 소유자에게 정산·입 안·옮겨진 자리 목록을 보낸다. 가구는 NGO 복제로 따라온다.
- **스테이지 전환**: 플레이어 오브젝트는 스테이지 사이에도 유지된다(ADR-0018). `PlayerMouth` 가 0.5초마다 사라진 재물(디스폰된 가구, 언로드된 씬의 귀중품)을
  입 기록에서 지운다.
- **플레이어 밀치기·야구 배트 연출**: 서버(`PlayerShoveController.ServerTryShove`)가 거리·생존·쿨다운·배트 장착 여부(`_hasBat && _batEquipped`)를 검증하고 넉백·재물 뱉기를 확정한 직후에만 `NotifyShoveImpactRpc(impactPoint, direction, targetObjectId, isBatHit)` (`SendTo.ClientsAndHost`, `Unreliable`, `InvokePermission.Server`)를 브로드캐스트한다. 배트 장착 시 강화 수치(`BatShoveMaxSpeed = 22`, `BatShoveUpwardSpeed = 6.5`, `BatShoveMaxDistance = 2.6`, `BatShoveCooldown = 0.95`)가 적용되며, 1.45× 확장된 골드-크림슨 충격파·목재 배트 크랙 효과음·강화 카메라 펀치·3인칭 대폭 반동·강조 히트마커가 재생된다. 허공 스윙도 `RequestBatSwingRpc` → `NotifyBatSwingRpc`로 원격 3인칭 스윙과 풍압음을 동기화한다. 배트 보유 플레이어는 1인칭 장착 시 우측 하단에 배트를 들고, 다른 피어에게는 장착 중 오른손 거치·비장착(또는 카지노 착석) 중 등 뒤 대각선 패용으로 표시된다. 튜닝 수치는 `MouthCarrySettings` `[TEMP]` 항목에 두며 런타임 F2 튜닝 HUD에서 조정할 수 있다.
- **호스트 이전**: 정산된 귀중품·금액(`StageRecoverySnapshot.StolenValuables`·`StolenMoney`)만 옮긴다. 입 안·끌림·옮겨진 귀중품 자리는 옮기지 않는다 —
  새 호스트에서 가구는 스냅샷 자리에 바닥 상태로, 귀중품은 처음 자리로 돌아간다. 가구의 `HasBeenCarried` 는 스냅샷 옛 칸 `HasLaunched` 로 옮긴다.

## 4. 돈·정신력·정산

| 대상 | 처리 |
| --- | --- |
| 공동 잔액 | `IStageShopService.ServerAddStolenMoney(price)` — 반출 정산 순간 즉시. 사망·실종·전멸에도 되돌리지 않는다(TH-Q2) |
| 이번 판 합계 | `IStageTheftService.ServerAddLootMoney(price)` — 귀중품·가구 공통. 정산 기록 8번째 칸 `StolenMoney` 로 Result 에 표시, 잔액에 다시 더하지 않는다 |
| 정신력 | 정산 받은 사람에게 `SanityNetworkState.ServerApplyValuableFound(price)` — $2 +3 / $3 +5 / $5 +10 / $10 +15 |
| 받는 사람 | 귀중품: 뱉은 사람. 가구: `FurnitureGrabTarget.LastCarrierClientId`(마지막으로 물었던 사람). 접속해 있지 않으면 돈만 |

## 5. 회복 테두리 포스트프로세싱

1.0 구현 그대로다. URP 기본 Vignette는 `input * lerp(color, 1, vfactor)`라 화면을 **어둡게만** 할 수 있어 전용 패스가 원본에 테두리 색을 **더한다**.
`TheftSettings` 의 `GlowFillSeconds`(0.5초) 동안 밝기·폭이 선형으로 차오르고 남은 1.5초에 밝기만 선형으로 빠진다. 모양은 화면에 맞춘 타원 거리
`r = |(uv−0.5)·2|` 의 `t^2.2` 곡선으로 네 모서리에서만 최대다. 합성은 스크린 블렌드, ±0.5/255 디더. Scene 뷰에는 그리지 않는다.

## 6. 임시 배치 ([TEMP] — TH-Q4)

1.0 의 귀중품 임시 배치(Tutorial·Stage1 4개씩, 씬 루트 `Valuables_TEMP`)를 그대로 쓴다. 이제는 물어서 반출 구역까지 옮겨야 돈이 된다.

| 씬 | 이름 | 가격 | 위치 |
| --- | --- | ---: | --- |
| Tutorial | `Valuable_TEMP_Room202_Bath` | $10 | 202호 욕실 타일 (−5.30, 3.574, −1.35) |
| Tutorial | `Valuable_TEMP_Room202_Corner` | $5 | 202호 방 구석 (−1.30, 3.570, −5.75) |
| Tutorial | `Valuable_TEMP_Corridor2F` | $3 | 2층 복도 (3.75, 3.569, 0.25) |
| Tutorial | `Valuable_TEMP_Lot_VendingMachine` | $2 | 1층 자판기 옆 주차장 (−7.40, 0.032, 0.50) |
| Stage1 | `Valuable_TEMP_Kitchen` | $3 | 1층 부엌 (81.67, 0, 2.63) |
| Stage1 | `Valuable_TEMP_Study` | $5 | 1층 서재 (60.67, 0, 11.33) |
| Stage1 | `Valuable_TEMP_FamilyRoom` | $2 | 2층 가족실 (66.98, 3, −8.75) |
| Stage1 | `Valuable_TEMP_AtticStorageRoom` | $10 | 다락 창고방 (75.95, 6, −1.65) |

## 7. 알려진 한계

- 볼 부풂 연출이 없다 — 두더지 모델에 볼 블렌드셰이프·본이 없다(TH-Q13). 단계 값만 계산한다.
- 물기·뱉기 전용 FBX 애니메이션·녹음 SFX 파일 대신 1인칭 두더지 주둥이·앞니 3D 뷰모델, 3인칭 프로시저럴 본 포즈, 합성 PCM 효과음(선택 `SoundCue` 덮어쓰기 가능)을 사용한다(TH-Q5).
- 입 안 가구는 물었던 자리에 숨어 있다. 그 자리를 다른 가구가 차지한 뒤 그쪽으로 뱉지는 않으므로(눈앞에서 나온다) 겹침 문제는 없지만,
  뱉는 자리가 좁으면 PhysX 겹침 해소로 튈 수 있다.
- 끄는 가구가 벽·문틀이나 닫힌 문 너머에 걸려도 자동으로 놓이지 않는다 — 플레이어도 반대쪽에서 구속되며 `R` 로 직접 놓아야 풀린다(옛 2인 운반의 끼임 보조는 없앴다).
- 외형·폰트가 임시다(귀중품 코드 상자, 기본 폰트 굵게).
- 귀중품 내구도는 호스트 이전 스냅샷에 들어가지 않는다(옮겨진 자리와 같은 한계) — 새 호스트에서 100 으로 돌아간다.
- 귀신 기절에 전용 연출이 없다(밀치기 3D 타격 이펙트만). 도박하는 다람쥐 NPC 는 없다.
- Steam 2인·실기 화면 검증 전.

## 8. 검증

- EditMode `MouthCarryRulesTests`: 물기 판정 표 전체, 감속 3%·상한 60%, 볼 30·60·90, 부피 → 용량·질량 → 무게·가격(금액표 안), 꺼진 콜라이더 부피,
  물린 점이 입까지 당겨 올라오는 고정점 경로, `DragTether` 수평 여유·벽 구속·질량비 충격 당김·점프 억제·상승 매달림·스냅 반경 축소, 설정 에셋 원문·물리 값, 입력 바인딩(F 물기·R 뱉기·G 헤드라이트·휠 회전 없음·F 중복 없음).
- EditMode `TheftSystemTests`: Player 프리팹 배선(PlayerMouth 설정·입력·카메라·모터·정신력·도둑질, HUD 의 `_mouth`), 원문 UI 값, 임시 배치.
- PlayMode `MouthCarryFlowTests`(호스트 세션): 입에 넣기·숨김·용량·무게·감속, 공간 부족 시 제자리, 뱉기, 끌기(문 점이 입에서 0.2m 안에 붙고 물러나는 내내 0.5m 안)·끄는 중 새 물기 거절·R 은 끄는 것부터,
  **벽에 걸려도 자동 해제 없이 플레이어가 가구에 묶임·외부 물리 충격 시 플레이어가 함께 끌림·난간 밖 낙하 시 플레이어도 딸려 떨어짐**, 밀쳐짐 1개·사망 전부, 풀로 돌아간 가구는 입 기록에서 빠짐.
- PlayMode `TheftFlowTests`(실제 Tutorial 세션): 사거리 밖 거절 → 조준 안내·게이지 → 물기(수입 없음) → 구역 밖 뱉기(다시 놓임) → 반출 구역 뱉기 →
  잔액 +10·정신력 +15·"+ 10$"·테두리 → 2초 뒤 꺼짐 → 정산 `StolenMoney` 10.
- EditMode `PlayerShoveRulesTests` + PlayMode `PlayerShoveEffectFlowTests` + PlayMode `CasinoFlowTests`: 밀치기 타격점(`ComputeImpactPoint`)·전면 기기 반사 방향(`DeflectFromFrontBlocker`)·설정 기본값·합성 PCM 효과음 유한/무음 아님/클리핑 없음 검증, 실제 호스트 세션에서 밀치기 시 3D 버스트 생성·3인칭 몸 반동·1인칭 카메라 펀치·`TheftHud` 가해자 히트마커/피해자 테두리 플래시 발동 및 종료 후 복구·예외 0건 검증, 슬롯머신(스핀 중 배당 보존·기기 정면 반사)·블랙잭(진행 중 소프트락 없음·의자 뒤 조준 통과·야구 배트 강타) 착석 강제 이탈 및 비카지노 `MovementLocked` 무영향 검증.
- 결과는 [roadmap.md §0](../project/roadmap.md).

---

최종 갱신: 2026-12-13 (카지노 착석 동료 밀치기·배트 강제 이탈·넉백 및 `DeflectFromFrontBlocker` · `CasinoFlowTests` 검증 반영)
