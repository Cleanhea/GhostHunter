using System;
using System.Text;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 경마 베팅석 HUD — 왼쪽 출전표(게이트 색 번호 · 이름 · 단승/연승 배당, 클릭·1~6 선택),
    /// 오른쪽 내 마권, 하단 마권 종류(단승·연승·쌍승)·금액 칩·[SPACE] 구매·[ENTER] 출발 준비.
    /// 경주 중에는 하단이 실시간 순위 중계로 바뀐다. 블랙잭·룰렛과 같은 잉크·키캡 문법을 쓴다.
    /// </summary>
    internal sealed class CasinoHorseRaceUi
    {
        private static readonly int[] AmountChips = { 1, 5, 10, 25, 50 };
        private static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
        private const int TicketLines = 8;
        private static readonly string[] RankLabels = { "1위", "2위", "3위", "4위", "5위", "6위" };

        private readonly CasinoLobbyManager _manager;
        private readonly CasinoArtGenerator _art;
        private readonly Action _onCloseRequested;

        private readonly GameObject _root;
        private readonly Text _balanceText;
        private readonly Text _subText;
        private readonly Text _hintText;
        private readonly Text _phaseText;
        private readonly Image _phaseTrack;
        private readonly Image _phaseFill;

        private readonly Button[] _rowButtons = new Button[HorseRaceRules.RunnerCount];
        private readonly Image[] _rowAccents = new Image[HorseRaceRules.RunnerCount];
        private readonly Text[] _rowNames = new Text[HorseRaceRules.RunnerCount];
        private readonly Text[] _rowOdds = new Text[HorseRaceRules.RunnerCount];
        private readonly Text[] _rowTags = new Text[HorseRaceRules.RunnerCount];

        private readonly Text _ticketHeader;
        private readonly Text[] _ticketTexts = new Text[TicketLines];
        private readonly Button[] _ticketCancel = new Button[TicketLines];

        private readonly GameObject _bettingGroup;
        private readonly Button[] _typeTabs = new Button[3];
        private readonly Image[] _typeUnderlines = new Image[3];
        private readonly Text _typeHint;
        private readonly Button[] _amountChips = new Button[AmountChips.Length];
        private readonly Text _amountText;
        private readonly Button _buyBtn;
        private readonly Text _buyLabel;
        private readonly Button _readyBtn;
        private readonly Text _readyLabel;

        private readonly GameObject _liveGroup;
        private readonly Text _liveText;

        private readonly GameObject _toastRoot;
        private readonly Text _toastText;

        private CasinoHorseRaceTrack _track;
        private float _displayedBalance;
        private float _toastUntil;
        private int _liveKey = -1;
        private int _rowsRace = -1;
        private long _controlsKey = -1;
        private readonly StringBuilder _sb = new(256);

        public bool IsVisible => _root != null && _root.activeSelf;

        public CasinoHorseRaceUi(Transform canvasParent, CasinoLobbyManager manager, Action onCloseRequested)
        {
            _manager = manager;
            _art = manager.Art;
            _onCloseRequested = onCloseRequested;

            RectTransform rootRect = CasinoUiTheme.CreateRect("HorseRaceMinimalHud", canvasParent);
            CasinoUiTheme.Fill(rootRect);
            _root = rootRect.gameObject;

            _balanceText = CasinoUiTheme.CreateText("Balance", rootRect, "$0", 38, CasinoUiTheme.CashMint, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_balanceText.rectTransform, new Vector2(0f, 1f), new Vector2(148f, -44f), new Vector2(240f, 46f));
            _subText = CasinoUiTheme.CreateText("Sub", rootRect, "공금", 15, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_subText.rectTransform, new Vector2(0f, 1f), new Vector2(228f, -80f), new Vector2(400f, 24f));

            Button leaveBtn = CasinoUiTheme.CreateKeycapAction("LeaveBtn", rootRect, "Q", "일어나기", primary: false, out _, out _, out _);
            CasinoUiTheme.SetAnchored((RectTransform)leaveBtn.transform, new Vector2(1f, 1f), new Vector2(-102f, -46f), new Vector2(152f, 44f));
            leaveBtn.onClick.AddListener(() => _onCloseRequested?.Invoke());

            _phaseText = CasinoUiTheme.CreateText("Phase", rootRect, string.Empty, 24, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.SetAnchored(_phaseText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(640f, 36f));
            _phaseTrack = CasinoUiTheme.CreateSolid("PhaseTrack", rootRect, new Color(1f, 1f, 1f, 0.10f));
            CasinoUiTheme.SetAnchored(_phaseTrack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(420f, 3f));
            _phaseFill = CasinoUiTheme.CreateSolid("PhaseFill", _phaseTrack.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(_phaseFill.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            // 왼쪽 출전표.
            Text cardHead = CasinoUiTheme.CreateText("CardHead", rootRect, "출전표  ·  1~6 선택", 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleLeft, bold: true);
            CasinoUiTheme.SetAnchored(cardHead.rectTransform, new Vector2(0f, 0.5f), new Vector2(250f, 200f), new Vector2(420f, 24f));
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                int gate = g;
                Button row = CasinoUiTheme.CreateCleanTab($"Runner_{g + 1}", rootRect, string.Empty, 16, out Text dummy, out Image underline);
                dummy.text = string.Empty;
                CasinoUiTheme.SetAnchored((RectTransform)row.transform, new Vector2(0f, 0.5f), new Vector2(250f, 160f - g * 58f), new Vector2(420f, 52f));
                row.onClick.AddListener(() => _manager.SelectRaceHorse(gate));
                Image gateBlock = CasinoUiTheme.CreateSolid("Gate", row.transform, CasinoArtGenerator.GateColor(g));
                CasinoUiTheme.SetRect(gateBlock.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(6f, 5f), new Vector2(48f, -5f));
                Text num = CasinoUiTheme.CreateText("Num", gateBlock.transform, (g + 1).ToString(), 24, CasinoArtGenerator.GateNumberColor(g), TextAnchor.MiddleCenter, bold: true, shadow: false);
                CasinoUiTheme.Fill(num.rectTransform);
                _rowNames[g] = CasinoUiTheme.CreateText("Name", row.transform, string.Empty, 19, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: true);
                CasinoUiTheme.SetRect(_rowNames[g].rectTransform, Vector2.zero, new Vector2(0.55f, 1f), new Vector2(60f, 0f), Vector2.zero);
                _rowOdds[g] = CasinoUiTheme.CreateText("Odds", row.transform, string.Empty, 17, CasinoUiTheme.WarmAmber, TextAnchor.MiddleRight, bold: true, shadow: true);
                CasinoUiTheme.SetRect(_rowOdds[g].rectTransform, new Vector2(0.50f, 0f), new Vector2(0.86f, 1f), Vector2.zero, Vector2.zero);
                _rowTags[g] = CasinoUiTheme.CreateText("Tag", row.transform, string.Empty, 16, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: true);
                CasinoUiTheme.SetRect(_rowTags[g].rectTransform, new Vector2(0.86f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
                _rowAccents[g] = underline;
                _rowButtons[g] = row;
            }

            // 오른쪽 내 마권.
            _ticketHeader = CasinoUiTheme.CreateText("TicketHead", rootRect, "내 마권", 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleLeft, bold: true);
            CasinoUiTheme.SetAnchored(_ticketHeader.rectTransform, new Vector2(1f, 0.5f), new Vector2(-230f, 200f), new Vector2(400f, 24f));
            for (int i = 0; i < TicketLines; i++)
            {
                int idx = i;
                Text t = CasinoUiTheme.CreateText($"Ticket_{i}", rootRect, string.Empty, 17, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true);
                CasinoUiTheme.SetAnchored(t.rectTransform, new Vector2(1f, 0.5f), new Vector2(-250f, 166f - i * 36f), new Vector2(360f, 32f));
                Button cancel = CasinoUiTheme.CreateCleanTab($"Cancel_{i}", rootRect, "취소", 13, out _, out _);
                CasinoUiTheme.SetAnchored((RectTransform)cancel.transform, new Vector2(1f, 0.5f), new Vector2(-44f, 166f - i * 36f), new Vector2(52f, 28f));
                cancel.onClick.AddListener(() => _manager.RequestCancelRaceTicket(idx));
                _ticketTexts[i] = t;
                _ticketCancel[i] = cancel;
            }

            _hintText = CasinoUiTheme.CreateText("HintText", rootRect, string.Empty, 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true);
            CasinoUiTheme.SetAnchored(_hintText.rectTransform, new Vector2(1f, 0f), new Vector2(-300f, 132f), new Vector2(560f, 26f));

            RectTransform bottomStage = CasinoUiTheme.CreateRect("BottomStage", rootRect);
            CasinoUiTheme.SetAnchored(bottomStage, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1240f, 96f));

            // 베팅 그룹(위 줄: 마권 종류 · 아래 줄: 금액 · 구매 · 출발 준비).
            RectTransform betCtrl = CasinoUiTheme.CreateRect("BettingGroup", bottomStage);
            CasinoUiTheme.Fill(betCtrl);
            _bettingGroup = betCtrl.gameObject;

            string[] typeLabels = { "단승", "연승", "쌍승" };
            for (int i = 0; i < 3; i++)
            {
                var type = (HorseBetType)i;
                Button tab = CasinoUiTheme.CreateCleanTab($"Type_{i}", betCtrl, typeLabels[i], 17, out _, out Image ul);
                CasinoUiTheme.SetRect((RectTransform)tab.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f + i * 96f, -34f), new Vector2(96f + i * 96f, 0f));
                tab.onClick.AddListener(() => _manager.SetRaceBetType(type));
                _typeTabs[i] = tab;
                _typeUnderlines[i] = ul;
            }
            _typeHint = CasinoUiTheme.CreateText("TypeHint", betCtrl, string.Empty, 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleLeft, bold: true);
            CasinoUiTheme.SetRect(_typeHint.rectTransform, new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(304f, -34f), new Vector2(0f, 0f));

            for (int i = 0; i < AmountChips.Length; i++)
            {
                int add = AmountChips[i];
                Button chip = CasinoUiTheme.CreateChipButton($"Amt_{add}", betCtrl, _art, add, $"+${add}", out _);
                float x = 8f + i * 60f;
                CasinoUiTheme.SetRect((RectTransform)chip.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(x, 2f), new Vector2(x + 52f, 54f));
                chip.onClick.AddListener(() => _manager.AdjustStagedRaceAmount(add));
                _amountChips[i] = chip;
            }
            float ax = 16f + AmountChips.Length * 60f;
            _amountText = CasinoUiTheme.CreateText("Amount", betCtrl, "$10", 28, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.SetRect(_amountText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(ax, 4f), new Vector2(ax + 110f, 52f));
            Button minBtn = CasinoUiTheme.CreateCleanTab("AmtReset", betCtrl, "최소", 15, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)minBtn.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(ax + 114f, 10f), new Vector2(ax + 174f, 46f));
            minBtn.onClick.AddListener(() => _manager.SetStagedRaceAmount(_manager.Settings.RaceMinBet));

            _readyBtn = CasinoUiTheme.CreateKeycapAction("ReadyBtn", betCtrl, "ENTER", "출발 준비", primary: false, out _readyLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_readyBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-520f, 4f), new Vector2(-312f, 52f));
            _readyBtn.onClick.AddListener(() => _manager.RequestRaceReady());

            _buyBtn = CasinoUiTheme.CreateKeycapAction("BuyBtn", betCtrl, "SPACE", "마권 구매", primary: true, out _buyLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_buyBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-300f, 4f), new Vector2(-8f, 52f));
            _buyBtn.onClick.AddListener(() => _manager.RequestPlaceRaceBet());

            // 경주 중계 그룹.
            RectTransform liveCtrl = CasinoUiTheme.CreateRect("LiveGroup", bottomStage);
            CasinoUiTheme.Fill(liveCtrl);
            _liveGroup = liveCtrl.gameObject;
            _liveText = CasinoUiTheme.CreateText("LiveTxt", liveCtrl, string.Empty, 26, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.Fill(_liveText.rectTransform);

            Image toastBg = CasinoUiTheme.CreateSolid("RaceToast", rootRect, new Color(0.14f, 0.05f, 0.05f, 0.92f));
            CasinoUiTheme.SetAnchored(toastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(520f, 40f));
            Image toastBar = CasinoUiTheme.CreateSolid("Bar", toastBg.transform, CasinoUiTheme.AlertRed);
            CasinoUiTheme.SetRect(toastBar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            _toastText = CasinoUiTheme.CreateText("Txt", toastBg.transform, string.Empty, 17, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(_toastText.rectTransform);
            _toastRoot = toastBg.gameObject;
            _toastRoot.SetActive(false);

            _root.SetActive(false);
        }

        public void Open(CasinoHorseRaceTrack track)
        {
            if (_track != null)
                _track.StateUpdated -= Refresh;
            _track = track;
            _displayedBalance = _manager.SharedBalance;
            _toastUntil = 0f;
            _toastRoot.SetActive(false);
            _liveKey = -1;
            _track.StateUpdated += Refresh;
            Refresh();
            _root.SetActive(true);
        }

        public void Close()
        {
            if (_track != null)
            {
                _track.StateUpdated -= Refresh;
                _track = null;
            }
            if (_root != null)
                _root.SetActive(false);
        }

        public void ShowNotice(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;
            _toastText.text = message;
            _toastRoot.SetActive(true);
            _toastUntil = Time.unscaledTime + 3.2f;
        }

        public void Tick(float dt, bool allowHotkeys)
        {
            if (!IsVisible || _track == null)
                return;
            if (_toastRoot.activeSelf && Time.unscaledTime >= _toastUntil)
                _toastRoot.SetActive(false);

            int targetBal = _manager.SharedBalance;
            if (Mathf.Abs(_displayedBalance - targetBal) < 0.5f)
                _displayedBalance = targetBal;
            else
                _displayedBalance = Mathf.MoveTowards(_displayedBalance, targetBal, Mathf.Max(28f, Mathf.Abs(targetBal - _displayedBalance) * 5.5f) * dt);
            _balanceText.text = CasinoUiTheme.FormatMoney(Mathf.RoundToInt(_displayedBalance));

            bool hovering = !string.IsNullOrEmpty(_manager.HoverHint);
            _hintText.text = hovering ? _manager.HoverHint : "말 클릭 선택 · T 마권 종류 · 우클릭 드래그 둘러보기";
            _hintText.color = hovering ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperDim;

            UpdatePhaseStrip();
            UpdateRows();
            if (_track.IsBettingOpen)
                UpdateBettingControls();
            else
                UpdateLive();

            if (allowHotkeys && Keyboard.current != null)
                HandleHotkeys(Keyboard.current);
        }

        private void Refresh()
        {
            if (_track == null)
                return;
            int st = _track.FindStationOf(_manager.LocalClientId);
            bool betting = _track.IsBettingOpen && st >= 0;
            _bettingGroup.SetActive(betting);
            _liveGroup.SetActive(!betting);
            _liveKey = -1;
            _controlsKey = -1;
            RefreshTickets(st);
        }

        private void RefreshTickets(int st)
        {
            HorseRaceStation station = st >= 0 ? _track.Stations[st] : null;
            int count = station != null ? station.Tickets.Count : 0;
            bool canCancel = _track.IsBettingOpen;
            bool settled = _track.Phase == HorseRacePhase.Result;
            int total = 0;
            for (int i = 0; i < TicketLines; i++)
            {
                bool show = i < count;
                _ticketTexts[i].gameObject.SetActive(show);
                _ticketCancel[i].gameObject.SetActive(show && canCancel);
                if (!show)
                    continue;
                HorseRaceTicket tk = station.Tickets[i];
                total += tk.Amount;
                string pick = tk.Type == HorseBetType.Exacta ? $"{tk.A + 1}→{tk.B + 1}" : $"{tk.A + 1}번";
                string line = $"{HorseRaceRules.BetTypeName(tk.Type)} {pick}  {CasinoUiTheme.FormatMoney(tk.Amount)} × {HorseRaceRules.FormatOdds(tk.Odds10)}";
                if (settled)
                {
                    _ticketTexts[i].text = tk.Return > 0 ? $"{line}  적중 +{CasinoUiTheme.FormatMoney(tk.Return)}" : $"{line}  빗나감";
                    _ticketTexts[i].color = tk.Return > 0 ? CasinoUiTheme.CashMint : CasinoUiTheme.AlertRed;
                }
                else
                {
                    _ticketTexts[i].text = line;
                    _ticketTexts[i].color = CasinoUiTheme.Paper;
                }
            }
            _ticketHeader.text = count > 0 ? $"내 마권 {count}장 · {CasinoUiTheme.FormatMoney(total)}" : "내 마권 · 아직 없음";
            string ready = station != null && station.Ready ? " · 출발 준비 완료" : string.Empty;
            _subText.text = $"공금  ·  {_track.RaceNumber}경주  ·  마권 {CasinoUiTheme.FormatMoney(total)} / {CasinoUiTheme.FormatMoney(_manager.Settings.RaceMaxTotalPerStation)}{ready}";
        }

        private void UpdatePhaseStrip()
        {
            float fill = 0f;
            Color accent = CasinoUiTheme.WarmAmber;
            string text;
            switch (_track.Phase)
            {
                case HorseRacePhase.Countdown:
                {
                    float total = Mathf.Max(0.1f, _manager.Settings.RaceBettingSeconds);
                    float rem = _track.PhaseRemaining;
                    fill = Mathf.Clamp01(rem / total);
                    text = $"{_track.RaceNumber}경주 출발까지 {Mathf.CeilToInt(rem)}초";
                    if (rem < 5f)
                        accent = CasinoUiTheme.AlertRed;
                    break;
                }
                case HorseRacePhase.Post:
                    text = "발매 마감 · 게이트 입장";
                    accent = CasinoUiTheme.AlertRed;
                    fill = 1f;
                    break;
                case HorseRacePhase.Racing:
                    text = _track.PhotoFinish && _track.RaceElapsed > _track.FinishTimeOfGate[_track.FinishOrder[0]] ? "사진 판독 중..." : $"{_track.RaceNumber}경주 · 경주 중";
                    accent = CasinoUiTheme.CashMint;
                    fill = Mathf.Clamp01(_track.CurrentProgress(_track.GetLiveOrder()[0]));
                    break;
                case HorseRacePhase.Result:
                    text = $"{_track.RaceNumber}경주 결과 확정";
                    accent = CasinoUiTheme.CashMint;
                    fill = 1f;
                    break;
                default:
                    text = $"{_track.RaceNumber}경주 마권 발매 중 · 첫 마권이 팔리면 출발 카운트다운";
                    break;
            }
            _phaseText.text = text;
            _phaseText.color = _track.Phase == HorseRacePhase.Open ? CasinoUiTheme.Paper : accent;
            _phaseFill.color = accent;
            _phaseFill.rectTransform.anchorMax = new Vector2(fill, 1f);

            // 연출 디렉터의 긴장 문구(상단 중앙)와 겹치지 않게 그동안은 단계 띠를 숨긴다.
            bool tensionShown = _manager.Juice != null && !string.IsNullOrEmpty(_manager.Juice.TensionLabel);
            _phaseText.enabled = !tensionShown;
            _phaseTrack.gameObject.SetActive(!tensionShown && _track.Phase != HorseRacePhase.Open);
        }

        private void UpdateRows()
        {
            bool live = (_track.Phase == HorseRacePhase.Racing || _track.Phase == HorseRacePhase.Result) && _track.HasRaceData;
            int[] order = live ? _track.GetLiveOrder() : null;
            bool rewrite = _rowsRace != _track.RaceNumber * 2 + (_track.IsBettingOpen ? 1 : 0);
            _rowsRace = _track.RaceNumber * 2 + (_track.IsBettingOpen ? 1 : 0);
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
            {
                HorseRunner r = _track.Runners[g];
                if (rewrite)
                {
                    _rowNames[g].text = HorseRaceRules.NameOf(r);
                    _rowOdds[g].text = $"단 {r.WinOdds10 / 10}.{r.WinOdds10 % 10}  연 {r.PlaceOdds10 / 10}.{r.PlaceOdds10 % 10}";
                }
                string tag = string.Empty;
                Color tagCol = CasinoUiTheme.WarmAmber;
                Color accent = Color.clear;
                if (live)
                {
                    int rank = _track.Phase == HorseRacePhase.Result ? Array.IndexOf(_track.FinishOrder, g) : Array.IndexOf(order, g);
                    tag = rank >= 0 && rank < RankLabels.Length ? RankLabels[rank] : string.Empty;
                    tagCol = rank == 0 ? CasinoUiTheme.WarmAmber : rank == 1 ? CasinoUiTheme.CashMint : CasinoUiTheme.PaperDim;
                    if (rank == 0)
                        accent = CasinoUiTheme.WarmAmber;
                }
                else if (_manager.SelectedRaceFirst == g)
                {
                    tag = _manager.SelectedRaceBetType == HorseBetType.Exacta ? "1착" : "선택";
                    accent = CasinoUiTheme.WarmAmber;
                }
                else if (_manager.SelectedRaceSecond == g && _manager.SelectedRaceBetType == HorseBetType.Exacta)
                {
                    tag = "2착";
                    tagCol = new Color(0.35f, 0.9f, 1f, 1f);
                    accent = tagCol;
                }
                _rowTags[g].text = tag;
                _rowTags[g].color = tagCol;
                _rowAccents[g].color = accent;
                _rowButtons[g].interactable = _track.IsBettingOpen;
            }
        }

        private void UpdateBettingControls()
        {
            HorseBetType type = _manager.SelectedRaceBetType;
            int balance = _manager.SharedBalance;
            int amount = _manager.StagedRaceAmount;
            int stIdx = _track.FindStationOf(_manager.LocalClientId);
            HorseRaceStation st0 = stIdx >= 0 ? _track.Stations[stIdx] : null;
            long key = ((long)balance << 32) ^ ((long)amount << 16) ^ ((int)type << 12) ^ ((_manager.SelectedRaceFirst + 1) << 8)
                ^ ((_manager.SelectedRaceSecond + 1) << 4) ^ (st0 != null && st0.Ready ? 2 : 0) ^ (st0 != null && st0.Tickets.Count > 0 ? 1 : 0)
                ^ ((long)_track.RaceNumber << 40);
            if (key == _controlsKey)
                return;
            _controlsKey = key;
            for (int i = 0; i < 3; i++)
                _typeUnderlines[i].color = (int)type == i ? CasinoUiTheme.WarmAmber : Color.clear;
            _typeHint.text = $"[T] {HorseRaceRules.BetTypeName(type)} · {HorseRaceRules.BetTypeHint(type)}";

            _amountText.text = CasinoUiTheme.FormatMoney(amount);
            for (int i = 0; i < AmountChips.Length; i++)
                _amountChips[i].interactable = amount + AmountChips[i] <= Math.Min(_manager.Settings.RaceMaxBetPerTicket, Math.Max(1, balance));

            int odds10 = _manager.PreviewRaceOdds10();
            bool complete = _manager.IsRaceSelectionComplete;
            bool affordable = amount <= balance;
            _buyBtn.interactable = complete && affordable;
            _buyLabel.text = !complete
                ? (type == HorseBetType.Exacta ? (_manager.SelectedRaceFirst < 0 ? "1착 말을 고르세요" : "2착 말을 고르세요") : "말을 고르세요")
                : !affordable ? "잔액 부족"
                : $"구매 {HorseRaceRules.FormatOdds(odds10)} → {CasinoUiTheme.FormatMoney((int)((long)amount * odds10 / 10))}";
            _buyLabel.color = _buyBtn.interactable ? CasinoUiTheme.DarkText : CasinoUiTheme.PaperDim;

            int st = _track.FindStationOf(_manager.LocalClientId);
            HorseRaceStation station = st >= 0 ? _track.Stations[st] : null;
            bool hasTickets = station != null && station.Tickets.Count > 0;
            _readyBtn.interactable = hasTickets && !station.Ready;
            _readyLabel.text = station != null && station.Ready ? "준비 완료" : "출발 준비";
        }

        private void UpdateLive()
        {
            if (_track.Phase == HorseRacePhase.Racing && _track.HasRaceData)
            {
                int[] order = _track.GetLiveOrder();
                int key = order[0] * 100 + order[1] * 10 + order[2];
                if (key == _liveKey)
                    return;
                _liveKey = key;
                _sb.Clear();
                for (int i = 0; i < 3; i++)
                {
                    if (i > 0)
                        _sb.Append("     ");
                    _sb.Append(i + 1).Append("위  ").Append(order[i] + 1).Append("번 ").Append(HorseRaceRules.NameOf(_track.Runners[order[i]]));
                }
                _liveText.text = _sb.ToString();
                _liveText.color = CasinoUiTheme.Paper;
                return;
            }

            int resultKey = 10000 + (int)_track.Phase * 1000 + _track.RaceNumber;
            if (resultKey == _liveKey)
                return;
            _liveKey = resultKey;
            int st = _track.FindStationOf(_manager.LocalClientId);
            if (_track.Phase == HorseRacePhase.Result)
            {
                int w = _track.FinishOrder[0];
                HorseRaceStation s = st >= 0 ? _track.Stations[st] : null;
                string mine = s == null || s.LastWagered <= 0 ? "관전"
                    : s.LastReturn > 0 ? $"내 마권 적중 +{CasinoUiTheme.FormatMoney(s.LastReturn)}"
                    : $"내 마권 {CasinoUiTheme.FormatMoney(s.LastWagered)} 빗나감";
                _liveText.text = $"1착 {w + 1}번 {HorseRaceRules.NameOf(_track.Runners[w])}  ·  {mine}";
                _liveText.color = s != null && s.LastReturn > 0 ? CasinoUiTheme.CashMint : CasinoUiTheme.Paper;
            }
            else if (_track.Phase == HorseRacePhase.Post)
            {
                _liveText.text = "출발 나팔! 게이트가 곧 열립니다";
                _liveText.color = CasinoUiTheme.WarmAmber;
            }
            else
            {
                _liveText.text = "자리를 정리하는 중...";
                _liveText.color = CasinoUiTheme.PaperDim;
            }
            RefreshTickets(st);
        }

        private void HandleHotkeys(Keyboard kb)
        {
            if (!_track.IsBettingOpen)
                return;
            for (int g = 0; g < DigitKeys.Length; g++)
            {
                if (kb[DigitKeys[g]].wasPressedThisFrame)
                    _manager.SelectRaceHorse(g);
            }
            if (kb.tKey.wasPressedThisFrame)
                _manager.CycleRaceBetType();
            else if (kb.spaceKey.wasPressedThisFrame && _buyBtn.interactable)
                _manager.RequestPlaceRaceBet();
            else if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && _readyBtn.interactable)
                _manager.RequestRaceReady();
            else if (kb.backspaceKey.wasPressedThisFrame)
            {
                int st = _track.FindStationOf(_manager.LocalClientId);
                if (st >= 0 && _track.Stations[st].Tickets.Count > 0)
                    _manager.RequestCancelRaceTicket(_track.Stations[st].Tickets.Count - 1);
            }
            else if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame)
                _manager.AdjustStagedRaceAmount(5);
            else if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame)
                _manager.AdjustStagedRaceAmount(-5);
        }
    }
}
