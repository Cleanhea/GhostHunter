using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Cleaning;
using GhostHunter.Gameplay.FurnitureDriver;
using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.UI;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 실제 씬(Bootstrap → Title → Tutorial → 정산 → 인게임 로비 ⇄ Stage1)으로 세션 유지 흐름(ADR-0018·0019)을 끝까지 돌린다.
    /// Build Settings·SceneNameSO 에 두 씬이 등록되어 있어야 한다.
    ///
    /// <para>Steam 이 없는 환경이라 Steam·음성 초기화 로그가 나온다 — 로그 실패는 끄고 예외만 모아 단언한다.</para>
    /// </summary>
    public sealed class InGameLobbyFlowTests
    {
        // 개발자 에디터가 7777 을 쥐고 있을 수 있다(플레이 중 재컴파일로 소켓이 샌 경우).
        private const ushort TestPort = 17795;
        private const float SceneTimeoutSeconds = 120f;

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

            Scene cleanup = SceneManager.CreateScene($"{nameof(InGameLobbyFlowTests)}Cleanup");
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

        [UnityTest, Timeout(400000)]
        public IEnumerator 정산을_중복_수신해도_이력과_기본_보상과_실패_상태를_중복_변경하지_않는다()
        {
            ISceneFlow flow = Services.Get<ISceneFlow>();
            IStageSessionFlow stages = Services.Get<IStageSessionFlow>();
            yield return StartLocalHostInLobby(flow, stages);
            // ADR-0018/SF-FIX-1에 남아 있는 기존 NGO 첫 로비 언로드 오류를 별도로 확인한다.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(
                "Failed to remove InGameLobby scene handles"));
            Assert.IsTrue(stages.StartStage());
            yield return WaitForPlayerIn(flow, stages, SceneId.Tutorial);
            IStageShopService shop = Services.Get<IStageShopService>();
            int balance = shop.Balance;
            int count = flow.SettlementHistory.Count;
            var record = new StageSettlementRecord(1, 2, 50, 1, 0, 0, false);
            flow.RecordStageSettlement(record);
            flow.RecordStageSettlement(new StageSettlementRecord(2, 2, 100, 0, 0, 2, true));
            Assert.AreEqual(count + 1, flow.SettlementHistory.Count);
            Assert.AreEqual(balance + StageShopRules.StageReward, shop.Balance);
            Assert.AreEqual(1, flow.SettlementHistory[count].DeliveredFurniture);
            Assert.AreEqual(0, flow.StageFailureDeadCount);
            CollectionAssert.IsEmpty(_exceptions);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator NGO_로드_중_세션이_끝나도_전환_잠금이_풀리고_타이틀로_복귀한다()
        {
            ISceneFlow flow = Services.Get<ISceneFlow>();
            IStageSessionFlow stages = Services.Get<IStageSessionFlow>();
            yield return StartLocalHostInLobby(flow, stages);
            flow.Load(SceneId.Result);
            Assert.IsTrue(flow.IsLoading);
            NetworkManager.Singleton.Shutdown();
            yield return WaitUntil(() => !flow.IsLoading, "세션 종료 뒤 씬 전환 잠금이 풀리지 않았다");
            flow.Load(SceneId.Title);
            yield return WaitUntil(() => flow.Current == SceneId.Title && !flow.IsLoading,
                "세션 종료 뒤 타이틀로 복귀하지 못했다");
            CollectionAssert.IsEmpty(_exceptions);
        }

        private IEnumerator StartLocalHostInLobby(ISceneFlow flow, IStageSessionFlow stages)
        {
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");
            IConnectionService connection = Services.Get<IConnectionService>();
            connection.SetTransportMode(TransportMode.Local);
            connection.StartHostInGameScene(SceneId.InGameLobby);
            yield return WaitForPlayerIn(flow, stages, SceneId.InGameLobby);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator 인게임_로비에서_세션을_열고_스테이지를_오가며_플레이어를_다시_스폰한다()
        {
            LogAssert.ignoreFailingMessages = true;
            ISceneFlow sceneFlow = Services.Get<ISceneFlow>();
            IStageSessionFlow stageFlow = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            Assert.IsFalse(Services.Get<IStageShopService>().TrySetBalanceForDebug(100),
                "세션을 열기 전 로컬 잔액 변경을 거절한다");
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");

            connection.SetTransportMode(TransportMode.Local);
            connection.StartHostInGameScene(SceneId.InGameLobby);
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            NetworkObject lobbyPlayer = LocalPlayer();
            Assert.AreEqual("InGameLobby", lobbyPlayer.gameObject.scene.name, "세션은 인게임 로비에서 열린다");
            for (int i = 0; i < 10; i++)
                yield return null;
            Vector3 lobbyPosition = lobbyPlayer.transform.position;
            // 카지노 홀 20×14m(stage-system.md §1.1.1) 벽 안쪽.
            Assert.That(Mathf.Abs(lobbyPosition.x) < 9.5f && Mathf.Abs(lobbyPosition.z) < 6.5f,
                $"인게임 로비 방 안의 스폰 지점에 서야 한다 — {lobbyPosition}");
            Assert.IsTrue(stageFlow.CanControl, "호스트는 스테이지를 출발시킬 수 있다");
            ulong lobbyPlayerId = lobbyPlayer.NetworkObjectId;

            // 로컬 세션(Steam 방 아님)에서도 상점을 쓴다(2026-09-30) — 시작 $25, 호스트가 산다.
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable, "로컬 세션에서 상점이 열리지 않았다");
            Assert.IsTrue(shop.CanManage, "로컬 호스트는 상점을 쓴다");
            Assert.AreEqual(StageShopRules.StartingBalance, shop.Balance, "시작 자금");
            ulong me = shop.LocalMemberKey;
            Assert.IsFalse(shop.GetMemberGear(me).HasLighter, "라이터는 선반에서 꺼내야 생긴다");
            Assert.IsTrue(shop.TryPurchase(ShopItem.IronLighter), "철제 라이터 구매");
            Assert.AreEqual(StageShopRules.StartingBalance - StageShopRules.PriceOf(ShopItem.IronLighter), shop.Balance);
            Assert.AreEqual(1, shop.Shelf.CountOf(ShopItem.IronLighter), "산 라이터는 드릴카 선반에 쌓인다");
            Assert.IsFalse(shop.GetMemberGear(me).HasLighter, "사기만 해서는 누구의 장비도 아니다");
            Assert.IsFalse(shop.TryPurchase(ShopItem.IronDriver), "잔액이 모자라면 못 산다");

            int balanceBeforeTuning = shop.Balance;
            Assert.IsFalse(shop.TrySetBalanceForDebug(-1), "음수 잔액은 거절한다");
            Assert.AreEqual(balanceBeforeTuning, shop.Balance);
            Assert.IsTrue(shop.TrySetBalanceForDebug(100), "호스트가 현재 돈을 튜닝한다");
            Assert.AreEqual(100, shop.Balance);
            Assert.AreEqual(1, shop.Shelf.CountOf(ShopItem.IronLighter), "잔액 튜닝으로 선반 재고가 바뀌면 안 된다");
            Assert.IsTrue(shop.TryPurchase(ShopItem.CandleSet), "튜닝한 잔액으로 실제 상점 구매가 가능하다");
            Assert.AreEqual(100 - StageShopRules.PriceOf(ShopItem.CandleSet), shop.Balance);
            Assert.AreEqual(new ShelfStock(0, 1, 1), shop.Shelf);
            Assert.IsTrue(shop.TrySetBalanceForDebug(int.MaxValue));
            shop.ServerGrantStageReward();
            Assert.AreEqual(int.MaxValue, shop.Balance, "최대 정수 잔액의 보상이 음수로 오버플로하면 안 된다");
            Assert.IsTrue(shop.TrySetBalanceForDebug(balanceBeforeTuning));
            Assert.AreEqual(new ShelfStock(0, 1, 1), shop.Shelf, "잔액 튜닝은 선반 재고를 보존한다");

            Assert.IsTrue(stageFlow.StartStage());
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Tutorial);
            NetworkObject stagePlayer = LocalPlayer();
            Assert.AreNotEqual(lobbyPlayerId, stagePlayer.NetworkObjectId, "스테이지 씬에서 플레이어를 새로 스폰한다");
            Assert.AreEqual("Tutorial", stagePlayer.gameObject.scene.name, "첫 출발은 Tutorial 을 올린다");
            AssertTutorialContents(stagePlayer);

            // 드릴카 선반(2026-11-09) — 산 아이템이 쌓여 있고, 선반에서 E(서버 RPC)로 꺼낸 사람이 갖는다.
            var lighter = stagePlayer.GetComponent<GhostHunter.Gameplay.Player.PlayerLighter>();
            Assert.IsFalse(lighter.IsOwned, "선반에서 꺼내기 전에는 라이터가 없다");
            yield return WaitUntil(() => ShelfItemCount() == 2, "산 아이템 2개가 드릴카 선반에 쌓이지 않았다");
            AssertShelfItemsCenteredOnShelf();
            yield return TakeFromShelf(stagePlayer, ShopItem.IronLighter);
            yield return WaitUntil(() => lighter.IsOwned, "선반에서 꺼낸 라이터가 지금 판에 오지 않았다");
            Assert.IsTrue(shop.GetMemberGear(me).HasLighter, "꺼낸 라이터는 판 사이에도 유지된다");
            Assert.AreEqual(new ShelfStock(0, 0, 1), shop.Shelf);
            yield return TakeFromShelf(stagePlayer, ShopItem.CandleSet);
            Assert.AreEqual(StageShopRules.CandlesPerSet, shop.GetMemberGear(me).Candles, "촛대 세트를 꺼내면 촛불 5개");
            Assert.AreEqual(default(ShelfStock), shop.Shelf);
            yield return WaitUntil(() => ShelfItemCount() == 0, "꺼낸 아이템이 선반에 남았다");
            yield return TakeFromShelf(stagePlayer, ShopItem.CandleSet);
            Assert.AreEqual(StageShopRules.CandlesPerSet, shop.GetMemberGear(me).Candles, "빈 선반에서는 꺼내지 못한다");
            Assert.IsTrue(connection.IsRunning, "스테이지로 넘어가도 세션은 유지된다");
            Assert.IsFalse(SceneManager.GetSceneByName("InGameLobby").isLoaded, "인게임 로비는 내려간다");

            // 정상 종료처럼 정산(Result)으로 간다 — 플레이어는 정산 화면으로 옮겨진다(전원 음성).
            int balanceBeforeSettlement = shop.Balance;
            sceneFlow.RecordStageSettlement(new StageSettlementRecord(0, 0, 0, 1, 0, 0, false));
            Assert.AreEqual(balanceBeforeSettlement + StageShopRules.StageReward, shop.Balance, "한 판 보상 $50");
            Vector3 settlementPosition = stagePlayer.transform.position;
            sceneFlow.Load(SceneId.Result);
            yield return WaitUntil(() => sceneFlow.Current == SceneId.Result && !sceneFlow.IsLoading,
                "정산 화면으로 가지 못했다");
            Assert.IsTrue(connection.IsRunning, "정산 화면에서도 세션은 유지된다");
            Assert.That(Vector3.Distance(settlementPosition, stagePlayer.transform.position), Is.LessThan(0.01f),
                "정산 로딩 중에도 플레이어가 이동·낙하하지 않는다");
            Assert.AreEqual(stagePlayer.NetworkObjectId, LocalPlayer().NetworkObjectId,
                "정산 음성에 쓰는 플레이어는 유지한다");
            yield return AssertResultPlayersStayStill();

            Assert.IsTrue(stageFlow.ReturnToInGameLobby(), "정산 뒤 — 인게임 로비로 돌아간다");
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            NetworkObject returnedPlayer = LocalPlayer();
            Assert.AreNotEqual(stagePlayer.NetworkObjectId, returnedPlayer.NetworkObjectId);
            Assert.AreEqual("InGameLobby", returnedPlayer.gameObject.scene.name);
            Assert.IsTrue(connection.IsRunning, "인게임 로비로 돌아와도 세션은 유지된다");
            Assert.IsFalse(SceneManager.GetSceneByName("Result").isLoaded, "정산 씬은 내려간다");
            Vector3 airborne = returnedPlayer.transform.position + Vector3.up;
            returnedPlayer.GetComponent<GhostHunter.Gameplay.Player.PlayerMotor>()
                .Teleport(airborne, returnedPlayer.transform.rotation);
            yield return new WaitForSeconds(0.5f);
            Assert.Less(returnedPlayer.transform.position.y, airborne.y - 0.1f,
                "인게임 로비 복귀 후 새 플레이어의 중력은 다시 동작해야 한다");

            // 두 번째 스테이지 — 인게임 로비 ⇄ 스테이지가 반복된다. 이번에는 ESC '스테이지 나가기' 경로로 돌아온다.
            Assert.IsTrue(stageFlow.StartStage(), "다음 스테이지 출발");
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Stage1);
            AssertStage1Contents(LocalPlayer());
            yield return AssertStage1GhostAndCleaning(LocalPlayer().gameObject.scene);
            Assert.IsTrue(stageFlow.ReturnToInGameLobby(), "스테이지 나가기 — 인게임 로비로 돌아간다");
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            Assert.IsFalse(SceneManager.GetSceneByName("Stage1").isLoaded, "스테이지 씬은 내려간다");
            Assert.IsTrue(connection.IsRunning);

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator 상점_목록_순회_중_구매와_수리가_성공해도_예외가_없다()
        {
            ISceneFlow sceneFlow = Services.Get<ISceneFlow>();
            IStageSessionFlow stageFlow = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");
            connection.SetTransportMode(TransportMode.Local);
            connection.StartHostInGameScene(SceneId.InGameLobby);
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);

            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable, "로컬 세션에서 상점이 열리지 않았다");
            Assert.IsTrue(shop.TrySetBalanceForDebug(100));
            InGameLobbyPanel panel = Object.FindFirstObjectByType<InGameLobbyPanel>();
            Assert.IsNotNull(panel);
            MethodInfo capture = typeof(InGameLobbyPanel).GetMethod("CaptureShopMembers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(capture);
            var members = (IReadOnlyList<ShopMember>)capture.Invoke(panel, null);
            Assert.AreEqual(1, members.Count, "로컬 호스트 한 명의 참가자 목록");

            int visited = 0;
            foreach (ShopMember member in members)
            {
                Assert.AreEqual(shop.LocalMemberKey, member.Key);
                Assert.IsTrue(shop.TryPurchase(ShopItem.IronDriver));
                Assert.IsTrue(shop.TryPurchase(ShopItem.IronLighter));
                Assert.IsTrue(shop.TryTakeShelfItem(member.Key, ShopItem.IronDriver));
                Assert.IsTrue(shop.TryTakeShelfItem(member.Key, ShopItem.IronLighter));
                Assert.IsTrue(shop.TrySaveDriverDurability(member.Key, 90));
                Assert.IsTrue(shop.TryRepairDriver(member.Key));
                Assert.AreEqual(1, shop.GetMembers().Count, "서비스 목록을 다시 조회해도 UI 순회는 유지된다");
                visited++;
            }

            Assert.AreEqual(1, visited, "목록 끝까지 순회해야 한다");
            Assert.AreEqual(50, shop.Balance, "구매·수리 비용이 각각 한 번 차감된다");
            Assert.AreEqual(100, shop.GetMemberGear(shop.LocalMemberKey).DriverDurability);
            Assert.IsTrue(shop.GetMemberGear(shop.LocalMemberKey).HasLighter);
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest]
        public IEnumerator 로컬_상점의_거절은_보유품과_변경_알림을_보존한다()
        {
            ISceneFlow sceneFlow = Services.Get<ISceneFlow>();
            IStageSessionFlow stageFlow = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");
            connection.SetTransportMode(TransportMode.Local);
            connection.StartHostInGameScene(SceneId.InGameLobby);
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable, "로컬 세션에서 상점이 열리지 않았다");
            Assert.IsTrue(shop.TrySetBalanceForDebug(100));
            ulong me = shop.LocalMemberKey;
            int changes = 0;
            Action changed = () => changes++;
            shop.Changed += changed;
            try
            {
                Assert.IsFalse(shop.TryPurchase(ShopItem.None));
                Assert.IsFalse(shop.TryPurchase((ShopItem)999));
                Assert.IsFalse(shop.TryRepairDriver(me), "드라이버가 없으면 수리 거절");
                Assert.IsFalse(shop.TryTakeShelfItem(me, ShopItem.IronLighter), "빈 선반에서는 꺼내지 못한다");
                Assert.IsFalse(shop.TryConsumeCandle(me), "촛불이 없으면 쓰지 못한다");
                Assert.AreEqual(100, shop.Balance);
                Assert.AreEqual(default(ShelfStock), shop.Shelf);
                Assert.AreEqual(MemberGear.Starting, shop.GetMemberGear(me));
                Assert.AreEqual(0, changes, "거절된 거래는 변경 알림을 내지 않는다");

                Assert.IsTrue(shop.TrySaveDriverDurability(me, 73), "드라이버가 없으면 적을 내구도가 없다 — 바꾸지 않고 성공");
                Assert.AreEqual(0, changes, "드라이버 없이 내구도를 적어도 변경 알림을 내지 않는다");
                Assert.IsTrue(shop.TryPurchase(ShopItem.IronLighter));
                Assert.IsTrue(shop.TryPurchase(ShopItem.IronDriver));
                Assert.IsTrue(shop.TryPurchase(ShopItem.CandleSet));
                Assert.IsTrue(shop.TryPurchase(ShopItem.CandleSet));
                Assert.AreEqual(5, shop.Balance);
                Assert.AreEqual(new ShelfStock(1, 1, 2), shop.Shelf);
                Assert.AreEqual(MemberGear.Starting, shop.GetMemberGear(me),
                    "사기만 해서는 장비가 바뀌지 않는다 — 시작은 맨손(드라이버 없음)");

                Assert.IsFalse(shop.TryTakeShelfItem(ulong.MaxValue, ShopItem.IronLighter), "참가자가 아니면 꺼내지 못한다");
                Assert.IsTrue(shop.TryTakeShelfItem(me, ShopItem.IronLighter));
                Assert.IsFalse(shop.GetMemberGear(me).HasDriver, "라이터를 꺼내도 드라이버는 생기지 않는다");
                Assert.IsTrue(shop.TryTakeShelfItem(me, ShopItem.IronDriver));
                Assert.AreEqual(new MemberGear(DriverTier.Iron, 100, true), shop.GetMemberGear(me),
                    "드라이버 교체는 기존 라이터를 보존");
                Assert.IsTrue(shop.TrySaveDriverDurability(me, 99));
                Assert.IsTrue(shop.TryRepairDriver(me));
                Assert.IsTrue(shop.TryTakeShelfItem(me, ShopItem.CandleSet));
                Assert.IsTrue(shop.TryConsumeCandle(me));
                Assert.AreEqual(4, shop.Balance);
                Assert.AreEqual(new ShelfStock(0, 0, 1), shop.Shelf);
                Assert.AreEqual(new MemberGear(DriverTier.Iron, 100, true, 4), shop.GetMemberGear(me));

                int beforeRejected = changes;
                Assert.IsFalse(shop.TryPurchase(ShopItem.CandleSet), "잔액 부족");
                Assert.IsFalse(shop.TryTakeShelfItem(me, ShopItem.IronDriver), "선반에 없는 품목");
                Assert.AreEqual(4, shop.Balance);
                Assert.AreEqual(new ShelfStock(0, 0, 1), shop.Shelf);
                Assert.AreEqual(new MemberGear(DriverTier.Iron, 100, true, 4), shop.GetMemberGear(me));
                Assert.AreEqual(beforeRejected, changes);
            }
            finally
            {
                shop.Changed -= changed;
            }
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator 첫_출발은_Tutorial이고_종료_후_Stage1로_진행한다()
        {
            yield return VerifyTutorialEnd(false);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Tutorial에서_전멸해도_정산_후_Stage1로_진행한다()
        {
            yield return VerifyTutorialEnd(true);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Stage1은_정산_없이_재시도하고_정상_종료하면_Stage2로_진행한다()
        {
            yield return VerifyStage2Progression(false);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Stage1에서_전멸해도_정산_뒤_Stage2의_서비스와_플레이어를_올린다()
        {
            yield return VerifyStage2Progression(true);
        }

        private IEnumerator VerifyStage2Progression(bool teamWiped)
        {
            yield return VerifyTutorialEnd(teamWiped);
            ISceneFlow flow = Services.Get<ISceneFlow>();
            IStageSessionFlow stages = Services.Get<IStageSessionFlow>();
            if (!teamWiped)
            {
                Assert.IsTrue(stages.ReturnToInGameLobby());
                yield return WaitForPlayerIn(flow, stages, SceneId.InGameLobby);
                Assert.IsTrue(stages.StartStage());
                yield return WaitForPlayerIn(flow, stages, SceneId.Stage1);
            }
            yield return WaitUntil(() => Services.Get<ICleaningService>().DirtyCount > 0, "Stage1 초기화 대기");
            ulong oldPlayerId = LocalPlayer().NetworkObjectId;
            if (teamWiped)
                Assert.IsTrue(LocalPlayer().GetComponent<SanityNetworkState>().ServerMarkDead());
            else
                yield return EndStageThroughTerminal();
            yield return WaitUntil(() => flow.Current == SceneId.Result && !flow.IsLoading, "Stage1 정산");
            yield return ClickResultReturn();
            yield return WaitForPlayerIn(flow, stages, SceneId.InGameLobby);
            Assert.IsTrue(stages.StartStage());
            yield return WaitForPlayerIn(flow, stages, SceneId.Stage2);
            Assert.AreNotEqual(oldPlayerId, LocalPlayer().NetworkObjectId);
            Assert.IsFalse(SceneManager.GetSceneByName("Stage1").isLoaded);
            Assert.IsNotNull(FindRoot(LocalPlayer().gameObject.scene, "Stage2Navigation"));
            Assert.IsTrue(LocalPlayer().GetComponent<SanityNetworkState>().HasSanity);
            Assert.IsNotNull(Object.FindFirstObjectByType<StageExitInteractable>());
            Assert.IsNotNull(Object.FindFirstObjectByType<BatteryPack>());
            Assert.IsTrue(DrillCarSafeZone.Contains(LocalPlayer().transform.position), "Stage2 드릴카 내부 스폰");
            ICleaningService cleaning = Services.Get<ICleaningService>();
            yield return WaitUntil(() => cleaning.DirtyCount > 0, "Stage2 청소 배치");
            var furniture = Object.FindFirstObjectByType<GhostHunter.Gameplay.Map.FurnitureSpawnController>();
            yield return WaitUntil(() => furniture.IsReady, "Stage2 가구 배치");
            Assert.AreEqual(18, Array.FindAll(furniture.Items, item => item.IsPresent).Length);
            Assert.AreEqual(18, cleaning.TaskProgress.TotalFurniture, "원본 이동 가구 전부를 반출 목표로 집계한다");
            foreach (var item in furniture.Items)
            {
                var grab = item.GetComponent<GhostHunter.Gameplay.Furniture.FurnitureGrabTarget>();
                Assert.IsTrue(grab.CanBite, item.name);
                Assert.IsTrue(grab.ServerEnterMouth(NetworkManager.Singleton.LocalClientId), item.name);
                Assert.AreEqual(GhostHunter.Gameplay.Furniture.FurnitureState.InMouth, grab.State);
                grab.ServerResetForPool();
                Assert.AreEqual(GhostHunter.Gameplay.Furniture.FurnitureState.Idle, grab.State);
            }
            yield return WalkStage2Passages();
            var target = Array.Find(furniture.Items, item => item.IsWorkTarget);
            var delivery = GhostHunter.Gameplay.Map.FurnitureDeliveryZone.Current;
            Vector3 deliveryPosition = delivery.transform.position;
            deliveryPosition.y = 0.03f;
            Assert.IsTrue(target.ServerPlace(new Pose(deliveryPosition, Quaternion.identity), true));
            target.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
            yield return WaitUntil(() => target.IsDelivered, "Stage2 실제 반출 구역에서 포장 완료");
            Assert.AreEqual(1, cleaning.TaskProgress.DeliveredFurniture);
            var spawner = Object.FindFirstObjectByType<GhostPrototypeSpawner>();
            yield return WaitUntil(() => spawner.ActiveGhost != null, "Stage2 귀신 스폰");
            Assert.IsTrue(NavMesh.SamplePosition(spawner.ActiveGhost.transform.position, out NavMeshHit ghostOnMesh, 1f, NavMesh.AllAreas));
            // 2층 바닥은 귀신 NavMesh에 들어가 계단으로 이어지고, 지붕은 걸어 다니는 곳이 아니다(2026-11-16).
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(-4.4f, 2.85f, 4.2f), out NavMeshHit upperFloor, 0.6f, NavMesh.AllAreas), "2층 NavMesh");
            Assert.AreEqual(2.8f, upperFloor.position.y, 0.15f);
            var upperPath = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(ghostOnMesh.position, upperFloor.position, NavMesh.AllAreas, upperPath));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, upperPath.status, "귀신이 계단으로 2층에 간다");
            Assert.IsFalse(NavMesh.SamplePosition(new Vector3(-12f, 2.85f, 15f), out _, 0.3f, NavMesh.AllAreas), "1층 지붕은 NavMesh가 아니다");
            var ritual = Object.FindFirstObjectByType<GhostHunter.Gameplay.Revival.RevivalRitual>();
            yield return WaitUntil(() => ritual.IsPlaced, "Stage2 부활 의식 배치");
            Assert.AreEqual("Stage2RitualRoom", ritual.RoomName);
            if (!teamWiped)
            {
                yield return EndStageThroughTerminal();
                yield return WaitUntil(() => flow.Current == SceneId.Result && !flow.IsLoading, "Stage2 종료 단말기 정산");
                Assert.AreEqual(1, flow.SettlementHistory[flow.SettlementHistory.Count - 1].DeliveredFurniture);
                Assert.AreEqual(18, flow.SettlementHistory[flow.SettlementHistory.Count - 1].TargetFurniture);
                yield return ClickResultReturn();
            }
            else
                Assert.IsTrue(stages.ReturnToInGameLobby());
            yield return WaitForPlayerIn(flow, stages, SceneId.InGameLobby);
            Assert.IsTrue(stages.StartStage());
            yield return WaitForPlayerIn(flow, stages, SceneId.Stage2);
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        private static IEnumerator WalkStage2Passages()
        {
            NetworkObject player = LocalPlayer();
            player.GetComponent<SanityNetworkState>().ServerGrantProtection(SceneTimeoutSeconds);
            var motor = player.GetComponent<GhostHunter.Gameplay.Player.PlayerMotor>();
            motor.enabled = false;
            CharacterController body = player.GetComponent<CharacterController>();
            var entrance = Array.Find(Object.FindObjectsByType<GhostHunter.Gameplay.Interaction.DoorInteractable>(
                FindObjectsSortMode.None), door => door.name == "Stage2EntranceDoor");
            Assert.IsNotNull(entrance);
            entrance.ServerForceOpen();
            for (int i = 0; i < 30; i++) yield return null;
            Vector3[][] routes =
            {
                new[] { new Vector3(1.4f, 0.03f, 12f), new Vector3(-1f, 0.03f, 12f) },
                new[] { new Vector3(-5.2f, 0.03f, 2.7f), new Vector3(-6.7f, 0.03f, 2.7f) },
                // 2026-11-16 원본 여닫이문을 상호작용 문으로 바꿨다 — 열린 상태로 시작하는 문틀을 지나간다.
                new[] { new Vector3(-3.9f, 0.03f, 0.69f), new Vector3(-2.6f, 0.03f, 0.69f) },      // 1층 방
                new[] { new Vector3(-0.69f, 0.03f, 15.3f), new Vector3(-0.69f, 0.03f, 16.8f) },     // 1층 화장실
                new[] { new Vector3(-14.19f, 0.03f, 9.6f), new Vector3(-14.19f, 0.03f, 7.6f) },     // 안방
                new[] { new Vector3(-14.47f, 0.03f, 3.8f), new Vector3(-14.47f, 0.03f, 2.2f) },     // 안방 욕실
                new[] { new Vector3(-15.15f, 0.03f, 10.4f), new Vector3(-15.15f, 0.03f, 12.0f) },   // 의식 방(식당) 남쪽 문
                // 계단으로 2층에 오르고, 2층에서 리프트 입구까지 간다.
                new[] { new Vector3(-7.35f, 0.03f, 9.3f), new Vector3(-7.35f, 0f, 2.6f) },
                new[] { new Vector3(-2f, 2.83f, 1f), new Vector3(0.02f, 0f, 1f) },
                // 드레스룸: 원본 배치의 침실 옷장 2개가 미닫이문 앞을 막는다(stage2.md '확인 필요') — 마지막에 둔다.
                new[] { new Vector3(-10.3f, 0.03f, 0.7f), new Vector3(-10.3f, 0.03f, -1f) },
            };
            foreach (Vector3[] route in routes)
            {
                motor.Teleport(route[0], Quaternion.identity);
                for (int step = 0; step < 200; step++)
                {
                    Vector3 delta = route[1] - player.transform.position;
                    delta.y = 0f;
                    if (delta.magnitude < 0.08f) break;
                    body.Move(delta.normalized * Mathf.Min(0.05f, delta.magnitude) + Vector3.down * 0.02f);
                    yield return null;
                }
                Vector3 remaining = route[1] - player.transform.position;
                remaining.y = 0f;
                Assert.Less(remaining.magnitude, 0.13f, "Stage2 출입 통로 막힘 " + player.transform.position);
                if (route[0].z > 9f && route[1].z < 3f)
                    Assert.Greater(player.transform.position.y, 2.75f, "계단으로 2층 바닥에 올라선다");
            }
            motor.enabled = true;
        }

        private IEnumerator VerifyTutorialEnd(bool teamWiped)
        {
            LogAssert.ignoreFailingMessages = true;
            ISceneFlow sceneFlow = Services.Get<ISceneFlow>();
            IStageSessionFlow stageFlow = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");
            connection.SetTransportMode(TransportMode.Local);
            connection.StartHost();
            // 세션은 인게임 로비(드릴카 상점)에서 열리고, 첫 출발이 Tutorial 이다.
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            Assert.IsTrue(stageFlow.StartStage());
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Tutorial);
            AssertTutorialContents(LocalPlayer());

            if (!teamWiped)
            {
                // 정산 없이 나가면 다음 출발에도 Tutorial 을 플레이한다.
                Assert.IsTrue(stageFlow.ReturnToInGameLobby());
                yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
                Assert.IsTrue(stageFlow.StartStage());
                yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Tutorial);
            }

            for (int i = 0; i < 10; i++)
                yield return null;
            if (teamWiped)
                Assert.IsTrue(LocalPlayer().GetComponent<SanityNetworkState>().ServerMarkDead());
            else
                yield return EndStageThroughTerminal();

            yield return WaitUntil(() => sceneFlow.Current == SceneId.Result && !sceneFlow.IsLoading,
                "Tutorial 이 정상 종료·전멸 후 정산 화면으로 가지 못했다");
            Assert.AreEqual(1, sceneFlow.SettlementHistory.Count);
            Assert.AreEqual(teamWiped, sceneFlow.SettlementHistory[0].TeamWiped);
            Assert.IsTrue(connection.IsRunning, "정산 화면에서도 세션이 유지돼야 한다");
            yield return AssertResultPlayersStayStill();
            yield return ClickResultReturn();
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            Assert.IsTrue(stageFlow.StartStage());
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Stage1);
            AssertStage1Contents(LocalPlayer());
            Assert.IsTrue(connection.IsRunning);
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        private static IEnumerator AssertResultPlayersStayStill()
        {
            var players = new List<NetworkObject>();
            var positions = new List<Vector3>();
            foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
            {
                Assert.IsNotNull(client.PlayerObject, "정산 중에도 플레이어를 보존한다");
                players.Add(client.PlayerObject);
                positions.Add(client.PlayerObject.transform.position);
            }

            // 바닥 없는 Result 에서 중력이 계속 돌면 몇 프레임 안에 위치가 변한다.
            float elapsed = 0f;
            while (elapsed < 0.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                for (int i = 0; i < players.Count; i++)
                {
                    Assert.IsTrue(players[i].IsSpawned);
                    Assert.That(Vector3.Distance(positions[i], players[i].transform.position), Is.LessThan(0.01f),
                        $"정산 중 플레이어가 이동·낙하했다 — {positions[i]} → {players[i].transform.position}");
                }
            }

            Scene result = SceneManager.GetSceneByName("Result");
            Camera resultCamera = null;
            foreach (GameObject root in result.GetRootGameObjects())
            {
                if (root.TryGetComponent(out Camera camera))
                    resultCamera = camera;
            }
            Assert.IsNotNull(resultCamera);
            Assert.IsTrue(resultCamera.enabled);
            Assert.AreEqual(CameraClearFlags.SolidColor, resultCamera.clearFlags);
            Assert.AreEqual(0, resultCamera.cullingMask, "정산 배경에 유지된 플레이어를 그리지 않는다");
        }

        private static IEnumerator EndStageThroughTerminal()
        {
            SceneId currentStage = Services.Get<ISceneFlow>().Current;
            StageExitInteractable terminal = Object.FindFirstObjectByType<StageExitInteractable>();
            DrillCarSafeZone zone = terminal.GetComponentInParent<DrillCarSafeZone>();
            Vector3 probe = terminal.transform.position - zone.transform.forward * 0.8f;
            Assert.IsTrue(Physics.Raycast(probe, Vector3.down, out RaycastHit floor, 4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "종료 단말기 앞 실내 바닥이 있어야 한다");

            NetworkObject player = LocalPlayer();
            CharacterController controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.position = floor.point + Vector3.up * 0.02f;
            controller.enabled = true;
            Physics.SyncTransforms();
            Assert.IsTrue(DrillCarSafeZone.Contains(player.transform.position),
                $"실내 바닥에 선 플레이어가 드릴카 안으로 판정돼야 한다 — 플레이어 {player.transform.position}, " +
                $"세이프 존 {zone.transform.position}, 크기 {zone.Size}");
            PlayerInteractor interactor = player.GetComponent<PlayerInteractor>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo confirmation = typeof(PlayerInteractor).GetField("_confirmStageExit", flags);
            typeof(PlayerInteractor).GetField("_currentStageExit", flags).SetValue(interactor, terminal);
            MethodInfo open = typeof(PlayerInteractor).GetMethod("OpenStageExitConfirmation", flags);
            InputSettings.BackgroundBehavior previousBackground = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode previousBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                open.Invoke(interactor, null);
                yield return null;
                Assert.IsTrue((bool)confirmation.GetValue(interactor));
                Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
                Vector2 cancel = new(Screen.width * 0.5f, Screen.height * 0.5f - 34f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero }.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = cancel });
                yield return null;
                Assert.IsTrue((bool)confirmation.GetValue(interactor), "버튼 밖에서 눌러 안에서 놓는 드래그는 클릭이 아니다");
                yield return Click(mouse, cancel);
                Assert.IsFalse((bool)confirmation.GetValue(interactor), "새 Input System 클릭으로 취소창이 닫혀야 한다");
                Assert.AreEqual(currentStage, Services.Get<ISceneFlow>().Current);

                typeof(PlayerInteractor).GetField("_currentStageExit", flags).SetValue(interactor, terminal);
                open.Invoke(interactor, null);
                yield return null;
                Vector2 confirm = new(Screen.width * 0.5f, Screen.height * 0.5f + 7f);
                yield return Click(mouse, confirm);
                Assert.IsFalse((bool)confirmation.GetValue(interactor), "새 Input System 클릭으로 종료 확인창이 닫혀야 한다");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.editorInputBehaviorInPlayMode = previousBehavior;
                InputSystem.settings.backgroundBehavior = previousBackground;
            }
        }

        private static IEnumerator Click(Mouse mouse, Vector2 position)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return null;
        }

        private static IEnumerator ClickResultReturn()
        {
            InputSettings.BackgroundBehavior previousBackground = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode previousBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                yield return null;
                yield return Click(mouse, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f - 110f));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.editorInputBehaviorInPlayMode = previousBehavior;
                InputSystem.settings.backgroundBehavior = previousBackground;
            }
        }


        [UnityTest, Timeout(400000)]
        public IEnumerator Tutorial의_배치와_청소_반출_퀘스트가_실제_세션에서_진행된다()
        {
            // 테스트 러너는 SetUp 이후 로그 범위를 초기화하므로 테스트 본문에서도 적용한다.
            LogAssert.ignoreFailingMessages = true;
            ISceneFlow sceneFlow = Services.Get<ISceneFlow>();
            IStageSessionFlow stageFlow = Services.Get<IStageSessionFlow>();
            IConnectionService connection = Services.Get<IConnectionService>();
            foreach (UnityTransport transport in Object.FindObjectsByType<UnityTransport>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                transport.SetConnectionData("127.0.0.1", TestPort, "127.0.0.1");
            connection.SetTransportMode(TransportMode.Local);
            connection.StartHost();
            // 세션은 인게임 로비(드릴카 상점)에서 열리고, 첫 출발이 Tutorial 이다.
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.InGameLobby);
            Assert.IsTrue(stageFlow.StartStage());
            yield return WaitForPlayerIn(sceneFlow, stageFlow, SceneId.Tutorial);
            var furniture = Object.FindFirstObjectByType<GhostHunter.Gameplay.Map.FurnitureSpawnController>();
            CleaningController cleaning = Object.FindFirstObjectByType<CleaningController>();
            yield return WaitUntil(() => furniture.IsReady && cleaning.DirtyCount == 7, "원룸 배치가 준비되지 않았다");
            Assert.AreEqual(10, furniture.Items.Length);
            Assert.AreEqual(10, cleaning.TaskProgress.TotalFurniture, "튜토리얼 설정 가구 10개 전체가 반출 가능 집계에 포함된다");
            GhostPrototypeSpawner spawner = Object.FindFirstObjectByType<GhostPrototypeSpawner>();
            yield return WaitUntil(() => spawner.HasGhost, "베이직 귀신이 없다");
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(-3.325f, 3.57f, -4.9f), out var room, .5f, NavMesh.AllAreas));
            Assert.That(room.position.y, Is.InRange(3.4f, 3.8f));
            var ghostState = spawner.ActiveGhost.CaptureStageState();
            int kinds = 0;
            for (int i = 1; i <= 8; i++) if ((ghostState.PhenomenaPoolMask & (1u << i)) != 0) kinds++;
            Assert.AreEqual(3, kinds);
            spawner.DespawnGhost();
            yield return WalkTutorialRoom();
            var books = Array.Find(furniture.Items, item => item.PoolId == "TutorialBooks");
            Assert.Less(Quaternion.Angle(books.transform.rotation, Quaternion.identity), 5f, "책 더미가 시작부터 넘어지면 안 된다");

            // 네 후보 모두에서 책 더미가 다른 책상 소품에 밀려 넘어지지 않아야 한다.
            var propStates = new GhostHunter.Gameplay.Recovery.StageRecoverySnapshot.FurnitureState[furniture.Items.Length];
            for (int i = 0; i < furniture.Items.Length; i++)
            {
                propStates[i] = furniture.Items[i].CaptureStageState();
                if (!furniture.Items[i].IsAssignedWorkTarget) furniture.Items[i].ServerPark();
            }
            var lamp = Array.Find(furniture.Items, item => item.PoolId == "TutorialLamp");
            Assert.IsFalse(lamp.GetComponentInChildren<Light>().enabled);
            foreach (var point in furniture.Points)
                if (point.name.StartsWith("BluePropPoint", StringComparison.Ordinal))
                {
                    books.GetPlacement(point, out Pose pose, out _);
                    Assert.IsTrue(books.ServerPlace(pose, false));
                    yield return new WaitForSeconds(.8f);
                    Assert.Less(Quaternion.Angle(books.transform.rotation, Quaternion.identity), 5f, point.name);
                    Vector3 delta = books.transform.position - pose.position; delta.y = 0f;
                    Assert.Less(delta.magnitude, .05f, point.name);
                    books.ServerPark();
                }
            for (int i = 0; i < furniture.Items.Length; i++)
                if (!furniture.Items[i].IsAssignedWorkTarget)
                    Assert.IsTrue(furniture.Items[i].ServerRestoreStageState(propStates[i]));
            Assert.IsTrue(lamp.GetComponentInChildren<Light>().enabled);

            var mandatory = new Vector3[4];
            for (int i = 0; i < 4; i++) mandatory[i] = cleaning.Stains[i].transform.position;
            var layouts = new HashSet<string>();
            for (int reset = 0; reset < 12; reset++)
            {
                cleaning.ResetStains();
                Assert.AreEqual(7, cleaning.DirtyCount);
                var randomPlaces = new List<string>();
                for (int i = 0; i < 7; i++)
                {
                    if (i < 4) Assert.AreEqual(mandatory[i], cleaning.Stains[i].transform.position);
                    else randomPlaces.Add(cleaning.Stains[i].transform.position.ToString("F2"));
                }
                randomPlaces.Sort(); layouts.Add(string.Join("|", randomPlaces));
            }
            Assert.Greater(layouts.Count, 1);

            var chair = Array.Find(furniture.Items, item => item.PoolId == "TutorialChair");
            var chairGrab = chair.GetComponent<GhostHunter.Gameplay.Furniture.FurnitureGrabTarget>();
            Assert.IsFalse(chairGrab.HasBeenCarried);
            Assert.IsTrue(chairGrab.ServerEnterMouth(NetworkManager.Singleton.LocalClientId));
            Assert.IsTrue(chairGrab.HasBeenCarried);
            chairGrab.ServerResetForPool();
            var launchState = chair.CaptureStageState();
            Assert.IsTrue(launchState.HasLaunched, "스냅샷 칸 이름은 옛 것(HasLaunched)이고 '한 번이라도 물렸는가'를 싣는다");
            chairGrab.ServerRestoreCarryRecord(false);
            Assert.IsFalse(chairGrab.HasBeenCarried);
            Assert.IsTrue(chair.ServerRestoreStageState(launchState));
            Assert.IsTrue(chairGrab.HasBeenCarried);
            yield return new WaitForSeconds(.3f);
            var hud = Object.FindFirstObjectByType<GhostHunter.UI.TutorialHud>();
            // 처음엔 가운데에 기본 조작 카드가 뜬다. 닫으면 지금 단계(반출) 카드가 뜬다 — 대걸레가 퀵슬롯에서 빠져(2026-12-13)
            // 청소 단계는 안내하지 않는다.
            Assert.IsTrue(Array.Exists(hud.GetComponentsInChildren<UnityEngine.UI.Text>(true), text => text.text.Contains("기본 조작")));
            hud.Dismiss();
            yield return null;
            Assert.IsTrue(Array.Exists(hud.GetComponentsInChildren<UnityEngine.UI.Text>(true), text => text.text.Contains("가구 반출")));
            Assert.IsFalse(Array.Exists(hud.GetComponentsInChildren<UnityEngine.UI.Text>(true), text => text.text.Contains("얼룩 청소")));

            // 실제 서버 기록을 닦기/반출로 갱신하고 HUD가 같은 기준을 읽는지 확인한다.
            foreach (CleaningStain stain in cleaning.Stains)
            {
                Assert.IsTrue(stain.ServerClean(stain.Revision));
                Assert.IsFalse(stain.ServerClean(stain.Revision));
            }
            Assert.AreEqual(7, cleaning.TaskProgress.CleanedStains);
            var delivery = Object.FindFirstObjectByType<GhostHunter.Gameplay.Map.FurnitureDeliveryZone>();
            int deliverableCount = 0;
            foreach (var item in furniture.Items)
                if (item.IsDeliverable)
                {
                    deliverableCount++;
                    Assert.IsTrue(item.ServerPlace(new Pose(delivery.transform.position, Quaternion.identity), item.IsAssignedWorkTarget));
                    Assert.IsTrue(item.ServerCompleteDelivery());
                    Assert.IsFalse(item.ServerCompleteDelivery());
                }
            yield return new WaitForSeconds(.3f);
            Assert.AreEqual(10, deliverableCount, "튜토리얼에 배치된 설정 가구 10개 모두 반출 가능하다");
            Assert.AreEqual(deliverableCount, cleaning.TaskProgress.DeliveredFurniture);
            Assert.AreEqual(deliverableCount, cleaning.TaskProgress.TotalFurniture);
            Assert.IsTrue(Array.Exists(hud.GetComponentsInChildren<UnityEngine.UI.Text>(true), text => text.text.Contains("목표 완료")),
                "반출 카드를 닫지 않았어도 팀이 다음 단계로 가면 새 카드로 바뀐다");
            Assert.IsEmpty(_exceptions);
        }

        private static IEnumerator WalkTutorialRoom()
        {
            NetworkObject player = LocalPlayer();
            var motor = player.GetComponent<GhostHunter.Gameplay.Player.PlayerMotor>();
            CharacterController body = player.GetComponent<CharacterController>();
            motor.ServerTeleport(new Vector3(2.12f, .04f, 2.289f), Quaternion.identity);
            yield return null;
            motor.enabled = false;
            Vector3[] points = {
                new(7.2f, 1.8f, 2.289f), new(7.2f, 1.8f, .389f),
                new(3.9f, 3.57f, .389f), new(3.9f, 3.57f, .85f),
                new(-1.625f, 3.57f, .85f), new(-1.625f, 3.57f, -1.15f),
            };
            foreach (Vector3 point in points)
            {
                for (int step = 0; step < 400; step++)
                {
                    Vector3 delta = point - player.transform.position; delta.y = 0f;
                    if (delta.magnitude < .08f) break;
                    body.Move(delta.normalized * Mathf.Min(.05f, delta.magnitude) + Vector3.down * .02f);
                    yield return null;
                }
                Vector3 remaining = point - player.transform.position; remaining.y = 0;
                Assert.Less(remaining.magnitude, .13f, $"통로 막힘 {point} → {player.transform.position}");
                Assert.That(player.transform.position.y, Is.InRange(point.y - .15f, point.y + .15f),
                    $"계단/발코니 지지 높이 {point} → {player.transform.position}");
            }
            motor.enabled = true;
        }


        private static void AssertTutorialContents(NetworkObject player)
        {
            Scene stage = player.gameObject.scene;
            Assert.AreEqual("Tutorial", stage.name);
            Assert.IsNotNull(FindRoot(stage, "TutorialMap"));
            Assert.IsNotNull(Object.FindFirstObjectByType<StageExitInteractable>());
            Assert.IsTrue(player.GetComponent<SanityNetworkState>().HasSanity);
            Assert.That(player.transform.position.x, Is.InRange(-4f, 4f));
            Assert.That(player.transform.position.z, Is.InRange(4f, 6f));
            DrillCarSafeZone car = Object.FindFirstObjectByType<DrillCarSafeZone>();
            Assert.IsNotNull(car);
            Assert.AreEqual(stage, car.gameObject.scene);
            Assert.Greater(car.transform.position.z, player.transform.position.z);
            Assert.IsTrue(Services.TryGet(out GhostHunter.Gameplay.Lighting.IStageLightingDebug _));
        }

        private static NetworkObject LocalPlayer() => NetworkManager.Singleton.LocalClient.PlayerObject;

        /// <summary>상자 묶음이 실제 선반 면 가운데에 놓이고, 맨 아래 상자마다 바로 밑에 선반 면이 있는가.</summary>
        private static void AssertShelfItemsCenteredOnShelf()
        {
            var shelf = Object.FindFirstObjectByType<GhostHunter.Gameplay.Map.DrillCarItemShelf>();
            Assert.IsNotNull(shelf);
            Assert.IsTrue(shelf.FoundShelfSurface, "드릴카 선반 앵커 아래에서 선반 면을 찾지 못했다");
            // 드릴카 선반은 플레이어 크기 3단(2026-12-13 — 실내 바닥에서 0.30·0.80·1.30m) — 높이로 가운데 칸(0.80m)에 올린다.
            IReadOnlyList<float> tiers = shelf.TierHeights;
            Assert.GreaterOrEqual(tiers.Count, 3, "선반 칸을 여러 개 찾아야 한다");
            Assert.AreEqual(tiers[(tiers.Count - 1) / 2], shelf.StackBaseHeight, 0.001f, "높이로 가운데 칸에 쌓는다");
            Assert.Less(shelf.StackBaseHeight, tiers[0] - 0.1f, "선반 맨 윗면(천장 쪽)에 올리지 않는다");

            float min = float.MaxValue;
            float max = float.MinValue;
            int mask = GameLayers.Player >= 0 ? ~(1 << GameLayers.Player) : ~0;
            foreach (var item in Object.FindObjectsByType<GhostHunter.Gameplay.Map.DrillCarShelfItem>(FindObjectsSortMode.None))
            {
                var box = item.GetComponent<BoxCollider>();
                Vector3 local = shelf.StackRoot.InverseTransformPoint(item.transform.position);
                min = Mathf.Min(min, local.x - box.size.x * 0.5f);
                max = Mathf.Max(max, local.x + box.size.x * 0.5f);

                // 상자 안 바닥 바로 위에서 아래로 — 시작점이 든 자기 충돌체는 맞지 않는다.
                Vector3 origin = item.transform.position - shelf.StackRoot.up * (box.size.y * 0.5f - 0.01f);
                Assert.IsTrue(Physics.Raycast(origin, -shelf.StackRoot.up, 0.06f, mask, QueryTriggerInteraction.Ignore),
                    $"{item.name} 아래에 선반 면이 없다");
            }
            Assert.AreEqual(shelf.StackCenterX, (min + max) * 0.5f, 0.001f, "상자 묶음의 가운데가 선반 면 가운데다");
            Debug.Log($"[ShelfTest] 칸 {string.Join(", ", tiers)} 중 {shelf.StackBaseHeight:F2}, " +
                      $"가운데 앵커 로컬 X {shelf.StackCenterX:F2}m, 상자 묶음 {min:F2}~{max:F2}m");
        }

        private static int ShelfItemCount() =>
            Object.FindObjectsByType<GhostHunter.Gameplay.Map.DrillCarShelfItem>(FindObjectsSortMode.None).Length;

        /// <summary>
        /// 플레이어를 드릴카 실내 선반 앞 바닥에 세우고, 선반 상자에서 E 를 누른 것처럼 소유자 RPC 로 <paramref name="item"/> 을 꺼낸다
        /// (서버의 생존·드릴카 안·거리·재고 검사를 그대로 거친다). 2026-12-13 선반이 드릴카 실내 왼쪽(-X) 벽으로 복원돼 안쪽(+X) 통로에 선다.
        /// </summary>
        private static IEnumerator TakeFromShelf(NetworkObject player, ShopItem item)
        {
            var shelf = Object.FindFirstObjectByType<GhostHunter.Gameplay.Map.DrillCarItemShelf>();
            DrillCarSafeZone zone = Object.FindFirstObjectByType<DrillCarSafeZone>();
            Assert.IsNotNull(shelf, "스테이지에 드릴카 선반이 있다");
            Assert.IsNotNull(zone);

            Vector3 stand = shelf.Anchor + zone.transform.right * 1.1f;
            int mask = GameLayers.Player >= 0 ? ~(1 << GameLayers.Player) : ~0;
            stand.y = Physics.Raycast(stand, Vector3.down, out RaycastHit floor, 4f, mask, QueryTriggerInteraction.Ignore)
                ? floor.point.y + 0.05f
                : shelf.Anchor.y - 1.7f;
            player.GetComponent<GhostHunter.Gameplay.Player.PlayerMotor>().Teleport(stand, player.transform.rotation);
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.IsTrue(DrillCarSafeZone.Contains(player.transform.position),
                $"선반 앞({player.transform.position})이 드릴카 실내 안전 구역 안이어야 한다");
            Assert.LessOrEqual(Vector3.Distance(player.transform.position, shelf.Anchor),
                GhostHunter.Gameplay.Map.DrillCarItemShelf.InteractDistance, "선반에 손이 닿는 거리");

            MethodInfo rpc = typeof(PlayerInteractor).GetMethod("RequestTakeShelfItemRpc",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(rpc);
            rpc.Invoke(player.GetComponent<PlayerInteractor>(), new object[] { item });
            for (int i = 0; i < 3; i++)
                yield return null;
        }

        /// <summary>Stage1 에 옮긴 B안·드릴카·조립 영역·정신력 UI 가 살아 있고 서로 이어졌는가.</summary>
        private static void AssertStage1Contents(NetworkObject stagePlayer)
        {
            Scene stage = stagePlayer.gameObject.scene;
            Assert.IsNotNull(FindRoot(stage, "House_Prototype_PlanB"), "B안 집");
            // HP 개편(2026-11-29): 드릴카 4인 월드 모니터 제거, Player 개인 HP 바 HUD 사용.
            Assert.IsTrue(stagePlayer.TryGetComponent(out HealthHud healthHud) && healthHud != null,
                "스테이지 플레이어에 개인 HP HUD 가 붙어 있다");
            Assert.IsTrue(Services.TryGet(out ISanityTeamService _), "Stage1 이 HP·죽음 팀 서비스를 등록한다");
            Assert.IsTrue(stagePlayer.TryGetComponent(out SanityNetworkState sanity) && sanity.IsAlive && sanity.Health == 100,
                "스테이지 플레이어는 100 HP 생존 상태로 스폰된다");

            DrillCarSafeZone drillCar = Object.FindFirstObjectByType<DrillCarSafeZone>();
            Assert.IsNotNull(drillCar, "드릴카 안전 구역");
            Assert.AreEqual(stage, drillCar.gameObject.scene);
            FurnitureAssemblyZone assembly = Object.FindFirstObjectByType<FurnitureAssemblyZone>();
            Assert.IsNotNull(assembly, "조립 영역");
            Assert.AreEqual(stage, assembly.gameObject.scene);

            // 플레이어는 B안 앞마당(x 64~71, z -14 부근)에 서고, 드릴카는 그 뒤 땅으로 옮겨진다(GameInstaller).
            Vector3 position = stagePlayer.transform.position;
            Assert.That(position.x > 55f && position.x < 80f && position.z > -20f && position.z < -8f,
                $"B안 앞마당 스폰 지점에 서야 한다 — {position}");
            Assert.Less(drillCar.transform.position.z, position.z, "드릴카는 스폰 줄 뒤(남쪽)에 선다");
            Assert.IsNotNull(Object.FindFirstObjectByType<StageExitInteractable>(), "드릴카 종료 단말기가 생긴다");
        }

        /// <summary>Stage1 의 기본 귀신이 B안 집 NavMesh 위에 스폰되고, 청소 얼룩이 배치되는가.</summary>
        private IEnumerator AssertStage1GhostAndCleaning(Scene stage)
        {
            Assert.IsTrue(Services.TryGet(out ICleaningService cleaning), "Stage1 이 청소 서비스를 등록한다");
            Assert.IsTrue(Services.TryGet(out IGhostDebug _), "Stage1 이 귀신 서비스를 등록한다");
            GhostPrototypeSpawner spawner = Object.FindFirstObjectByType<GhostPrototypeSpawner>();
            Assert.IsNotNull(spawner, "귀신 스포너");
            Assert.AreEqual(stage, spawner.gameObject.scene);

            yield return WaitUntil(() => spawner.ActiveGhost != null, "Stage1 에 기본 귀신이 스폰되지 않았다");
            GhostPrototypeController ghost = spawner.ActiveGhost;
            Assert.AreEqual(stage, ghost.gameObject.scene, "귀신은 스테이지 씬과 함께 내려가야 한다");
            Vector3 ghostPosition = ghost.transform.position;
            Assert.That(ghostPosition.x > 52.67f && ghostPosition.x < 82.67f
                    && ghostPosition.z > -12f && ghostPosition.z < 12f,
                $"귀신은 B안 집 안에 선다 — {ghostPosition}");
            Assert.IsTrue(NavMesh.SamplePosition(ghostPosition, out NavMeshHit ghostOnMesh, 1f, NavMesh.AllAreas),
                "B안 집 NavMesh 가 구워져 귀신 발밑에 있다");
            // MAP-11: 계단으로 2층(바닥 3m)·다락(6m)까지 이어져 있어야 귀신이 층을 오간다.
            Assert.IsTrue(HasCompletePathToFloor(ghostOnMesh.position, 3f), "귀신 NavMesh 가 2층까지 이어진다");
            Assert.IsTrue(HasCompletePathToFloor(ghostOnMesh.position, 6f), "귀신 NavMesh 가 다락까지 이어진다");

            yield return WaitUntil(() => cleaning.DirtyCount > 0, "Stage1 에 청소 얼룩이 배치되지 않았다");

            // 청소 진행도 HUD 가 읽는 두 작업 — 시작 직후라 닦은 얼룩·반출한 가구는 0이다.
            yield return WaitUntil(() => cleaning.TaskProgress.TotalFurniture > 0,
                "Stage1 에 반출 목표 가구가 정해지지 않았다");
            CleaningTaskProgress progress = cleaning.TaskProgress;
            Assert.AreEqual(cleaning.DirtyCount, progress.TotalStains - progress.CleanedStains);
            Assert.AreEqual(0, progress.CleanedStains, "시작 직후 닦은 얼룩은 없다");
            Assert.AreEqual(0, progress.DeliveredFurniture, "시작 직후 반출한 가구는 없다");
            Assert.IsNotNull(Object.FindFirstObjectByType<GhostHunter.UI.CleaningProgressHud>(),
                "Stage1 에 청소 진행도 HUD 가 있다");

            // 부활 의식 — 문이 있는 방 하나를 의식 방으로 비우고 가운데에 소환진을 놓는다. 촛불은 상점 재고.
            GhostHunter.Gameplay.Revival.RevivalRitual ritual =
                Object.FindFirstObjectByType<GhostHunter.Gameplay.Revival.RevivalRitual>();
            Assert.IsNotNull(ritual, "Stage1 에 부활 의식이 있다");
            yield return WaitUntil(() => ritual.IsPlaced, "소환진이 놓이지 않았다");
            Assert.IsNotEmpty(ritual.RoomName, "소환진이 놓인 방");
            Vector3 center = ritual.Center;
            Assert.That(center.x > 52.67f && center.x < 82.67f && center.z > -12f && center.z < 12f,
                $"소환진은 B안 집 안에 선다 — {center}");
            IStageShopService shop = Services.Get<IStageShopService>();
            Assert.AreEqual(shop.GetMemberGear(shop.LocalMemberKey).Candles, ritual.LocalCandleCount,
                "로컬 세션도 선반에서 꺼낸 내 촛불을 쓴다");
            for (int i = 0; i < GhostHunter.Gameplay.Revival.RevivalRules.CandleCount; i++)
                Assert.AreEqual(GhostHunter.Gameplay.Revival.CandleSlotState.Empty, ritual.GetSlot(i));

            // 의식 방은 비어 있다 — 가구(고정·랜덤)도 얼룩도 없고, 마법진 둘레에 촛대 5개만 선다(2026-09-30).
            Assert.IsTrue(ritual.ContainsInRoom(center), "소환진은 의식 방 가운데에 있다");
            foreach (GhostHunter.Gameplay.Furniture.FurnitureNetworkPhysics item in
                     Object.FindObjectsByType<GhostHunter.Gameplay.Furniture.FurnitureNetworkPhysics>(
                         FindObjectsSortMode.None))
                Assert.IsFalse(item.IsAvailable && ritual.ContainsInRoom(item.transform.position),
                    $"의식 방({ritual.RoomName})에 가구가 남았다 — {item.name}");
            foreach (GhostHunter.Gameplay.Map.RandomFurnitureItem item in
                     Object.FindObjectsByType<GhostHunter.Gameplay.Map.RandomFurnitureItem>(FindObjectsSortMode.None))
                Assert.IsFalse(item.IsPresent && ritual.ContainsInRoom(item.transform.position),
                    $"의식 방({ritual.RoomName})에 랜덤 가구가 놓였다 — {item.name}");
            foreach (CleaningStain stain in Object.FindObjectsByType<CleaningStain>(FindObjectsSortMode.None))
                Assert.IsFalse(stain.IsPlaced && ritual.ContainsInRoom(stain.transform.position),
                    $"의식 방({ritual.RoomName})에 얼룩이 놓였다");
            Assert.AreEqual(GhostHunter.Gameplay.Revival.RevivalRules.CandleCount,
                Object.FindObjectsByType<GhostHunter.Gameplay.Revival.RevivalCandleSlot>(FindObjectsSortMode.None).Length,
                "촛대 5개");
        }

        /// <summary>B안 집 X/Z 안, 높이 floorY±0.4 의 NavMesh 정점 중 하나라도 완전한 경로로 닿는가(지붕 같은 끊긴 섬은 건너뛴다).</summary>
        private static bool HasCompletePathToFloor(Vector3 from, float floorY)
        {
            var path = new NavMeshPath();
            foreach (Vector3 vertex in NavMesh.CalculateTriangulation().vertices)
            {
                if (Mathf.Abs(vertex.y - floorY) > 0.4f
                    || vertex.x < 53.67f || vertex.x > 81.67f || vertex.z < -11f || vertex.z > 11f)
                {
                    continue;
                }

                if (NavMesh.CalculatePath(from, vertex, NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete)
                {
                    return true;
                }
            }

            return false;
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name)
                    return root;
            return null;
        }

        private IEnumerator WaitForPlayerIn(ISceneFlow sceneFlow, IStageSessionFlow stageFlow, SceneId scene)
        {
            yield return WaitUntil(() =>
            {
                NetworkManager network = NetworkManager.Singleton;
                NetworkObject player = network != null && network.IsListening ? network.LocalClient.PlayerObject : null;
                return sceneFlow.Current == scene && !sceneFlow.IsLoading && !stageFlow.IsTransitioning
                    && player != null && player.IsSpawned;
            }, $"{scene} 에 플레이어가 스폰되지 않았다 (현재 {sceneFlow.Current})");
        }

        private IEnumerator WaitUntil(Func<bool> condition, string failure)
        {
            float deadline = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail(failure + (_exceptions.Count > 0 ? "\n예외:\n" + string.Join("\n---\n", _exceptions) : string.Empty));
                yield return null;
            }
        }

        private void CollectException(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception)
                _exceptions.Add(condition + "\n" + stackTrace);
        }
    }
}
