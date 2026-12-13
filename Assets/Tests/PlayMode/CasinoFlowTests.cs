using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Casino;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Player;
using GhostHunter.UI;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 실제 Bootstrap → InGameLobby 로컬 호스트 세션에서 카지노 슬롯머신(Classic·VIP)과
    /// 6덱 블랙잭 테이블의 상호작용·UI 잠금·3D 비주얼·공동 자금 원자적 정산을 검증한다.
    /// </summary>
    public sealed class CasinoFlowTests
    {
        private const ushort TestPort = 17798;
        private readonly List<string> _exceptions = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _exceptions.Clear();
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += CollectException;
            SceneManager.LoadScene(0, LoadSceneMode.Single);
            yield return WaitUntil(() => Services.TryGet(out ISceneFlow flow) && flow.Current == SceneId.Title,
                "Bootstrap 이 Title 을 올리지 못했다");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= CollectException;
            NetworkManager network = NetworkManager.Singleton;
            if (network != null && network.IsListening)
                network.Shutdown();
            for (int i = 0; i < 10; i++)
                yield return null;

            Scene cleanup = SceneManager.CreateScene($"{nameof(CasinoFlowTests)}Cleanup");
            SceneManager.SetActiveScene(cleanup);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != cleanup && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }

            if (network != null)
                Object.Destroy(network.gameObject);
            yield return null;
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 슬롯머신_상호작용과_스핀_배당과_잔액부족_거절이_동작한다()
        {
            yield return StartLocalHostInLobby();

            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");

            Assert.AreEqual(16, manager.SlotMachines.Count, "슬롯머신 16대 발견");
            Assert.AreEqual(2, manager.BlackjackTables.Count, "블랙잭 테이블 2대 발견");
            Assert.IsNotNull(manager.Art);
            Assert.IsNotNull(manager.Sound);
            Assert.IsFalse(hud.IsOpen);

            Assert.IsTrue(shop.TrySetBalanceForDebug(100));
            CasinoSlotMachine slot = manager.SlotMachines[0];
            Assert.IsNotNull(slot.transform.Find("SlotLiveVisuals"), "3D 슬롯 릴·레버·코인 비주얼이 생성돼야 한다");

            // 멀리 떨어져 있으면 서버가 거리 검증으로 거절한다.
            NetworkObject player = LocalPlayer();
            MovePlayerNear(player, slot.transform.position + new Vector3(0f, 0f, 10f));
            string notice = null;
            manager.LocalNoticeReceived += msg => notice = msg;
            slot.RequestInteract();
            yield return null;
            Assert.IsFalse(hud.IsSlotOpen, "거리 초과 슬롯은 열리지 않는다");
            Assert.IsFalse(string.IsNullOrEmpty(notice));

            // 가까이 이동해 열기 — 3D 착석 + 카메라 포커스 진입 검증.
            Vector3 standingBeforeSeat = slot.transform.position + slot.transform.forward * 1.4f;
            MovePlayerNear(player, standingBeforeSeat);
            slot.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsSlotOpen, "슬롯 인월드 도크가 열려야 한다");
            Assert.IsTrue(manager.IsSeatedInWorld, "3D 슬롯머신에 착석해야 한다");
            Assert.IsTrue(player.GetComponent<PlayerMotor>().MovementLocked, "착석 중 이동 잠금");
            Assert.IsTrue(player.GetComponent<PlayerLook>().LookLocked, "착석 중 기본 마우스 시점 잠금");
            Assert.AreEqual(slot, manager.ActiveSlot);
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Assert.IsTrue(Services.Get<ILocalPlayerContext>().Input.IsGameplayInputLocked);

            // 실제 스핀 — 즉시 베팅 차감 후 3번 릴 정지 시점에 배당 정산.
            int bet = manager.Settings.GetSlotBets(slot.Tier)[1];
            manager.RequestSlotSpin(bet);
            yield return null;
            Assert.IsTrue(slot.IsSpinning);
            Assert.AreEqual(100 - bet, shop.Balance, "스핀 시작 즉시 베팅이 원자적 차감된다");

            yield return WaitUntil(() => manager.IsMachineReadyForSpin(slot), "릴 정지 및 배당 정산 대기", 10f);
            Assert.AreEqual(100 - bet + slot.LastOutcome.Payout, shop.Balance,
                "3번 릴 정지 후 공동 자금이 정확히 정산돼야 한다");

            // 잔액 0일 때 스핀 거절.
            Assert.IsTrue(shop.TrySetBalanceForDebug(0));
            notice = null;
            manager.RequestSlotSpin(bet);
            yield return null;
            Assert.IsFalse(slot.IsSpinning);
            Assert.AreEqual(0, shop.Balance);
            Assert.IsFalse(string.IsNullOrEmpty(notice));

            // 닫기 — 점유 해제 + 착석 복원 + 입력 잠금 해제.
            hud.Close();
            yield return null;
            Assert.IsFalse(hud.IsOpen);
            Assert.IsFalse(manager.IsSeatedInWorld);
            Assert.IsFalse(player.GetComponent<PlayerMotor>().MovementLocked);
            Assert.IsFalse(player.GetComponent<PlayerLook>().LookLocked);
            Assert.IsNull(manager.ActiveSlot);
            Assert.AreEqual(CasinoSlotMachine.NoOccupant, slot.OccupantClientId);
            Assert.IsFalse(Services.Get<ILocalPlayerContext>().Input.IsGameplayInputLocked);

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 블랙잭_테이블_베팅_딜_스탠드_서렌더_정산과_3D_카드칩이_동작한다()
        {
            yield return StartLocalHostInLobby();

            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");

            Assert.IsTrue(shop.TrySetBalanceForDebug(120));
            CasinoBlackjackTable table = manager.BlackjackTables[0];
            Assert.IsNotNull(table.transform.Find("BlackjackLiveVisuals"), "3D 펠트 카드·칩 루트 생성");

            NetworkObject player = LocalPlayer();
            MovePlayerNear(player, table.transform.position + table.transform.forward * 1.4f);
            table.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsBlackjackOpen, "블랙잭 UGUI 오버레이가 열려야 한다");
            Assert.AreEqual(0, table.FindSeatOf(manager.LocalClientId), "좌석 0 착석");

            // 라운드 1: $10 베팅 → 딜 → 스탠드 → 정산 금액 정확성 확인.
            manager.RequestBjSetBet(10);
            yield return null;
            Assert.AreEqual(10, table.Seats[0].StagedBet);

            int balanceBeforeDeal = shop.Balance;
            manager.RequestBjDeal();
            yield return null;
            Assert.AreEqual(BlackjackPhase.Dealing, table.Phase, "딜 시작 직후에는 즉시 정산되지 않고 카드 배분 단계에 진입해야 한다");
            Assert.IsTrue(hud.IsBlackjackDealingViewVisible, "초기 카드 배분 과정 뷰가 표시돼야 한다");
            Assert.AreEqual(1, table.Seats[0].Hands[0].Cards.Count, "1장씩 순차 배분 — 첫 프레임에 플레이어 첫 장만 배분");
            Assert.AreEqual(0, table.DealerCards.Count, "1장씩 순차 배분 — 첫 프레임에는 아직 딜러 카드 미배분");
            Assert.AreEqual(balanceBeforeDeal - 10, shop.Balance, "딜 시 베팅 차감");

            yield return WaitUntil(() => table.Phase != BlackjackPhase.Dealing, "초기 4장 순차 배분 완료 대기", 8f);
            Assert.AreEqual(2, table.DealerCards.Count);
            Assert.AreEqual(2, table.Seats[0].Hands[0].Cards.Count);
            Assert.AreEqual(308, table.ShoeRemaining, "6덱(312) - 4장 = 308장");

            if (table.Phase == BlackjackPhase.Insurance)
            {
                manager.RequestBjInsurance(false);
                yield return null;
            }
            if (table.Phase == BlackjackPhase.PlayerTurn)
            {
                manager.RequestBjStand();
                yield return null;
            }

            yield return WaitUntil(() => table.Phase == BlackjackPhase.Settled, "딜러 드로우 및 라운드 정산 대기", 12f);
            Assert.IsTrue(table.DealerHoleRevealed);
            (BlackjackHandOutcome expectedOutcome, int expectedPayout) = BlackjackRules.SettleHand(
                table.Seats[0].Hands[0].Cards, 10, false, false, table.DealerCards);
            Assert.AreEqual(expectedOutcome, table.Seats[0].Hands[0].Outcome);
            Assert.AreEqual(expectedPayout, table.Seats[0].Hands[0].Payout);
            Assert.AreEqual(balanceBeforeDeal - 10 + expectedPayout, shop.Balance, "공동 자금 정산 일치");

            // 라운드 2: 새 라운드 → 딜 → 플레이어 턴이면 서렌더(절반 회수) 검증.
            manager.RequestBjNewRound();
            yield return null;
            Assert.AreEqual(BlackjackPhase.Betting, table.Phase);
            Assert.IsTrue(shop.TrySetBalanceForDebug(100));
            manager.RequestBjSetBet(20);
            manager.RequestBjDeal();
            yield return WaitUntil(() => table.Phase != BlackjackPhase.Dealing, "라운드 2 초기 카드 배분 완료 대기", 8f);
            if (table.Phase == BlackjackPhase.Insurance)
            {
                manager.RequestBjInsurance(false);
                yield return null;
            }
            if (table.Phase == BlackjackPhase.PlayerTurn)
            {
                manager.RequestBjSurrender();
                yield return WaitUntil(() => table.Phase == BlackjackPhase.Settled, "서렌더 정산 대기", 8f);
                Assert.AreEqual(BlackjackHandOutcome.Surrender, table.Seats[0].Hands[0].Outcome);
                Assert.AreEqual(10, table.Seats[0].Hands[0].Payout);
                Assert.AreEqual(90, shop.Balance, "서렌더 시 $20 중 $10 회수");
            }

            // 테이블 일어나기.
            hud.Close();
            yield return null;
            Assert.IsFalse(hud.IsOpen);
            Assert.AreEqual(-1, table.FindSeatOf(manager.LocalClientId));
            Assert.AreEqual(BlackjackPhase.Betting, table.Phase);

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 카지노_3D_비주얼과_UGUI_오버레이가_실제_렌더링된다()
        {
            yield return StartLocalHostInLobby();

            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");
            Assert.IsTrue(shop.TrySetBalanceForDebug(250));

            string dumpDir = Environment.GetEnvironmentVariable("GH_CASINO_CAPTURE_DIR");
            NetworkObject player = LocalPlayer();
            Camera playerCam = player.GetComponent<PlayerLook>().PlayerCamera;
            Assert.IsNotNull(playerCam, "로컬 플레이어 1인칭 카메라가 있어야 한다");
            Canvas overlayCanvas = hud.GetComponentInChildren<Canvas>(true);
            Assert.IsNotNull(overlayCanvas);

            // 1) 3D 슬롯머신 착석 시점(실제 1인칭 카메라 + World-Space LED/데크 라벨 + 슬림 하단 도크).
            float originalFov = playerCam.fieldOfView;
            CasinoSlotMachine slot = manager.SlotMachines[0];
            MovePlayerNear(player, slot.transform.position + slot.transform.forward * 1.6f);
            slot.RequestInteract();
            yield return new WaitForSeconds(0.45f);
            manager.SetSelectedSlotBetIndex(2); // $10
            manager.TriggerSelectedSlotSpin();
            yield return new WaitForSeconds(0.25f);
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-inworld-slot.png");
            yield return WaitUntil(() => manager.IsMachineReadyForSpin(slot), "슬롯 정지 대기", 10f);

            // 1-b) 서스펜스 긴장감 포스트프로세싱(블룸·비네트·렌즈왜곡·FOV 줌인) 실렌더 검증.
            manager.Juice.ResetImmediate();
            float suspenseUntil = Time.unscaledTime + 0.40f;
            while (Time.unscaledTime < suspenseUntil)
            {
                manager.Juice.SetTension(0.96f, "3RD REEL · FEVER CHANCE!!");
                yield return null;
            }
            Assert.Greater(manager.Juice.VolumeWeight, 0.7f, "서스펜스 중 URP 포스트 Volume 활성화");
            Assert.Greater(manager.Juice.ActiveBloomIntensity, 2.2f, "서스펜스 중 블룸 상승");
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-juice-suspense.png");

            // 1-c) 잭팟 극한 폭주(180° 화면 뒤집기 + 블룸/색수차 오버드라이브 + 콘페티 + 컷인 슬래시) 실렌더 검증.
            manager.Juice.TriggerWinCelebration(
                CasinoWinIntensity.Jackpot,
                "★★★ JACKPOT 777!! ★★★",
                "77× 잭팟 폭주 · 완전 화면 반전!!",
                770,
                77);
            yield return new WaitForSeconds(0.68f);
            Assert.IsTrue(manager.Juice.IsScreenFlipped, "잭팟 연출 중 1인칭 카메라가 실제로 180° 뒤집혀야 한다");
            Assert.Greater(manager.Juice.ActiveBloomIntensity, 3.0f, "잭팟 연출 중 블룸 폭주");
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-juice-jackpot.png");

            hud.Close();
            yield return null;
            Assert.AreEqual(0f, manager.Juice.VolumeWeight, 0.001f, "자리 이탈 후 포스트프로세싱 즉시 복구");
            Assert.AreEqual(0f, manager.Juice.CurrentRollDegrees, 0.001f, "자리 이탈 후 카메라 롤 즉시 복구");
            Assert.AreEqual(originalFov, playerCam.fieldOfView, 0.05f, "자리 이탈 후 카메라 FOV 즉시 복구");

            // 2) 3D 블랙잭 테이블 착석 시점 — 베팅 단계(에메랄드 벨벳 펠트 + 3D 칩 랙 + World-Space 배지).
            CasinoBlackjackTable table = manager.BlackjackTables[0];
            MovePlayerNear(player, table.transform.position + table.transform.forward * 1.6f);
            table.RequestInteract();
            yield return new WaitForSeconds(0.45f);
            manager.RequestBjSetBet(35);
            yield return null;
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-inworld-bj-betting.png");

            // 3) 3D 블랙잭 테이블 착석 시점 — 초기 카드 배분 뷰 → 배분 완료 플레이 중.
            manager.RequestBjDeal();
            yield return new WaitForSeconds(0.45f);
            Assert.IsTrue(hud.IsBlackjackDealingViewVisible, "배분 진행 중 카드 배분 뷰가 렌더돼야 한다");
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-inworld-bj-dealing.png");
            yield return WaitUntil(() => table.Phase != BlackjackPhase.Dealing, "초기 카드 배분 완료 대기", 8f);
            yield return new WaitForSeconds(0.25f);
            CaptureFrame(playerCam, overlayCanvas, 1920, 1080, dumpDir, "casino-inworld-bj-play.png");

            hud.Close();
            yield return null;

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 슬롯머신과_블랙잭_착석_중_밀치기나_배트를_맞으면_자리에서_강제_이탈하며_날아간다()
        {
            yield return StartLocalHostInLobby();

            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            ILocalPlayerContext localCtx = Services.Get<ILocalPlayerContext>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null && localCtx.Input != null,
                "카지노 매니저·HUD·입력 대기");

            Assert.IsTrue(shop.TrySetBalanceForDebug(150));

            NetworkObject victim = LocalPlayer();
            Assert.IsNotNull(victim);
            PlayerMotor victimMotor = victim.GetComponent<PlayerMotor>();
            PlayerLook victimLook = victim.GetComponent<PlayerLook>();

            // 가해자 플레이어 스폰(단일 호스트 테스트용).
            GameObject playerPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
            GameObject attackerGo = Object.Instantiate(playerPrefab, Vector3.zero, Quaternion.identity);
            NetworkObject attacker = attackerGo.GetComponent<NetworkObject>();
            LogAssert.ignoreFailingMessages = true;
            attacker.Spawn(destroyWithScene: true);
            LogAssert.ignoreFailingMessages = false;
            yield return null;
            yield return null;

            PlayerShoveController attackerShove = attacker.GetComponent<PlayerShoveController>();
            Camera attackerCam = attacker.GetComponentInChildren<Camera>(true);
            Assert.IsNotNull(attackerShove);
            Assert.IsNotNull(attackerCam);

            // 1) 슬롯머신 착석·스핀 도중 등 뒤(기기 정면 방향)에서 맨손 밀치기 → 자리 강제 이탈 + 기기 바깥으로 튕겨남 + 미정산 배당 유지.
            CasinoSlotMachine slot = manager.SlotMachines[0];
            MovePlayerNear(victim, slot.transform.position + slot.transform.forward * 1.4f);
            slot.RequestInteract();
            yield return null;
            Assert.IsTrue(manager.IsSeatedInWorld, "슬롯 착석 확인");
            Assert.IsTrue(hud.IsSlotOpen, "슬롯 HUD 열림 확인");
            Assert.IsTrue(victimMotor.MovementLocked);
            Assert.IsTrue(victimLook.LookLocked);

            int slotBet = manager.Settings.GetSlotBets(slot.Tier)[1];
            int balanceBeforeSpin = shop.Balance;
            manager.RequestSlotSpin(slotBet);
            yield return null;
            Assert.IsTrue(slot.IsSpinning, "스핀 시작 확인");
            Assert.AreEqual(balanceBeforeSpin - slotBet, shop.Balance);

            Vector3 slotSeatPos = victim.transform.position;
            Vector3 intoSlotDir = -slot.transform.forward;
            MovePlayerNear(attacker, slotSeatPos + slot.transform.forward * 1.15f);
            AimCameraAt(attackerCam, slotSeatPos + Vector3.up * 0.72f);
            Assert.IsTrue(attackerShove.TryFindTargetForTests(out ulong slotAimId, attackerShove.Settings.ShoveMaxDistance),
                "슬롯 스툴에 앉은 동료의 등 뒤 조준선도 대상에 맞아야 한다");
            Assert.AreEqual(victim.NetworkObjectId, slotAimId);

            Assert.IsTrue(attackerShove.ServerTryShove(victim.NetworkObjectId, intoSlotDir),
                "슬롯 착석 중인 동료 밀치기가 성공해야 한다");

            Assert.IsFalse(manager.IsSeatedInWorld, "밀쳐진 즉시 슬롯 착석이 풀려야 한다");
            Assert.IsNull(manager.ActiveSlot, "활성 슬롯 참조가 비워져야 한다");
            Assert.IsFalse(hud.IsOpen, "카지노 HUD 가 즉시 닫혀야 한다");
            Assert.IsFalse(victimMotor.MovementLocked, "이동 잠금이 즉시 풀려야 한다");
            Assert.IsFalse(victimLook.LookLocked, "시점 잠금이 즉시 풀려야 한다");
            Assert.AreEqual(CasinoSlotMachine.NoOccupant, slot.OccupantClientId, "서버 슬롯 점유가 즉시 해제돼야 한다");
            Assert.IsFalse(localCtx.Input.IsGameplayInputLocked, "게임플레이 입력 잠금이 풀려야 한다");
            Assert.IsTrue(victimLook.HasActiveCameraPunch, "피해자 1인칭 카메라 펀치가 재생돼야 한다");
            Assert.IsTrue(victimMotor.HasActiveShoveRecoil, "피해자 3인칭 몸 반동이 재생돼야 한다");

            float slotFlightEnd = Time.time + 0.45f;
            while (Time.time < slotFlightEnd)
                yield return null;

            Vector3 slotDelta = victim.transform.position - slotSeatPos;
            float slotFlatDist = new Vector2(slotDelta.x, slotDelta.z).magnitude;
            Assert.Greater(slotFlatDist, 1.2f, $"슬롯 자리에서 충분히 튕겨 나가야 한다(이동={slotFlatDist:F2}m)");
            Assert.Greater(Vector3.Dot(new Vector3(slotDelta.x, 0f, slotDelta.z).normalized, slot.transform.forward), 0.2f,
                "기기 정면으로 때려도 기기에 박혀 멈추지 않고 바깥 통로 방향으로 튕겨 나와야 한다");

            // 도중에 튕겨 나갔더라도 이미 돌린 슬롯 배당은 공동 자금에 누락 없이 정산돼야 한다.
            yield return WaitUntil(() => manager.IsMachineReadyForSpin(slot), "강제 이탈 후 슬롯 배당 정산 대기", 10f);
            Assert.AreEqual(balanceBeforeSpin - slotBet + slot.LastOutcome.Payout, shop.Balance,
                "강제 이탈 뒤에도 진행 중이던 슬롯 배당은 정확히 정산돼야 한다");

            // 2) 블랙잭 테이블 진행 중(PlayerTurn/배분 완료) 야구 배트 강타 → 의자 뒤 조준 통과 + 테이블 위로 멀리 날아감 + 테이블 소프트락 없음.
            attackerShove.ServerGrantBat();
            yield return null;

            CasinoBlackjackTable table = manager.BlackjackTables[0];
            MovePlayerNear(victim, table.transform.position + table.transform.forward * 1.4f);
            table.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsBlackjackOpen, "블랙잭 HUD 열림 확인");
            Assert.AreEqual(0, table.FindSeatOf(manager.LocalClientId));

            manager.RequestBjSetBet(10);
            manager.RequestBjDeal();
            yield return WaitUntil(() => table.Phase != BlackjackPhase.Dealing, "블랙잭 초기 배분 대기", 8f);
            if (table.Phase == BlackjackPhase.Insurance)
            {
                manager.RequestBjInsurance(false);
                yield return null;
            }

            // 쿨다운 확보.
            float batReadyAt = Time.unscaledTime + attackerShove.Settings.BatShoveCooldown + 0.1f;
            while (Time.unscaledTime < batReadyAt)
                yield return null;

            Vector3 bjSeatPos = victim.transform.position;
            Vector3 behindChairOffset = (bjSeatPos - table.transform.position);
            behindChairOffset.y = 0f;
            Vector3 behindDir = behindChairOffset.normalized;
            Vector3 towardTableDir = -behindDir;

            MovePlayerNear(attacker, bjSeatPos + behindDir * 1.25f);
            AimCameraAt(attackerCam, bjSeatPos + Vector3.up * 0.72f);
            Assert.IsTrue(attackerShove.TryFindTargetForTests(out ulong bjAimId, attackerShove.Settings.BatShoveMaxDistance),
                "블랙잭 의자(높이 1m) 뒤에서 몸통을 조준해도 착석한 동료가 맞아야 한다");
            Assert.AreEqual(victim.NetworkObjectId, bjAimId);

            Assert.IsTrue(attackerShove.ServerTryShove(victim.NetworkObjectId, towardTableDir),
                "블랙잭 착석 중인 동료 야구 배트 강타가 성공해야 한다");

            Assert.IsFalse(manager.IsSeatedInWorld, "배트 강타 즉시 블랙잭 착석이 풀려야 한다");
            Assert.IsNull(manager.ActiveBlackjack);
            Assert.IsFalse(hud.IsOpen);
            Assert.IsFalse(victimMotor.MovementLocked);
            Assert.IsFalse(victimLook.LookLocked);
            Assert.AreEqual(-1, table.FindSeatOf(manager.LocalClientId), "서버 블랙잭 좌석이 즉시 비워져야 한다");
            Assert.AreEqual(BlackjackPhase.Betting, table.Phase, "혼자 앉아 있던 테이블은 소프트락 없이 베팅 대기 상태로 복귀해야 한다");

            float batFlightEnd = Time.time + 0.45f;
            while (Time.time < batFlightEnd)
                yield return null;

            Vector3 bjDelta = victim.transform.position - bjSeatPos;
            float bjFlatDist = new Vector2(bjDelta.x, bjDelta.z).magnitude;
            Assert.Greater(bjFlatDist, 3.0f, $"야구 배트로 치면 의자·테이블을 넘어 멀리 날아가야 한다(이동={bjFlatDist:F2}m)");

            // 3) 카지노 미착석 상태의 일반 MovementLocked(굴착 등)는 여전히 넉백을 무시해야 한다.
            victimMotor.Teleport(new Vector3(0f, 0.05f, -3.5f), Quaternion.identity);
            Vector3 lockedStart = victim.transform.position;
            victimMotor.MovementLocked = true;
            try
            {
                victimMotor.ServerKnockback(new Vector3(14f, 4f, 0f));
                float lockCheckEnd = Time.time + 0.25f;
                while (Time.time < lockCheckEnd)
                    yield return null;

                Assert.IsTrue(victimMotor.MovementLocked, "비카지노 이동 잠금은 넉백으로 풀리지 않는다");
                Assert.Less(Vector3.Distance(lockedStart, victim.transform.position), 0.05f,
                    "비카지노 MovementLocked 상태에서는 넉백 이동이 무시돼야 한다");
            }
            finally
            {
                victimMotor.MovementLocked = false;
            }

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        private static void AimCameraAt(Camera cam, Vector3 worldTarget)
        {
            Vector3 dir = worldTarget - cam.transform.position;
            if (dir.sqrMagnitude > 1e-6f)
                cam.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        private static void CaptureFrame(Camera cam, Canvas overlay, int width, int height, string dir, string fileName)
        {
            RenderMode prevMode = RenderMode.ScreenSpaceOverlay;
            Camera prevCam = null;
            float prevDist = 100f;
            if (overlay != null)
            {
                prevMode = overlay.renderMode;
                prevCam = overlay.worldCamera;
                prevDist = overlay.planeDistance;
                overlay.renderMode = RenderMode.ScreenSpaceCamera;
                overlay.worldCamera = cam;
                overlay.planeDistance = 0.18f;
                Canvas.ForceUpdateCanvases();
            }

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    tex.Apply();
                    Color32[] pixels = tex.GetPixels32();
                    int nonDark = 0;
                    for (int i = 0; i < pixels.Length; i += 37)
                    {
                        if (pixels[i].r > 20 || pixels[i].g > 20 || pixels[i].b > 20)
                            nonDark++;
                    }
                    Assert.Greater(nonDark, 50, $"{fileName} 렌더 결과가 비어 있습니다");

                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllBytes(Path.Combine(dir, fileName), tex.EncodeToPNG());
                    }
                }
                finally
                {
                    Object.Destroy(tex);
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = null;
                Object.Destroy(rt);
                if (overlay != null)
                {
                    overlay.renderMode = prevMode;
                    overlay.worldCamera = prevCam;
                    overlay.planeDistance = prevDist;
                    Canvas.ForceUpdateCanvases();
                }
            }
        }

        private IEnumerator StartLocalHostInLobby()
        {
            ISceneFlow flow = Services.Get<ISceneFlow>();
            IStageSessionFlow stages = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");

            connection.SetTransportMode(TransportMode.Local);
            connection.StartHostInGameScene(SceneId.InGameLobby);
            yield return WaitUntil(() =>
                flow.Current == SceneId.InGameLobby
                && !flow.IsLoading
                && LocalPlayer() != null
                && LocalPlayer().gameObject.scene.name == "InGameLobby",
                "InGameLobby 호스트 세션 진입 실패", 60f);
            for (int i = 0; i < 4; i++)
                yield return null;
        }

        private static void MovePlayerNear(NetworkObject player, Vector3 worldPos)
        {
            worldPos.y = 0.05f;
            if (player.TryGetComponent(out PlayerMotor motor))
                motor.Teleport(worldPos, Quaternion.identity);
            else
                player.transform.position = worldPos;
            Physics.SyncTransforms();
        }

        private static NetworkObject LocalPlayer()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.LocalClient == null)
                return null;
            return nm.LocalClient.PlayerObject;
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, string reason, float timeoutSeconds = 30f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!predicate())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"시간 초과 ({timeoutSeconds:0.#}s): {reason}");
                yield return null;
            }
        }

        private void CollectException(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception)
                _exceptions.Add($"{condition}\n{stackTrace}");
        }
    }
}
