using GhostHunter.Core;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 화면 중앙 전술 조준점과 문 상호작용([E] 문 열기/닫기) UGUI HUD.
    /// 구 IMGUI 하단 조작 안내 상자(입 안 용량 게이지와 겹치던 프로토타입 박스)를 제거하고,
    /// <see cref="HealthHud"/>·<see cref="TheftHud"/> 와 통일된 SDF 안티앨리어싱 스타일로 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrosshairUI : MonoBehaviour
    {
        private const int CanvasSortingOrder = 125;
        private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);
        private static readonly Color MopAccent = new(0.42f, 0.88f, 1f, 1f);
        private static readonly Color IdleBracket = new(1f, 1f, 1f, 0.28f);

        private ILocalPlayerContext _localPlayer;
        private readonly HudUiFactory _ui = new();

        private Canvas _canvas;
        private GameObject _reticleRoot;
        private Image _dot;
        private RectTransform _bracketsRect;
        private Image _brackets;

        private GameObject _doorPrompt;
        private RectTransform _doorPromptRect;
        private Text _doorLabel;
        private bool _shownDoorOpen;
        private bool _doorPromptInitialized;

        private GameObject _preSpawnBanner;
        private float _bracketScale = 1.15f;

        private void Awake()
        {
            Services.TryGet(out _localPlayer);
            BuildCanvas();
        }

        private void LateUpdate()
        {
            if (_localPlayer == null)
                Services.TryGet(out _localPlayer);

            if (_localPlayer == null)
            {
                SetVisible(reticle: false, door: false, preSpawn: false);
                return;
            }

            bool hasPlayer = _localPlayer.Targeter != null;
            PlayerInputReader input = _localPlayer.Input;
            bool hidden = input != null
                && (input.IsGameplayInputLocked || input.IsWheelInputLocked || input.IsDeathInputLocked);

            if (_preSpawnBanner.activeSelf != !hasPlayer)
                _preSpawnBanner.SetActive(!hasPlayer);

            bool showReticle = hasPlayer && !hidden;
            if (_reticleRoot.activeSelf != showReticle)
                _reticleRoot.SetActive(showReticle);

            if (!showReticle)
            {
                if (_doorPrompt.activeSelf)
                    _doorPrompt.SetActive(false);
                return;
            }

            UpdateReticle();
            UpdateDoorPrompt();
        }

        private void OnDestroy() => _ui.Dispose();

        private void SetVisible(bool reticle, bool door, bool preSpawn)
        {
            if (_reticleRoot != null && _reticleRoot.activeSelf != reticle)
                _reticleRoot.SetActive(reticle);
            if (_doorPrompt != null && _doorPrompt.activeSelf != door)
                _doorPrompt.SetActive(door);
            if (_preSpawnBanner != null && _preSpawnBanner.activeSelf != preSpawn)
                _preSpawnBanner.SetActive(preSpawn);
        }

        private void UpdateReticle()
        {
            Color targetColor = ResolveReticleState(out bool engaged);
            _dot.color = targetColor;

            Color bracketColor = engaged
                ? new Color(targetColor.r, targetColor.g, targetColor.b, 0.90f)
                : IdleBracket;
            _brackets.color = Color.Lerp(_brackets.color, bracketColor, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));

            float desiredScale = engaged ? 0.88f : 1.16f;
            _bracketScale = Mathf.Lerp(_bracketScale, desiredScale, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            _bracketsRect.localScale = new Vector3(_bracketScale, _bracketScale, 1f);
        }

        private Color ResolveReticleState(out bool engaged)
        {
            PlayerInteractor interactor = _localPlayer.Interactor;
            if (interactor != null && interactor.CurrentDoor != null)
            {
                engaged = true;
                return HudUiFactory.CashMint;
            }

            PlayerCleaningController cleaning = _localPlayer.CleaningController;
            if (cleaning != null && cleaning.IsMopEquipped)
            {
                engaged = false;
                return MopAccent;
            }

            PlayerMouth mouth = _localPlayer.Mouth;
            if (mouth != null && mouth.CurrentPrompt != PlayerMouth.Prompt.None)
            {
                engaged = true;
                return mouth.CurrentPrompt switch
                {
                    PlayerMouth.Prompt.NoSpace => HudUiFactory.AlertCrimson,
                    PlayerMouth.Prompt.Drag => HudUiFactory.WarmAmber,
                    _ => HudUiFactory.CashMint,
                };
            }

            FurnitureTargeter targeter = _localPlayer.Targeter;
            if (targeter != null && targeter.CurrentTarget != null)
            {
                engaged = true;
                return targeter.CurrentTarget.CanBite
                    ? HudUiFactory.CashMint
                    : HudUiFactory.AlertCrimson;
            }

            engaged = false;
            return HudUiFactory.Paper;
        }

        private void UpdateDoorPrompt()
        {
            PlayerInteractor interactor = _localPlayer.Interactor;
            DoorInteractable door = interactor != null ? interactor.CurrentDoor : null;
            bool show = door != null;
            if (_doorPrompt.activeSelf != show)
                _doorPrompt.SetActive(show);
            if (!show)
                return;

            bool isOpen = door.IsOpen;
            if (!_doorPromptInitialized || _shownDoorOpen != isOpen)
            {
                _doorPromptInitialized = true;
                _shownDoorOpen = isOpen;
                _doorLabel.text = isOpen ? "문 닫기" : "문 열기";
                float width = 58f + _doorLabel.preferredWidth + 18f;
                _doorPromptRect.sizeDelta = new Vector2(Mathf.Max(136f, width), 42f);
            }
        }

        private void BuildCanvas()
        {
            _canvas = _ui.CreateCanvas("CrosshairCanvas", transform, CanvasSortingOrder, ReferenceResolution);
            Font font = HudUiFactory.DefaultFont;

            Sprite dotSprite = _ui.CreateReticleDotSprite(32, "CrosshairDotRuntime");
            Sprite bracketsSprite = _ui.CreateReticleBracketsSprite(64, "CrosshairBracketsRuntime");
            Sprite cardSprite = _ui.CreateRoundedRectSprite(64, 10f, "CrosshairCardRuntime");
            Sprite borderSprite = _ui.CreateRoundedBorderSprite(64, 10f, 1.6f, "CrosshairBorderRuntime");
            Sprite shadowSprite = _ui.CreateSoftShadowSprite(64, 10f, 10f, "CrosshairShadowRuntime");
            Sprite keySprite = _ui.CreateRoundedRectSprite(48, 7f, "CrosshairKeyRuntime");
            Sprite keyRimSprite = _ui.CreateRoundedBorderSprite(48, 7f, 1.3f, "CrosshairKeyRimRuntime");
            Sprite chipSprite = _ui.CreateRoundedRectSprite(32, 6f, "CrosshairAccentRuntime");

            // 중앙 전술 조준점.
            RectTransform reticleRect = HudUiFactory.CreateRect("Reticle", _canvas.transform);
            reticleRect.anchorMin = reticleRect.anchorMax = new Vector2(0.5f, 0.5f);
            reticleRect.pivot = new Vector2(0.5f, 0.5f);
            reticleRect.sizeDelta = new Vector2(36f, 36f);
            reticleRect.anchoredPosition = Vector2.zero;

            _brackets = HudUiFactory.CreateImage("Brackets", reticleRect, bracketsSprite);
            _brackets.color = IdleBracket;
            _bracketsRect = _brackets.rectTransform;
            _bracketsRect.anchorMin = _bracketsRect.anchorMax = new Vector2(0.5f, 0.5f);
            _bracketsRect.sizeDelta = new Vector2(30f, 30f);

            _dot = HudUiFactory.CreateImage("Dot", reticleRect, dotSprite);
            _dot.color = HudUiFactory.Paper;
            RectTransform dotRect = _dot.rectTransform;
            dotRect.anchorMin = dotRect.anchorMax = new Vector2(0.5f, 0.5f);
            dotRect.sizeDelta = new Vector2(14f, 14f);
            _reticleRoot = reticleRect.gameObject;

            // 중앙 아래 문 상호작용 카드([E] 문 열기/닫기).
            _doorPromptRect = HudUiFactory.CreateRect("DoorPrompt", _canvas.transform);
            _doorPromptRect.anchorMin = _doorPromptRect.anchorMax = new Vector2(0.5f, 0.5f);
            _doorPromptRect.pivot = new Vector2(0.5f, 1f);
            _doorPromptRect.sizeDelta = new Vector2(144f, 42f);
            _doorPromptRect.anchoredPosition = new Vector2(0f, -44f);

            Image doorShadow = HudUiFactory.CreateSlicedImage("Shadow", _doorPromptRect, shadowSprite, HudUiFactory.SoftShadow);
            HudUiFactory.Stretch(doorShadow.rectTransform, new Vector2(-9f, -9f), new Vector2(9f, 9f));

            Image doorSurface = HudUiFactory.CreateSlicedImage("Surface", _doorPromptRect, cardSprite, HudUiFactory.CardSurfaceStrong);
            HudUiFactory.Stretch(doorSurface.rectTransform);

            Image doorAccent = HudUiFactory.CreateSlicedImage("Accent", _doorPromptRect, chipSprite, HudUiFactory.CashMint);
            doorAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            doorAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            doorAccent.rectTransform.offsetMin = new Vector2(4f, 7f);
            doorAccent.rectTransform.offsetMax = new Vector2(7f, -7f);

            RectTransform key = HudUiFactory.CreateKeycapBadge("KeyE", _doorPromptRect, "E", 26f, 26f, 15,
                keySprite, keyRimSprite, font, out _);
            key.anchorMin = key.anchorMax = new Vector2(0f, 0.5f);
            key.pivot = new Vector2(0f, 0.5f);
            key.anchoredPosition = new Vector2(16f, 0f);

            RectTransform doorLabelRect = HudUiFactory.CreateRect("LabelArea", _doorPromptRect);
            doorLabelRect.anchorMin = Vector2.zero;
            doorLabelRect.anchorMax = Vector2.one;
            doorLabelRect.offsetMin = new Vector2(52f, 0f);
            doorLabelRect.offsetMax = new Vector2(-14f, 0f);
            _doorLabel = HudUiFactory.CreateText("Label", doorLabelRect, font, "문 열기", 17,
                TextAnchor.MiddleLeft, HudUiFactory.Paper);

            Image doorBorder = HudUiFactory.CreateSlicedImage("Border", _doorPromptRect, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(doorBorder.rectTransform);

            _doorPrompt = _doorPromptRect.gameObject;
            _doorPrompt.SetActive(false);

            // 스폰 전(프로토타입 단독 실행) 안내 배너 — 상단 중앙에 배치해 하단 HUD를 가리지 않는다.
            RectTransform banner = HudUiFactory.CreateRect("PreSpawnBanner", _canvas.transform);
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.sizeDelta = new Vector2(420f, 40f);
            banner.anchoredPosition = new Vector2(0f, -24f);

            Image bannerBg = HudUiFactory.CreateSlicedImage("Surface", banner, cardSprite, HudUiFactory.CardSurface);
            HudUiFactory.Stretch(bannerBg.rectTransform);
            Image bannerBorder = HudUiFactory.CreateSlicedImage("Border", banner, borderSprite, HudUiFactory.CardBorder);
            HudUiFactory.Stretch(bannerBorder.rectTransform);
            HudUiFactory.CreateText("Text", banner, font, "Tab 접속 패널에서 Local → Host 를 눌러 시작", 15,
                TextAnchor.MiddleCenter, HudUiFactory.PaperDim, FontStyle.Bold, addShadow: false);

            _preSpawnBanner = banner.gameObject;
            _preSpawnBanner.SetActive(false);
        }
    }
}
