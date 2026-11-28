using System;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 3D 슬롯머신 착석 시 화면 위에 최소한으로 떠 있는 GhostHunter 네이티브 키캡 HUD.
    /// 둥근 테두리·컨테이너 박스를 제거하고, 좌상단 공금 타이포·우상단 키캡([I]·[Q])·
    /// 하단 플로팅 베팅 탭과 [SPACE] 당기기만 깔끔하게 배치한다.
    /// </summary>
    internal sealed class CasinoSlotUi
    {
        private readonly CasinoLobbyManager _manager;
        private readonly CasinoArtGenerator _art;
        private readonly Action _onCloseRequested;

        private readonly GameObject _root;
        private readonly Text _balanceText;
        private readonly Text _tierSubText;
        private readonly Text _hintText;

        private readonly Button[] _betButtons = new Button[4];
        private readonly Text[] _betLabels = new Text[4];
        private readonly Image[] _betUnderlines = new Image[4];
        private readonly Button _maxBetButton;
        private readonly Button _autoButton;
        private readonly Text _autoLabel;
        private readonly Image _autoUnderline;
        private readonly Button _spinButton;
        private readonly Text _spinLabel;

        private readonly GameObject _paytableDrawer;
        private readonly Text _payHeaderText;
        private readonly Text[] _payMultTexts = new Text[8];
        private readonly Text[] _payDollarTexts = new Text[8];
        private readonly Image[] _payRowBgs = new Image[8];

        private readonly GameObject _toastRoot;
        private readonly Text _toastText;

        private CasinoSlotMachine _machine;
        private float _displayedBalance;
        private float _toastUntil;
        private bool _paytableOpen;

        public bool IsVisible => _root != null && _root.activeSelf;
        public int SelectedBet => _manager != null ? _manager.SelectedSlotBet : 1;

        public CasinoSlotUi(Transform canvasParent, CasinoLobbyManager manager, Action onCloseRequested)
        {
            _manager = manager;
            _art = manager.Art;
            _onCloseRequested = onCloseRequested;

            RectTransform rootRect = CasinoUiTheme.CreateRect("SlotMinimalHud", canvasParent);
            CasinoUiTheme.Fill(rootRect);
            _root = rootRect.gameObject;

            // ── 좌상단: 박스 없는 순수 타이포 공금 + 등급 ──
            _balanceText = CasinoUiTheme.CreateText("Balance", rootRect, "$0", 38, CasinoUiTheme.CashMint, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_balanceText.rectTransform, new Vector2(0f, 1f), new Vector2(148f, -44f), new Vector2(240f, 46f));

            _tierSubText = CasinoUiTheme.CreateText("TierSub", rootRect, "CLASSIC SLOTS · MAX 77×", 15, CasinoUiTheme.PaperDim, TextAnchor.UpperLeft, bold: true);
            CasinoUiTheme.SetAnchored(_tierSubText.rectTransform, new Vector2(0f, 1f), new Vector2(180f, -80f), new Vector2(304f, 24f));

            // ── 우상단: [I] 배당표 · [Q] 일어나기 플로팅 키캡 ──
            Button payBtn = CasinoUiTheme.CreateKeycapAction("PayToggle", rootRect, "I", "배당표", primary: false, out _, out _, out _);
            CasinoUiTheme.SetAnchored((RectTransform)payBtn.transform, new Vector2(1f, 1f), new Vector2(-248f, -46f), new Vector2(128f, 44f));
            payBtn.onClick.AddListener(TogglePaytable);

            Button leaveBtn = CasinoUiTheme.CreateKeycapAction("LeaveBtn", rootRect, "Q", "일어나기", primary: false, out _, out _, out _);
            CasinoUiTheme.SetAnchored((RectTransform)leaveBtn.transform, new Vector2(1f, 1f), new Vector2(-102f, -46f), new Vector2(152f, 44f));
            leaveBtn.onClick.AddListener(() => _onCloseRequested?.Invoke());

            // ── 우측 선택형 직각 배당표 서랍(기본 닫힘) ──
            Image payBg = CasinoUiTheme.CreateSolid("PaytableDrawer", rootRect, new Color(0.05f, 0.05f, 0.07f, 0.92f), raycast: true);
            CasinoUiTheme.SetAnchored(payBg.rectTransform, new Vector2(1f, 0.5f), new Vector2(-186f, 10f), new Vector2(328f, 488f));
            Image payTopBar = CasinoUiTheme.CreateSolid("TopBar", payBg.transform, CasinoUiTheme.WarmAmber);
            CasinoUiTheme.SetRect(payTopBar.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -3f), Vector2.zero);
            _paytableDrawer = payBg.gameObject;

            _payHeaderText = CasinoUiTheme.CreateText("PayHead", payBg.transform, "배당표 · MAX 77×", 18, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: false);
            CasinoUiTheme.SetRect(_payHeaderText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(16f, -42f), new Vector2(-16f, -6f));

            SlotSymbol[] order =
            {
                SlotSymbol.Seven, SlotSymbol.Diamond, SlotSymbol.Mole,
                SlotSymbol.Bell, SlotSymbol.Bar, SlotSymbol.Clover, SlotSymbol.Cherry,
            };
            for (int r = 0; r < 8; r++)
            {
                bool twoCherry = r == 7;
                SlotSymbol sym = twoCherry ? SlotSymbol.Cherry : order[r];
                float topY = -48f - r * 53f;

                Image rowBg = CasinoUiTheme.CreateSolid($"Row_{r}", payBg.transform,
                    (r & 1) == 0 ? new Color(1f, 1f, 1f, 0.03f) : Color.clear);
                CasinoUiTheme.SetRect(rowBg.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(10f, topY - 48f), new Vector2(-10f, topY));
                _payRowBgs[r] = rowBg;

                RectTransform iconRect = CasinoUiTheme.CreateRect("Icon", rowBg.transform);
                CasinoUiTheme.SetRect(iconRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -18f), new Vector2(44f, 18f));
                Image ic = iconRect.gameObject.AddComponent<Image>();
                ic.sprite = _art.GetSymbolSprite(sym);
                ic.preserveAspect = true;
                ic.raycastTarget = false;

                string label = twoCherry ? "체리 ×2" : $"{SlotMachineRules.SymbolName(sym)} ×3";
                Text nm = CasinoUiTheme.CreateText("Nm", rowBg.transform, label, 15, CasinoUiTheme.Paper, TextAnchor.MiddleLeft, bold: true, shadow: false);
                CasinoUiTheme.SetRect(nm.rectTransform, new Vector2(0f, 0f), new Vector2(0.60f, 1f), new Vector2(52f, 0f), Vector2.zero);

                _payMultTexts[r] = CasinoUiTheme.CreateText("Mult", rowBg.transform, "77×", 16, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true, shadow: false);
                CasinoUiTheme.SetRect(_payMultTexts[r].rectTransform, new Vector2(0.55f, 0f), new Vector2(0.76f, 1f), Vector2.zero, Vector2.zero);

                _payDollarTexts[r] = CasinoUiTheme.CreateText("Dol", rowBg.transform, "$77", 15, CasinoUiTheme.CashMint, TextAnchor.MiddleRight, bold: true, shadow: false);
                CasinoUiTheme.SetRect(_payDollarTexts[r].rectTransform, new Vector2(0.76f, 0f), Vector2.one, Vector2.zero, new Vector2(-10f, 0f));
            }
            _paytableDrawer.SetActive(false);

            // ── 우하단 보조 힌트 ──
            _hintText = CasinoUiTheme.CreateText("HintText", rootRect, "3D 레버 클릭 · 우클릭 둘러보기", 15, CasinoUiTheme.PaperDim, TextAnchor.MiddleRight, bold: true);
            CasinoUiTheme.SetAnchored(_hintText.rectTransform, new Vector2(1f, 0f), new Vector2(-180f, 36f), new Vector2(320f, 26f));

            // ── 하단 중앙: 컨테이너 박스 없이 떠 있는 플로팅 베팅 + [SPACE] 당기기 ──
            RectTransform bottomStage = CasinoUiTheme.CreateRect("BottomStage", rootRect);
            CasinoUiTheme.SetAnchored(bottomStage, new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(780f, 56f));

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                Button b = CasinoUiTheme.CreateCleanTab($"Bet_{i}", bottomStage, "$1", 18, out Text lbl, out Image ul);
                float x = 10f + i * 78f;
                CasinoUiTheme.SetRect((RectTransform)b.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(x, -22f), new Vector2(x + 70f, 22f));
                b.onClick.AddListener(() => _manager.SetSelectedSlotBetIndex(idx));
                _betButtons[i] = b;
                _betLabels[i] = lbl;
                _betUnderlines[i] = ul;
            }

            _maxBetButton = CasinoUiTheme.CreateCleanTab("MaxBtn", bottomStage, "최대", 15, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_maxBetButton.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(328f, -22f), new Vector2(390f, 22f));
            _maxBetButton.onClick.AddListener(() => _manager.SelectMaxSlotBet());

            _autoButton = CasinoUiTheme.CreateCleanTab("AutoBtn", bottomStage, "자동 OFF", 15, out _autoLabel, out _autoUnderline);
            CasinoUiTheme.SetRect((RectTransform)_autoButton.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(398f, -22f), new Vector2(492f, 22f));
            _autoButton.onClick.AddListener(() => _manager.ToggleSlotAutoSpin());

            _spinButton = CasinoUiTheme.CreateKeycapAction("SpinBtn", bottomStage, "SPACE", "당기기", primary: true, out _spinLabel, out _, out _);
            CasinoUiTheme.SetRect((RectTransform)_spinButton.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-264f, -24f), new Vector2(-10f, 24f));
            _spinButton.onClick.AddListener(() => _manager.TriggerSelectedSlotSpin());

            // 상단 중앙 토스트.
            Image toastBg = CasinoUiTheme.CreateSolid("SlotToast", rootRect, new Color(0.14f, 0.05f, 0.05f, 0.92f));
            CasinoUiTheme.SetAnchored(toastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(460f, 40f));
            Image toastBar = CasinoUiTheme.CreateSolid("Bar", toastBg.transform, CasinoUiTheme.AlertRed);
            CasinoUiTheme.SetRect(toastBar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            _toastText = CasinoUiTheme.CreateText("Txt", toastBg.transform, string.Empty, 17, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.Fill(_toastText.rectTransform);
            _toastRoot = toastBg.gameObject;
            _toastRoot.SetActive(false);

            _root.SetActive(false);
        }

        public void Open(CasinoSlotMachine machine)
        {
            _machine = machine;
            _displayedBalance = _manager.SharedBalance;
            _paytableOpen = false;
            _paytableDrawer.SetActive(false);
            _toastUntil = 0f;
            _toastRoot.SetActive(false);

            bool isVip = machine.Tier == SlotMachineTier.Vip;
            _tierSubText.text = isVip ? $"VIP SLOTS #{machine.MachineId + 1} · MAX 100×" : $"CLASSIC SLOTS #{machine.MachineId + 1} · MAX 77×";
            _payHeaderText.text = isVip ? "VIP 배당표 · MAX 100×" : "클래식 배당표 · MAX 77×";

            int[] bets = _manager.Settings.GetSlotBets(machine.Tier);
            for (int i = 0; i < _betButtons.Length; i++)
            {
                bool active = i < bets.Length;
                _betButtons[i].gameObject.SetActive(active);
                if (active)
                    _betLabels[i].text = CasinoUiTheme.FormatMoney(bets[i]);
            }

            _root.SetActive(true);
            RefreshDynamic();
        }

        public void Close()
        {
            _machine = null;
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
            if (!IsVisible || _machine == null)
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

            RefreshDynamic();

            if (allowHotkeys && Keyboard.current != null)
            {
                Keyboard kb = Keyboard.current;
                bool ready = _manager.IsMachineReadyForSpin(_machine);
                if (kb.spaceKey.wasPressedThisFrame && ready && _manager.SharedBalance >= _manager.SelectedSlotBet)
                    _manager.TriggerSelectedSlotSpin();
                else if (kb.iKey.wasPressedThisFrame)
                    TogglePaytable();
                else if (ready && kb.digit1Key.wasPressedThisFrame)
                    _manager.SetSelectedSlotBetIndex(0);
                else if (ready && kb.digit2Key.wasPressedThisFrame)
                    _manager.SetSelectedSlotBetIndex(1);
                else if (ready && kb.digit3Key.wasPressedThisFrame)
                    _manager.SetSelectedSlotBetIndex(2);
                else if (ready && kb.digit4Key.wasPressedThisFrame)
                    _manager.SetSelectedSlotBetIndex(3);
            }
        }

        private void RefreshDynamic()
        {
            if (_machine == null)
                return;

            bool ready = _manager.IsMachineReadyForSpin(_machine);
            int bet = _manager.SelectedSlotBet;
            bool canAfford = _manager.SharedBalance >= bet;

            _spinButton.interactable = ready && canAfford;
            _spinLabel.text = !ready ? "회전 중..." : canAfford ? "당기기" : "잔액 부족";
            _spinLabel.color = _spinButton.interactable ? CasinoUiTheme.DarkText : CasinoUiTheme.PaperDim;

            int selIdx = _manager.SelectedSlotBetIndex;
            for (int i = 0; i < _betButtons.Length; i++)
            {
                _betButtons[i].interactable = ready;
                bool sel = i == selIdx;
                _betUnderlines[i].color = sel ? CasinoUiTheme.WarmAmber : Color.clear;
                _betLabels[i].color = sel ? CasinoUiTheme.WarmAmber : CasinoUiTheme.Paper;
            }
            _maxBetButton.interactable = ready;

            _autoLabel.text = _manager.SlotAutoSpin ? "자동 ON" : "자동 OFF";
            _autoLabel.color = _manager.SlotAutoSpin ? CasinoUiTheme.CashMint : CasinoUiTheme.Paper;
            _autoUnderline.color = _manager.SlotAutoSpin ? CasinoUiTheme.CashMint : Color.clear;

            _hintText.text = !string.IsNullOrEmpty(_manager.HoverHint)
                ? _manager.HoverHint
                : "3D 레버 클릭 · 우클릭 둘러보기";
            _hintText.color = !string.IsNullOrEmpty(_manager.HoverHint) ? CasinoUiTheme.WarmAmber : CasinoUiTheme.PaperDim;

            if (_paytableOpen)
            {
                SlotSymbol[] order =
                {
                    SlotSymbol.Seven, SlotSymbol.Diamond, SlotSymbol.Mole,
                    SlotSymbol.Bell, SlotSymbol.Bar, SlotSymbol.Clover, SlotSymbol.Cherry,
                };
                int winRow = -1;
                if (_machine.IsCelebrating)
                    winRow = _machine.LastOutcome.IsTwoCherry ? 7 : 6 - (int)_machine.LastOutcome.MatchedSymbol;

                for (int r = 0; r < 8; r++)
                {
                    int mult = r == 7 ? 1 : SlotMachineRules.TripleMultiplier(_machine.Tier, order[r]);
                    _payMultTexts[r].text = $"{mult}×";
                    _payDollarTexts[r].text = CasinoUiTheme.FormatMoney(bet * mult);
                    _payRowBgs[r].color = r == winRow
                        ? new Color(0.12f, 0.34f, 0.24f, 0.72f)
                        : ((r & 1) == 0 ? new Color(1f, 1f, 1f, 0.03f) : Color.clear);
                }
            }
        }

        private void TogglePaytable()
        {
            _paytableOpen = !_paytableOpen;
            _paytableDrawer.SetActive(_paytableOpen);
            if (_paytableOpen)
                RefreshDynamic();
        }
    }
}
