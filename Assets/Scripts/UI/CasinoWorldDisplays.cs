using System;
using System.Collections.Generic;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.UI
{
    /// <summary>
    /// 3D 카지노 기기(슬롯 16대)와 3D 블랙잭 테이블(2대) 표면에 부착되는 고가독성 World-Space 표시부.
    /// 둥근 금테 박스를 전부 제거하고, 큰 숫자 위계(48px 점수 · 좌측 직선 강조바 · 무테두리 대형 승패 타이포)로
    /// 3D 테이블 진행 상황을 0.1초 만에 판독할 수 있게 한다.
    /// </summary>
    internal sealed partial class CasinoWorldDisplays : IDisposable
    {
        private sealed class SlotWorldView
        {
            public CasinoSlotMachine Machine;
            public GameObject Root;
            public Image LedBg;
            public Image LedAccent;
            public Text LedMainText;
            public Text LedSubText;
            public readonly List<Text> DeckLabels = new();
        }

        private sealed class BlackjackWorldView
        {
            public CasinoBlackjackTable Table;
            public GameObject Root;
            public Image DealerBg;
            public Image DealerAccent;
            public Text DealerScoreText;
            public Text ShoeText;
            public Text CenterCalloutText;
            public readonly GameObject[] SeatRoots = new GameObject[CasinoBlackjackTable.MaxSeats];
            public readonly Image[] SeatBgs = new Image[CasinoBlackjackTable.MaxSeats];
            public readonly Image[] SeatAccents = new Image[CasinoBlackjackTable.MaxSeats];
            public readonly Text[] SeatScoreTexts = new Text[CasinoBlackjackTable.MaxSeats];
            public readonly Text[] SeatMetaTexts = new Text[CasinoBlackjackTable.MaxSeats];
        }

        private readonly CasinoLobbyManager _manager;
        private readonly List<SlotWorldView> _slotViews = new();
        private readonly List<BlackjackWorldView> _bjViews = new();

        public CasinoWorldDisplays(CasinoLobbyManager manager)
        {
            _manager = manager;

            for (int i = 0; i < manager.SlotMachines.Count; i++)
                _slotViews.Add(BuildSlotView(manager.SlotMachines[i]));

            for (int i = 0; i < manager.BlackjackTables.Count; i++)
                _bjViews.Add(BuildBlackjackView(manager.BlackjackTables[i]));

            BuildRouletteAndRaceViews();
        }

        public void Tick()
        {
            if (_manager == null)
                return;

            for (int i = 0; i < _slotViews.Count; i++)
                UpdateSlotView(_slotViews[i]);

            for (int i = 0; i < _bjViews.Count; i++)
                UpdateBlackjackView(_bjViews[i]);

            TickRouletteAndRaceViews();
        }

        public void Dispose()
        {
            for (int i = 0; i < _slotViews.Count; i++)
                DestroyObj(_slotViews[i].Root);
            _slotViews.Clear();

            for (int i = 0; i < _bjViews.Count; i++)
                DestroyObj(_bjViews[i].Root);
            _bjViews.Clear();

            DisposeRouletteAndRaceViews();
        }

        // ───────────────────────── 3D 슬롯머신 LED + 데크 라벨 ─────────────────────────

        private SlotWorldView BuildSlotView(CasinoSlotMachine machine)
        {
            var root = new GameObject("SlotWorldDisplays");
            root.transform.SetParent(machine.transform, false);

            // 직각 다크-글라스 LED 전광판(테두리 박스 대신 깔끔한 하단 컬러 라인 1줄).
            Pose ledPose = machine.GetLedDisplayPose();
            Canvas ledCanvas = CreateWorldCanvas("LedCanvas", root.transform, 580f, 82f, 0.001f);
            ledCanvas.transform.SetPositionAndRotation(ledPose.position, ledPose.rotation);

            Image bg = CasinoUiTheme.CreateSolid("LedBg", ledCanvas.transform, new Color(0.05f, 0.05f, 0.07f, 0.94f));
            CasinoUiTheme.Fill(bg.rectTransform);

            Image accent = CasinoUiTheme.CreateSolid("LedAccent", bg.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(accent.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f));

            Text main = CasinoUiTheme.CreateText(
                "LedMain", bg.transform,
                machine.Tier == SlotMachineTier.Vip ? "VIP · 100×" : "CLASSIC · 77×",
                28, CasinoUiTheme.Paper, TextAnchor.UpperCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(main.rectTransform, new Vector2(0f, 0.42f), Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, -6f));

            Text sub = CasinoUiTheme.CreateText(
                "LedSub", bg.transform, "E 참여 · 두더지 WILD", 18, CasinoUiTheme.PaperDim, TextAnchor.LowerCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(sub.rectTransform, Vector2.zero, new Vector2(1f, 0.46f), new Vector2(10f, 8f), new Vector2(-10f, 0f));

            var view = new SlotWorldView
            {
                Machine = machine,
                Root = root,
                LedBg = bg,
                LedAccent = accent,
                LedMainText = main,
                LedSubText = sub,
            };

            int[] bets = _manager.Settings.GetSlotBets(machine.Tier);
            for (int i = 0; i < 4 && i < bets.Length; i++)
            {
                if (machine.TryGetDeckButtonPose(Slot3DControlKind.BetButton, i, out Vector3 p, out Quaternion r))
                    view.DeckLabels.Add(CreateDeckCapLabel(root.transform, $"CapBet_{i}", p, r, $"${bets[i]}", 28, CasinoUiTheme.Paper));
            }
            if (machine.TryGetDeckButtonPose(Slot3DControlKind.AutoButton, 0, out Vector3 ap, out Quaternion ar))
                view.DeckLabels.Add(CreateDeckCapLabel(root.transform, "CapAuto", ap, ar, "AUTO", 22, CasinoUiTheme.Paper));
            if (machine.TryGetDeckButtonPose(Slot3DControlKind.SpinButton, 0, out Vector3 sp, out Quaternion sr))
                view.DeckLabels.Add(CreateDeckCapLabel(root.transform, "CapSpin", sp, sr, "SPIN", 28, CasinoUiTheme.DarkText));

            return view;
        }

        private void UpdateSlotView(SlotWorldView v)
        {
            CasinoSlotMachine m = v.Machine;
            if (m == null)
                return;

            bool isActiveLocal = _manager.ActiveSlot == m;
            if (m.IsAnticipating)
            {
                v.LedBg.color = new Color(0.24f, 0.12f, 0.03f, 0.96f);
                v.LedAccent.color = CasinoUiTheme.WarmAmber;
                v.LedMainText.text = SlotMachineRules.TryGetAnticipationTarget(m.LastOutcome.Reel0, m.LastOutcome.Reel1, out SlotSymbol target)
                    && target != SlotSymbol.Seven
                    ? $"{SlotMachineRules.SymbolName(target)} ×3 찬스!"
                    : "잭팟 찬스!";
                v.LedMainText.color = CasinoUiTheme.WarmAmber;
                v.LedSubText.text = $"베팅 {CasinoUiTheme.FormatMoney(m.CurrentBet)}";
                v.LedSubText.color = CasinoUiTheme.Paper;
                return;
            }

            if (m.IsCelebrating)
            {
                SlotSpinOutcome o = m.LastOutcome;
                bool jp = o.WinTier == SlotWinTier.Jackpot;
                v.LedBg.color = jp ? CasinoUiTheme.WarmAmber : new Color(0.06f, 0.22f, 0.16f, 0.96f);
                v.LedAccent.color = jp ? CasinoUiTheme.Paper : CasinoUiTheme.CashMint;
                v.LedMainText.text = jp
                    ? $"JACKPOT  +{CasinoUiTheme.FormatMoney(o.Payout)}"
                    : o.IsTwoCherry
                        ? $"체리 ×2  +{CasinoUiTheme.FormatMoney(o.Payout)}"
                        : $"{SlotMachineRules.SymbolName(o.MatchedSymbol)} ×3  +{CasinoUiTheme.FormatMoney(o.Payout)}";
                v.LedMainText.color = jp ? CasinoUiTheme.DarkText : CasinoUiTheme.CashMint;
                v.LedSubText.text = $"{o.Multiplier}×  ·  공금 {CasinoUiTheme.FormatMoney(_manager.SharedBalance)}";
                v.LedSubText.color = jp ? CasinoUiTheme.DarkText : CasinoUiTheme.Paper;
                return;
            }

            v.LedBg.color = new Color(0.05f, 0.05f, 0.07f, 0.94f);
            v.LedAccent.color = isActiveLocal ? CasinoUiTheme.CashMint
                : m.Tier == SlotMachineTier.Vip ? new Color(0.32f, 0.68f, 1f, 0.9f)
                : CasinoUiTheme.WarmAmber;
            v.LedSubText.color = CasinoUiTheme.PaperDim;

            if (m.IsSpinning)
            {
                v.LedMainText.text = "회전 중...";
                v.LedMainText.color = CasinoUiTheme.Paper;
                v.LedSubText.text = $"베팅 {CasinoUiTheme.FormatMoney(m.CurrentBet)}";
            }
            else if (isActiveLocal)
            {
                v.LedMainText.text = $"베팅 {CasinoUiTheme.FormatMoney(_manager.SelectedSlotBet)}";
                v.LedMainText.color = CasinoUiTheme.Paper;
                v.LedSubText.text = _manager.SlotAutoSpin ? "자동 회전 ON" : "레버 클릭 또는 [SPACE]";
            }
            else if (m.OccupantClientId != CasinoSlotMachine.NoOccupant)
            {
                v.LedMainText.text = m.OccupantName;
                v.LedMainText.color = CasinoUiTheme.Paper;
                v.LedSubText.text = "플레이 중";
            }
            else
            {
                v.LedMainText.text = m.Tier == SlotMachineTier.Vip ? "VIP · 100×" : "CLASSIC · 77×";
                v.LedMainText.color = CasinoUiTheme.Paper;
                v.LedSubText.text = "E 참여 · 두더지 WILD";
            }
        }

        // ───────────────────────── 3D 블랙잭 고가독성 점수 콜아웃 ─────────────────────────

        private BlackjackWorldView BuildBlackjackView(CasinoBlackjackTable table)
        {
            var root = new GameObject("BlackjackWorldDisplays");
            root.transform.SetParent(table.transform, false);

            // 착석자 시선과 거의 직각이 되도록 38° 기울여 글자가 일그러지지 않고 선명하게 읽힌다.
            Quaternion facePlayerRot = table.transform.rotation * Quaternion.Euler(38f, 180f, 0f);

            // 1) 딜러 점수 콜아웃 (카드 바로 옆, 큰 숫자 위계).
            Canvas dealerC = CreateWorldCanvas("DealerCallout", root.transform, 192f, 84f, 0.0010f);
            dealerC.transform.SetPositionAndRotation(table.GetDealerBadgeWorldPos(), facePlayerRot);
            Image dBg = CasinoUiTheme.CreateSolid("Bg", dealerC.transform, new Color(0.05f, 0.05f, 0.07f, 0.78f));
            CasinoUiTheme.Fill(dBg.rectTransform);
            Image dAcc = CasinoUiTheme.CreateSolid("Accent", dBg.transform, CasinoUiTheme.PaperFaint);
            CasinoUiTheme.SetRect(dAcc.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 0f));

            Text dCap = CasinoUiTheme.CreateText("Cap", dBg.transform, "딜러", 19, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(dCap.rectTransform, new Vector2(0f, 0.62f), Vector2.one, new Vector2(18f, 0f), new Vector2(-10f, -6f));

            Text dScore = CasinoUiTheme.CreateText("Score", dBg.transform, "-", 42, CasinoUiTheme.Paper, TextAnchor.LowerLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(dScore.rectTransform, Vector2.zero, new Vector2(1f, 0.68f), new Vector2(18f, 6f), new Vector2(-10f, 0f));

            // 2) 슈 잔여 매수 — 박스 없는 깔끔한 플로팅 텍스트.
            Canvas shoeC = CreateWorldCanvas("ShoeText", root.transform, 180f, 44f, 0.00095f);
            shoeC.transform.SetPositionAndRotation(table.GetShoeBadgeWorldPos(), facePlayerRot);
            Text shoeTxt = CasinoUiTheme.CreateText("Txt", shoeC.transform, "슈 312", 24, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.Fill(shoeTxt.rectTransform);

            // 3) 중앙 펠트 결과 콜아웃 — 박스 없이 굵은 타이포만 필요할 때(정산/인슈어런스) 띄운다.
            Canvas bannerC = CreateWorldCanvas("FeltCallout", root.transform, 640f, 92f, 0.00115f);
            bannerC.transform.SetPositionAndRotation(table.GetBannerWorldPos(), facePlayerRot);
            Text centerTxt = CasinoUiTheme.CreateText("Txt", bannerC.transform, string.Empty, 48, CasinoUiTheme.CashMint, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.Fill(centerTxt.rectTransform);

            var view = new BlackjackWorldView
            {
                Table = table,
                Root = root,
                DealerBg = dBg,
                DealerAccent = dAcc,
                DealerScoreText = dScore,
                ShoeText = shoeTxt,
                CenterCalloutText = centerTxt,
            };

            // 4) 4좌석 대형 점수 콜아웃(카드 좌측 여유 간격 배치 — 큰 숫자 44px + 1줄 이름/베팅).
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                Canvas sc = CreateWorldCanvas($"SeatCallout_{s}", root.transform, 200f, 92f, 0.00098f);
                sc.transform.SetPositionAndRotation(table.GetSeatBadgeWorldPos(s), facePlayerRot);
                Image sBg = CasinoUiTheme.CreateSolid("Bg", sc.transform, new Color(0.05f, 0.05f, 0.07f, 0.80f));
                CasinoUiTheme.Fill(sBg.rectTransform);
                Image sAcc = CasinoUiTheme.CreateSolid("Accent", sBg.transform, CasinoUiTheme.PaperFaint);
                CasinoUiTheme.SetRect(sAcc.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 0f));

                Text scoreTxt = CasinoUiTheme.CreateText("Score", sBg.transform, string.Empty, 46, CasinoUiTheme.Paper, TextAnchor.UpperLeft, bold: true, shadow: false);
                CasinoUiTheme.SetRect(scoreTxt.rectTransform, new Vector2(0f, 0.34f), Vector2.one, new Vector2(18f, 0f), new Vector2(-10f, -4f));

                Text metaTxt = CasinoUiTheme.CreateText("Meta", sBg.transform, string.Empty, 20, CasinoUiTheme.PaperDim, TextAnchor.LowerLeft, bold: true, shadow: false);
                CasinoUiTheme.SetRect(metaTxt.rectTransform, Vector2.zero, new Vector2(1f, 0.38f), new Vector2(18f, 6f), new Vector2(-10f, 0f));

                sc.gameObject.SetActive(false);
                view.SeatRoots[s] = sc.gameObject;
                view.SeatBgs[s] = sBg;
                view.SeatAccents[s] = sAcc;
                view.SeatScoreTexts[s] = scoreTxt;
                view.SeatMetaTexts[s] = metaTxt;
            }

            return view;
        }

        private void UpdateBlackjackView(BlackjackWorldView v)
        {
            CasinoBlackjackTable t = v.Table;
            if (t == null)
                return;

            v.ShoeText.text = $"슈 {t.ShoeRemaining}";

            // 딜러 점수.
            bool showDealer = t.DealerCards.Count > 0;
            v.DealerBg.gameObject.SetActive(showDealer);
            if (showDealer)
            {
                if (!t.DealerHoleRevealed && t.DealerCards.Count >= 2)
                {
                    v.DealerScoreText.text = $"{t.DealerCards[0].BlackjackValue} + ?";
                    v.DealerScoreText.color = CasinoUiTheme.Paper;
                    v.DealerAccent.color = CasinoUiTheme.PaperFaint;
                }
                else
                {
                    HandEvaluation dEval = BlackjackRules.EvaluateHand(t.DealerCards);
                    v.DealerScoreText.text = dEval.IsBust ? $"BUST {dEval.Total}" : dEval.DisplayLabel;
                    v.DealerScoreText.color = dEval.IsBust ? CasinoUiTheme.AlertRed
                        : dEval.IsNaturalBlackjack ? CasinoUiTheme.WarmAmber
                        : CasinoUiTheme.Paper;
                    v.DealerAccent.color = dEval.IsBust ? CasinoUiTheme.AlertRed
                        : dEval.IsNaturalBlackjack ? CasinoUiTheme.WarmAmber
                        : CasinoUiTheme.Paper;
                }
            }

            // 중앙 대형 콜아웃 — 배분·정산·인슈어런스처럼 즉각 주목이 필요할 때만 깔끔하게 표시.
            if (t.Phase == BlackjackPhase.Dealing && !string.IsNullOrEmpty(t.StatusBanner))
            {
                v.CenterCalloutText.text = t.StatusBanner;
                bool isBjBanner = t.StatusBanner.Contains("BLACKJACK");
                v.CenterCalloutText.color = isBjBanner ? CasinoUiTheme.WarmAmber : CasinoUiTheme.Paper;
            }
            else if (t.Phase == BlackjackPhase.Settled && !string.IsNullOrEmpty(t.StatusBanner))
            {
                v.CenterCalloutText.text = t.StatusBanner;
                int localSeat = t.FindSeatOf(_manager.LocalClientId);
                BlackjackHandOutcome lo = localSeat >= 0 ? t.Seats[localSeat].Hands[0].Outcome : BlackjackHandOutcome.None;
                v.CenterCalloutText.color = lo == BlackjackHandOutcome.Blackjack ? CasinoUiTheme.WarmAmber
                    : lo == BlackjackHandOutcome.Win ? CasinoUiTheme.CashMint
                    : (lo == BlackjackHandOutcome.Bust || lo == BlackjackHandOutcome.Lose) ? CasinoUiTheme.AlertRed
                    : CasinoUiTheme.Paper;
            }
            else if (t.Phase == BlackjackPhase.Insurance)
            {
                v.CenterCalloutText.text = "인슈어런스 (2:1)?";
                v.CenterCalloutText.color = CasinoUiTheme.WarmAmber;
            }
            else
            {
                v.CenterCalloutText.text = string.Empty;
            }

            // 4좌석 대형 점수 콜아웃.
            ulong localId = _manager.LocalClientId;
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                BlackjackSeatState seat = t.Seats[s];
                bool occupied = seat.IsOccupied;
                v.SeatRoots[s].SetActive(occupied);
                if (!occupied)
                    continue;

                bool isLocal = seat.OccupantClientId == localId;
                bool isTurn = t.Phase == BlackjackPhase.PlayerTurn && t.ActiveSeatIndex == s;
                string who = isLocal ? "나" : seat.OccupantName;

                if (t.Phase == BlackjackPhase.Betting)
                {
                    v.SeatScoreTexts[s].text = CasinoUiTheme.FormatMoney(seat.StagedBet);
                    v.SeatScoreTexts[s].fontSize = 40;
                    v.SeatScoreTexts[s].color = CasinoUiTheme.CashMint;
                    v.SeatMetaTexts[s].text = $"{who} · 베팅 대기";
                    v.SeatMetaTexts[s].color = CasinoUiTheme.PaperDim;
                    v.SeatAccents[s].color = isLocal ? CasinoUiTheme.CashMint : CasinoUiTheme.PaperFaint;
                    continue;
                }

                BlackjackHandState h0 = seat.Hands[0];
                if (h0.Bet <= 0)
                {
                    v.SeatScoreTexts[s].text = "-";
                    v.SeatMetaTexts[s].text = $"{who} · 관전";
                    v.SeatAccents[s].color = CasinoUiTheme.PaperFaint;
                    continue;
                }

                if (h0.Cards.Count == 0)
                {
                    v.SeatScoreTexts[s].fontSize = 44;
                    v.SeatScoreTexts[s].text = "-";
                    v.SeatScoreTexts[s].color = CasinoUiTheme.PaperDim;
                    v.SeatMetaTexts[s].text = $"{who} · 배분 대기";
                    v.SeatMetaTexts[s].color = CasinoUiTheme.PaperDim;
                    v.SeatAccents[s].color = isLocal ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperFaint;
                    continue;
                }

                HandEvaluation e0 = BlackjackRules.EvaluateHand(h0.Cards, seat.HasSplit);
                if (seat.HasSplit)
                {
                    HandEvaluation e1 = BlackjackRules.EvaluateHand(seat.Hands[1].Cards, true);
                    v.SeatScoreTexts[s].fontSize = 30;
                    v.SeatScoreTexts[s].text = $"{e0.DisplayLabel}  |  {e1.DisplayLabel}";
                    v.SeatScoreTexts[s].color = CasinoUiTheme.Paper;
                }
                else
                {
                    v.SeatScoreTexts[s].fontSize = e0.IsSoft && e0.Total < 21 ? 38 : 48;
                    v.SeatScoreTexts[s].text = e0.IsBust ? $"BUST {e0.Total}" : e0.DisplayLabel;
                    v.SeatScoreTexts[s].color = e0.IsBust ? CasinoUiTheme.AlertRed
                        : e0.IsNaturalBlackjack ? CasinoUiTheme.WarmAmber
                        : e0.Total == 21 ? CasinoUiTheme.CashMint
                        : CasinoUiTheme.Paper;
                }

                int totalBet = h0.Bet + seat.Hands[1].Bet;
                if (t.Phase == BlackjackPhase.Settled && h0.Outcome != BlackjackHandOutcome.None)
                {
                    int totalPay = h0.Payout + seat.Hands[1].Payout + seat.InsurancePayout;
                    if (totalPay > 0)
                    {
                        v.SeatMetaTexts[s].text = $"{who} · +{CasinoUiTheme.FormatMoney(totalPay)}";
                        v.SeatMetaTexts[s].color = h0.Outcome == BlackjackHandOutcome.Blackjack ? CasinoUiTheme.WarmAmber : CasinoUiTheme.CashMint;
                        v.SeatAccents[s].color = h0.Outcome == BlackjackHandOutcome.Blackjack ? CasinoUiTheme.WarmAmber : CasinoUiTheme.CashMint;
                    }
                    else
                    {
                        v.SeatMetaTexts[s].text = $"{who} · 패배";
                        v.SeatMetaTexts[s].color = CasinoUiTheme.AlertRed;
                        v.SeatAccents[s].color = CasinoUiTheme.AlertRed;
                    }
                }
                else if (isTurn)
                {
                    string handTag = seat.HasSplit ? $"핸드 {t.ActiveHandIndex + 1} · " : string.Empty;
                    v.SeatMetaTexts[s].text = $"{handTag}{who} · {CasinoUiTheme.FormatMoney(totalBet)}";
                    v.SeatMetaTexts[s].color = CasinoUiTheme.WarmAmber;
                    v.SeatAccents[s].color = CasinoUiTheme.WarmAmber;
                }
                else
                {
                    string st = h0.IsStanding ? "스탠드 · " : string.Empty;
                    v.SeatMetaTexts[s].text = $"{st}{who} · {CasinoUiTheme.FormatMoney(totalBet)}";
                    v.SeatMetaTexts[s].color = CasinoUiTheme.PaperDim;
                    v.SeatAccents[s].color = CasinoUiTheme.PaperFaint;
                }
            }
        }

        private static Canvas CreateWorldCanvas(string name, Transform parent, float widthPx, float heightPx, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Canvas c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(widthPx, heightPx);
            rt.localScale = Vector3.one * scale;
            return c;
        }

        private static Text CreateDeckCapLabel(Transform parent, string name, Vector3 pos, Quaternion rot, string text, int fontSize, Color color)
        {
            Canvas c = CreateWorldCanvas(name, parent, 96f, 44f, 0.00085f);
            c.transform.SetPositionAndRotation(pos, rot);
            Text t = CasinoUiTheme.CreateText("Txt", c.transform, text, fontSize, color, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(t.rectTransform);
            return t;
        }

        private static void DestroyObj(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
