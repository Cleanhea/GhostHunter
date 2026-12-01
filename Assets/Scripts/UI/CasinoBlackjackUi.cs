using System;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 3D 블랙잭 테이블 착석 시 화면 위에 최소한으로 떠 있는 GhostHunter 네이티브 키캡 HUD.
    /// 둥근 테두리 컨테이너와 무지개색 웹 버튼을 전부 없애고, 좌상단 현금 타이포·우상단 [Q] 프롬프트·
    /// 하단 플로팅 칩/키캡 액션만 깔끔하게 배치한다.
    /// </summary>
    internal sealed class CasinoBlackjackUi
    {
        private static readonly int[] BetChipDenominations = { 1, 5, 10, 25, 50 };

        private readonly CasinoLobbyManager _manager;
        private readonly CasinoArtGenerator _art;
        private readonly Action _onCloseRequested;

        private readonly GameObject _root;
        private readonly Text _balanceText;
        private readonly Text _shoeSubText;
        private readonly Text _hintText;

        private readonly GameObject _bettingGroup;
        private readonly Button[] _chipButtons = new Button[BetChipDenominations.Length];
        private readonly Text _stagedBetText;
        private readonly Button _clearBetBtn;
        private readonly Button _rebetBtn;
        private readonly Button _doubleBetBtn;
        private readonly Button _allInBtn;
        private readonly Button _dealBtn;
        private readonly Text _dealLabel;

        private readonly GameObject _insuranceGroup;
        private readonly Button _insAcceptBtn;
        private readonly Text _insAcceptLabel;
        private readonly Button _insDeclineBtn;

        private readonly GameObject _actionGroup;
        private readonly Button _hitBtn;
        private readonly Button _standBtn;
        private readonly Button _doubleBtn;
        private readonly Button _splitBtn;
        private readonly Button _surrenderBtn;
        private readonly Text _surrenderLabel;
        private readonly Image _doubleKeyBg;
        private readonly Image _splitKeyBg;
        private readonly Image _surrenderKeyBg;
        private readonly Text _doubleLabel;
        private readonly Text _splitLabel;

        private readonly GameObject _waitingGroup;
        private readonly Text _waitingText;

        // 초기 카드 배분(및 즉시 블랙잭 시 딜러 홀카드 공개) 과정을 1장씩 시각화하는 뷰.
        private readonly GameObject _dealingViewRoot;
        private readonly Image _dealAccentBar;
        private readonly Text _dealTitleText;
        private readonly Text _dealStatusText;
        private readonly Text _dealStepText;
        private readonly Image _dealProgressFill;
        private readonly Image[] _dealPlayerCards = new Image[2];
        private readonly Image[] _dealDealerCards = new Image[2];
        private readonly Text _dealPlayerScoreText;
        private readonly Text _dealDealerScoreText;
        private readonly Text _dealVsText;
        private readonly float[] _dealPlayerPop = new float[2];
        private readonly float[] _dealDealerPop = new float[2];
        private int _lastDealPlayerCount;
        private int _lastDealDealerCount;
        private bool _lastDealHoleRevealed;
        private bool _showRevealAfterDeal;

        private readonly GameObject _toastRoot;
        private readonly Text _toastText;

        private CasinoBlackjackTable _table;
        private float _displayedBalance;
        private float _toastUntil;

        public bool IsVisible => _root != null && _root.activeSelf;
        public bool IsDealingViewVisible => _dealingViewRoot != null && _dealingViewRoot.activeSelf;

        public CasinoBlackjackUi(Transform canvasParent, CasinoLobbyManager manager, Action onCloseRequested)
        {
            _manager = manager;
            _art = manager.Art;
            _onCloseRequested = onCloseRequested;

            RectTransform rootRect = CasinoUiTheme.CreateRect("BlackjackMinimalHud", canvasParent);
            CasinoUiTheme.Fill(rootRect);
            _root = rootRect.gameObject;

            // ── 좌상단: 박스 없는 순수 타이포 공금 + 슈 정보 ──
            _balanceText = CasinoUiTheme.CreateText("Balance", rootRect, "$0", 38, CasinoUiTheme.CashMint, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_balanceText.rectTransform, new Vector2(0f, 1f), new Vector2(148f, -44f), new Vector2(240f, 46f));

            _shoeSubText = CasinoUiTheme.CreateText("ShoeSub", rootRect, "공금  ·  슈 312 / 312  ·  3:2  S17", 15, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_shoeSubText.rectTransform, new Vector2(0f, 1f), new Vector2(204f, -80f), new Vector2(352f, 24f));

            // ── 우상단: 단일 플로팅 [Q] 일어나기 키캡 ──
            Button leaveBtn = CasinoUiTheme.CreateKeycapAction(
                "LeaveBtn", rootRect, "Q", "일어나기", primary: false, out _, out _, out _);
            CasinoUiTheme.SetAnchored((RectTransform)leaveBtn.transform, new Vector2(1f, 1f), new Vector2(-102f, -46f), new Vector2(152f, 44f));
            leaveBtn.onClick.AddListener(() => _onCloseRequested?.Invoke());

            // ── 우하단: 조용한 보조 힌트 ──
            _hintText = CasinoUiTheme.CreateText(
                "HintText", rootRect, "우클릭 드래그 · 둘러보기",
                15, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true);
            CasinoUiTheme.SetAnchored(_hintText.rectTransform, new Vector2(1f, 0f), new Vector2(-180f, 36f), new Vector2(310f, 26f));

            // ── 하단 중앙: 컨테이너 박스 없이 떠 있는 조작 그룹 ──
            RectTransform bottomStage = CasinoUiTheme.CreateRect("BottomStage", rootRect);
            CasinoUiTheme.SetAnchored(bottomStage, new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(1020f, 64f));

            // 1) 베팅 그룹.
            RectTransform betCtrl = CasinoUiTheme.CreateRect("BettingGroup", bottomStage);
            CasinoUiTheme.Fill(betCtrl);
            _bettingGroup = betCtrl.gameObject;

            for (int i = 0; i < BetChipDenominations.Length; i++)
            {
                int denom = BetChipDenominations[i];
                Button chip = CasinoUiTheme.CreateChipButton($"Chip_{denom}", betCtrl, _art, denom, $"+${denom}", out _);
                float x = 10f + i * 62f;
                CasinoUiTheme.SetRect((RectTransform)chip.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(x, -27f), new Vector2(x + 54f, 27f));
                chip.onClick.AddListener(() => _manager.AdjustLocalBlackjackBet(denom));
                _chipButtons[i] = chip;
            }

            _stagedBetText = CasinoUiTheme.CreateText("StagedBet", betCtrl, "$10", 28, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.SetRect(_stagedBetText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(332f, -24f), new Vector2(458f, 24f));

            _clearBetBtn = CreateBetUtility(betCtrl, "Clear", "비우기", 468f, 70f, () => _manager.RequestBjSetBet(0));
            _rebetBtn = CreateBetUtility(betCtrl, "Rebet", "재베팅", 544f, 70f, HandleRebet);
            _doubleBetBtn = CreateBetUtility(betCtrl, "DoubleBet", "×2", 620f, 52f, HandleDoubleStagedBet);
            _allInBtn = CreateBetUtility(betCtrl, "AllIn", "올인", 678f, 62f, HandleAllInBet);

            _dealBtn = CasinoUiTheme.CreateKeycapAction(
                "DealBtn", betCtrl, "SPACE", "딜 시작", primary: true, out _dealLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_dealBtn.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-246f, -26f), new Vector2(-10f, 26f));
            _dealBtn.onClick.AddListener(() => _manager.RequestBjDeal());

            // 2) 인슈어런스 그룹.
            RectTransform insCtrl = CasinoUiTheme.CreateRect("InsuranceGroup", bottomStage);
            CasinoUiTheme.Fill(insCtrl);
            _insuranceGroup = insCtrl.gameObject;

            _insAcceptBtn = CasinoUiTheme.CreateKeycapAction(
                "InsAccept", insCtrl, "Y", "인슈어런스 가입 ($5)", primary: true, out _insAcceptLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_insAcceptBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-280f, -24f), new Vector2(12f, 24f));
            _insAcceptBtn.onClick.AddListener(() => _manager.RequestBjInsurance(true));

            _insDeclineBtn = CasinoUiTheme.CreateKeycapAction(
                "InsDecline", insCtrl, "N", "거절 · 계속", primary: false, out _, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_insDeclineBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(28f, -24f), new Vector2(246f, 24f));
            _insDeclineBtn.onClick.AddListener(() => _manager.RequestBjInsurance(false));

            // 3) 플레이어 턴 키캡 액션 행(박스·테두리·무지개색 없음).
            RectTransform actCtrl = CasinoUiTheme.CreateRect("ActionGroup", bottomStage);
            CasinoUiTheme.Fill(actCtrl);
            _actionGroup = actCtrl.gameObject;

            _hitBtn = CasinoUiTheme.CreateKeycapAction("HitBtn", actCtrl, "H", "히트", primary: true, out _, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_hitBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-436f, -24f), new Vector2(-282f, 24f));
            _hitBtn.onClick.AddListener(() => _manager.RequestBjHit());

            _standBtn = CasinoUiTheme.CreateKeycapAction("StandBtn", actCtrl, "S", "스탠드", primary: false, out _, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_standBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-268f, -24f), new Vector2(-102f, 24f));
            _standBtn.onClick.AddListener(() => _manager.RequestBjStand());

            _doubleBtn = CasinoUiTheme.CreateKeycapAction("DoubleBtn", actCtrl, "D", "더블", primary: false, out _doubleLabel, out _doubleKeyBg, out _);
            CasinoUiTheme.SetRect((RectTransform)_doubleBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-88f, -24f), new Vector2(66f, 24f));
            _doubleBtn.onClick.AddListener(() => _manager.RequestBjDouble());

            _splitBtn = CasinoUiTheme.CreateKeycapAction("SplitBtn", actCtrl, "P", "스플릿", primary: false, out _splitLabel, out _splitKeyBg, out _);
            CasinoUiTheme.SetRect((RectTransform)_splitBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(80f, -24f), new Vector2(246f, 24f));
            _splitBtn.onClick.AddListener(() => _manager.RequestBjSplit());

            _surrenderBtn = CasinoUiTheme.CreateKeycapAction("SurrenderBtn", actCtrl, "X", "포기", primary: false, out _surrenderLabel, out _surrenderKeyBg, out _);
            CasinoUiTheme.SetRect((RectTransform)_surrenderBtn.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(260f, -24f), new Vector2(442f, 24f));
            _surrenderBtn.onClick.AddListener(() => _manager.RequestBjSurrender());

            // 4) 대기 표시.
            RectTransform waitCtrl = CasinoUiTheme.CreateRect("WaitingGroup", bottomStage);
            CasinoUiTheme.Fill(waitCtrl);
            _waitingGroup = waitCtrl.gameObject;
            _waitingText = CasinoUiTheme.CreateText("WaitTxt", waitCtrl, "딜러 진행 중...", 20, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.Fill(_waitingText.rectTransform);

            // 5) 초기 카드 배분 과정 뷰(1장씩 뽑히는 카드·점수·진행도를 하단 중앙에 선명하게 시각화).
            Image dealBg = CasinoUiTheme.CreateSolid("DealingView", rootRect, new Color(0.05f, 0.06f, 0.08f, 0.90f), raycast: false);
            CasinoUiTheme.SetAnchored(dealBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 108f), new Vector2(760f, 154f));
            _dealingViewRoot = dealBg.gameObject;

            _dealAccentBar = CasinoUiTheme.CreateSolid("TopAccent", dealBg.transform, CasinoUiTheme.WarmAmber, raycast: false);
            CasinoUiTheme.SetRect(_dealAccentBar.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -3f), Vector2.zero);

            _dealTitleText = CasinoUiTheme.CreateText("DealTitle", dealBg.transform, "카드 배분", 15, CasinoUiTheme.WarmAmber, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(_dealTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(0.28f, 1f), new Vector2(18f, -32f), new Vector2(0f, -6f));

            _dealStatusText = CasinoUiTheme.CreateText("DealStatus", dealBg.transform, "카드 배분 중...", 16, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetRect(_dealStatusText.rectTransform, new Vector2(0.24f, 1f), new Vector2(0.76f, 1f), new Vector2(0f, -32f), new Vector2(0f, -6f));

            _dealStepText = CasinoUiTheme.CreateText("DealStep", dealBg.transform, "0 / 4", 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true, shadow: false);
            CasinoUiTheme.SetRect(_dealStepText.rectTransform, new Vector2(0.76f, 1f), Vector2.one, new Vector2(0f, -32f), new Vector2(-18f, -6f));

            Image progTrack = CasinoUiTheme.CreateSolid("ProgressTrack", dealBg.transform, new Color(1f, 1f, 1f, 0.10f), raycast: false);
            CasinoUiTheme.SetRect(progTrack.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(18f, -37f), new Vector2(-18f, -34f));
            _dealProgressFill = CasinoUiTheme.CreateSolid("ProgressFill", progTrack.transform, CasinoUiTheme.WarmAmber, raycast: false);
            CasinoUiTheme.SetRect(_dealProgressFill.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            // 좌측: 내 패 (캡션 + 실시간 점수 + 카드 슬롯 2칸).
            Text pCap = CasinoUiTheme.CreateText("PlayerCap", dealBg.transform, "내 패", 14, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(pCap.rectTransform, new Vector2(0f, 0.5f), new Vector2(68f, 10f), new Vector2(100f, 22f));

            _dealPlayerScoreText = CasinoUiTheme.CreateText("PlayerScore", dealBg.transform, "-", 34, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(_dealPlayerScoreText.rectTransform, new Vector2(0f, 0.5f), new Vector2(88f, -24f), new Vector2(140f, 44f));

            for (int i = 0; i < 2; i++)
                _dealPlayerCards[i] = CreateDealingCardSlot(dealBg.transform, $"PlayerSlot_{i}", new Vector2(204f + i * 76f, -18f), new Vector2(0f, 0.5f));

            // 중앙 구분선(상·하 분리해 VS 텍스트와 겹치지 않게) + VS / BJ 배지.
            Image dividerTop = CasinoUiTheme.CreateSolid("DividerTop", dealBg.transform, new Color(1f, 1f, 1f, 0.14f), raycast: false);
            CasinoUiTheme.SetAnchored(dividerTop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(1f, 24f));
            Image dividerBot = CasinoUiTheme.CreateSolid("DividerBot", dealBg.transform, new Color(1f, 1f, 1f, 0.14f), raycast: false);
            CasinoUiTheme.SetAnchored(dividerBot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -48f), new Vector2(1f, 24f));

            _dealVsText = CasinoUiTheme.CreateText("VsText", dealBg.transform, "VS", 16, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(_dealVsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -18f), new Vector2(64f, 28f));

            // 우측: 딜러 (카드 슬롯 2칸 + 캡션 + 실시간 점수).
            for (int i = 0; i < 2; i++)
                _dealDealerCards[i] = CreateDealingCardSlot(dealBg.transform, $"DealerSlot_{i}", new Vector2(-280f + i * 76f, -18f), new Vector2(1f, 0.5f));

            Text dCap = CasinoUiTheme.CreateText("DealerCap", dealBg.transform, "딜러", 14, CasinoUiTheme.PaperDim, TextAnchor.UpperRight, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(dCap.rectTransform, new Vector2(1f, 0.5f), new Vector2(-68f, 10f), new Vector2(100f, 22f));

            _dealDealerScoreText = CasinoUiTheme.CreateText("DealerScore", dealBg.transform, "-", 34, CasinoUiTheme.Paper, TextAnchor.MiddleRight, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(_dealDealerScoreText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-88f, -24f), new Vector2(140f, 44f));

            _dealingViewRoot.SetActive(false);

            // 상단 중앙 토스트.
            Image toastBg = CasinoUiTheme.CreateSolid("BjToast", rootRect, new Color(0.14f, 0.05f, 0.05f, 0.92f));
            CasinoUiTheme.SetAnchored(toastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(460f, 40f));
            Image toastBar = CasinoUiTheme.CreateSolid("Bar", toastBg.transform, CasinoUiTheme.AlertRed);
            CasinoUiTheme.SetRect(toastBar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            _toastText = CasinoUiTheme.CreateText("Txt", toastBg.transform, string.Empty, 17, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(_toastText.rectTransform);
            _toastRoot = toastBg.gameObject;
            _toastRoot.SetActive(false);

            _root.SetActive(false);
        }

        public void Open(CasinoBlackjackTable table)
        {
            if (_table != null)
                _table.StateUpdated -= RefreshFromTable;

            _table = table;
            _displayedBalance = _manager.SharedBalance;
            _toastUntil = 0f;
            _toastRoot.SetActive(false);
            ResetDealingViewTracking();

            _table.StateUpdated += RefreshFromTable;
            RefreshFromTable();
            _root.SetActive(true);
        }

        public void Close()
        {
            if (_table != null)
            {
                _table.StateUpdated -= RefreshFromTable;
                _table = null;
            }
            ResetDealingViewTracking();
            if (_dealingViewRoot != null)
                _dealingViewRoot.SetActive(false);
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
            {
                _displayedBalance = targetBal;
            }
            else
            {
                float speed = Mathf.Max(28f, Mathf.Abs(targetBal - _displayedBalance) * 5.5f);
                _displayedBalance = Mathf.MoveTowards(_displayedBalance, targetBal, speed * dt);
            }
            _balanceText.text = CasinoUiTheme.FormatMoney(Mathf.RoundToInt(_displayedBalance));

            _hintText.text = !string.IsNullOrEmpty(_manager.HoverHint)
                ? _manager.HoverHint
                : "우클릭 드래그 · 둘러보기";
            _hintText.color = !string.IsNullOrEmpty(_manager.HoverHint) ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperDim;

            TickDealingViewAnimations(dt);

            if (allowHotkeys && Keyboard.current != null)
                HandleHotkeys(Keyboard.current, _table.FindSeatOf(_manager.LocalClientId));
        }

        private void RefreshFromTable()
        {
            if (_table == null)
                return;

            int maxCards = _manager.Settings.BlackjackDeckCount * 52;
            _shoeSubText.text = $"공금  ·  슈 {_table.ShoeRemaining}/{maxCards}  ·  3:2  S17";

            int localSeatIdx = _table.FindSeatOf(_manager.LocalClientId);
            BlackjackSeatState localSeat = localSeatIdx >= 0 ? _table.Seats[localSeatIdx] : null;

            if (_table.Phase == BlackjackPhase.Dealing)
                _showRevealAfterDeal = true;
            else if (_table.Phase != BlackjackPhase.DealerTurn)
                _showRevealAfterDeal = false;

            bool showDealingView = _table.Phase == BlackjackPhase.Dealing
                || (_showRevealAfterDeal && _table.Phase == BlackjackPhase.DealerTurn);

            bool showBetting = (_table.Phase == BlackjackPhase.Betting || _table.Phase == BlackjackPhase.Settled) && localSeat != null;
            bool showInsurance = _table.Phase == BlackjackPhase.Insurance && localSeat != null && localSeat.Hands[0].Bet > 0 && !localSeat.InsuranceDecided;
            bool showAction = _table.Phase == BlackjackPhase.PlayerTurn && localSeat != null && _table.ActiveSeatIndex == localSeatIdx;
            bool showWaiting = !showBetting && !showInsurance && !showAction && !showDealingView;

            _bettingGroup.SetActive(showBetting);
            _insuranceGroup.SetActive(showInsurance);
            _actionGroup.SetActive(showAction);
            _waitingGroup.SetActive(showWaiting);
            _dealingViewRoot.SetActive(showDealingView);

            if (showDealingView)
                RefreshDealingView(localSeat);
            else
                ResetDealingViewTracking();

            int balance = _manager.SharedBalance;
            int maxBet = _manager.Settings.BlackjackMaxBet;

            if (showBetting)
            {
                int staged = _table.Phase == BlackjackPhase.Settled ? localSeat.LastBet : localSeat.StagedBet;
                _stagedBetText.text = CasinoUiTheme.FormatMoney(staged);
                for (int i = 0; i < BetChipDenominations.Length; i++)
                    _chipButtons[i].interactable = staged + BetChipDenominations[i] <= Math.Min(maxBet, balance);

                _clearBetBtn.interactable = staged > 0;
                _rebetBtn.interactable = localSeat.LastBet > 0 && localSeat.LastBet <= balance;
                _doubleBetBtn.interactable = staged > 0 && staged * 2 <= Math.Min(maxBet, balance);
                _allInBtn.interactable = balance > 0;

                bool canDeal = staged >= _manager.Settings.BlackjackMinBet && staged <= balance;
                _dealBtn.interactable = canDeal;
                _dealLabel.text = _table.Phase == BlackjackPhase.Settled
                    ? (canDeal ? "다음 판 딜" : "잔액 부족")
                    : (canDeal ? "딜 시작" : "베팅 필요");
                _dealLabel.color = canDeal ? CasinoUiTheme.DarkText : CasinoUiTheme.PaperDim;
            }
            else if (showInsurance)
            {
                int cost = BlackjackRules.InsuranceCost(localSeat.Hands[0].Bet);
                _insAcceptLabel.text = $"인슈어런스 가입 ({CasinoUiTheme.FormatMoney(cost)})";
                _insAcceptBtn.interactable = balance >= cost;
                _insAcceptLabel.color = _insAcceptBtn.interactable ? CasinoUiTheme.DarkText : CasinoUiTheme.PaperDim;
            }
            else if (showAction)
            {
                BlackjackHandState hand = localSeat.Hands[_table.ActiveHandIndex];
                _hitBtn.interactable = true;
                _standBtn.interactable = true;

                bool canDouble = BlackjackRules.CanDoubleDown(hand.Cards, hand.Bet, balance);
                bool canSplit = BlackjackRules.CanSplit(hand.Cards, localSeat.HasSplit, hand.Bet, balance);
                bool canSurrender = BlackjackRules.CanSurrender(hand.Cards, localSeat.HasSplit, hand.Bet);

                SetActionEnabled(_doubleBtn, _doubleKeyBg, _doubleLabel, canDouble);
                SetActionEnabled(_splitBtn, _splitKeyBg, _splitLabel, canSplit);
                SetActionEnabled(_surrenderBtn, _surrenderKeyBg, _surrenderLabel, canSurrender);
                _surrenderLabel.text = canSurrender ? $"포기 (+{CasinoUiTheme.FormatMoney(hand.Bet / 2)})" : "포기";
            }
            else if (showWaiting)
            {
                _waitingText.text = _table.Phase == BlackjackPhase.DealerTurn
                    ? "딜러가 카드를 공개하는 중..."
                    : _table.Phase == BlackjackPhase.Insurance
                        ? "다른 플레이어의 인슈어런스 선택 대기 중..."
                        : _table.ActiveSeatIndex is >= 0 and < CasinoBlackjackTable.MaxSeats
                            ? $"{_table.Seats[_table.ActiveSeatIndex].OccupantName} 차례 대기 중..."
                            : "대기 중...";
            }
        }

        private static void SetActionEnabled(Button btn, Image keyBg, Text label, bool enabled)
        {
            btn.interactable = enabled;
            keyBg.color = enabled ? CasinoUiTheme.Paper : new Color(0.96f, 0.95f, 0.92f, 0.20f);
            label.color = enabled ? CasinoUiTheme.Paper : new Color(0.96f, 0.95f, 0.92f, 0.28f);
        }

        private void HandleHotkeys(Keyboard kb, int localSeatIdx)
        {
            if (_table.Phase == BlackjackPhase.Betting || _table.Phase == BlackjackPhase.Settled)
            {
                if (kb.spaceKey.wasPressedThisFrame && _dealBtn.interactable)
                    _manager.RequestBjDeal();
                return;
            }

            if (_table.Phase == BlackjackPhase.Insurance)
            {
                if (kb.yKey.wasPressedThisFrame && _insAcceptBtn.interactable)
                    _manager.RequestBjInsurance(true);
                else if (kb.nKey.wasPressedThisFrame)
                    _manager.RequestBjInsurance(false);
                return;
            }

            if (_table.Phase == BlackjackPhase.PlayerTurn && _table.ActiveSeatIndex == localSeatIdx)
            {
                if (kb.hKey.wasPressedThisFrame && _hitBtn.interactable)
                    _manager.RequestBjHit();
                else if (kb.sKey.wasPressedThisFrame && _standBtn.interactable)
                    _manager.RequestBjStand();
                else if (kb.dKey.wasPressedThisFrame && _doubleBtn.interactable)
                    _manager.RequestBjDouble();
                else if (kb.pKey.wasPressedThisFrame && _splitBtn.interactable)
                    _manager.RequestBjSplit();
                else if (kb.xKey.wasPressedThisFrame && _surrenderBtn.interactable)
                    _manager.RequestBjSurrender();
            }
        }

        private void HandleRebet()
        {
            if (_table == null)
                return;
            int seatIdx = _table.FindSeatOf(_manager.LocalClientId);
            if (seatIdx < 0)
                return;
            int target = Math.Min(_table.Seats[seatIdx].LastBet, _manager.SharedBalance);
            _manager.RequestBjSetBet(Math.Max(0, target));
        }

        private void HandleDoubleStagedBet()
        {
            if (_table == null)
                return;
            int seatIdx = _table.FindSeatOf(_manager.LocalClientId);
            if (seatIdx < 0)
                return;
            BlackjackSeatState seat = _table.Seats[seatIdx];
            int cur = _table.Phase == BlackjackPhase.Settled ? seat.LastBet : seat.StagedBet;
            int cap = Math.Min(_manager.Settings.BlackjackMaxBet, _manager.SharedBalance);
            _manager.RequestBjSetBet(Math.Min(cap, cur * 2));
        }

        private void HandleAllInBet()
        {
            int cap = Math.Min(_manager.Settings.BlackjackMaxBet, _manager.SharedBalance);
            _manager.RequestBjSetBet(Math.Max(0, cap));
        }

        private Button CreateBetUtility(Transform parent, string name, string label, float x, float width, Action onClick)
        {
            Button btn = CasinoUiTheme.CreateCleanTab(name, parent, label, 15, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)btn.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(x, -20f), new Vector2(x + width, 20f));
            btn.onClick.AddListener(() => onClick());
            return btn;
        }

        private static Image CreateDealingCardSlot(Transform parent, string name, Vector2 pos, Vector2 anchor)
        {
            Image slotBg = CasinoUiTheme.CreateSolid(name, parent, new Color(1f, 1f, 1f, 0.06f), raycast: false);
            CasinoUiTheme.SetAnchored(slotBg.rectTransform, anchor, pos, new Vector2(64f, 88f));

            Text placeholder = CasinoUiTheme.CreateText("Empty", slotBg.transform, "·", 24, CasinoUiTheme.PaperFaint, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(placeholder.rectTransform);

            RectTransform cardRect = CasinoUiTheme.CreateRect("CardArt", slotBg.transform);
            CasinoUiTheme.Fill(cardRect);
            Image cardImg = cardRect.gameObject.AddComponent<Image>();
            cardImg.preserveAspect = true;
            cardImg.raycastTarget = false;
            cardImg.enabled = false;
            return cardImg;
        }

        private void ResetDealingViewTracking()
        {
            _lastDealPlayerCount = 0;
            _lastDealDealerCount = 0;
            _lastDealHoleRevealed = false;
            _dealPlayerPop[0] = 0f;
            _dealPlayerPop[1] = 0f;
            _dealDealerPop[0] = 0f;
            _dealDealerPop[1] = 0f;
        }

        private void RefreshDealingView(BlackjackSeatState localSeat)
        {
            if (_table == null)
                return;

            // 테이블 전체 배분 진행도 계산(베팅 좌석 수 × 2 + 딜러 2장).
            int bettingSeats = 0;
            int dealtTotal = _table.DealerCards.Count;
            for (int s = 0; s < CasinoBlackjackTable.MaxSeats; s++)
            {
                if (_table.Seats[s].Hands[0].Bet > 0)
                {
                    bettingSeats++;
                    dealtTotal += _table.Seats[s].Hands[0].Cards.Count;
                }
            }
            int expectedTotal = Math.Max(4, (bettingSeats + 1) * 2);
            int clampedDealt = Math.Min(dealtTotal, expectedTotal);

            // 내 패 2장 슬롯 갱신.
            int playerCount = localSeat != null && localSeat.Hands[0].Bet > 0 ? localSeat.Hands[0].Cards.Count : 0;
            bool playerNaturalBj = false;
            for (int i = 0; i < 2; i++)
            {
                if (i < playerCount)
                {
                    PlayingCard c = localSeat.Hands[0].Cards[i];
                    _dealPlayerCards[i].sprite = _art.GetCardSprite(c);
                    _dealPlayerCards[i].enabled = true;
                    if (i >= _lastDealPlayerCount)
                        _dealPlayerPop[i] = 1f;
                }
                else
                {
                    _dealPlayerCards[i].enabled = false;
                    _dealPlayerCards[i].rectTransform.localScale = Vector3.one;
                }
            }

            if (playerCount > 0)
            {
                HandEvaluation pEval = BlackjackRules.EvaluateHand(localSeat.Hands[0].Cards);
                playerNaturalBj = pEval.IsNaturalBlackjack;
                _dealPlayerScoreText.text = pEval.DisplayLabel;
                _dealPlayerScoreText.color = playerNaturalBj ? CasinoUiTheme.WarmAmber
                    : pEval.Total == 21 ? CasinoUiTheme.CashMint
                    : CasinoUiTheme.Paper;
            }
            else
            {
                _dealPlayerScoreText.text = "-";
                _dealPlayerScoreText.color = CasinoUiTheme.PaperDim;
            }

            // 딜러 2장 슬롯 갱신(2번째 카드는 공개 전 뒷면, 공개 시 앞면 팝인).
            int dealerCount = _table.DealerCards.Count;
            bool holeRevealed = _table.DealerHoleRevealed;
            for (int i = 0; i < 2; i++)
            {
                if (i < dealerCount)
                {
                    bool faceDown = i == 1 && !holeRevealed;
                    _dealDealerCards[i].sprite = faceDown
                        ? _art.GetCardBackSprite()
                        : _art.GetCardSprite(_table.DealerCards[i]);
                    _dealDealerCards[i].enabled = true;
                    if (i >= _lastDealDealerCount || (i == 1 && holeRevealed && !_lastDealHoleRevealed))
                        _dealDealerPop[i] = 1f;
                }
                else
                {
                    _dealDealerCards[i].enabled = false;
                    _dealDealerCards[i].rectTransform.localScale = Vector3.one;
                }
            }

            bool dealerNaturalBj = false;
            if (dealerCount == 0)
            {
                _dealDealerScoreText.text = "-";
                _dealDealerScoreText.color = CasinoUiTheme.PaperDim;
            }
            else if (!holeRevealed && dealerCount >= 2)
            {
                _dealDealerScoreText.text = $"{_table.DealerCards[0].BlackjackValue} + ?";
                _dealDealerScoreText.color = CasinoUiTheme.Paper;
            }
            else
            {
                HandEvaluation dEval = BlackjackRules.EvaluateHand(_table.DealerCards);
                dealerNaturalBj = dEval.IsNaturalBlackjack;
                _dealDealerScoreText.text = dEval.DisplayLabel;
                _dealDealerScoreText.color = dealerNaturalBj ? CasinoUiTheme.WarmAmber : CasinoUiTheme.Paper;
            }

            // 상단 상태·진행바 갱신.
            bool isDealerReveal = _table.Phase == BlackjackPhase.DealerTurn;
            Color accent = playerNaturalBj || dealerNaturalBj
                ? CasinoUiTheme.WarmAmber
                : isDealerReveal
                    ? CasinoUiTheme.CashMint
                    : CasinoUiTheme.WarmAmber;
            _dealAccentBar.color = accent;
            _dealProgressFill.color = accent;
            _dealProgressFill.rectTransform.anchorMax = new Vector2(
                isDealerReveal ? 1f : Mathf.Clamp01((float)clampedDealt / expectedTotal), 1f);

            _dealTitleText.text = isDealerReveal ? "딜러 공개" : "카드 배분";
            _dealTitleText.color = accent;
            _dealStepText.text = isDealerReveal ? "오픈 확인" : $"{clampedDealt} / {expectedTotal}";

            if (playerNaturalBj)
            {
                _dealStatusText.text = isDealerReveal ? "★ BLACKJACK 21! · 딜러 패 확인 중..." : "★ BLACKJACK 21! · 배분 마무리 중...";
                _dealStatusText.color = CasinoUiTheme.WarmAmber;
                _dealVsText.text = "BJ!";
                _dealVsText.color = CasinoUiTheme.WarmAmber;
            }
            else if (dealerNaturalBj && holeRevealed)
            {
                _dealStatusText.text = "딜러 BLACKJACK 21 공개!";
                _dealStatusText.color = CasinoUiTheme.AlertRed;
                _dealVsText.text = "VS";
                _dealVsText.color = CasinoUiTheme.AlertRed;
            }
            else
            {
                _dealStatusText.text = !string.IsNullOrEmpty(_table.StatusBanner) ? _table.StatusBanner : "카드 배분 중...";
                _dealStatusText.color = CasinoUiTheme.Paper;
                _dealVsText.text = "VS";
                _dealVsText.color = CasinoUiTheme.PaperDim;
            }

            _lastDealPlayerCount = playerCount;
            _lastDealDealerCount = dealerCount;
            _lastDealHoleRevealed = holeRevealed;
        }

        private void TickDealingViewAnimations(float dt)
        {
            if (_dealingViewRoot == null || !_dealingViewRoot.activeSelf)
                return;

            for (int i = 0; i < 2; i++)
            {
                if (_dealPlayerPop[i] > 0f)
                {
                    _dealPlayerPop[i] = Mathf.Max(0f, _dealPlayerPop[i] - dt * 5.2f);
                    float s = 1f + _dealPlayerPop[i] * _dealPlayerPop[i] * 0.28f;
                    _dealPlayerCards[i].rectTransform.localScale = new Vector3(s, s, 1f);
                }
                if (_dealDealerPop[i] > 0f)
                {
                    _dealDealerPop[i] = Mathf.Max(0f, _dealDealerPop[i] - dt * 5.2f);
                    float s = 1f + _dealDealerPop[i] * _dealDealerPop[i] * 0.28f;
                    _dealDealerCards[i].rectTransform.localScale = new Vector3(s, s, 1f);
                }
            }
        }
    }
}
