using System;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 3D 룰렛 테이블 착석 HUD — 블랙잭과 같은 GhostHunter 네이티브 키캡 문법.
    /// 좌상단 공금 타이포, 상단 중앙 단계 띠(마감 카운트다운 게이지 + 최근 결과 칩 줄),
    /// 하단 칩 선택·되돌리기·비우기·재베팅·×2·[SPACE] 스핀. 베팅 자체는 3D 레이아웃을 직접 클릭한다.
    /// </summary>
    internal sealed class CasinoRouletteUi
    {
        private const int RecentCount = 12;
        private static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };

        private readonly CasinoLobbyManager _manager;
        private readonly CasinoArtGenerator _art;
        private readonly Action _onCloseRequested;

        private readonly GameObject _root;
        private readonly Text _balanceText;
        private readonly Text _subText;
        private readonly Text _hintText;
        private readonly Text _phaseText;
        private readonly Image _phaseFill;
        private readonly Image _phaseTrack;
        private readonly Image[] _recentBgs = new Image[RecentCount];
        private readonly Text[] _recentTexts = new Text[RecentCount];

        private readonly GameObject _bettingGroup;
        private readonly Button[] _chipButtons;
        private readonly RectTransform[] _chipRects;
        private readonly Image[] _chipUnderlines;
        private readonly Text _totalBetText;
        private readonly Button _undoBtn;
        private readonly Button _clearBtn;
        private readonly Button _rebetBtn;
        private readonly Button _doubleBtn;
        private readonly Button _spinBtn;
        private readonly Text _spinLabel;

        private readonly GameObject _waitingGroup;
        private readonly Text _waitingText;

        private readonly GameObject _toastRoot;
        private readonly Text _toastText;

        private CasinoRouletteTable _table;
        private float _displayedBalance;
        private float _toastUntil;
        private int _recentKey = -1;
        private int _buttonsBalance = int.MinValue;

        public bool IsVisible => _root != null && _root.activeSelf;

        public CasinoRouletteUi(Transform canvasParent, CasinoLobbyManager manager, Action onCloseRequested)
        {
            _manager = manager;
            _art = manager.Art;
            _onCloseRequested = onCloseRequested;

            RectTransform rootRect = CasinoUiTheme.CreateRect("RouletteMinimalHud", canvasParent);
            CasinoUiTheme.Fill(rootRect);
            _root = rootRect.gameObject;

            _balanceText = CasinoUiTheme.CreateText("Balance", rootRect, "$0", 38, CasinoUiTheme.CashMint, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_balanceText.rectTransform, new Vector2(0f, 1f), new Vector2(148f, -44f), new Vector2(240f, 46f));
            _subText = CasinoUiTheme.CreateText("Sub", rootRect, "공금", 15, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_subText.rectTransform, new Vector2(0f, 1f), new Vector2(228f, -80f), new Vector2(400f, 24f));

            Button leaveBtn = CasinoUiTheme.CreateKeycapAction("LeaveBtn", rootRect, "Q", "일어나기", primary: false, out _, out _, out _);
            CasinoUiTheme.SetAnchored((RectTransform)leaveBtn.transform, new Vector2(1f, 1f), new Vector2(-102f, -46f), new Vector2(152f, 44f));
            leaveBtn.onClick.AddListener(() => _onCloseRequested?.Invoke());

            // 상단 중앙: 단계 띠 + 마감 게이지.
            _phaseText = CasinoUiTheme.CreateText("Phase", rootRect, string.Empty, 24, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.SetAnchored(_phaseText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(620f, 36f));
            _phaseTrack = CasinoUiTheme.CreateSolid("PhaseTrack", rootRect, new Color(1f, 1f, 1f, 0.10f));
            CasinoUiTheme.SetAnchored(_phaseTrack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(420f, 3f));
            _phaseFill = CasinoUiTheme.CreateSolid("PhaseFill", _phaseTrack.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(_phaseFill.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            // 최근 결과 칩 줄.
            for (int i = 0; i < RecentCount; i++)
            {
                float x = (i - (RecentCount - 1) * 0.5f) * 36f;
                Image b = CasinoUiTheme.CreateSolid($"Recent_{i}", rootRect, Color.clear);
                CasinoUiTheme.SetAnchored(b.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, -86f), new Vector2(32f, 26f));
                Text t = CasinoUiTheme.CreateText("Txt", b.transform, string.Empty, 15, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
                CasinoUiTheme.Fill(t.rectTransform);
                _recentBgs[i] = b;
                _recentTexts[i] = t;
            }

            _hintText = CasinoUiTheme.CreateText("HintText", rootRect, string.Empty, 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true);
            CasinoUiTheme.SetAnchored(_hintText.rectTransform, new Vector2(1f, 0f), new Vector2(-300f, 112f), new Vector2(560f, 26f));

            RectTransform bottomStage = CasinoUiTheme.CreateRect("BottomStage", rootRect);
            CasinoUiTheme.SetAnchored(bottomStage, new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(1180f, 72f));

            // 베팅 그룹.
            RectTransform betCtrl = CasinoUiTheme.CreateRect("BettingGroup", bottomStage);
            CasinoUiTheme.Fill(betCtrl);
            _bettingGroup = betCtrl.gameObject;

            int[] chips = manager.Settings.RouletteChipValues;
            _chipButtons = new Button[chips.Length];
            _chipRects = new RectTransform[chips.Length];
            _chipUnderlines = new Image[chips.Length];
            for (int i = 0; i < chips.Length; i++)
            {
                int idx = i;
                Button chip = CasinoUiTheme.CreateChipButton($"Chip_{chips[i]}", betCtrl, _art, chips[i], $"${chips[i]}", out _);
                float x = 8f + i * 64f;
                var rect = (RectTransform)chip.transform;
                CasinoUiTheme.SetRect(rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, -28f), new Vector2(x + 56f, 28f));
                chip.onClick.AddListener(() => _manager.SetSelectedRouletteChipIndex(idx));
                Image underline = CasinoUiTheme.CreateSolid("Sel", betCtrl, CasinoUiTheme.WarmAmber);
                CasinoUiTheme.SetRect(underline.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x + 8f, -36f), new Vector2(x + 48f, -33f));
                Text key = CasinoUiTheme.CreateText("Key", betCtrl, (i + 1).ToString(), 12, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: false);
                CasinoUiTheme.SetRect(key.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 28f), new Vector2(x + 56f, 42f));
                _chipButtons[i] = chip;
                _chipRects[i] = rect;
                _chipUnderlines[i] = underline;
            }

            float afterChips = 16f + chips.Length * 64f;
            _totalBetText = CasinoUiTheme.CreateText("TotalBet", betCtrl, "$0", 28, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.SetRect(_totalBetText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(afterChips, -24f), new Vector2(afterChips + 120f, 24f));

            float ux = afterChips + 128f;
            _undoBtn = CreateUtility(betCtrl, "Undo", "Z 되돌리기", ux, 104f, () => _manager.RequestRouletteUndo());
            _clearBtn = CreateUtility(betCtrl, "Clear", "C 비우기", ux + 110f, 92f, () => _manager.RequestRouletteClear());
            _rebetBtn = CreateUtility(betCtrl, "Rebet", "R 재베팅", ux + 208f, 92f, () => _manager.RequestRouletteRebet());
            _doubleBtn = CreateUtility(betCtrl, "Double", "D ×2", ux + 306f, 66f, () => _manager.RequestRouletteDouble());

            _spinBtn = CasinoUiTheme.CreateKeycapAction("SpinBtn", betCtrl, "SPACE", "스핀", primary: true, out _spinLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_spinBtn.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-262f, -26f), new Vector2(-8f, 26f));
            _spinBtn.onClick.AddListener(() => _manager.RequestRouletteSpin());

            // 대기 그룹.
            RectTransform waitCtrl = CasinoUiTheme.CreateRect("WaitingGroup", bottomStage);
            CasinoUiTheme.Fill(waitCtrl);
            _waitingGroup = waitCtrl.gameObject;
            _waitingText = CasinoUiTheme.CreateText("WaitTxt", waitCtrl, string.Empty, 22, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.Fill(_waitingText.rectTransform);

            // 토스트.
            Image toastBg = CasinoUiTheme.CreateSolid("RlToast", rootRect, new Color(0.14f, 0.05f, 0.05f, 0.92f));
            CasinoUiTheme.SetAnchored(toastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(520f, 40f));
            Image toastBar = CasinoUiTheme.CreateSolid("Bar", toastBg.transform, CasinoUiTheme.AlertRed);
            CasinoUiTheme.SetRect(toastBar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            _toastText = CasinoUiTheme.CreateText("Txt", toastBg.transform, string.Empty, 17, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(_toastText.rectTransform);
            _toastRoot = toastBg.gameObject;
            _toastRoot.SetActive(false);

            _root.SetActive(false);
        }

        public void Open(CasinoRouletteTable table)
        {
            if (_table != null)
                _table.StateUpdated -= Refresh;
            _table = table;
            _displayedBalance = _manager.SharedBalance;
            _toastUntil = 0f;
            _toastRoot.SetActive(false);
            _recentKey = -1;
            _table.StateUpdated += Refresh;
            Refresh();
            _root.SetActive(true);
        }

        public void Close()
        {
            if (_table != null)
            {
                _table.StateUpdated -= Refresh;
                _table = null;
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
            if (!IsVisible || _table == null)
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
            _hintText.text = hovering ? _manager.HoverHint : "클릭 베팅 · 우클릭 회수 · 휠 칩 변경 · 우클릭 드래그 둘러보기";
            _hintText.color = hovering ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperDim;

            UpdatePhaseStrip();
            UpdateChipSelection();
            UpdateRecent();
            if (_table.IsBettingOpen && _buttonsBalance != _manager.SharedBalance)
                RefreshButtons();

            if (allowHotkeys && Keyboard.current != null)
                HandleHotkeys(Keyboard.current);
        }

        private void Refresh()
        {
            if (_table == null)
                return;
            int seat = _table.FindSeatOf(_manager.LocalClientId);
            bool betting = _table.IsBettingOpen && seat >= 0;
            _bettingGroup.SetActive(betting);
            _waitingGroup.SetActive(!betting);
            RefreshButtons();

            if (!betting)
            {
                int myWager = seat >= 0 ? _table.Seats[seat].TotalBet : 0;
                _waitingText.text = _table.Phase switch
                {
                    RoulettePhase.NoMoreBets => "NO MORE BETS · 딜러가 볼을 던집니다",
                    RoulettePhase.Spinning => myWager > 0 ? $"볼 회전 중 · 내 베팅 {CasinoUiTheme.FormatMoney(myWager)}" : "볼 회전 중 · 관전",
                    RoulettePhase.Result => ResultLine(seat),
                    _ => "자리를 정리하는 중...",
                };
            }
        }

        private string ResultLine(int seat)
        {
            if (!_table.IsResultRevealed)
                return "볼이 떨어지는 중...";
            string label = RouletteRules.ResultLabel(_table.WinningNumber);
            if (seat < 0 || _table.Seats[seat].LastWagered <= 0)
                return $"{label} · 다음 스핀 준비 중";
            RouletteSeatState s = _table.Seats[seat];
            int net = s.LastReturn - s.LastWagered;
            return net >= 0
                ? $"{label} · 회수 {CasinoUiTheme.FormatMoney(s.LastReturn)} (순이익 +{CasinoUiTheme.FormatMoney(net)})"
                : $"{label} · 베팅 {CasinoUiTheme.FormatMoney(s.LastWagered)} 몰수";
        }

        private void RefreshButtons()
        {
            int seat = _table.FindSeatOf(_manager.LocalClientId);
            if (seat < 0)
                return;
            RouletteSeatState s = _table.Seats[seat];
            int balance = _manager.SharedBalance;
            _buttonsBalance = balance;
            _totalBetText.text = CasinoUiTheme.FormatMoney(s.TotalBet);
            _undoBtn.interactable = s.TotalBet > 0;
            _clearBtn.interactable = s.TotalBet > 0;
            _rebetBtn.interactable = s.TotalBet == 0;
            _doubleBtn.interactable = s.TotalBet > 0 && s.TotalBet <= balance && s.TotalBet * 2 <= _manager.Settings.RouletteMaxTotalPerSeat;

            int withBets = 0;
            int ready = 0;
            for (int i = 0; i < CasinoRouletteTable.MaxSeats; i++)
            {
                RouletteSeatState o = _table.Seats[i];
                if (o.TotalBet <= 0)
                    continue;
                withBets++;
                if (o.Ready)
                    ready++;
            }
            bool canSpin = s.TotalBet > 0 && !s.Ready;
            _spinBtn.interactable = canSpin;
            _spinLabel.text = s.Ready
                ? (withBets > 1 ? $"준비 완료 {ready}/{withBets}" : "준비 완료")
                : s.TotalBet <= 0 ? "칩을 놓으세요"
                : withBets > 1 ? "스핀 요청" : "스핀";
            _spinLabel.color = canSpin ? CasinoUiTheme.DarkText : CasinoUiTheme.PaperDim;
            _subText.text = $"공금  ·  내 베팅 {CasinoUiTheme.FormatMoney(s.TotalBet)} / {CasinoUiTheme.FormatMoney(_manager.Settings.RouletteMaxTotalPerSeat)}";
        }

        private void UpdatePhaseStrip()
        {
            float fill = 0f;
            Color accent = CasinoUiTheme.WarmAmber;
            string text;
            switch (_table.Phase)
            {
                case RoulettePhase.Closing:
                {
                    float total = Mathf.Max(0.1f, _manager.Settings.RouletteCloseCountdownSeconds);
                    float rem = _table.PhaseRemaining;
                    fill = Mathf.Clamp01(rem / total);
                    text = $"마감까지 {Mathf.CeilToInt(rem)}초 · 칩을 더 놓을 수 있습니다";
                    if (rem < 4f)
                        accent = CasinoUiTheme.AlertRed;
                    break;
                }
                case RoulettePhase.NoMoreBets:
                    text = "NO MORE BETS";
                    accent = CasinoUiTheme.AlertRed;
                    fill = 1f;
                    break;
                case RoulettePhase.Spinning:
                    text = "볼 회전 중";
                    accent = CasinoUiTheme.CashMint;
                    fill = 1f - Mathf.Clamp01(_table.PhaseRemaining / Mathf.Max(0.1f, _manager.Settings.RouletteSpinSeconds));
                    break;
                case RoulettePhase.Result:
                    text = _table.IsResultRevealed ? RouletteRules.ResultLabel(_table.WinningNumber) : "볼 회전 중";
                    accent = CasinoUiTheme.CashMint;
                    fill = 1f;
                    break;
                default:
                    text = "베팅하세요 · 준비되면 [SPACE] 스핀";
                    break;
            }
            _phaseText.text = text;
            _phaseText.color = _table.Phase == RoulettePhase.Betting ? CasinoUiTheme.Paper : accent;
            _phaseFill.color = accent;
            _phaseFill.rectTransform.anchorMax = new Vector2(fill, 1f);

            // 연출 디렉터의 긴장 문구(상단 중앙)와 겹치지 않게 그동안은 단계 띠를 숨긴다.
            bool tensionShown = _manager.Juice != null && !string.IsNullOrEmpty(_manager.Juice.TensionLabel);
            _phaseText.enabled = !tensionShown;
            _phaseTrack.gameObject.SetActive(!tensionShown && _table.Phase != RoulettePhase.Betting);
        }

        private void UpdateChipSelection()
        {
            int sel = _manager.SelectedRouletteChipIndex;
            int balance = _manager.SharedBalance;
            int[] chips = _manager.Settings.RouletteChipValues;
            for (int i = 0; i < _chipButtons.Length; i++)
            {
                bool selected = i == sel;
                float s = selected ? 1.18f : 0.92f;
                _chipRects[i].localScale = new Vector3(s, s, 1f);
                _chipUnderlines[i].enabled = selected;
                _chipButtons[i].interactable = i < chips.Length && chips[i] <= balance;
            }
        }

        private void UpdateRecent()
        {
            int key = _table.History.Count * 1000 + (_table.History.Count > 0 ? _table.History[0] : 0) + (_table.IsResultRevealed ? 500 : 0);
            if (key == _recentKey)
                return;
            _recentKey = key;
            int offset = _table.Phase == RoulettePhase.Result && !_table.IsResultRevealed ? 1 : 0;
            for (int i = 0; i < RecentCount; i++)
            {
                int idx = i + offset;
                if (idx >= _table.History.Count)
                {
                    _recentBgs[i].color = Color.clear;
                    _recentTexts[i].text = string.Empty;
                    continue;
                }
                int n = _table.History[idx];
                RouletteColor c = RouletteRules.ColorOf(n);
                Color bg = c == RouletteColor.Red ? new Color(0.70f, 0.07f, 0.09f, 0.92f)
                    : c == RouletteColor.Black ? new Color(0.06f, 0.06f, 0.07f, 0.92f)
                    : new Color(0.03f, 0.48f, 0.26f, 0.92f);
                if (i == 0)
                    bg = Color.Lerp(bg, Color.white, 0.12f);
                _recentBgs[i].color = bg;
                _recentTexts[i].text = n.ToString();
            }
        }

        private void HandleHotkeys(Keyboard kb)
        {
            if (!_table.IsBettingOpen)
                return;
            int[] chips = _manager.Settings.RouletteChipValues;
            for (int i = 0; i < chips.Length && i < DigitKeys.Length; i++)
            {
                if (kb[DigitKeys[i]].wasPressedThisFrame)
                    _manager.SetSelectedRouletteChipIndex(i);
            }
            if (kb.zKey.wasPressedThisFrame && _undoBtn.interactable)
                _manager.RequestRouletteUndo();
            else if (kb.cKey.wasPressedThisFrame && _clearBtn.interactable)
                _manager.RequestRouletteClear();
            else if (kb.rKey.wasPressedThisFrame && _rebetBtn.interactable)
                _manager.RequestRouletteRebet();
            else if (kb.dKey.wasPressedThisFrame && _doubleBtn.interactable)
                _manager.RequestRouletteDouble();
            else if (kb.spaceKey.wasPressedThisFrame && _spinBtn.interactable)
                _manager.RequestRouletteSpin();
        }

        private static Button CreateUtility(Transform parent, string name, string label, float x, float width, Action onClick)
        {
            Button btn = CasinoUiTheme.CreateCleanTab(name, parent, label, 15, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)btn.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, -20f), new Vector2(x + width, 20f));
            btn.onClick.AddListener(() => onClick());
            return btn;
        }
    }
}
