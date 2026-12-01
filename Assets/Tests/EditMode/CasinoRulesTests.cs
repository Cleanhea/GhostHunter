using System.Collections.Generic;
using System.Linq;
using GhostHunter.Gameplay.Casino;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 카지노 슬롯머신·6덱 블랙잭 순수 규칙, 절차적 아트 생성, 설정 에셋 및 InGameLobby 씬 배선을 검증한다.
    /// </summary>
    public sealed class CasinoRulesTests
    {
        [Test]
        public void 슬롯_3매치와_두더지_WILD와_체리2개_배당을_정확히_계산한다()
        {
            SlotSpinOutcome classicSeven = SlotMachineRules.Evaluate(
                SlotMachineTier.Classic, 10, SlotSymbol.Seven, SlotSymbol.Seven, SlotSymbol.Seven);
            Assert.AreEqual(77, classicSeven.Multiplier);
            Assert.AreEqual(770, classicSeven.Payout);
            Assert.AreEqual(SlotWinTier.Jackpot, classicSeven.WinTier);

            SlotSpinOutcome vipSevenWild = SlotMachineRules.Evaluate(
                SlotMachineTier.Vip, 25, SlotSymbol.Seven, SlotSymbol.Mole, SlotSymbol.Seven);
            Assert.AreEqual(100, vipSevenWild.Multiplier);
            Assert.AreEqual(2500, vipSevenWild.Payout);
            Assert.AreEqual(SlotWinTier.Jackpot, vipSevenWild.WinTier);
            Assert.AreEqual(SlotSymbol.Seven, vipSevenWild.MatchedSymbol);

            SlotSpinOutcome tripleMole = SlotMachineRules.Evaluate(
                SlotMachineTier.Classic, 5, SlotSymbol.Mole, SlotSymbol.Mole, SlotSymbol.Mole);
            Assert.AreEqual(30, tripleMole.Multiplier);
            Assert.AreEqual(150, tripleMole.Payout);
            Assert.AreEqual(SlotWinTier.Big, tripleMole.WinTier);

            SlotSpinOutcome doubleWildDiamond = SlotMachineRules.Evaluate(
                SlotMachineTier.Vip, 10, SlotSymbol.Mole, SlotSymbol.Diamond, SlotSymbol.Mole);
            Assert.AreEqual(50, doubleWildDiamond.Multiplier);
            Assert.AreEqual(500, doubleWildDiamond.Payout);
            Assert.AreEqual(SlotSymbol.Diamond, doubleWildDiamond.MatchedSymbol);

            SlotSpinOutcome twoCherries = SlotMachineRules.Evaluate(
                SlotMachineTier.Classic, 5, SlotSymbol.Cherry, SlotSymbol.Bell, SlotSymbol.Cherry);
            Assert.AreEqual(1, twoCherries.Multiplier);
            Assert.AreEqual(5, twoCherries.Payout);
            Assert.IsTrue(twoCherries.IsTwoCherry);
            Assert.AreEqual(SlotWinTier.Small, twoCherries.WinTier);

            SlotSpinOutcome miss = SlotMachineRules.Evaluate(
                SlotMachineTier.Classic, 5, SlotSymbol.Mole, SlotSymbol.Seven, SlotSymbol.Clover);
            Assert.AreEqual(0, miss.Multiplier);
            Assert.AreEqual(0, miss.Payout);
            Assert.AreEqual(SlotWinTier.None, miss.WinTier);
        }

        [Test]
        public void 슬롯_서스펜스_조건은_고액_심볼_쌍과_WILD에서만_발동한다()
        {
            Assert.IsTrue(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Seven, SlotSymbol.Seven));
            Assert.IsTrue(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Diamond, SlotSymbol.Mole));
            Assert.IsTrue(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Mole, SlotSymbol.Bell));
            Assert.IsTrue(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Mole, SlotSymbol.Mole));

            Assert.IsTrue(SlotMachineRules.TryGetAnticipationTarget(SlotSymbol.Seven, SlotSymbol.Seven, out SlotSymbol tSeven));
            Assert.AreEqual(SlotSymbol.Seven, tSeven);
            Assert.IsTrue(SlotMachineRules.TryGetAnticipationTarget(SlotSymbol.Diamond, SlotSymbol.Mole, out SlotSymbol tDia));
            Assert.AreEqual(SlotSymbol.Diamond, tDia);
            Assert.IsTrue(SlotMachineRules.TryGetAnticipationTarget(SlotSymbol.Mole, SlotSymbol.Bell, out SlotSymbol tBell));
            Assert.AreEqual(SlotSymbol.Bell, tBell);
            Assert.IsTrue(SlotMachineRules.TryGetAnticipationTarget(SlotSymbol.Mole, SlotSymbol.Mole, out SlotSymbol tWilds));
            Assert.AreEqual(SlotSymbol.Seven, tWilds);

            Assert.IsFalse(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Cherry, SlotSymbol.Cherry));
            Assert.IsFalse(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Bar, SlotSymbol.Bar));
            Assert.IsFalse(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Mole, SlotSymbol.Bar));
            Assert.IsFalse(SlotMachineRules.ShouldTriggerAnticipation(SlotSymbol.Seven, SlotSymbol.Diamond));
            Assert.IsFalse(SlotMachineRules.TryGetAnticipationTarget(SlotSymbol.Seven, SlotSymbol.Diamond, out _));
        }

        [Test]
        public void 슬롯_Classic과_VIP_기대_환수율이_공정한_카지노_범위에_있다()
        {
            double classicRtp = SlotMachineRules.ComputeExactRtp(SlotMachineTier.Classic);
            double vipRtp = SlotMachineRules.ComputeExactRtp(SlotMachineTier.Vip);

            Assert.That(classicRtp, Is.InRange(0.92, 1.03), $"Classic RTP={classicRtp:P2}");
            Assert.That(vipRtp, Is.InRange(0.92, 1.03), $"VIP RTP={vipRtp:P2}");
        }

        [Test]
        public void 블랙잭_핸드_평가와_소프트_에이스와_S17_규칙이_정확하다()
        {
            var natural = new[]
            {
                new PlayingCard(CardSuit.Spades, CardRank.Ace),
                new PlayingCard(CardSuit.Hearts, CardRank.King),
            };
            HandEvaluation natEval = BlackjackRules.EvaluateHand(natural);
            Assert.AreEqual(21, natEval.Total);
            Assert.IsTrue(natEval.IsNaturalBlackjack);
            Assert.AreEqual("BJ 21", natEval.DisplayLabel);

            HandEvaluation split21 = BlackjackRules.EvaluateHand(natural, isSplitHand: true);
            Assert.AreEqual(21, split21.Total);
            Assert.IsFalse(split21.IsNaturalBlackjack);

            var soft17 = new[]
            {
                new PlayingCard(CardSuit.Clubs, CardRank.Ace),
                new PlayingCard(CardSuit.Diamonds, CardRank.Six),
            };
            HandEvaluation s17 = BlackjackRules.EvaluateHand(soft17);
            Assert.AreEqual(17, s17.Total);
            Assert.IsTrue(s17.IsSoft);
            Assert.AreEqual("7 / 17", s17.DisplayLabel);
            Assert.IsFalse(BlackjackRules.DealerMustHit(soft17), "S17: 소프트 17에서 딜러는 스탠드한다");

            var soft16 = new[]
            {
                new PlayingCard(CardSuit.Clubs, CardRank.Ace),
                new PlayingCard(CardSuit.Diamonds, CardRank.Five),
            };
            Assert.IsTrue(BlackjackRules.DealerMustHit(soft16));

            var bust = new[]
            {
                new PlayingCard(CardSuit.Spades, CardRank.Ten),
                new PlayingCard(CardSuit.Hearts, CardRank.Nine),
                new PlayingCard(CardSuit.Clubs, CardRank.Five),
            };
            HandEvaluation bustEval = BlackjackRules.EvaluateHand(bust);
            Assert.AreEqual(24, bustEval.Total);
            Assert.IsTrue(bustEval.IsBust);
        }

        [Test]
        public void 블랙잭_정산과_더블_스플릿_인슈어런스_서렌더_규칙이_정확하다()
        {
            var playerBj = new[] { new PlayingCard(CardSuit.Spades, CardRank.Ace), new PlayingCard(CardSuit.Hearts, CardRank.Jack) };
            var dealer20 = new[] { new PlayingCard(CardSuit.Clubs, CardRank.Queen), new PlayingCard(CardSuit.Diamonds, CardRank.Ten) };
            var dealerBj = new[] { new PlayingCard(CardSuit.Diamonds, CardRank.Ace), new PlayingCard(CardSuit.Clubs, CardRank.King) };
            var dealerBust = new[]
            {
                new PlayingCard(CardSuit.Spades, CardRank.Ten),
                new PlayingCard(CardSuit.Hearts, CardRank.Six),
                new PlayingCard(CardSuit.Clubs, CardRank.Ten),
            };
            var player18 = new[] { new PlayingCard(CardSuit.Hearts, CardRank.Ten), new PlayingCard(CardSuit.Spades, CardRank.Eight) };
            var pairTens = new[] { new PlayingCard(CardSuit.Spades, CardRank.Ten), new PlayingCard(CardSuit.Hearts, CardRank.King) };

            Assert.AreEqual((BlackjackHandOutcome.Blackjack, 25),
                BlackjackRules.SettleHand(playerBj, 10, false, false, dealer20));
            Assert.AreEqual((BlackjackHandOutcome.Push, 10),
                BlackjackRules.SettleHand(playerBj, 10, false, false, dealerBj));
            Assert.AreEqual((BlackjackHandOutcome.Win, 20),
                BlackjackRules.SettleHand(player18, 10, false, false, dealerBust));
            Assert.AreEqual((BlackjackHandOutcome.Lose, 0),
                BlackjackRules.SettleHand(player18, 10, false, false, dealer20));
            Assert.AreEqual((BlackjackHandOutcome.Surrender, 5),
                BlackjackRules.SettleHand(player18, 10, false, true, dealer20));

            Assert.AreEqual(5, BlackjackRules.InsuranceCost(10));
            Assert.AreEqual(1, BlackjackRules.InsuranceCost(1));
            Assert.AreEqual(15, BlackjackRules.InsurancePayout(5, dealerNaturalBlackjack: true));
            Assert.AreEqual(0, BlackjackRules.InsurancePayout(5, dealerNaturalBlackjack: false));

            Assert.IsTrue(BlackjackRules.CanDoubleDown(player18, 10, 10));
            Assert.IsFalse(BlackjackRules.CanDoubleDown(player18, 10, 9));
            Assert.IsTrue(BlackjackRules.CanSplit(pairTens, false, 10, 10));
            Assert.IsFalse(BlackjackRules.CanSplit(pairTens, true, 10, 100));
            Assert.IsTrue(BlackjackRules.CanSurrender(player18, false, 2));
            Assert.IsFalse(BlackjackRules.CanSurrender(player18, false, 1));

            // 6덱 슈 312장 무결성 + 1바이트 카드 직렬화 왕복.
            for (byte code = 0; code < 52; code++)
                Assert.AreEqual(code, PlayingCard.FromByte(code).ToByte());

            var shoe = new List<PlayingCard>();
            BlackjackRules.BuildShuffledShoe(shoe, 6, new System.Random(12345));
            Assert.AreEqual(312, shoe.Count);
            int[] counts = new int[52];
            for (int i = 0; i < shoe.Count; i++)
                counts[shoe[i].ToByte()]++;
            for (int c = 0; c < 52; c++)
                Assert.AreEqual(6, counts[c], $"카드 코드 {c} 매수");
        }

        [Test]
        public void 절차적_아트_제너레이터가_52장_카드와_심볼과_릴스트립과_칩을_정상_생성하고_해제한다()
        {
            using var art = new CasinoArtGenerator();

            Assert.IsNotNull(art.GetCardBackTexture());
            Assert.IsNotNull(art.GetCardBackSprite());
            for (byte code = 0; code < 52; code++)
            {
                PlayingCard card = PlayingCard.FromByte(code);
                Texture2D tex = art.GetCardTexture(card);
                Assert.IsNotNull(tex);
                Assert.AreEqual(CasinoArtGenerator.CardWidth, tex.width);
                Assert.AreEqual(CasinoArtGenerator.CardHeight, tex.height);
                Assert.IsNotNull(art.GetCardSprite(card));
            }

            for (int i = 0; i < SlotMachineRules.SymbolCount; i++)
                Assert.IsNotNull(art.GetSymbolSprite((SlotSymbol)i));

            Texture2D strip = art.GetReelStripTexture();
            Assert.IsNotNull(strip);
            Assert.AreEqual(CasinoArtGenerator.SymbolSize, strip.width);
            Assert.AreEqual(CasinoArtGenerator.SymbolSize * SlotMachineRules.SymbolCount, strip.height);
            Assert.AreEqual(TextureWrapMode.Repeat, strip.wrapMode);

            Texture2D felt = art.GetBlackjackFeltTexture();
            Assert.IsNotNull(felt);
            Assert.AreEqual(1024, felt.width);
            Assert.AreEqual(512, felt.height);

            foreach (int denom in new[] { 1, 5, 10, 25, 50, 100 })
                Assert.IsNotNull(art.GetChipSprite(denom));
            Assert.IsNotNull(art.GetRoundedPanelSprite());
            Assert.IsNotNull(art.GetRoundedBorderSprite());
            Assert.IsNotNull(art.GetCircleSprite());
        }

        [Test]
        public void 카지노_설정과_InGameLobby_씬_배선이_완전하다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CasinoSettings>("Assets/Settings/Gameplay/CasinoSettings_Default.asset");
            Assert.IsNotNull(settings, "CasinoSettings_Default.asset 을 로드할 수 있어야 한다");
            Assert.GreaterOrEqual(settings.ClassicSlotBets.Length, 4);
            Assert.GreaterOrEqual(settings.VipSlotBets.Length, 4);
            Assert.AreEqual(6, settings.BlackjackDeckCount);
            Assert.Greater(settings.BlackjackDealCardInterval, 0f);
            Assert.Greater(settings.BlackjackDealCompleteHold, 0f);

            const string scenePath = "Assets/Scenes/InGameLobby.unity";
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedHere = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                openedHere = true;
            }

            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                CasinoSlotMachine[] slots = roots.SelectMany(r => r.GetComponentsInChildren<CasinoSlotMachine>(true)).ToArray();
                CasinoBlackjackTable[] tables = roots.SelectMany(r => r.GetComponentsInChildren<CasinoBlackjackTable>(true)).ToArray();
                CasinoLobbyManager[] managers = roots.SelectMany(r => r.GetComponentsInChildren<CasinoLobbyManager>(true)).ToArray();
                CasinoHudController[] huds = roots.SelectMany(r => r.GetComponentsInChildren<CasinoHudController>(true)).ToArray();

                Assert.AreEqual(16, slots.Length, "카지노 홀 슬롯머신 16대");
                Assert.AreEqual(8, slots.Count(s => s.Tier == SlotMachineTier.Classic), "빨강 Classic 슬롯 8대");
                Assert.AreEqual(8, slots.Count(s => s.Tier == SlotMachineTier.Vip), "파랑 VIP 슬롯 8대");
                foreach (CasinoSlotMachine s in slots)
                    Assert.IsNotNull(s.GetComponent<Collider>(), s.name);

                Assert.AreEqual(2, tables.Length, "블랙잭 테이블 2대");
                foreach (CasinoBlackjackTable t in tables)
                    Assert.IsNotNull(t.GetComponent<Collider>(), t.name);

                Assert.AreEqual(1, managers.Length, "CasinoLobbyManager 1개");
                SerializedProperty settingsProp = new SerializedObject(managers[0]).FindProperty("_settings");
                Assert.AreEqual(settings, settingsProp.objectReferenceValue, "CasinoLobbyManager._settings 배선");

                Assert.AreEqual(1, huds.Length, "CasinoHudController 1개");
            }
            finally
            {
                if (openedHere && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void 카지노_연출_디렉터가_서스펜스_블룸과_당첨_화면뒤집기와_즉시복구를_정확히_수행한다()
        {
            var host = new GameObject("JuiceDirectorTestHost");
            try
            {
                using var director = new CasinoJuiceDirector(host.transform, sound: null);

                int cutInCount = 0;
                int confettiCount = 0;
                director.CutInTriggered += _ => cutInCount++;
                director.ConfettiBurstRequested += (count, _) => confettiCount += count;

                // 1) 초기 대기 상태: Volume 비활성(로비 렌더 무영향).
                Assert.AreEqual(0f, director.VolumeWeight, 0.001f);
                Assert.IsFalse(director.IsScreenFlipped);

                // 2) 서스펜스 긴장감: 블룸·Volume 가중치 상승 + FOV 줌인.
                for (int i = 0; i < 12; i++)
                {
                    director.SetTension(1f, "3RD REEL!");
                    director.Tick(0.03f, isSeated: true);
                }
                Assert.Greater(director.VolumeWeight, 0.75f, "서스펜스 중 URP Volume 가중치가 올라야 한다");
                Assert.Greater(director.ActiveBloomIntensity, 2.2f, "서스펜스 중 Bloom 이 강하게 올라야 한다");
                Assert.Less(director.FovOffset, -4.0f, "서스펜스 중 FOV 가 줌인돼야 한다");

                // 3) 잭팟 폭주: 히트프리즈 이후 실제 180° 화면 반전(IsScreenFlipped) 진입.
                director.TriggerWinCelebration(CasinoWinIntensity.Jackpot, "JACKPOT 777!!", "77x", 770, 77);
                Assert.AreEqual(1, cutInCount);
                Assert.Greater(confettiCount, 20);

                bool sawFlip = false;
                float peakBloom = 0f;
                for (int i = 0; i < 40; i++)
                {
                    director.Tick(0.03f, isSeated: true);
                    if (director.IsScreenFlipped)
                        sawFlip = true;
                    if (director.ActiveBloomIntensity > peakBloom)
                        peakBloom = director.ActiveBloomIntensity;
                }
                Assert.IsTrue(sawFlip, "잭팟 연출 중 카메라가 180° 화면 반전 상태에 도달해야 한다");
                Assert.Greater(peakBloom, 3.2f, "잭팟 연출 중 블룸이 3.2 이상 치솟아야 한다");

                // 4) 자리 이탈 시 즉시 원상 복구.
                director.ResetImmediate();
                Assert.AreEqual(0f, director.VolumeWeight, 0.001f);
                Assert.AreEqual(0f, director.CurrentRollDegrees, 0.001f);
                Assert.AreEqual(0f, director.FovOffset, 0.001f);
                Assert.IsFalse(director.IsScreenFlipped);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
