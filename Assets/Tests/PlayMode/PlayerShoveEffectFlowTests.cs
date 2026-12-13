using System;
using System.Collections;
using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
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
    /// 실제 Bootstrap → InGameLobby 로컬 호스트 세션에서 플레이어가 다른 플레이어를 밀쳤을 때
    /// 3D 타격 이펙트(<see cref="PlayerShoveImpactEffect"/>), 3인칭 몸 반동(<see cref="PlayerMotor"/>),
    /// 1인칭 카메라 펀치(<see cref="PlayerLook"/>), 2D 히트마커·피격 테두리 플래시(<see cref="TheftHud"/>)가
    /// 모두 발동하고 종료 후 예외 없이 원상 복귀하는지 검증한다.
    /// </summary>
    public sealed class PlayerShoveEffectFlowTests
    {
        private const ushort TestPort = 17799;
        private readonly List<string> _exceptions = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _exceptions.Clear();
            PlayerShoveImpactEffect.DisposeInstanceForTests();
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
            PlayerShoveImpactEffect.DisposeInstanceForTests();

            NetworkManager network = NetworkManager.Singleton;
            if (network != null && network.IsListening)
                network.Shutdown();
            for (int i = 0; i < 10; i++)
                yield return null;

            Scene cleanup = SceneManager.CreateScene($"{nameof(PlayerShoveEffectFlowTests)}Cleanup");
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
        public IEnumerator 플레이어를_밀치면_3D이펙트_몸반동_카메라펀치_HUD피드백이_재생되고_깔끔하게_복귀한다()
        {
            yield return StartLocalHostInLobby();

            NetworkObject shover = LocalPlayer();
            Assert.IsNotNull(shover, "로컬 플레이어가 스폰돼야 한다");

            GameObject playerPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
            Assert.IsNotNull(playerPrefab, "NetworkConfig.PlayerPrefab 이 지정돼야 한다");

            Vector3 basePos = shover.transform.position;
            GameObject targetGo = Object.Instantiate(playerPrefab, basePos + Vector3.forward * 1.35f, Quaternion.identity);
            NetworkObject target = targetGo.GetComponent<NetworkObject>();
            // 단일 호스트 테스트에서 두 번째 Player.prefab 을 Host 소유로 스폰하면 LocalPlayerContext 가
            // 중복 등록 방어 LogError 를 남긴다. 스폰 직후 바로 꺼서 밀치기·연출 구간의 오류는 엄격히 검출한다.
            LogAssert.ignoreFailingMessages = true;
            target.Spawn(destroyWithScene: true);
            LogAssert.ignoreFailingMessages = false;

            // 두 플레이어의 TheftHud 캔버스 생성 및 구독까지 한두 프레임 대기한다.
            yield return null;
            yield return null;

            PlayerShoveController shoveController = shover.GetComponent<PlayerShoveController>();
            PlayerLook shoverLook = shover.GetComponent<PlayerLook>();
            TheftHud shoverHud = shover.GetComponent<TheftHud>();

            PlayerMotor targetMotor = target.GetComponent<PlayerMotor>();
            PlayerLook targetLook = target.GetComponent<PlayerLook>();
            TheftHud targetHud = target.GetComponent<TheftHud>();

            Assert.IsNotNull(shoveController);
            Assert.IsNotNull(shoverLook);
            Assert.IsNotNull(shoverHud);
            Assert.IsNotNull(targetMotor);
            Assert.IsNotNull(targetLook);
            Assert.IsNotNull(targetHud);

            bool shoverFeedbackReceived = false;
            bool victimFeedbackReceived = false;
            void OnFeedback(PlayerShoveController.ShoveFeedbackEvent ev)
            {
                if (ev.ParticipantObjectId == shover.NetworkObjectId && ev.IsShover)
                    shoverFeedbackReceived = true;
                if (ev.ParticipantObjectId == target.NetworkObjectId && !ev.IsShover)
                    victimFeedbackReceived = true;
            }

            PlayerShoveController.LocalShoveFeedback += OnFeedback;
            try
            {
                bool shoved = shoveController.ServerTryShove(target.NetworkObjectId, Vector3.forward);
                Assert.IsTrue(shoved, "사거리 안 살아 있는 플레이어 밀치기는 성공해야 한다");

                Assert.IsTrue(shoverFeedbackReceived, "가해자 HUD 피드백 이벤트가 발생해야 한다");
                Assert.IsTrue(victimFeedbackReceived, "피해자 HUD 피드백 이벤트가 발생해야 한다");
                Assert.GreaterOrEqual(PlayerShoveImpactEffect.ActiveBurstCount, 1, "3D 밀치기 임팩트 버스트가 생성돼야 한다");
                Assert.IsTrue(targetMotor.HasActiveShoveRecoil, "피해자 3인칭 몸 반동이 시작돼야 한다");
                Assert.IsTrue(shoverLook.HasActiveCameraPunch, "가해자 1인칭 카메라 펀치가 시작돼야 한다");
                Assert.IsTrue(targetLook.HasActiveCameraPunch, "피해자 1인칭 카메라 펀치가 시작돼야 한다");
                Assert.IsTrue(shoverHud.IsShoveHitMarkerVisible, "가해자 히트마커가 표시돼야 한다");
                Assert.IsFalse(shoverHud.IsShoveVictimFlashVisible, "가해자 HUD 에는 피해자 테두리 플래시가 뜨지 않는다");
                Assert.IsTrue(targetHud.IsShoveVictimFlashVisible, "피해자 방향성 테두리 플래시가 표시돼야 한다");
                Assert.IsFalse(targetHud.IsShoveHitMarkerVisible, "피해자 HUD 에는 가해자 히트마커가 뜨지 않는다");

                // 모든 연출(버스트 0.38s · 몸 반동 0.36s · 카메라 펀치 감쇠 · HUD 플래시)이 자연 종료될 때까지 대기한다.
                yield return WaitUntil(() =>
                        PlayerShoveImpactEffect.ActiveBurstCount == 0
                        && !targetMotor.HasActiveShoveRecoil
                        && !shoverLook.HasActiveCameraPunch
                        && !targetLook.HasActiveCameraPunch
                        && !shoverHud.IsShoveHitMarkerVisible
                        && !targetHud.IsShoveVictimFlashVisible,
                    "밀치기 연출이 제한 시간 안에 자연 종료되지 않았다",
                    timeoutSeconds: 3f);

                // LookLocked 상태(카지노 착석 등)에서는 카메라 펀치가 외부 카메라 포즈를 덮어쓰지 않아야 한다.
                float cooldown = shoveController.Settings != null ? shoveController.Settings.ShoveCooldown : 0.8f;
                float waitUntil = Time.unscaledTime + cooldown + 0.08f;
                while (Time.unscaledTime < waitUntil)
                    yield return null;

                targetMotor.Teleport(shover.transform.position + Vector3.forward * 1.3f, Quaternion.identity);
                shoverLook.LookLocked = true;
                Camera shoverCam = shover.GetComponentInChildren<Camera>(true);
                Vector3 lockedPos = shoverCam.transform.localPosition;
                Quaternion lockedRot = shoverCam.transform.localRotation;
                float lockedFov = shoverCam.fieldOfView;

                Assert.IsTrue(shoveController.ServerTryShove(target.NetworkObjectId, Vector3.forward),
                    "쿨다운 후 두 번째 밀치기도 성공해야 한다");
                yield return null;

                Assert.IsFalse(shoverLook.HasActiveCameraPunch, "LookLocked 동안에는 카메라 펀치를 걸지 않는다");
                Assert.AreEqual(lockedPos, shoverCam.transform.localPosition);
                Assert.AreEqual(lockedRot, shoverCam.transform.localRotation);
                Assert.AreEqual(lockedFov, shoverCam.fieldOfView, 0.001f);
                Assert.GreaterOrEqual(PlayerShoveImpactEffect.ActiveBurstCount, 1, "LookLocked 여도 3D 월드 이펙트는 재생돼야 한다");
            }
            finally
            {
                PlayerShoveController.LocalShoveFeedback -= OnFeedback;
                shoverLook.LookLocked = false;
            }

            CollectionAssert.IsEmpty(_exceptions, "밀치기 이펙트 재생 중 예외가 없어야 한다");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 상점에서_야구배트를_사서_장착하면_뷰모델이_보이고_맨손보다_훨씬_멀리_날려보낸다()
        {
            yield return StartLocalHostInLobby();

            NetworkObject shover = LocalPlayer();
            Assert.IsNotNull(shover);
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable, "상점 서비스 대기");

            GameObject playerPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
            Vector3 shoverStart = new(0f, 0.05f, -3.5f);
            shover.GetComponent<PlayerMotor>().Teleport(shoverStart, Quaternion.identity);

            Vector3 targetStart = shoverStart + Vector3.forward * 1.4f;
            GameObject targetGo = Object.Instantiate(playerPrefab, targetStart, Quaternion.identity);
            NetworkObject target = targetGo.GetComponent<NetworkObject>();
            LogAssert.ignoreFailingMessages = true;
            target.Spawn(destroyWithScene: true);
            LogAssert.ignoreFailingMessages = false;
            yield return null;
            yield return null;

            PlayerShoveController shoveController = shover.GetComponent<PlayerShoveController>();
            PlayerCleaningController cleaning = shover.GetComponent<PlayerCleaningController>();
            PlayerMotor targetMotor = target.GetComponent<PlayerMotor>();

            Assert.IsFalse(shoveController.HasBat, "구매 전에는 배트가 없다");
            Assert.IsFalse(shoveController.IsBatFirstPersonVisible, "배트가 없으면 1인칭 뷰모델도 꺼져 있다");

            // 1) 기준 측정: 맨손 밀치기 수평 이동 거리 & 최고 높이.
            Assert.IsTrue(shoveController.ServerTryShove(target.NetworkObjectId, Vector3.forward), "맨손 밀치기 성공");
            float bareMaxY = target.transform.position.y;
            float bareEnd = Time.time + 0.45f;
            while (Time.time < bareEnd)
            {
                if (target.transform.position.y > bareMaxY)
                    bareMaxY = target.transform.position.y;
                yield return null;
            }
            float bareDistance = Vector3.Distance(
                new Vector3(targetStart.x, 0f, targetStart.z),
                new Vector3(target.transform.position.x, 0f, target.transform.position.z));

            // 2) 상점에서 $25 야구 배트 구매 → 선반 적재 → 로비에서 수령 및 자동 장착.
            Assert.AreEqual(25, shop.Balance);
            Assert.IsTrue(shop.TryPurchase(ShopItem.BaseballBat), "야구 배트 구매 성공");
            Assert.AreEqual(0, shop.Balance);
            Assert.AreEqual(1, shop.Shelf.Bats);
            Assert.IsTrue(shop.TryTakeShelfItem(shop.LocalMemberKey, ShopItem.BaseballBat), "선반에서 배트 수령");
            Assert.AreEqual(0, shop.Shelf.Bats);
            Assert.IsTrue(shop.GetMemberGear(shop.LocalMemberKey).HasBat);

            PlayerShoveController.ServerGrantBatToMember(shop.LocalMemberKey);
            yield return null;
            yield return null;

            Assert.IsTrue(shoveController.HasBat, "배트 지급 반영");
            Assert.IsTrue(shoveController.IsBatEquipped, "수령 직후 배트 자동 장착");
            Assert.IsTrue(shoveController.IsBatFirstPersonVisible, "1인칭 배트 뷰모델이 표시돼야 한다");

            // 3) 3인칭 손 거치 & 등 뒤 패용 전환(원격 피어 기준) 검증.
            var remoteVisuals = new PlayerBatVisuals(target.transform, null, targetMotor, shoveController.Settings);
            try
            {
                remoteVisuals.UpdateVisuals(isOwner: false, hasBat: true, isEquipped: true,
                    alive: true, isBurrowed: false, lookLocked: false, deltaTime: 0.016f);
                Assert.IsTrue(remoteVisuals.IsThirdPersonVisible, "원격 장착 시 3인칭 배트가 보여야 한다");
                Assert.IsFalse(remoteVisuals.IsThirdPersonHolstered, "장착 중에는 손에 쥐고 있다");

                remoteVisuals.UpdateVisuals(isOwner: false, hasBat: true, isEquipped: false,
                    alive: true, isBurrowed: false, lookLocked: false, deltaTime: 0.016f);
                Assert.IsTrue(remoteVisuals.IsThirdPersonVisible, "비장착 보유 시에도 등 뒤에 배트가 보여야 한다");
                Assert.IsTrue(remoteVisuals.IsThirdPersonHolstered, "비장착 시 등 뒤 패용 상태여야 한다");
            }
            finally
            {
                remoteVisuals.Dispose();
            }

            // 4) 쿨다운 후 배트 강타: 맨손보다 훨씬 멀리·높게 날아가고 IsBatHit 피드백·스윙이 발생한다.
            float waitCooldown = Time.unscaledTime + (shoveController.Settings != null ? shoveController.Settings.ShoveCooldown : 0.6f) + 0.1f;
            while (Time.unscaledTime < waitCooldown)
                yield return null;

            targetMotor.Teleport(targetStart, Quaternion.identity);
            yield return null;

            bool gotBatHitFeedback = false;
            void OnBatFeedback(PlayerShoveController.ShoveFeedbackEvent ev)
            {
                if (ev.ParticipantObjectId == shover.NetworkObjectId && ev.IsShover && ev.IsBatHit)
                    gotBatHitFeedback = true;
            }

            PlayerShoveController.LocalShoveFeedback += OnBatFeedback;
            try
            {
                Assert.IsTrue(shoveController.ServerTryShove(target.NetworkObjectId, Vector3.forward), "배트 강타 성공");
                Assert.IsTrue(gotBatHitFeedback, "배트 타격 HUD 피드백(IsBatHit=true)이 발생해야 한다");
                Assert.IsTrue(shoveController.IsBatSwinging, "배트 스윙 애니메이션이 재생돼야 한다");
                Assert.GreaterOrEqual(PlayerShoveImpactEffect.ActiveBurstCount, 1);

                float batMaxY = target.transform.position.y;
                float batEnd = Time.time + 0.45f;
                while (Time.time < batEnd)
                {
                    if (target.transform.position.y > batMaxY)
                        batMaxY = target.transform.position.y;
                    yield return null;
                }

                float batDistance = Vector3.Distance(
                    new Vector3(targetStart.x, 0f, targetStart.z),
                    new Vector3(target.transform.position.x, 0f, target.transform.position.z));

                Assert.Greater(batDistance, bareDistance * 1.6f,
                    $"배트 넉백 거리({batDistance:F2}m)가 맨손({bareDistance:F2}m)보다 훨씬 멀어야 한다");
                Assert.Greater(batMaxY, bareMaxY + 0.35f,
                    $"배트 타격 최고 높이({batMaxY:F2}m)가 맨손({bareMaxY:F2}m)보다 훨씬 높게 띄워야 한다");
            }
            finally
            {
                PlayerShoveController.LocalShoveFeedback -= OnBatFeedback;
            }

            // 5) 맨손(기본 로드아웃 카탈로그 0번)으로 바꾸면 1인칭 배트는 숨겨지고 보유는 유지된다.
            Assert.IsTrue(cleaning.EquipSlot(0), "맨손 슬롯 전환");
            yield return null;
            Assert.IsTrue(shoveController.HasBat, "슬롯을 바꿔도 배트 보유는 유지된다");
            Assert.IsFalse(shoveController.IsBatEquipped, "맨손 슬롯에서는 배트 비장착");
            Assert.IsFalse(shoveController.IsBatFirstPersonVisible, "비장착 시 1인칭 배트 숨김");

            CollectionAssert.IsEmpty(_exceptions, "야구 배트 흐름 중 예외가 없어야 한다");
        }

        private IEnumerator StartLocalHostInLobby()
        {
            ISceneFlow flow = Services.Get<ISceneFlow>();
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
