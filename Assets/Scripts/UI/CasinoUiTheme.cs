using System.Globalization;
using GhostHunter.Gameplay.Casino;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// GhostHunter 네이티브 인월드 HUD 디자인 토큰·키캡 액션 빌더.
    /// 둥근 검정+얇은 금테 웹 대시보드 스타일을 배제하고, 프로젝트의 <see cref="TheftHud"/>·
    /// <see cref="SettingsUiKit"/> 와 통일된 직각 잉크·아이보리 키캡·민트 현금색(<c>#54D6AD</c>)·
    /// 직관적 타이포그래피 위주로 구성한다.
    /// </summary>
    internal static class CasinoUiTheme
    {
        public static readonly Color Ink = new(0.06f, 0.06f, 0.07f, 0.84f);
        public static readonly Color InkSoft = new(0.06f, 0.06f, 0.07f, 0.56f);
        public static readonly Color InkHover = new(0.14f, 0.14f, 0.17f, 0.92f);
        public static readonly Color InkPress = new(0.03f, 0.03f, 0.04f, 0.96f);

        public static readonly Color Paper = new(0.96f, 0.95f, 0.92f, 1f);
        public static readonly Color PaperDim = new(0.76f, 0.75f, 0.72f, 0.88f);
        public static readonly Color PaperFaint = new(0.96f, 0.95f, 0.92f, 0.24f);
        public static readonly Color DarkText = new(0.08f, 0.08f, 0.10f, 1f);

        // TheftHud 의 현금 정산 색(#54d6ad)과 통일.
        public static readonly Color CashMint = new(0.33f, 0.84f, 0.68f, 1f);
        public static readonly Color WarmAmber = new(0.96f, 0.75f, 0.30f, 1f);
        public static readonly Color AlertRed = new(0.91f, 0.30f, 0.30f, 1f);
        public static readonly Color Hairline = new(1f, 1f, 1f, 0.12f);

        private static Font _font;

        public static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static void SetRect(
            RectTransform rect,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin = default,
            Vector2 offsetMax = default)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        public static void SetAnchored(RectTransform rect, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        public static void Fill(RectTransform rect) => SetRect(rect, Vector2.zero, Vector2.one);

        public static Image CreateSolid(string name, Transform parent, Color color, bool raycast = false)
        {
            RectTransform rect = CreateRect(name, parent);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor alignment,
            bool bold = false,
            bool shadow = true)
        {
            RectTransform rect = CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;

            if (shadow)
            {
                Shadow sh = rect.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.82f);
                sh.effectDistance = new Vector2(1.5f, -2f);
            }

            return text;
        }

        /// <summary>
        /// GhostHunter <see cref="TheftHud"/> 스타일의 직각 키캡 + 깔끔한 라벨 액션 버튼.
        /// 둥근 테두리·무지개 색 없이 게임 화면 위에 자연스럽게 뜨는 1인칭 인터랙션 프롬프트다.
        /// </summary>
        public static Button CreateKeycapAction(
            string name,
            Transform parent,
            string keyLabel,
            string actionLabel,
            bool primary,
            out Text labelText,
            out Image keycapBg,
            out Image accentBar)
        {
            Color normalBg = primary ? Paper : Ink;
            Color hoverBg = primary ? Color.white : InkHover;
            Color pressBg = primary ? new Color(0.84f, 0.82f, 0.78f, 1f) : InkPress;

            Image bg = CreateSolid(name, parent, Color.white, raycast: true);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = new ColorBlock
            {
                normalColor = normalBg,
                highlightedColor = hoverBg,
                pressedColor = pressBg,
                selectedColor = normalBg,
                disabledColor = new Color(0.06f, 0.06f, 0.07f, 0.34f),
                colorMultiplier = 1f,
                fadeDuration = 0.07f,
            };
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            bool wideKey = keyLabel.Length > 2;
            float keyW = wideKey ? 68f : 32f;

            keycapBg = CreateSolid("Keycap", bg.transform, primary ? DarkText : Paper);
            SetRect(keycapBg.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(10f, -15f), new Vector2(10f + keyW, 15f));

            Text keyTxt = CreateText("KeyTxt", keycapBg.transform, keyLabel, wideKey ? 13 : 16,
                primary ? Paper : DarkText, TextAnchor.MiddleCenter, bold: true, shadow: false);
            Fill(keyTxt.rectTransform);

            labelText = CreateText("Label", bg.transform, actionLabel, 19,
                primary ? DarkText : Paper, TextAnchor.MiddleLeft, bold: true, shadow: !primary);
            SetRect(labelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f + keyW, 0f), new Vector2(-10f, 0f));

            accentBar = CreateSolid("AccentBar", bg.transform, primary ? WarmAmber : Color.clear);
            SetRect(accentBar.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));

            return button;
        }

        /// <summary>테두리 없이 글자와 밑줄로만 반응하는 미니멀 텍스트 버튼(베팅 선택·재베팅 등).</summary>
        public static Button CreateCleanTab(
            string name,
            Transform parent,
            string label,
            int fontSize,
            out Text labelText,
            out Image underline)
        {
            Image bg = CreateSolid(name, parent, Color.white, raycast: true);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = new ColorBlock
            {
                normalColor = InkSoft,
                highlightedColor = InkHover,
                pressedColor = InkPress,
                selectedColor = InkSoft,
                disabledColor = new Color(0.06f, 0.06f, 0.07f, 0.25f),
                colorMultiplier = 1f,
                fadeDuration = 0.07f,
            };
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            labelText = CreateText("Label", bg.transform, label, fontSize, Paper, TextAnchor.MiddleCenter, bold: true, shadow: true);
            Fill(labelText.rectTransform);

            underline = CreateSolid("Underline", bg.transform, Color.clear);
            SetRect(underline.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));
            return button;
        }

        public static Button CreateChipButton(
            string name,
            Transform parent,
            CasinoArtGenerator art,
            int denomination,
            string label,
            out Text labelText)
        {
            RectTransform rect = CreateRect(name, parent);
            var img = rect.gameObject.AddComponent<Image>();
            img.sprite = art != null ? art.GetChipSprite(denomination) : null;
            img.preserveAspect = true;
            img.color = Color.white;
            img.raycastTarget = true;

            Shadow sh = rect.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.72f);
            sh.effectDistance = new Vector2(0f, -4f);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1f, 0.98f, 0.88f, 1f),
                pressedColor = new Color(0.78f, 0.76f, 0.72f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.38f, 0.38f, 0.38f, 0.42f),
                colorMultiplier = 1f,
                fadeDuration = 0.06f,
            };
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            Color textCol = denomination <= 1 ? DarkText : Paper;
            labelText = CreateText("Label", rect, label, 15, textCol, TextAnchor.MiddleCenter, bold: true, shadow: denomination > 1);
            Fill(labelText.rectTransform);
            return button;
        }

        public static string FormatMoney(int amount)
            => "$" + amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
