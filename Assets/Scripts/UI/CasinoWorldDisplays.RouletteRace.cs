using System.Collections.Generic;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 룰렛 테이블(휠 끝 기둥 전광 이력판 · 레이아웃 위 상태 콜아웃 · 좌석 칩 합계 라벨)과
    /// 경마 기계(북쪽 벽 JACKPOT 화면을 덮는 토트보드 · 말 머리 위 번호 태그)의 World-Space 표시부.
    /// 관전자도 같은 정보를 보도록 착석 여부와 상관없이 항상 갱신한다.
    /// </summary>
    internal sealed partial class CasinoWorldDisplays
    {
        private const int HistoryRows = 10;

        private static readonly Color RouletteRedText = new(0.98f, 0.30f, 0.30f, 1f);
        private static readonly Color RouletteRedBg = new(0.70f, 0.07f, 0.09f, 1f);
        private static readonly Color RouletteBlackBg = new(0.10f, 0.10f, 0.12f, 1f);
        private static readonly Color RouletteGreenBg = new(0.03f, 0.48f, 0.26f, 1f);

        private sealed class RouletteWorldView
        {
            public CasinoRouletteTable Table;
            public GameObject Root;
            public Image LastBg;
            public Text LastNumber;
            public Text LastLabel;
            public readonly Text[] HistRed = new Text[HistoryRows];
            public readonly Text[] HistGreen = new Text[HistoryRows];
            public readonly Text[] HistBlack = new Text[HistoryRows];
            public Text Callout;
            public readonly GameObject[] SeatRoots = new GameObject[CasinoRouletteTable.MaxSeats];
            public readonly Text[] SeatTexts = new Text[CasinoRouletteTable.MaxSeats];
        }

        private sealed class RaceWorldView
        {
            public CasinoHorseRaceTrack Track;
            public GameObject Root;
            public Text RaceNo;
            public Text Status;
            public readonly Image[] GateBgs = new Image[HorseRaceRules.RunnerCount];
            public readonly Text[] GateNums = new Text[HorseRaceRules.RunnerCount];
            public readonly Text[] Names = new Text[HorseRaceRules.RunnerCount];
            public readonly Text[] WinOdds = new Text[HorseRaceRules.RunnerCount];
            public readonly Text[] PlaceOdds = new Text[HorseRaceRules.RunnerCount];
            public readonly Text[] Positions = new Text[HorseRaceRules.RunnerCount];
            public readonly Image[] RowBgs = new Image[HorseRaceRules.RunnerCount];
            public Text PanelTitle;
            public Text PanelBig;
            public Text PanelLines;
            public Text Footer;
            public readonly Transform[] Tags = new Transform[HorseRaceRules.RunnerCount];
            public int FooterKey = -1;
            public int LinesKey = -1;
        }

        private readonly List<RouletteWorldView> _rlViews = new();
        private RaceWorldView _raceView;

        private void BuildRouletteAndRaceViews()
        {
            for (int i = 0; i < _manager.RouletteTables.Count; i++)
                _rlViews.Add(BuildRouletteView(_manager.RouletteTables[i]));
            if (_manager.HorseRace != null)
                _raceView = BuildRaceView(_manager.HorseRace);
        }

        private void TickRouletteAndRaceViews()
        {
            for (int i = 0; i < _rlViews.Count; i++)
                UpdateRouletteView(_rlViews[i]);
            if (_raceView != null)
                UpdateRaceView(_raceView);
        }

        private void DisposeRouletteAndRaceViews()
        {
            for (int i = 0; i < _rlViews.Count; i++)
                DestroyObj(_rlViews[i].Root);
            _rlViews.Clear();
            if (_raceView != null)
            {
                DestroyObj(_raceView.Root);
                _raceView = null;
            }
        }

        // ───────────────────────── 룰렛 ─────────────────────────

        private RouletteWorldView BuildRouletteView(CasinoRouletteTable table)
        {
            var root = new GameObject("RouletteWorldDisplays");
            root.transform.SetParent(table.transform, false);
            var v = new RouletteWorldView { Table = table, Root = root };

            // 1) 휠 끝 전광 이력판(400 × 600).
            Pose board = table.GetHistoryBoardPose();
            Canvas bc = CreateWorldCanvas("HistoryBoard", root.transform, 400f, 600f, 0.001f);
            bc.transform.SetPositionAndRotation(board.position, board.rotation);
            Image bg = CasinoUiTheme.CreateSolid("Bg", bc.transform, new Color(0.025f, 0.025f, 0.035f, 0.97f));
            CasinoUiTheme.Fill(bg.rectTransform);

            Text header = CasinoUiTheme.CreateText("Header", bg.transform, "ROULETTE", 26, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(header.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -44f), new Vector2(0f, -8f));
            Image hl = CasinoUiTheme.CreateSolid("HeaderLine", bg.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(hl.rectTransform, new Vector2(0.08f, 1f), new Vector2(0.92f, 1f), new Vector2(0f, -48f), new Vector2(0f, -46f));

            v.LastBg = CasinoUiTheme.CreateSolid("LastBg", bg.transform, RouletteGreenBg);
            CasinoUiTheme.SetAnchored(v.LastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -122f), new Vector2(150f, 128f));
            v.LastNumber = CasinoUiTheme.CreateText("LastNumber", v.LastBg.transform, "-", 92, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.Fill(v.LastNumber.rectTransform);
            v.LastLabel = CasinoUiTheme.CreateText("LastLabel", bg.transform, "결과 대기", 22, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(v.LastLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -205f), new Vector2(360f, 30f));

            for (int r = 0; r < HistoryRows; r++)
            {
                float y = -246f - r * 30f;
                v.HistRed[r] = CreateHistCell(bg.transform, $"Red_{r}", -110f, y, RouletteRedText);
                v.HistGreen[r] = CreateHistCell(bg.transform, $"Green_{r}", 0f, y, CasinoUiTheme.CashMint);
                v.HistBlack[r] = CreateHistCell(bg.transform, $"Black_{r}", 110f, y, CasinoUiTheme.Paper);
            }
            int maxIn = _manager.Settings != null ? _manager.Settings.RouletteMaxInsidePerSpot : 50;
            int maxOut = _manager.Settings != null ? _manager.Settings.RouletteMaxOutsidePerSpot : 200;
            Text limits = CasinoUiTheme.CreateText("Limits", bg.transform, $"인사이드 최대 ${maxIn}  ·  아웃사이드 ${maxOut}", 17, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(limits.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 10f), new Vector2(0f, 38f));

            // 2) 레이아웃 위 상태 콜아웃.
            Pose callout = table.GetCalloutPose();
            Canvas cc = CreateWorldCanvas("StatusCallout", root.transform, 760f, 100f, 0.00105f);
            cc.transform.SetPositionAndRotation(callout.position, callout.rotation);
            v.Callout = CasinoUiTheme.CreateText("Txt", cc.transform, string.Empty, 52, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.Fill(v.Callout.rectTransform);

            // 3) 좌석 앞 펠트 위 칩 합계 라벨.
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                Canvas sc = CreateWorldCanvas($"SeatLabel_{s}", root.transform, 320f, 64f, 0.0008f);
                sc.transform.SetPositionAndRotation(table.GetSeatLabelWorldPos(s), table.GetFlatLabelRotation());
                Image acc = CasinoUiTheme.CreateSolid("Accent", sc.transform, CasinoRouletteTable.SeatColors[s]);
                CasinoUiTheme.SetRect(acc.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(7f, 0f));
                Text t = CasinoUiTheme.CreateText("Txt", sc.transform, string.Empty, 34, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: true);
                CasinoUiTheme.SetRect(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 0f), Vector2.zero);
                v.SeatRoots[s] = sc.gameObject;
                v.SeatTexts[s] = t;
                sc.gameObject.SetActive(false);
            }
            return v;
        }

        private static Text CreateHistCell(Transform parent, string name, float x, float y, Color color)
        {
            Text t = CasinoUiTheme.CreateText(name, parent, string.Empty, 26, color, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(100f, 30f));
            return t;
        }

        private void UpdateRouletteView(RouletteWorldView v)
        {
            CasinoRouletteTable t = v.Table;
            if (t == null)
                return;

            // 이력판 — 공이 안착하기 전에는 직전 결과를 그대로 둔다(스포일러 방지).
            int historyOffset = t.Phase == RoulettePhase.Result && !t.IsResultRevealed ? 1 : 0;
            int last = t.History.Count > historyOffset ? t.History[historyOffset] : -1;
            if (last >= 0)
            {
                RouletteColor c = RouletteRules.ColorOf(last);
                v.LastBg.color = c == RouletteColor.Red ? RouletteRedBg : c == RouletteColor.Black ? RouletteBlackBg : RouletteGreenBg;
                v.LastNumber.text = last.ToString();
                v.LastLabel.text = RouletteRules.ResultLabel(last);
                bool fresh = t.Phase == RoulettePhase.Result && historyOffset == 0;
                v.LastLabel.color = fresh ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperDim;
                float pulse = fresh ? 1f + 0.06f * Mathf.Abs(Mathf.Sin(Time.time * 6f)) : 1f;
                v.LastBg.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
            }
            else
            {
                v.LastBg.color = RouletteGreenBg * 0.6f;
                v.LastNumber.text = "-";
                v.LastLabel.text = "첫 스핀 대기";
                v.LastLabel.color = CasinoUiTheme.PaperDim;
            }
            for (int r = 0; r < HistoryRows; r++)
            {
                int idx = r + historyOffset;
                int n = idx < t.History.Count ? t.History[idx] : -1;
                RouletteColor c = n >= 0 ? RouletteRules.ColorOf(n) : RouletteColor.Green;
                v.HistRed[r].text = n >= 0 && c == RouletteColor.Red ? n.ToString() : string.Empty;
                v.HistBlack[r].text = n >= 0 && c == RouletteColor.Black ? n.ToString() : string.Empty;
                v.HistGreen[r].text = n == 0 ? "0" : string.Empty;
            }

            // 상태 콜아웃.
            bool anyoneSeated = t.OccupiedSeatCount > 0;
            switch (t.Phase)
            {
                case RoulettePhase.Betting:
                    v.Callout.text = anyoneSeated ? "PLACE YOUR BETS" : string.Empty;
                    v.Callout.color = CasinoUiTheme.PaperDim;
                    break;
                case RoulettePhase.Closing:
                    v.Callout.text = $"마감까지 {Mathf.CeilToInt(t.PhaseRemaining)}초";
                    v.Callout.color = CasinoUiTheme.WarmAmber;
                    break;
                case RoulettePhase.NoMoreBets:
                    v.Callout.text = "NO MORE BETS";
                    v.Callout.color = CasinoUiTheme.AlertRed;
                    break;
                case RoulettePhase.Spinning:
                    v.Callout.text = t.IsBallRolling ? string.Empty : RouletteRules.ResultLabel(t.WinningNumber);
                    v.Callout.color = CasinoUiTheme.Paper;
                    break;
                case RoulettePhase.Result:
                    if (t.IsResultRevealed)
                    {
                        v.Callout.text = RouletteRules.ResultLabel(t.WinningNumber);
                        RouletteColor rc = RouletteRules.ColorOf(t.WinningNumber);
                        v.Callout.color = rc == RouletteColor.Red ? RouletteRedText : rc == RouletteColor.Green ? CasinoUiTheme.CashMint : CasinoUiTheme.Paper;
                    }
                    else
                    {
                        v.Callout.text = string.Empty;
                    }
                    break;
            }

            // 좌석 라벨.
            ulong localId = _manager.LocalClientId;
            for (int s = 0; s < CasinoRouletteTable.MaxSeats; s++)
            {
                RouletteSeatState seat = t.Seats[s];
                bool show = seat.IsOccupied || seat.TotalBet > 0;
                v.SeatRoots[s].SetActive(show);
                if (!show)
                    continue;
                string who = seat.OccupantClientId == localId ? "나" : seat.IsOccupied ? seat.OccupantName : "자리 비움";
                if (t.Phase == RoulettePhase.Result && t.IsResultRevealed && seat.LastWagered > 0)
                {
                    int net = seat.LastReturn - seat.LastWagered;
                    v.SeatTexts[s].text = net >= 0 ? $"{who} · +{CasinoUiTheme.FormatMoney(net)}" : $"{who} · -{CasinoUiTheme.FormatMoney(-net)}";
                    v.SeatTexts[s].color = seat.LastReturn > 0 ? CasinoUiTheme.CashMint : CasinoUiTheme.AlertRed;
                }
                else
                {
                    string ready = seat.Ready && t.IsBettingOpen ? " · 준비" : string.Empty;
                    v.SeatTexts[s].text = $"{who} · {CasinoUiTheme.FormatMoney(seat.TotalBet)}{ready}";
                    v.SeatTexts[s].color = seat.Ready ? CasinoUiTheme.WarmAmber : CasinoUiTheme.Paper;
                }
            }
        }

        // ───────────────────────── 경마 ─────────────────────────

        private RaceWorldView BuildRaceView(CasinoHorseRaceTrack track)
        {
            var root = new GameObject("HorseRaceWorldDisplays");
            root.transform.SetParent(track.transform, false);
            var v = new RaceWorldView { Track = track, Root = root };

            Vector2 size = track.ToteBoardSize;
            float w = size.x * 1000f;
            float h = size.y * 1000f;
            Pose pose = track.ToteBoardPose;
            Canvas c = CreateWorldCanvas("ToteBoard", root.transform, w, h, 0.001f);
            c.transform.SetPositionAndRotation(pose.position, pose.rotation);
            Image bg = CasinoUiTheme.CreateSolid("Bg", c.transform, new Color(0.02f, 0.025f, 0.03f, 0.98f));
            CasinoUiTheme.Fill(bg.rectTransform);

            Image top = CasinoUiTheme.CreateSolid("TopBar", bg.transform, new Color(0.03f, 0.18f, 0.10f, 1f));
            CasinoUiTheme.SetRect(top.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -118f), Vector2.zero);
            Image topLine = CasinoUiTheme.CreateSolid("TopLine", top.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(topLine.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f));
            v.RaceNo = CasinoUiTheme.CreateText("RaceNo", top.transform, "RACE 1", 66, CasinoUiTheme.WarmAmber, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.RaceNo.rectTransform, Vector2.zero, new Vector2(0.32f, 1f), new Vector2(40f, 0f), Vector2.zero);
            v.Status = CasinoUiTheme.CreateText("Status", top.transform, string.Empty, 52, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.Status.rectTransform, new Vector2(0.30f, 0f), new Vector2(0.80f, 1f), Vector2.zero, Vector2.zero);
            Text brand = CasinoUiTheme.CreateText("Brand", top.transform, "DERBY", 44, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true, shadow: false);
            CasinoUiTheme.SetRect(brand.rectTransform, new Vector2(0.78f, 0f), Vector2.one, Vector2.zero, new Vector2(-40f, 0f));

            // 출전표 6행(왼쪽 60%).
            Text colHead = CasinoUiTheme.CreateText("ColHead", bg.transform, "번호   출전마                                    단승        연승", 30, CasinoUiTheme.PaperDim, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(colHead.rectTransform, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(44f, -168f), new Vector2(0f, -128f));
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                float y = -180f - g * 130f;
                Image row = CasinoUiTheme.CreateSolid($"Row_{g}", bg.transform, new Color(1f, 1f, 1f, g % 2 == 0 ? 0.035f : 0.015f));
                CasinoUiTheme.SetRect(row.rectTransform, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(30f, y - 118f), new Vector2(0f, y));
                v.RowBgs[g] = row;
                v.GateBgs[g] = CasinoUiTheme.CreateSolid("Gate", row.transform, CasinoArtGenerator.GateColor(g));
                CasinoUiTheme.SetRect(v.GateBgs[g].rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(10f, 10f), new Vector2(118f, -10f));
                v.GateNums[g] = CasinoUiTheme.CreateText("Num", v.GateBgs[g].transform, (g + 1).ToString(), 74, CasinoArtGenerator.GateNumberColor(g), TextAnchor.MiddleCenter, bold: true, shadow: false);
                CasinoUiTheme.Fill(v.GateNums[g].rectTransform);
                v.Names[g] = CasinoUiTheme.CreateText("Name", row.transform, string.Empty, 54, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: false);
                CasinoUiTheme.SetRect(v.Names[g].rectTransform, Vector2.zero, new Vector2(0.62f, 1f), new Vector2(146f, 0f), Vector2.zero);
                v.WinOdds[g] = CasinoUiTheme.CreateText("Win", row.transform, string.Empty, 56, CasinoUiTheme.WarmAmber, TextAnchor.MiddleRight, bold: true, shadow: false);
                CasinoUiTheme.SetRect(v.WinOdds[g].rectTransform, new Vector2(0.56f, 0f), new Vector2(0.80f, 1f), Vector2.zero, Vector2.zero);
                v.PlaceOdds[g] = CasinoUiTheme.CreateText("Place", row.transform, string.Empty, 44, CasinoUiTheme.CashMint, TextAnchor.MiddleRight, bold: true, shadow: false);
                CasinoUiTheme.SetRect(v.PlaceOdds[g].rectTransform, new Vector2(0.80f, 0f), new Vector2(0.97f, 1f), Vector2.zero, Vector2.zero);
                v.Positions[g] = CasinoUiTheme.CreateText("Pos", row.transform, string.Empty, 50, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: true);
                CasinoUiTheme.SetRect(v.Positions[g].rectTransform, new Vector2(0.44f, 0f), new Vector2(0.58f, 1f), Vector2.zero, Vector2.zero);
            }

            // 오른쪽 패널(카운트다운 · 실시간 순위 · 결과).
            Image panel = CasinoUiTheme.CreateSolid("Panel", bg.transform, new Color(1f, 1f, 1f, 0.03f));
            CasinoUiTheme.SetRect(panel.rectTransform, new Vector2(0.64f, 0f), new Vector2(1f, 1f), new Vector2(0f, 90f), new Vector2(-30f, -140f));
            v.PanelTitle = CasinoUiTheme.CreateText("Title", panel.transform, string.Empty, 44, CasinoUiTheme.PaperDim, TextAnchor.UpperCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.PanelTitle.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(10f, -80f), new Vector2(-10f, -18f));
            v.PanelBig = CasinoUiTheme.CreateText("Big", panel.transform, string.Empty, 190, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.PanelBig.rectTransform, new Vector2(0f, 0.42f), new Vector2(1f, 0.90f), Vector2.zero, Vector2.zero);
            v.PanelLines = CasinoUiTheme.CreateText("Lines", panel.transform, string.Empty, 44, CasinoUiTheme.Paper, TextAnchor.UpperLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.PanelLines.rectTransform, Vector2.zero, new Vector2(1f, 0.92f), new Vector2(28f, 16f), new Vector2(-16f, -10f));
            v.Footer = CasinoUiTheme.CreateText("Footer", bg.transform, string.Empty, 36, CasinoUiTheme.PaperDim, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(v.Footer.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(44f, 14f), new Vector2(-40f, 78f));

            // 말 머리 위 번호 태그(관람석 쪽을 향해 약간 기울임).
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                Canvas tc = CreateWorldCanvas($"HorseTag_{g + 1}", root.transform, 64f, 48f, 0.0011f);
                Image tb = CasinoUiTheme.CreateSolid("Bg", tc.transform, CasinoArtGenerator.GateColor(g));
                CasinoUiTheme.Fill(tb.rectTransform);
                Text tn = CasinoUiTheme.CreateText("Num", tb.transform, (g + 1).ToString(), 38, CasinoArtGenerator.GateNumberColor(g), TextAnchor.MiddleCenter, bold: true, shadow: false);
                CasinoUiTheme.Fill(tn.rectTransform);
                v.Tags[g] = tc.transform;
            }
            return v;
        }

        private void UpdateRaceView(RaceWorldView v)
        {
            CasinoHorseRaceTrack t = v.Track;
            if (t == null)
                return;

            v.RaceNo.text = $"RACE {t.RaceNumber}";
            bool racing = t.Phase == HorseRacePhase.Racing;
            bool result = t.Phase == HorseRacePhase.Result;
            int[] live = (racing || result) && t.HasRaceData ? t.GetLiveOrder() : null;

            switch (t.Phase)
            {
                case HorseRacePhase.Open:
                    v.Status.text = "마권 발매 중";
                    v.Status.color = CasinoUiTheme.Paper;
                    break;
                case HorseRacePhase.Countdown:
                    v.Status.text = $"출발까지 {Mathf.CeilToInt(t.PhaseRemaining)}초";
                    v.Status.color = CasinoUiTheme.WarmAmber;
                    break;
                case HorseRacePhase.Post:
                    v.Status.text = "발매 마감 · 게이트 입장";
                    v.Status.color = CasinoUiTheme.AlertRed;
                    break;
                case HorseRacePhase.Racing:
                    v.Status.text = t.PhotoFinish && t.RaceElapsed > t.FinishTimeOfGate[t.FinishOrder[0]] ? "사진 판독 중..." : "경주 중";
                    v.Status.color = CasinoUiTheme.CashMint;
                    break;
                default:
                    v.Status.text = t.PhotoFinish ? "확정 · 사진 판독" : "결과 확정";
                    v.Status.color = CasinoUiTheme.WarmAmber;
                    break;
            }

            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                HorseRunner r = t.Runners[g];
                v.Names[g].text = HorseRaceRules.NameOf(r);
                v.WinOdds[g].text = $"{r.WinOdds10 / 10}.{r.WinOdds10 % 10}";
                v.PlaceOdds[g].text = $"{r.PlaceOdds10 / 10}.{r.PlaceOdds10 % 10}";
                string pos = string.Empty;
                Color rowCol = new(1f, 1f, 1f, g % 2 == 0 ? 0.035f : 0.015f);
                if (live != null)
                {
                    int rank = System.Array.IndexOf(live, g);
                    if (result)
                        rank = System.Array.IndexOf(t.FinishOrder, g);
                    pos = rank switch { 0 => "1위", 1 => "2위", 2 => "3위", _ => $"{rank + 1}위" };
                    if (rank == 0)
                        rowCol = result ? new Color(0.96f, 0.75f, 0.30f, 0.22f) : new Color(0.33f, 0.84f, 0.68f, 0.14f);
                }
                v.Positions[g].text = pos;
                v.RowBgs[g].color = rowCol;
            }

            // 오른쪽 패널.
            if (t.IsBettingOpen || t.Phase == HorseRacePhase.Post)
            {
                v.PanelTitle.text = t.Phase == HorseRacePhase.Open ? "첫 마권이 팔리면 출발 카운트다운" : t.Phase == HorseRacePhase.Post ? "AND THEY'RE OFF" : "출발까지";
                v.PanelBig.text = t.Phase == HorseRacePhase.Countdown ? Mathf.CeilToInt(t.PhaseRemaining).ToString()
                    : t.Phase == HorseRacePhase.Post ? Mathf.CeilToInt(t.PhaseRemaining).ToString() : "-";
                v.PanelBig.color = t.Phase == HorseRacePhase.Post ? CasinoUiTheme.AlertRed : CasinoUiTheme.WarmAmber;
                v.PanelLines.text = string.Empty;
                v.LinesKey = -1;
            }
            else if (racing && live != null)
            {
                v.PanelTitle.text = "실시간 순위";
                v.PanelBig.text = string.Empty;
                int key = 1000 + live[0] * 100 + live[1] * 10 + live[2];
                if (v.LinesKey != key)
                {
                    v.LinesKey = key;
                    v.PanelLines.text = $"\n1위   {live[0] + 1}번  {HorseRaceRules.NameOf(t.Runners[live[0]])}\n\n2위   {live[1] + 1}번  {HorseRaceRules.NameOf(t.Runners[live[1]])}\n\n3위   {live[2] + 1}번  {HorseRaceRules.NameOf(t.Runners[live[2]])}";
                }
            }
            else if (result && v.LinesKey != 2000 + t.RaceNumber)
            {
                v.LinesKey = 2000 + t.RaceNumber;
                int a = t.FinishOrder[0];
                int b = t.FinishOrder[1];
                int c = t.FinishOrder[2];
                float margin = HorseRaceMarginFor(t);
                int exacta = HorseRaceRules.ExactaOdds10(t.Runners, a, b, margin);
                v.PanelTitle.text = t.PhotoFinish ? "사진 판독 확정" : "결과";
                v.PanelBig.text = string.Empty;
                v.PanelLines.text =
                    $"1착  {a + 1}번  {HorseRaceRules.NameOf(t.Runners[a])}\n      단승 {HorseRaceRules.FormatOdds(t.Runners[a].WinOdds10)}\n" +
                    $"2착  {b + 1}번  {HorseRaceRules.NameOf(t.Runners[b])}\n" +
                    $"3착  {c + 1}번  {HorseRaceRules.NameOf(t.Runners[c])}\n\n" +
                    $"쌍승 {a + 1}-{b + 1}   {HorseRaceRules.FormatOdds(exacta)}";
            }

            int footerKey = t.RaceNumber * 32 + t.HistoryWinners.Count;
            if (v.FooterKey != footerKey)
            {
                v.FooterKey = footerKey;
                var sb = new System.Text.StringBuilder("최근 1착   ");
                for (int i = 0; i < t.HistoryWinners.Count; i++)
                {
                    if (i > 0)
                        sb.Append("  ·  ");
                    sb.Append(t.HistoryWinners[i] + 1).Append("번(").Append(HorseRaceRules.FormatOdds(t.HistoryOdds10[i])).Append(')');
                }
                if (t.HistoryWinners.Count == 0)
                    sb.Append("기록 없음");
                v.Footer.text = sb.ToString();
            }

            Quaternion tagRot = t.transform.rotation * Quaternion.Euler(22f, 180f, 0f);
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                Transform tag = v.Tags[g];
                if (tag == null)
                    continue;
                tag.SetPositionAndRotation(t.GetHorseWorldPosition(g) + Vector3.up * 0.18f, tagRot);
            }
        }

        private float HorseRaceMarginFor(CasinoHorseRaceTrack track)
            => _manager.Settings != null ? _manager.Settings.RaceHouseMargin : 0.05f;
    }
}
