using System;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.UI
{
    /// <summary>
    /// <see cref="CasinoJuiceDirector"/> 의 임팩트·서스펜스·당첨 폭주를 화면 공간에서 시각화하는
    /// 키네틱 VFX 오버레이(임팩트 플래시 · 4면 스트로브 프레임 · 방사형 콘페티 파편 ·
    /// 대각선 스피드 슬래시 컷인 · RGB 크로마틱 고스트 타이포 · 고속 롤링 배당 카운터).
    /// 모든 요소가 <c>raycastTarget = false</c> 여서 3D 클릭·HUD 조작을 절대 방해하지 않는다.
    /// </summary>
    internal sealed class CasinoJuiceOverlay : IDisposable
    {
        private const int ConfettiPoolSize = 40;

        private sealed class ConfettiShard
        {
            public RectTransform Rect;
            public Image Img;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Angle;
            public float Spin;
            public float Life;
            public float MaxLife;
            public Color BaseColor;
        }

        private readonly CasinoJuiceDirector _juice;
        private readonly GameObject _root;

        // 전체화면 플래시 + 4면 스트로브 바 + 코너 브래킷.
        private readonly Image _flashImage;
        private readonly Image[] _edgeBars = new Image[4];
        private readonly Image[] _cornerSegments = new Image[8];

        // 서스펜스 상단 긴장감 콜아웃.
        private readonly GameObject _tensionRoot;
        private readonly Text _tensionText;
        private readonly Image _tensionBar;

        // 방사형 스피드 파편 / 콘페티.
        private readonly ConfettiShard[] _shards = new ConfettiShard[ConfettiPoolSize];

        // 대각선 스피드 슬래시 컷인 배너.
        private readonly RectTransform _cutInRoot;
        private readonly Image _slashFill;
        private readonly Image _slashTopLaser;
        private readonly Image _slashBottomLaser;
        private readonly Text _headlineGhostCyan;
        private readonly Text _headlineGhostMagenta;
        private readonly Text _headlineMain;
        private readonly Text _payoutText;
        private readonly Text _subtitleText;
        private readonly Text _flippedTag;

        private bool _cutInActive;
        private CasinoCutInData _cutInData;
        private float _cutInElapsed;
        private bool _disposed;

        public CasinoJuiceOverlay(Transform canvasParent, CasinoJuiceDirector juice)
        {
            _juice = juice;

            RectTransform rootRect = CasinoUiTheme.CreateRect("CasinoJuiceOverlay", canvasParent);
            CasinoUiTheme.Fill(rootRect);
            // HUD 버튼이 위에 남아 클릭·가독성을 보장하도록 최하단 형제로 배치하고, 컷인만 상단 영역에 띄운다.
            rootRect.SetAsFirstSibling();
            _root = rootRect.gameObject;

            // 1) 전체화면 임팩트 플래시.
            _flashImage = CasinoUiTheme.CreateSolid("ImpactFlash", rootRect, Color.clear, raycast: false);
            CasinoUiTheme.Fill(_flashImage.rectTransform);

            // 2) 4면 스트로브 테두리 바(상·하·좌·우).
            _edgeBars[0] = CasinoUiTheme.CreateSolid("EdgeTop", rootRect, Color.clear, raycast: false);
            CasinoUiTheme.SetRect(_edgeBars[0].rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -12f), Vector2.zero);
            _edgeBars[1] = CasinoUiTheme.CreateSolid("EdgeBottom", rootRect, Color.clear, raycast: false);
            CasinoUiTheme.SetRect(_edgeBars[1].rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 12f));
            _edgeBars[2] = CasinoUiTheme.CreateSolid("EdgeLeft", rootRect, Color.clear, raycast: false);
            CasinoUiTheme.SetRect(_edgeBars[2].rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(12f, 0f));
            _edgeBars[3] = CasinoUiTheme.CreateSolid("EdgeRight", rootRect, Color.clear, raycast: false);
            CasinoUiTheme.SetRect(_edgeBars[3].rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-12f, 0f), Vector2.zero);

            // 3) 4코너 샤프 브래킷(서스펜스·피버 시 안쪽으로 조여드는 액션 프레임).
            BuildCornerBrackets(rootRect);

            // 4) 서스펜스 상단 긴장감 타이포 바.
            RectTransform tensionRect = CasinoUiTheme.CreateRect("TensionCallout", rootRect);
            CasinoUiTheme.SetAnchored(tensionRect, new Vector2(0.5f, 1f), new Vector2(0f, -54f), new Vector2(540f, 44f));
            _tensionRoot = tensionRect.gameObject;
            _tensionBar = CasinoUiTheme.CreateSolid("TensionUnderline", tensionRect, CasinoUiTheme.WarmAmber, raycast: false);
            CasinoUiTheme.SetRect(_tensionBar.rectTransform, new Vector2(0.15f, 0f), new Vector2(0.85f, 0f), Vector2.zero, new Vector2(0f, 4f));
            _tensionText = CasinoUiTheme.CreateText("TensionText", tensionRect, "3RD REEL...!", 30, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true);
            CasinoUiTheme.Fill(_tensionText.rectTransform);
            _tensionRoot.SetActive(false);

            // 5) 40개 키네틱 콘페티 / 스피드 파편 풀.
            RectTransform shardParent = CasinoUiTheme.CreateRect("ConfettiLayer", rootRect);
            CasinoUiTheme.Fill(shardParent);
            for (int i = 0; i < ConfettiPoolSize; i++)
            {
                Image img = CasinoUiTheme.CreateSolid($"Shard_{i}", shardParent, Color.clear, raycast: false);
                img.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                img.gameObject.SetActive(false);
                _shards[i] = new ConfettiShard { Rect = img.rectTransform, Img = img };
            }

            // 6) 대각선 슬래시 키네틱 컷인 배너(중앙 상단 — 하단 액션 도크를 절대 가리지 않는다).
            _cutInRoot = CasinoUiTheme.CreateRect("KineticCutIn", rootRect);
            CasinoUiTheme.SetAnchored(_cutInRoot, new Vector2(0.5f, 0.5f), new Vector2(0f, 145f), new Vector2(2200f, 248f));

            _slashFill = CasinoUiTheme.CreateSolid("SlashFill", _cutInRoot, new Color(0.03f, 0.03f, 0.05f, 0.90f), raycast: false);
            CasinoUiTheme.Fill(_slashFill.rectTransform);

            _slashTopLaser = CasinoUiTheme.CreateSolid("TopLaser", _cutInRoot, CasinoUiTheme.WarmAmber, raycast: false);
            CasinoUiTheme.SetRect(_slashTopLaser.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -6f), Vector2.zero);

            _slashBottomLaser = CasinoUiTheme.CreateSolid("BottomLaser", _cutInRoot, CasinoUiTheme.WarmAmber, raycast: false);
            CasinoUiTheme.SetRect(_slashBottomLaser.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 6f));

            // RGB 크로마틱 고스트 텍스트(시안/마젠타 이중 잔상으로 강렬한 타격감).
            _headlineGhostCyan = CasinoUiTheme.CreateText("GhostCyan", _cutInRoot, string.Empty, 76, new Color(0.10f, 0.95f, 1f, 0.65f), TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(_headlineGhostCyan.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-5f, 54f), new Vector2(1500f, 96f));

            _headlineGhostMagenta = CasinoUiTheme.CreateText("GhostMagenta", _cutInRoot, string.Empty, 76, new Color(1f, 0.16f, 0.68f, 0.65f), TextAnchor.MiddleCenter, bold: true, shadow: false);
            CasinoUiTheme.SetAnchored(_headlineGhostMagenta.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(5f, 50f), new Vector2(1500f, 96f));

            _headlineMain = CasinoUiTheme.CreateText("Headline", _cutInRoot, string.Empty, 76, CasinoUiTheme.Paper, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.SetAnchored(_headlineMain.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 52f), new Vector2(1500f, 96f));

            _payoutText = CasinoUiTheme.CreateText("Payout", _cutInRoot, string.Empty, 60, CasinoUiTheme.CashMint, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.SetAnchored(_payoutText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -26f), new Vector2(1200f, 76f));
            Outline payoutOutline = _payoutText.gameObject.AddComponent<Outline>();
            payoutOutline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            payoutOutline.effectDistance = new Vector2(2.5f, -2.5f);

            _subtitleText = CasinoUiTheme.CreateText("Subtitle", _cutInRoot, string.Empty, 24, CasinoUiTheme.PaperDim, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.SetAnchored(_subtitleText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -88f), new Vector2(1200f, 36f));

            _flippedTag = CasinoUiTheme.CreateText("FlippedTag", _cutInRoot, "▲ 화면 반전 OVERDRIVE ▲", 20, CasinoUiTheme.WarmAmber, TextAnchor.MiddleCenter, bold: true, shadow: true);
            CasinoUiTheme.SetAnchored(_flippedTag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 24f), new Vector2(560f, 32f));
            _flippedTag.gameObject.SetActive(false);

            _cutInRoot.gameObject.SetActive(false);

            if (_juice != null)
            {
                _juice.CutInTriggered += HandleCutInTriggered;
                _juice.ConfettiBurstRequested += SpawnConfettiBurst;
            }
        }

        public void HideImmediate()
        {
            _cutInActive = false;
            if (_cutInRoot != null)
                _cutInRoot.gameObject.SetActive(false);
            if (_tensionRoot != null)
                _tensionRoot.SetActive(false);
            if (_flashImage != null)
                _flashImage.color = Color.clear;
            for (int i = 0; i < _edgeBars.Length; i++)
            {
                if (_edgeBars[i] != null)
                    _edgeBars[i].color = Color.clear;
            }
            for (int i = 0; i < _cornerSegments.Length; i++)
            {
                if (_cornerSegments[i] != null)
                    _cornerSegments[i].color = Color.clear;
            }
            for (int i = 0; i < _shards.Length; i++)
            {
                _shards[i].Life = 0f;
                if (_shards[i].Img != null)
                    _shards[i].Img.gameObject.SetActive(false);
            }
        }

        public void Tick(float dt, bool isOpen)
        {
            if (_disposed || _root == null)
                return;

            if (!isOpen || _juice == null)
            {
                if (_root.activeSelf)
                {
                    HideImmediate();
                    _root.SetActive(false);
                }
                return;
            }

            if (!_root.activeSelf)
                _root.SetActive(true);

            dt = Mathf.Clamp(dt, 0f, 0.05f);
            float now = Time.unscaledTime;

            // 1) 전체화면 임팩트 플래시.
            Color fc = _juice.ScreenFlashColor;
            fc.a = _juice.ScreenFlashAlpha;
            _flashImage.color = fc;

            // 2) 4면 스트로브 바 + 코너 브래킷.
            float edgeAlpha = _juice.EdgeStrobeAlpha;
            Color edgeCol = _juice.EdgeStrobeColor;
            float thickness = edgeAlpha > 0.01f
                ? Mathf.Lerp(8f, _juice.ActiveCelebrationTier >= CasinoWinIntensity.Big ? 28f : 18f, edgeAlpha)
                : 0f;

            edgeCol.a = edgeAlpha * 0.85f;
            for (int i = 0; i < 4; i++)
                _edgeBars[i].color = edgeCol;
            _edgeBars[0].rectTransform.offsetMin = new Vector2(0f, -thickness);
            _edgeBars[1].rectTransform.offsetMax = new Vector2(0f, thickness);
            _edgeBars[2].rectTransform.offsetMax = new Vector2(thickness, 0f);
            _edgeBars[3].rectTransform.offsetMin = new Vector2(-thickness, 0f);

            Color bracketCol = edgeCol;
            bracketCol.a = edgeAlpha * 0.95f;
            float inset = Mathf.Lerp(26f, 64f, _juice.TensionLevel * 0.85f + _juice.HeartbeatPulse * 0.25f);
            UpdateCornerBrackets(inset, bracketCol);

            // 3) 서스펜스 상단 콜아웃.
            bool showTension = _juice.TensionLevel > 0.16f && !_cutInActive;
            _tensionRoot.SetActive(showTension);
            if (showTension)
            {
                string label = string.IsNullOrEmpty(_juice.TensionLabel) ? "HIGH TENSION!!" : _juice.TensionLabel;
                _tensionText.text = label;
                float pulse = 1f + _juice.HeartbeatPulse * 0.18f + 0.04f * Mathf.Sin(now * 24f);
                _tensionRoot.transform.localScale = new Vector3(pulse, pulse, 1f);
                Color tc = Color.Lerp(CasinoUiTheme.WarmAmber, new Color(1f, 0.28f, 0.20f, 1f), _juice.TensionLevel);
                _tensionText.color = tc;
                _tensionBar.color = tc;
            }

            // 4) 키네틱 콘페티 파편 시뮬레이션.
            TickConfetti(dt);

            // 5) 대각선 슬래시 컷인 애니메이션.
            TickCutIn(dt, now);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_juice != null)
            {
                _juice.CutInTriggered -= HandleCutInTriggered;
                _juice.ConfettiBurstRequested -= SpawnConfettiBurst;
            }
            if (_root != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(_root);
                else
                    Object.DestroyImmediate(_root);
            }
        }

        private void HandleCutInTriggered(CasinoCutInData data)
        {
            if (_disposed || _cutInRoot == null)
                return;

            _cutInActive = true;
            _cutInData = data;
            _cutInElapsed = 0f;

            int headSize = data.Intensity switch
            {
                CasinoWinIntensity.Jackpot => 84,
                CasinoWinIntensity.Big => 74,
                CasinoWinIntensity.Medium => 64,
                _ => 56,
            };
            _headlineMain.fontSize = headSize;
            _headlineGhostCyan.fontSize = headSize;
            _headlineGhostMagenta.fontSize = headSize;

            _headlineMain.text = data.Headline;
            _headlineGhostCyan.text = data.Headline;
            _headlineGhostMagenta.text = data.Headline;
            _headlineMain.color = data.IsLoss ? new Color(1f, 0.34f, 0.34f, 1f) : Color.white;

            bool hasPayout = data.Payout > 0;
            _payoutText.gameObject.SetActive(hasPayout);
            _payoutText.text = hasPayout ? "+$0" : string.Empty;
            _payoutText.color = data.Intensity >= CasinoWinIntensity.Big ? CasinoUiTheme.WarmAmber : CasinoUiTheme.CashMint;

            bool hasSub = !string.IsNullOrEmpty(data.Subtitle);
            _subtitleText.gameObject.SetActive(hasSub);
            _subtitleText.text = data.Subtitle;
            _subtitleText.color = data.IsLoss ? new Color(1f, 0.72f, 0.72f, 0.95f) : CasinoUiTheme.Paper;

            _slashTopLaser.color = data.AccentColor;
            _slashBottomLaser.color = data.AccentColor;
            _slashFill.color = data.IsLoss
                ? new Color(0.14f, 0.02f, 0.03f, 0.88f)
                : new Color(0.03f, 0.03f, 0.06f, 0.86f);

            _cutInRoot.gameObject.SetActive(true);
        }

        private void TickCutIn(float dt, float now)
        {
            if (!_cutInActive || _cutInRoot == null)
                return;

            _cutInElapsed += dt;
            if (_cutInElapsed >= _cutInData.Duration)
            {
                _cutInActive = false;
                _cutInRoot.gameObject.SetActive(false);
                return;
            }

            float t = _cutInElapsed;
            float dur = Mathf.Max(0.25f, _cutInData.Duration);
            float norm = t / dur;

            // 진입 슬램(0.00~0.14s: 2.55x → 1.0x 탄성 강타) + 퇴장 휘핑(0.84~1.00s).
            float scale;
            float slideX = 0f;
            float alpha = 1f;
            if (t < 0.14f)
            {
                float u = t / 0.14f;
                scale = Mathf.Lerp(2.55f, 0.94f, u * u);
            }
            else if (t < 0.24f)
            {
                float u = (t - 0.14f) / 0.10f;
                scale = Mathf.Lerp(0.94f, 1.0f, u);
            }
            else if (norm > 0.84f)
            {
                float u = (norm - 0.84f) / 0.16f;
                slideX = u * u * 1900f;
                scale = Mathf.Lerp(1f, 0.72f, u);
                alpha = 1f - u;
            }
            else
            {
                float beatHz = _cutInData.Intensity == CasinoWinIntensity.Jackpot ? 18f : 12f;
                scale = 1f + (_cutInData.IsLoss ? 0f : 0.055f * Mathf.Abs(Mathf.Sin(t * beatHz)));
            }

            // 카메라 롤·트라우마에 연동해 슬래시 배너도 과격하게 흔들리고 기울어진다!
            float tilt = _cutInData.IsLoss ? 3.2f : -4.2f;
            if (_juice != null)
                tilt += Mathf.Clamp(Mathf.Sin(now * 26f) * _juice.Trauma * 5.5f, -7f, 7f);

            float jitterX = _juice != null ? Mathf.Sin(now * 67f) * _juice.Trauma * 14f : 0f;
            float jitterY = _juice != null ? Mathf.Cos(now * 59f) * _juice.Trauma * 10f : 0f;

            _cutInRoot.anchoredPosition = new Vector2(slideX + jitterX, 152f + jitterY);
            _cutInRoot.localScale = new Vector3(scale, scale, 1f);
            _cutInRoot.localRotation = Quaternion.Euler(0f, 0f, tilt);

            // RGB 크로마틱 고스트 간격(트라우마·잭팟에 비례해 강렬하게 분리!).
            float ghostOffset = 4f + (_juice != null ? _juice.Trauma * 11f : 0f);
            _headlineGhostCyan.rectTransform.anchoredPosition = new Vector2(-ghostOffset, 54f + ghostOffset * 0.25f);
            _headlineGhostMagenta.rectTransform.anchoredPosition = new Vector2(ghostOffset, 50f - ghostOffset * 0.25f);

            // 잭팟·대승 시 네온 레이저 색 회전 + 고속 배당 롤링 카운트업.
            Color laser = _cutInData.Intensity == CasinoWinIntensity.Jackpot
                ? Color.HSVToRGB((now * 1.25f) % 1f, 0.85f, 1f)
                : _cutInData.AccentColor;
            laser.a = alpha;
            _slashTopLaser.color = laser;
            _slashBottomLaser.color = laser;

            Color fill = _slashFill.color;
            fill.a = 0.90f * alpha;
            _slashFill.color = fill;

            Color mainCol = _cutInData.IsLoss
                ? new Color(1f, 0.34f, 0.34f, alpha)
                : (_cutInData.Intensity == CasinoWinIntensity.Jackpot
                    ? Color.Lerp(Color.white, new Color(1f, 0.94f, 0.45f, 1f), 0.5f + 0.5f * Mathf.Sin(now * 28f))
                    : Color.white);
            mainCol.a = alpha;
            _headlineMain.color = mainCol;

            Color cyanCol = _headlineGhostCyan.color;
            cyanCol.a = 0.68f * alpha;
            _headlineGhostCyan.color = cyanCol;

            Color magCol = _headlineGhostMagenta.color;
            magCol.a = 0.68f * alpha;
            _headlineGhostMagenta.color = magCol;

            if (_cutInData.Payout > 0)
            {
                float countProgress = Mathf.Clamp01(t / Mathf.Min(0.75f, dur * 0.48f));
                float eased = 1f - Mathf.Pow(1f - countProgress, 3f);
                int shown = Mathf.Max(1, Mathf.RoundToInt(_cutInData.Payout * eased));
                string multTag = _cutInData.Multiplier >= 2 ? $"  ({ _cutInData.Multiplier }×)" : string.Empty;
                _payoutText.text = "+" + CasinoUiTheme.FormatMoney(shown) + multTag;
                float pScale = 1f + (1f - eased) * 0.26f + 0.05f * Mathf.Sin(now * 24f);
                _payoutText.rectTransform.localScale = new Vector3(pScale, pScale, 1f);
                Color pc = _payoutText.color;
                pc.a = alpha;
                _payoutText.color = pc;
            }

            if (_subtitleText.gameObject.activeSelf)
            {
                Color sc = _subtitleText.color;
                sc.a = alpha * 0.95f;
                _subtitleText.color = sc;
            }

            // 화면 반전 중일 때 아케이드 오버드라이브 배지 점멸!
            bool showFlipped = _juice != null && _juice.IsScreenFlipped && !_cutInData.IsLoss;
            _flippedTag.gameObject.SetActive(showFlipped);
            if (showFlipped)
            {
                Color ftc = Color.HSVToRGB((now * 1.4f) % 1f, 0.78f, 1f);
                ftc.a = alpha;
                _flippedTag.color = ftc;
            }
        }

        private void SpawnConfettiBurst(int count, Color accent)
        {
            if (_disposed)
                return;

            int spawned = 0;
            for (int i = 0; i < ConfettiPoolSize && spawned < count; i++)
            {
                ConfettiShard sh = _shards[i];
                if (sh.Life > 0f)
                    continue;

                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float speed = UnityEngine.Random.Range(460f, 1480f);
                sh.Pos = new Vector2(UnityEngine.Random.Range(-180f, 180f), UnityEngine.Random.Range(-80f, 160f));
                sh.Vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 240f);
                sh.Angle = UnityEngine.Random.Range(0f, 360f);
                sh.Spin = UnityEngine.Random.Range(-760f, 760f);
                sh.MaxLife = UnityEngine.Random.Range(0.75f, 1.55f);
                sh.Life = sh.MaxLife;

                Color c = (spawned % 4) switch
                {
                    0 => accent,
                    1 => new Color(1f, 0.92f, 0.35f, 1f),
                    2 => new Color(0.32f, 0.96f, 0.76f, 1f),
                    _ => new Color(1f, 0.36f, 0.74f, 1f),
                };
                sh.BaseColor = c;

                bool isStreak = (spawned % 3) == 0;
                sh.Rect.sizeDelta = isStreak
                    ? new Vector2(UnityEngine.Random.Range(44f, 96f), UnityEngine.Random.Range(6f, 11f))
                    : new Vector2(UnityEngine.Random.Range(14f, 26f), UnityEngine.Random.Range(14f, 26f));
                sh.Rect.anchoredPosition = sh.Pos;
                sh.Rect.localRotation = Quaternion.Euler(0f, 0f, sh.Angle);
                sh.Img.color = c;
                sh.Img.gameObject.SetActive(true);
                spawned++;
            }
        }

        private void TickConfetti(float dt)
        {
            for (int i = 0; i < ConfettiPoolSize; i++)
            {
                ConfettiShard sh = _shards[i];
                if (sh.Life <= 0f)
                    continue;

                sh.Life -= dt;
                if (sh.Life <= 0f)
                {
                    sh.Img.gameObject.SetActive(false);
                    continue;
                }

                sh.Vel.y -= 1180f * dt;
                sh.Vel *= 1f - 1.35f * dt;
                sh.Pos += sh.Vel * dt;
                sh.Angle += sh.Spin * dt;

                sh.Rect.anchoredPosition = sh.Pos;
                sh.Rect.localRotation = Quaternion.Euler(0f, 0f, sh.Angle);
                Color c = sh.BaseColor;
                c.a = Mathf.Clamp01(sh.Life / Mathf.Max(0.1f, sh.MaxLife * 0.45f));
                sh.Img.color = c;
            }
        }

        private void BuildCornerBrackets(RectTransform parent)
        {
            for (int i = 0; i < 8; i++)
                _cornerSegments[i] = CasinoUiTheme.CreateSolid($"CornerSeg_{i}", parent, Color.clear, raycast: false);
        }

        private void UpdateCornerBrackets(float inset, Color color)
        {
            const float len = 58f;
            const float thick = 5f;
            for (int i = 0; i < 8; i++)
                _cornerSegments[i].color = color;

            // 좌상단
            CasinoUiTheme.SetRect(_cornerSegments[0].rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(inset, -inset - thick), new Vector2(inset + len, -inset));
            CasinoUiTheme.SetRect(_cornerSegments[1].rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(inset, -inset - len), new Vector2(inset + thick, -inset));
            // 우상단
            CasinoUiTheme.SetRect(_cornerSegments[2].rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-inset - len, -inset - thick), new Vector2(-inset, -inset));
            CasinoUiTheme.SetRect(_cornerSegments[3].rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-inset - thick, -inset - len), new Vector2(-inset, -inset));
            // 좌하단
            CasinoUiTheme.SetRect(_cornerSegments[4].rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(inset, inset), new Vector2(inset + len, inset + thick));
            CasinoUiTheme.SetRect(_cornerSegments[5].rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(inset, inset), new Vector2(inset + thick, inset + len));
            // 우하단
            CasinoUiTheme.SetRect(_cornerSegments[6].rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-inset - len, inset), new Vector2(-inset, inset + thick));
            CasinoUiTheme.SetRect(_cornerSegments[7].rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-inset - thick, inset), new Vector2(-inset, inset + len));
        }
    }
}
