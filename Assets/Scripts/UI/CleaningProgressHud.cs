using GhostHunter.Core;
using GhostHunter.Gameplay.Cleaning;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 화면 좌측 상단에 스테이지 청소 진행도를 두 줄로 띄운다 — 대걸레로 닦은 얼룩, 드릴카로 반출한 목표 가구.
    /// 두 작업을 합친 전체 진행도는 미정(D-14)이라 합산하지 않는다. 값은 <see cref="ICleaningService.TaskProgress"/>
    /// (복제 상태)에서 읽으므로 Host·Client 모두 같은 수치를 본다. 청소 서비스가 없는 씬에서는 숨는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CleaningProgressHud : MonoBehaviour
    {
        private const int CanvasSortingOrder = 150;
        private const float RefreshInterval = 0.2f;
        private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
        private const float Margin = 28f;
        private const float PanelWidth = 312f;
        private const float PaddingX = 16f;
        private const float PaddingTop = 14f;
        private const float PaddingBottom = 14f;
        private const float TitleHeight = 24f;
        private const float DividerGap = 10f;
        private const float RowHeight = 24f;
        private const float BarHeight = 8f;
        private const float RowSpacing = 12f;
        private const float FillLerpSpeed = 10f;

        private static readonly Color BarColor = new(0.36f, 0.78f, 1f, 1f);
        private static readonly Color DoneColor = HudUiFactory.CashMint;

        private readonly HudUiFactory _ui = new();
        private ICleaningService _cleaning;
        private Canvas _canvas;
        private GameObject _panel;
        private Image _cardBorder;
        private Image _statusPillBg;
        private Text _statusPillText;
        private Row _stainRow;
        private Row _furnitureRow;
        private float _refreshRemaining;
        private bool _allCompleteShown;
        private bool _statusInitialized;

        private sealed class Row
        {
            public Image Icon;
            public Text Value;
            public RectTransform Fill;
            public Image FillImage;
            public int ShownDone = -1;
            public int ShownTotal = -1;
            public float TargetRatio;
            public float DisplayedRatio;
            public bool RatioInitialized;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_stainRow != null)
                StepFill(_stainRow, dt);
            if (_furnitureRow != null)
                StepFill(_furnitureRow, dt);

            _refreshRemaining -= dt;
            if (_refreshRemaining > 0f)
                return;

            _refreshRemaining = RefreshInterval;
            if (_cleaning == null || _cleaning is Object unityObject && unityObject == null)
                Services.TryGet(out _cleaning);

            bool visible = _cleaning != null && !(_cleaning is Object alive && alive == null);
            if (visible && _canvas == null)
                BuildCanvas();
            if (_panel != null && _panel.activeSelf != visible)
                _panel.SetActive(visible);
            if (!visible)
                return;

            CleaningTaskProgress progress = _cleaning.TaskProgress;
            bool stainsDone = Apply(_stainRow, progress.CleanedStains, progress.TotalStains);
            bool furnitureDone = Apply(_furnitureRow, progress.DeliveredFurniture, progress.TotalFurniture);
            bool allComplete = (progress.TotalStains > 0 || progress.TotalFurniture > 0)
                && (progress.TotalStains == 0 || stainsDone)
                && (progress.TotalFurniture == 0 || furnitureDone);

            if (!_statusInitialized || _allCompleteShown != allComplete)
            {
                _statusInitialized = true;
                _allCompleteShown = allComplete;
                _statusPillText.text = allComplete ? "완료" : "진행 중";
                _statusPillText.color = allComplete ? DoneColor : HudUiFactory.HeadlampGlow;
                _statusPillBg.color = allComplete
                    ? new Color(0.33f, 0.84f, 0.68f, 0.18f)
                    : new Color(1f, 0.79f, 0.60f, 0.14f);
                _cardBorder.color = allComplete
                    ? new Color(0.33f, 0.84f, 0.68f, 0.45f)
                    : HudUiFactory.CardBorder;
            }
        }

        private void OnDestroy() => _ui.Dispose();

        private static bool Apply(Row row, int done, int total)
        {
            bool complete = total > 0 && done >= total;
            if (row.ShownDone == done && row.ShownTotal == total)
                return complete;

            row.ShownDone = done;
            row.ShownTotal = total;
            row.Value.text = total > 0 ? $"{done} / {total}" : "-";
            row.Value.color = complete ? DoneColor : HudUiFactory.Paper;
            row.FillImage.color = complete ? DoneColor : BarColor;
            row.Icon.color = complete ? DoneColor : HudUiFactory.PaperDim;
            row.TargetRatio = CleaningTaskProgress.Ratio(done, total);
            if (!row.RatioInitialized)
            {
                row.RatioInitialized = true;
                row.DisplayedRatio = row.TargetRatio;
                row.Fill.anchorMax = new Vector2(row.DisplayedRatio, 1f);
            }
            return complete;
        }

        private static void StepFill(Row row, float deltaTime)
        {
            if (!row.RatioInitialized || Mathf.Approximately(row.DisplayedRatio, row.TargetRatio))
                return;

            row.DisplayedRatio = Mathf.Lerp(row.DisplayedRatio, row.TargetRatio,
                1f - Mathf.Exp(-FillLerpSpeed * deltaTime));
            if (Mathf.Abs(row.DisplayedRatio - row.TargetRatio) < 0.002f)
                row.DisplayedRatio = row.TargetRatio;
            row.Fill.anchorMax = new Vector2(row.DisplayedRatio, 1f);
        }

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("CleaningProgressCanvas", transform, CanvasSortingOrder, ReferenceResolution);
            Font font = HudUiFactory.DefaultFont;

            Sprite cardSprite = _ui.CreateRoundedRectSprite(64, 12f, "CleaningCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(64, 12f, 1.6f, "CleaningBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(64, 12f, 12f, "CleaningShadowRuntime");
            Sprite trackSprite = _ui.CreateGlossBarSprite(48, 16, 6f, "CleaningTrackRuntime", verticalGloss: false);
            Sprite fillSprite = _ui.CreateGlossBarSprite(48, 16, 6f, "CleaningFillRuntime", verticalGloss: true);
            Sprite chipSprite = _ui.CreateRoundedRectSprite(32, 7f, "CleaningChipRuntime");
            Sprite whiteSprite = _ui.CreateWhiteSprite("CleaningWhiteRuntime");
            Sprite sparkleSprite = _ui.CreateSparkleIconSprite(48, "CleaningSparkleRuntime");
            Sprite crateSprite = _ui.CreateCrateIconSprite(48, "CleaningCrateRuntime");

            float rowBlock = RowHeight + 4f + BarHeight;
            float height = PaddingTop + TitleHeight + DividerGap + rowBlock * 2f + RowSpacing + PaddingBottom;

            RectTransform panelRect = HudUiFactory.CreateRect("CleaningProgressPanel", _canvas.transform);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.sizeDelta = new Vector2(PanelWidth, height);
            panelRect.anchoredPosition = new Vector2(Margin, -Margin);
            _panel = panelRect.gameObject;

            Image shadow = HudUiFactory.CreateSlicedImage("Shadow", panelRect, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(shadow.rectTransform, new Vector2(-12f, -12f), new Vector2(12f, 12f));

            Image surface = HudUiFactory.CreateSlicedImage("Surface", panelRect, cardSprite, HudUiFactory.CardSurface);
            HudUiFactory.Stretch(surface.rectTransform);

            // 상단 헤드램프 앰버 포인트 바.
            Image topAccent = HudUiFactory.CreateImage("TopAccent", panelRect, whiteSprite);
            topAccent.color = new Color(1f, 0.79f, 0.60f, 0.45f);
            topAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            topAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            topAccent.rectTransform.offsetMin = new Vector2(14f, -2.5f);
            topAccent.rectTransform.offsetMax = new Vector2(-14f, -0.5f);

            float y = -PaddingTop;
            CreateAnchoredText("Title", panelRect, "청소 진행도", font, 17, FontStyle.Bold,
                TextAnchor.MiddleLeft, HudUiFactory.Paper, PaddingX, -PaddingX - 66f, y, TitleHeight);

            // 우상단 상태 칩("진행 중" / "완료").
            RectTransform pillRect = HudUiFactory.CreateRect("StatusPill", panelRect);
            pillRect.anchorMin = new Vector2(1f, 1f);
            pillRect.anchorMax = new Vector2(1f, 1f);
            pillRect.pivot = new Vector2(1f, 1f);
            pillRect.sizeDelta = new Vector2(58f, 20f);
            pillRect.anchoredPosition = new Vector2(-PaddingX, y - 2f);
            _statusPillBg = HudUiFactory.CreateSlicedImage("Bg", pillRect, chipSprite, new Color(1f, 0.79f, 0.60f, 0.14f));
            _statusPillText = HudUiFactory.CreateText("Label", pillRect, font, "진행 중", 12,
                TextAnchor.MiddleCenter, HudUiFactory.HeadlampGlow, FontStyle.Bold, addShadow: false);

            // 구분선.
            y -= TitleHeight + 4f;
            Image divider = HudUiFactory.CreateImage("Divider", panelRect, whiteSprite);
            divider.color = new Color(1f, 1f, 1f, 0.08f);
            divider.rectTransform.anchorMin = new Vector2(0f, 1f);
            divider.rectTransform.anchorMax = new Vector2(1f, 1f);
            divider.rectTransform.offsetMin = new Vector2(PaddingX, y - 1f);
            divider.rectTransform.offsetMax = new Vector2(-PaddingX, y);

            y -= DividerGap - 4f;
            _stainRow = CreateRow(panelRect, "Stains", "얼룩 닦기", sparkleSprite, trackSprite, fillSprite, font, y);
            y -= rowBlock + RowSpacing;
            _furnitureRow = CreateRow(panelRect, "Delivery", "물품 반출", crateSprite, trackSprite, fillSprite, font, y);

            _cardBorder = HudUiFactory.CreateSlicedImage("Border", panelRect, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(_cardBorder.rectTransform);
        }

        private static Row CreateRow(
            RectTransform parent,
            string name,
            string label,
            Sprite iconSprite,
            Sprite trackSprite,
            Sprite fillSprite,
            Font font,
            float y)
        {
            Image icon = HudUiFactory.CreateImage(name + "Icon", parent, iconSprite);
            icon.preserveAspect = true;
            icon.color = HudUiFactory.PaperDim;
            RectTransform iconRect = icon.rectTransform;
            iconRect.anchorMin = new Vector2(0f, 1f);
            iconRect.anchorMax = new Vector2(0f, 1f);
            iconRect.pivot = new Vector2(0f, 1f);
            iconRect.sizeDelta = new Vector2(16f, 16f);
            iconRect.anchoredPosition = new Vector2(PaddingX, y - 4f);

            CreateAnchoredText(name + "Label", parent, label, font, 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, HudUiFactory.PaperDim, PaddingX + 22f, -PaddingX - 68f, y, RowHeight);
            Text value = CreateAnchoredText(name + "Value", parent, "-", font, 15, FontStyle.Bold,
                TextAnchor.MiddleRight, HudUiFactory.Paper, PaddingX + 22f, -PaddingX, y, RowHeight);

            RectTransform back = HudUiFactory.CreateRect(name + "Bar", parent);
            back.anchorMin = new Vector2(0f, 1f);
            back.anchorMax = new Vector2(1f, 1f);
            back.pivot = new Vector2(0.5f, 1f);
            back.offsetMin = new Vector2(PaddingX, y - RowHeight - 4f - BarHeight);
            back.offsetMax = new Vector2(-PaddingX, y - RowHeight - 4f);
            Image backImage = back.gameObject.AddComponent<Image>();
            backImage.sprite = trackSprite;
            backImage.type = Image.Type.Sliced;
            backImage.color = HudUiFactory.TrackSurface;
            backImage.raycastTarget = false;

            Image fillImage = HudUiFactory.CreateSlicedImage("Fill", back, fillSprite, BarColor);
            RectTransform fill = fillImage.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;

            return new Row { Icon = icon, Value = value, Fill = fill, FillImage = fillImage };
        }

        private static Text CreateAnchoredText(
            string name,
            RectTransform parent,
            string content,
            Font font,
            int size,
            FontStyle style,
            TextAnchor alignment,
            Color color,
            float left,
            float right,
            float y,
            float height)
        {
            RectTransform rect = HudUiFactory.CreateRect(name, parent);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, y - height);
            rect.offsetMax = new Vector2(right, y);

            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.text = content;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Shadow shadow = rect.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.72f);
            shadow.effectDistance = new Vector2(1f, -1.2f);
            return text;
        }
    }
}
