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
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 실제 Bootstrap → InGameLobby 로컬 호스트 세션에서 룰렛 한 판(칩 배치·회수·스핀·정산)과
    /// 경마 한 경주(마권·출발·결승·정산), 착석 중 밀치기 강제 이탈을 검증한다.
    /// 환경 변수 <c>GH_CASINO_CAPTURE_DIR</c> 가 있으면 1인칭 착석 화면을 PNG 로 남긴다.
    /// </summary>
    public sealed class CasinoRouletteRaceFlowTests
    {
        private const ushort TestPort = 17799;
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

            Scene cleanup = SceneManager.CreateScene($"{nameof(CasinoRouletteRaceFlowTests)}Cleanup");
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

        [UnityTest, Timeout(240000)]
        public IEnumerator 룰렛_칩_배치_회수_스핀_정산과_3D_휠이_동작한다()
        {
            yield return StartLocalHostInLobby();
            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");

            Assert.AreEqual(2, manager.RouletteTables.Count, "룰렛 테이블 2대");
            CasinoRouletteTable table = manager.RouletteTables[0];
            Assert.IsNotNull(table.transform.Find("RouletteLiveVisuals"), "3D 휠·레이아웃 펠트 생성");
            Assert.IsNotNull(table.transform.Find("RouletteLiveVisuals/WheelRotor"), "회전판 생성");
            Assert.IsTrue(shop.TrySetBalanceForDebug(300));

            NetworkObject player = LocalPlayer();
            MovePlayerNear(player, table.transform.position + table.transform.forward * 1.6f);
            table.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsRouletteOpen, "룰렛 HUD 가 열려야 한다");
            Assert.IsTrue(manager.IsSeatedInWorld);
            Assert.AreEqual(table, manager.ActiveRoulette);
            int seat = table.FindSeatOf(manager.LocalClientId);
            Assert.GreaterOrEqual(seat, 0);
            Assert.IsTrue(player.GetComponent<PlayerMotor>().MovementLocked);

            // 칩 배치 → 즉시 차감, 되돌리기·비우기 → 환불.
            int straight17 = RouletteRules.StraightSpotOf(17);
            int redSpot = RouletteRules.HitTest(5f, 4.2f);
            manager.SetSelectedRouletteChipIndex(1); // $5
            manager.RequestRoulettePlace(straight17);
            yield return null;
            Assert.AreEqual(295, shop.Balance, "칩을 놓는 즉시 공동 자금에서 빠진다");
            Assert.AreEqual(5, table.Seats[seat].Bets[straight17]);
            manager.RequestRouletteUndo();
            yield return null;
            Assert.AreEqual(300, shop.Balance, "되돌리기는 환불");
            Assert.AreEqual(0, table.Seats[seat].TotalBet);

            manager.SetSelectedRouletteChipIndex(2); // $10
            manager.RequestRoulettePlace(redSpot);
            manager.SetSelectedRouletteChipIndex(1);
            manager.RequestRoulettePlace(straight17);
            manager.RequestRoulettePlace(RouletteRules.HitTest(6f, 1f)); // 코너 17·18·20·21
            yield return null;
            Assert.AreEqual(20, table.Seats[seat].TotalBet);
            Assert.AreEqual(280, shop.Balance);
            manager.RequestRouletteRemove(redSpot);
            yield return null;
            Assert.AreEqual(10, table.Seats[seat].TotalBet, "우클릭 회수");
            manager.RequestRoulettePlace(redSpot);
            yield return null;
            Assert.AreEqual(15, table.Seats[seat].TotalBet);

            // 한도: 스트레이트 한 칸 최대 $50.
            string notice = null;
            manager.LocalNoticeReceived += msg => notice = msg;
            manager.SetSelectedRouletteChipIndex(4); // $50
            manager.RequestRoulettePlace(straight17);
            yield return null;
            Assert.IsFalse(string.IsNullOrEmpty(notice), "칸 한도 초과는 거절 알림");
            Assert.AreEqual(5, table.Seats[seat].Bets[straight17]);

            string capture = Environment.GetEnvironmentVariable("GH_CASINO_CAPTURE_DIR");
            Camera cam = player.GetComponent<PlayerLook>().PlayerCamera;
            Canvas overlay = hud.GetComponentInChildren<Canvas>(true);
            yield return new WaitForSeconds(0.6f);
            table.SetHoveredSpot(RouletteRules.HitTest(6f, 1.5f), 10);
            CaptureFrame(cam, overlay, capture, "roulette-betting.png");

            int balanceBeforeSpin = shop.Balance;
            int[] bets = (int[])table.Seats[seat].Bets.Clone();
            manager.RequestRouletteSpin();
            yield return WaitUntil(() => table.Phase == RoulettePhase.NoMoreBets || table.Phase == RoulettePhase.Spinning, "혼자 준비 → 즉시 마감", 3f);
            yield return WaitUntil(() => table.Phase == RoulettePhase.Spinning, "공 발사", 4f);
            Assert.That(table.WinningNumber, Is.InRange(0, 36));
            Assert.IsTrue(table.IsBallRolling, "공이 굴러간다");
            yield return new WaitForSeconds(3.0f);
            CaptureFrame(cam, overlay, capture, "roulette-spinning.png");

            yield return WaitUntil(() => table.Phase == RoulettePhase.Result, "결과 정산", 15f);
            int expected = 0;
            for (int i = 0; i < bets.Length; i++)
                expected += RouletteRules.TotalReturn(i, bets[i], table.WinningNumber);
            Assert.AreEqual(balanceBeforeSpin + expected, shop.Balance, "공동 자금 정산 일치");
            Assert.AreEqual(expected, table.Seats[seat].LastReturn);
            Assert.AreEqual(15, table.Seats[seat].LastWagered);
            Assert.AreEqual(table.WinningNumber, table.History[0]);
            yield return new WaitForSeconds(0.9f);
            CaptureFrame(cam, overlay, capture, "roulette-result.png");

            yield return WaitUntil(() => table.Phase == RoulettePhase.Betting, "다음 베팅", 10f);
            Assert.AreEqual(0, table.Seats[seat].TotalBet, "새 스핀은 빈 레이아웃");
            Assert.IsTrue(shop.TrySetBalanceForDebug(100));
            manager.RequestRouletteRebet();
            yield return null;
            Assert.AreEqual(15, table.Seats[seat].TotalBet, "재베팅은 지난 베팅을 그대로");
            Assert.AreEqual(85, shop.Balance);

            // 베팅 중 일어나면 칩은 환불되고 좌석이 비워진다.
            hud.Close();
            yield return null;
            Assert.IsFalse(hud.IsOpen);
            Assert.IsNull(manager.ActiveRoulette);
            Assert.AreEqual(-1, table.FindSeatOf(manager.LocalClientId));
            Assert.AreEqual(100, shop.Balance, "베팅 중 이탈 시 칩 환불");
            Assert.IsFalse(player.GetComponent<PlayerMotor>().MovementLocked);

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator 경마_마권_출발_결승_정산과_중계_시점이_동작한다()
        {
            yield return StartLocalHostInLobby();
            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");

            CasinoHorseRaceTrack track = manager.HorseRace;
            Assert.IsNotNull(track, "경마 기계");
            Assert.IsNotNull(track.transform.Find("HorseRaceLiveVisuals/Horse_1"), "말 6마리 생성");
            Assert.IsTrue(shop.TrySetBalanceForDebug(200));
            Assert.AreEqual(HorseRacePhase.Open, track.Phase);

            NetworkObject player = LocalPlayer();
            MovePlayerNear(player, track.transform.position + track.transform.forward * 1.9f);
            track.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsHorseRaceOpen, "경마 HUD 가 열려야 한다");
            int st = track.FindStationOf(manager.LocalClientId);
            Assert.GreaterOrEqual(st, 0);

            string capture = Environment.GetEnvironmentVariable("GH_CASINO_CAPTURE_DIR");
            Camera cam = player.GetComponent<PlayerLook>().PlayerCamera;
            Canvas overlay = hud.GetComponentInChildren<Canvas>(true);

            // 단승 1번 $10 + 쌍승(가장 인기마 → 2번째 인기마) $5.
            int fav = 0;
            for (int g = 1; g < HorseRaceRules.RunnerCount; g++)
            {
                if (track.Runners[g].WinProbability > track.Runners[fav].WinProbability)
                    fav = g;
            }
            int second = fav == 0 ? 1 : 0;
            manager.SetRaceBetType(HorseBetType.Win);
            manager.SelectRaceHorse(fav);
            manager.SetStagedRaceAmount(10);
            Assert.IsTrue(manager.IsRaceSelectionComplete);
            int previewOdds = manager.PreviewRaceOdds10();
            manager.RequestPlaceRaceBet();
            yield return null;
            Assert.AreEqual(190, shop.Balance, "마권 구매 즉시 차감");
            Assert.AreEqual(HorseRacePhase.Countdown, track.Phase, "첫 마권 → 출발 카운트다운");
            Assert.AreEqual(previewOdds, track.Stations[st].Tickets[0].Odds10, "산 시점 배당 확정");

            manager.SetRaceBetType(HorseBetType.Exacta);
            manager.ClearRaceSelection();
            manager.SelectRaceHorse(fav);
            manager.SelectRaceHorse(second);
            manager.SetStagedRaceAmount(5);
            manager.RequestPlaceRaceBet();
            yield return null;
            Assert.AreEqual(2, track.Stations[st].Tickets.Count);
            Assert.AreEqual(185, shop.Balance);
            manager.RequestCancelRaceTicket(1);
            yield return null;
            Assert.AreEqual(1, track.Stations[st].Tickets.Count, "판매 중 취소");
            Assert.AreEqual(190, shop.Balance, "취소 환불");
            manager.RequestPlaceRaceBet();
            yield return null;
            Assert.AreEqual(185, shop.Balance);

            yield return new WaitForSeconds(0.6f);
            CaptureFrame(cam, overlay, capture, "race-betting.png");

            manager.RequestRaceReady();
            yield return null;
            Assert.LessOrEqual(track.PhaseRemaining, 3.05f, "전원 준비 → 3초 뒤 출발");
            yield return WaitUntil(() => track.Phase == HorseRacePhase.Post, "게이트 입장", 6f);
            Assert.IsTrue(track.HasRaceData);
            yield return WaitUntil(() => track.Phase == HorseRacePhase.Racing, "출발", 6f);
            yield return new WaitForSeconds(9.0f);
            CaptureFrame(cam, overlay, capture, "race-running.png");
            int[] live = track.GetLiveOrder();
            Assert.AreEqual(6, new HashSet<int>(live).Count);

            yield return WaitUntil(() => track.Phase == HorseRacePhase.Result, "결승 · 정산", 20f);
            int expected = 0;
            foreach (HorseRaceTicket tk in track.Stations[st].Tickets)
            {
                Assert.AreEqual(HorseRaceRules.TotalReturn(tk.Type, tk.A, tk.B, tk.Amount, tk.Odds10, track.FinishOrder), tk.Return);
                expected += tk.Return;
            }
            Assert.AreEqual(185 + expected, shop.Balance, "공동 자금 정산 일치");
            Assert.AreEqual(track.FinishOrder[0], track.HistoryWinners[0]);
            yield return new WaitForSeconds(1.0f);
            CaptureFrame(cam, overlay, capture, "race-result.png");

            int raceNo = track.RaceNumber;
            yield return WaitUntil(() => track.Phase == HorseRacePhase.Open, "다음 출전표", 15f);
            Assert.AreEqual(raceNo + 1, track.RaceNumber);
            Assert.AreEqual(0, track.Stations[st].Tickets.Count);

            hud.Close();
            yield return null;
            Assert.IsNull(manager.ActiveHorseRace);
            Assert.AreEqual(-1, track.FindStationOf(manager.LocalClientId));

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 룰렛과_경마_착석_중_밀치면_강제_이탈하고_베팅은_환불된다()
        {
            yield return StartLocalHostInLobby();
            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            CasinoHudController hud = Object.FindFirstObjectByType<CasinoHudController>();
            IStageShopService shop = Services.Get<IStageShopService>();
            yield return WaitUntil(() => shop.IsAvailable && manager != null && hud != null, "카지노 매니저/HUD 대기");
            Assert.IsTrue(shop.TrySetBalanceForDebug(150));

            NetworkObject victim = LocalPlayer();
            PlayerMotor motor = victim.GetComponent<PlayerMotor>();
            GameObject attackerGo = Object.Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab, Vector3.zero, Quaternion.identity);
            NetworkObject attacker = attackerGo.GetComponent<NetworkObject>();
            // 테스트용 두 번째 로컬 플레이어는 입력 리더 중복 등록 오류를 남긴다(기존 CasinoFlowTests 와 같은 처리).
            LogAssert.ignoreFailingMessages = true;
            attacker.Spawn(destroyWithScene: true);
            yield return null;
            yield return null;
            PlayerShoveController shove = attacker.GetComponent<PlayerShoveController>();

            // 1) 룰렛 — 베팅 중 밀치기.
            CasinoRouletteTable table = manager.RouletteTables[1];
            MovePlayerNear(victim, table.transform.position + table.transform.forward * 1.6f);
            table.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsRouletteOpen);
            manager.SetSelectedRouletteChipIndex(2);
            manager.RequestRoulettePlace(RouletteRules.StraightSpotOf(0));
            yield return null;
            Assert.AreEqual(140, shop.Balance);

            Vector3 seatPos = victim.transform.position;
            Vector3 away = (seatPos - table.transform.position);
            away.y = 0f;
            MovePlayerNear(attacker, seatPos + away.normalized * 1.1f);
            Assert.IsTrue(shove.ServerTryShove(victim.NetworkObjectId, -away.normalized), "룰렛 착석 동료 밀치기 성공");
            Assert.IsNull(manager.ActiveRoulette, "룰렛 좌석 강제 해제");
            Assert.IsFalse(hud.IsOpen);
            Assert.IsFalse(motor.MovementLocked);
            Assert.AreEqual(-1, table.FindSeatOf(manager.LocalClientId));
            Assert.AreEqual(150, shop.Balance, "베팅 중 강제 이탈 시 칩 환불");

            // 2) 경마 — 마권 산 뒤 밀치기.
            float until = Time.time + 1.2f;
            while (Time.time < until)
                yield return null;
            CasinoHorseRaceTrack track = manager.HorseRace;
            MovePlayerNear(victim, track.transform.position + track.transform.forward * 1.9f);
            track.RequestInteract();
            yield return null;
            Assert.IsTrue(hud.IsHorseRaceOpen);
            manager.SetRaceBetType(HorseBetType.Win);
            manager.SelectRaceHorse(2);
            manager.SetStagedRaceAmount(20);
            manager.RequestPlaceRaceBet();
            yield return null;
            Assert.AreEqual(130, shop.Balance);

            float cooldownEnd = Time.unscaledTime + shove.Settings.ShoveCooldown + 0.1f;
            while (Time.unscaledTime < cooldownEnd)
                yield return null;
            Vector3 stoolPos = victim.transform.position;
            MovePlayerNear(attacker, stoolPos + track.transform.forward * 1.0f);
            Assert.IsTrue(shove.ServerTryShove(victim.NetworkObjectId, -track.transform.forward), "경마 베팅석 동료 밀치기 성공");
            Assert.IsNull(manager.ActiveHorseRace, "베팅석 강제 해제");
            Assert.IsFalse(motor.MovementLocked);
            Assert.AreEqual(150, shop.Balance, "판매 중 강제 이탈 시 마권 환불");
            Assert.AreEqual(HorseRacePhase.Open, track.Phase, "마권이 모두 빠지면 카운트다운 취소");

            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator 헤드램프를_켜고_룰렛_휠과_경마_기계를_봐도_블룸_빛덩이가_생기지_않는다()
        {
            yield return StartLocalHostInLobby();
            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            yield return WaitUntil(() => manager != null && manager.RouletteTables.Count == 2 && manager.HorseRace != null, "카지노 대기");
            string capture = Environment.GetEnvironmentVariable("GH_CASINO_CAPTURE_DIR");

            NetworkObject player = LocalPlayer();
            PlayerLook look = player.GetComponent<PlayerLook>();
            Camera cam = look.PlayerCamera;
            PlayerHeadlamp lamp = player.GetComponent<PlayerHeadlamp>();
            Assert.IsNotNull(lamp, "플레이어 헤드램프");
            // 실제 게임처럼 헤드램프를 켠다(빛 + 빛줄기 메시 + 머리 추적은 PlayerHeadlamp 가 매 프레임 처리).
            var stateField = typeof(PlayerHeadlamp).GetField("_state", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            object state = stateField.GetValue(lamp);
            state.GetType().GetMethod("Toggle").Invoke(state, new object[] { true });
            for (int i = 0; i < 4; i++)
                yield return null;
            Assert.IsTrue(lamp.IsOn, "헤드램프 켜짐");

            // 2026-12-14 제보: 헤드램프를 켜고 룰렛 휠을 보면 화면 가운데에 큰 블룸 빛덩이가 생겼다.
            var views = new List<(string Name, Vector3 Target, Vector3 Stand)>();
            foreach (CasinoRouletteTable t in manager.RouletteTables)
            {
                Vector3 wheel = t.transform.TransformPoint(new Vector3(CasinoRouletteTable.WheelCenterX, 1.0f, 0f));
                for (int a = 0; a < 8; a++)
                {
                    float ang = a * 45f * Mathf.Deg2Rad;
                    foreach (float dist in new[] { 1.1f, 1.8f, 2.6f })
                        views.Add(($"{t.name} a{a * 45} d{dist:0.0}", wheel, wheel + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * dist));
                }
            }
            Vector3 trackTop = manager.HorseRace.transform.TransformPoint(new Vector3(0f, CasinoHorseRaceTrack.CabinetTopY + 0.06f, 0f));
            for (int a = 4; a < 8; a++)
            {
                float ang = a * 45f * Mathf.Deg2Rad;
                views.Add(($"HorseRace a{a * 45}", trackTop, trackTop + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 2.2f));
            }

            float worst = 0f;
            string worstName = string.Empty;
            foreach ((string name, Vector3 target, Vector3 stand) in views)
            {
                yield return AimPlayerAt(player, look, stand, target);
                float blown = MeasureCenterGlare(cam, null, null);
                if (blown > worst)
                {
                    worst = blown;
                    worstName = name;
                }
                if (!string.IsNullOrEmpty(capture) && name.Contains(" a0 d1.8"))
                    MeasureCenterGlare(cam, capture, $"casino-headlamp-{name.Replace(' ', '_')}.png");
            }
            Debug.Log($"[CasinoGlare] worst blown-out ratio at screen center = {worst:P2} ({worstName})");
            if (!string.IsNullOrEmpty(capture) && !string.IsNullOrEmpty(worstName))
            {
                (string n, Vector3 tg, Vector3 st) = views.Find(v => v.Name == worstName);
                yield return AimPlayerAt(player, look, st, tg);
                MeasureCenterGlare(cam, capture, "casino-glare-worst.png");
            }
            Assert.Less(worst, 0.03f, $"헤드램프로 카지노 소품을 비추면 화면 가운데가 하얗게 날아가면 안 된다 — 최악 {worst:P1} ({worstName})");
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator 블룸_빛덩이_안전장치_StopNaN_블룸클램프_무광_금속이_켜져_있다()
        {
            yield return StartLocalHostInLobby();
            CasinoLobbyManager manager = Object.FindFirstObjectByType<CasinoLobbyManager>();
            yield return WaitUntil(() => manager != null && manager.RouletteTables.Count == 2 && manager.HorseRace != null, "카지노 대기");
            for (int i = 0; i < 4; i++)
                yield return null;

            // 2026-12-14 제보(휠 위 눈뽕): 한 픽셀의 NaN·극단 HDR 값이 로비 블룸(클램프 65472)을 타고 화면을 덮었다.
            Camera cam = LocalPlayer().GetComponent<PlayerLook>().PlayerCamera;
            Assert.IsTrue(cam.GetUniversalAdditionalCameraData().stopNaN, "플레이어 카메라 Stop NaN 이 켜져 있어야 한다");

            bool foundLobbyBloom = false;
            foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v.sharedProfile == null || v.sharedProfile.name != "PP_CasinoLobby")
                    continue;
                Assert.IsTrue(v.sharedProfile.TryGet(out Bloom bloom));
                Assert.IsTrue(bloom.clamp.overrideState, "로비 블룸 클램프를 직접 지정");
                Assert.LessOrEqual(bloom.clamp.value, 60f, "로비 블룸 클램프 상한");
                foundLobbyBloom = true;
            }
            Assert.IsTrue(foundLobbyBloom, "PP_CasinoLobby 볼륨");

            foreach (CasinoRouletteTable table in manager.RouletteTables)
            {
                foreach (Material m in table.GetComponent<MeshRenderer>().sharedMaterials)
                {
                    if (m != null && m.name.Contains("Gold"))
                        Assert.LessOrEqual(m.GetFloat("_Smoothness"), 0.45f, $"{table.name} 장식 금 재질은 무광으로 교체");
                }
                Vector3 wheel = table.transform.TransformPoint(new Vector3(CasinoRouletteTable.WheelCenterX, 1.0f, 0f));
                foreach (Light light in table.GetComponentsInChildren<Light>(true))
                {
                    if (light.enabled && light.gameObject.activeInHierarchy)
                        Assert.Greater(Vector3.Distance(light.transform.position, wheel), 1.2f, $"{table.name} 휠 가까이 켜진 광원 {light.name}");
                }
                AssertNoGlossyMetal(table.transform.Find("RouletteLiveVisuals"));
            }
            AssertNoGlossyMetal(manager.HorseRace.transform.Find("HorseRaceLiveVisuals"));
            foreach (Light light in manager.HorseRace.GetComponentsInChildren<Light>(true))
                Assert.AreEqual(LightShadows.None, light.shadows, $"경마 런타임 광원 {light.name} 은 그림자 맵을 쓰지 않는다");
            Assert.IsEmpty(_exceptions, "예외:\n" + string.Join("\n---\n", _exceptions));
        }

        /// <summary>상시 보이는 런타임 재질은 금속 매끈도 0.65 이하, 발광 휘도 1.6 이하여야 한다(축하 연출 풀은 제외).</summary>
        private static void AssertNoGlossyMetal(Transform root)
        {
            Assert.IsNotNull(root);
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.parent != null && r.transform.parent.name == "TableCelebrationFx")
                    continue;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null)
                        continue;
                    float metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                    float smooth = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0f;
                    if (metallic > 0.5f)
                        Assert.LessOrEqual(smooth, 0.65f, $"{r.name}/{m.name} 금속 매끈도 과다");
                    if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor"))
                    {
                        Color e = m.GetColor("_EmissionColor");
                        float lum = 0.2126f * e.r + 0.7152f * e.g + 0.0722f * e.b;
                        Assert.LessOrEqual(lum, 1.6f, $"{r.name}/{m.name} 발광 과다");
                    }
                }
            }
        }

        /// <summary>플레이어를 서 있는 자리로 옮기고 몸·시선을 대상으로 돌린 뒤 머리 추적·빛줄기가 갱신되도록 몇 프레임 기다린다.</summary>
        private static IEnumerator AimPlayerAt(NetworkObject player, PlayerLook look, Vector3 stand, Vector3 target)
        {
            stand.y = 0.05f;
            Vector3 flat = target - stand;
            flat.y = 0f;
            Quaternion yaw = Quaternion.LookRotation(flat.normalized, Vector3.up);
            player.GetComponent<PlayerMotor>().Teleport(stand, yaw);
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++)
            {
                Vector3 eye = look.PlayerCamera.transform.position;
                Vector3 d = target - eye;
                float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                look.SetPitchImmediate(pitch);
                yield return null;
            }
        }

        /// <summary>현재 플레이어 카메라 그대로 렌더해 화면 가운데 반경 200px 안 RGB 245 이상 픽셀 비율을 잰다.</summary>
        private static float MeasureCenterGlare(Camera cam, string dir, string fileName)
        {
            const int width = 1280;
            const int height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            try
            {
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    tex.Apply();
                    Color32[] px = tex.GetPixels32();
                    int total = 0;
                    int blown = 0;
                    for (int y = -200; y <= 200; y += 3)
                    {
                        for (int x = -200; x <= 200; x += 3)
                        {
                            if (x * x + y * y > 200 * 200)
                                continue;
                            Color32 c = px[(height / 2 + y) * width + width / 2 + x];
                            total++;
                            if (c.r >= 245 && c.g >= 245 && c.b >= 245)
                                blown++;
                        }
                    }
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllBytes(Path.Combine(dir, fileName), tex.EncodeToPNG());
                    }
                    return total > 0 ? blown / (float)total : 0f;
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
            }
        }

        // ───────────────────────── 보조 ─────────────────────────

        private static void CaptureFrame(Camera cam, Canvas overlay, string dir, string fileName)
        {
            const int width = 1920;
            const int height = 1080;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderMode prevMode = overlay != null ? overlay.renderMode : RenderMode.ScreenSpaceOverlay;
            Camera prevCam = overlay != null ? overlay.worldCamera : null;
            float prevDist = overlay != null ? overlay.planeDistance : 100f;
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            try
            {
                if (overlay != null)
                {
                    overlay.renderMode = RenderMode.ScreenSpaceCamera;
                    overlay.worldCamera = cam;
                    overlay.planeDistance = 0.18f;
                    Canvas.ForceUpdateCanvases();
                    foreach (Graphic g in overlay.GetComponentsInChildren<Graphic>(true))
                        g.SetAllDirty();
                    Canvas.ForceUpdateCanvases();
                }
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    tex.Apply();
                    Color32[] pixels = tex.GetPixels32();
                    int nonDark = 0;
                    int magenta = 0;
                    for (int i = 0; i < pixels.Length; i += 37)
                    {
                        Color32 p = pixels[i];
                        if (p.r > 20 || p.g > 20 || p.b > 20)
                            nonDark++;
                        if (p.r > 240 && p.g < 30 && p.b > 240)
                            magenta++;
                    }
                    Assert.Greater(nonDark, 50, $"{fileName} 렌더 결과가 비어 있습니다");
                    Assert.Less(magenta, 40, $"{fileName} 셰이더 오류(분홍) 픽셀");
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
