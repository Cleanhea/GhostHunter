using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GhostHunter.Gameplay.FurnitureDriver;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.Gameplay.Theft;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>HUD 배치·게이지 방향과 런타임 도형의 소유·해제를 검증한다.</summary>
    public sealed class HudPresentationFlowTests
    {
        private readonly List<GameObject> _roots = new();
        private readonly List<Object> _assets = new();
        private Sprite _icon;

        [SetUp]
        public void SetUp()
        {
            var texture = new Texture2D(1, 1);
            _assets.Add(texture);
            _icon = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), Vector2.one * 0.5f);
            _assets.Add(_icon);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject root in _roots)
                if (root != null)
                    Object.Destroy(root);
            yield return null;
            foreach (Object asset in _assets)
                if (asset != null)
                    Object.DestroyImmediate(asset);
            _roots.Clear();
            _assets.Clear();
        }

        [Test]
        public void 원형_HUD의_배치와_채움_방향을_유지한다()
        {
            var settings = CreateSettings<MoleSkillUiSettings>();
            Canvas mole = Build<MoleSkillHud>(settings);
            Assert.AreEqual(200, mole.sortingOrder);
            CheckTopRight(mole, "DetectionIndicator", settings, 0);
            CheckTopRight(mole, "ExcavationIndicator", settings, 1);
            CheckRing(mole, "DetectionIndicator/ProgressRing", clockwise: false);
            CheckRing(mole, "ExcavationIndicator/ProgressRing", clockwise: false);

            Canvas headlamp = Build<HeadlampChargeHud>(settings);
            Assert.AreEqual(201, headlamp.sortingOrder);
            CheckTopRight(headlamp, "HeadlampChargeIndicator", settings, 2);
            CheckRing(headlamp, "HeadlampChargeIndicator/ChargeRing", clockwise: true);
            RectTransform icon = (RectTransform)headlamp.transform.Find("HeadlampChargeIndicator/Icon");
            Assert.AreEqual(new Vector2(0.31f, 0.16f), icon.anchorMin);
            Assert.AreEqual(new Vector2(0.69f, 0.54f), icon.anchorMax);

            Canvas lighter = Build<LighterFuelHud>(settings);
            Assert.AreEqual(201, lighter.sortingOrder);
            CheckTopRight(lighter, "LighterFuelIndicator", settings, 3);
            CheckRing(lighter, "LighterFuelIndicator/FuelRing", clockwise: true);

            var driverSettings = CreateSettings<FurnitureDriverUiSettings>();
            Canvas driver = Build<FurnitureDriverActionHud>(driverSettings);
            Assert.AreEqual(140, driver.sortingOrder);
            CheckRing(driver, "ActionGauge/Fill", clockwise: true);
            RectTransform gauge = (RectTransform)driver.transform.Find("ActionGauge");
            Assert.AreEqual(Vector2.one * 0.5f, gauge.anchorMin);
            Assert.AreEqual(Vector2.zero, gauge.anchoredPosition);
            Assert.AreEqual(Vector2.one * driverSettings.RingDiameter, gauge.sizeDelta);

            Canvas wheel = Build<QuickSlotWheelUi>(CreateSettings<QuickSlotUiSettings>());
            Assert.AreEqual(150, wheel.sortingOrder);
            // 휠: 맨손 + 아이템 5칸 = 부채꼴 6개. 도형만 회전하고 아이콘은 똑바로 선다.
            for (int i = 0; i < 6; i++)
            {
                Transform wedge = wheel.transform.Find($"Wheel/Content/Wedge_{i}");
                Assert.IsNotNull(wedge, $"휠 칸 {i} 가 없다");
                Assert.AreEqual(Image.Type.Simple, wedge.Find("Shape/Fill").GetComponent<Image>().type);
                Assert.AreEqual(0f, Mathf.DeltaAngle(-i * 60f, wedge.Find("Shape").localEulerAngles.z), 0.01f,
                    $"칸 {i} 도형은 12시에서 시계 방향 {i * 60}°");
                Assert.AreEqual(Quaternion.identity, wedge.Find("IconRoot").localRotation);
            }
            Assert.IsNull(wheel.transform.Find("Wheel/Content/Wedge_6"));
            // 상시 슬롯바는 없다(2026-12-13 사용자 요청) — 휠이 닫혀 있으면 화면에 퀵슬롯이 떠 있지 않다.
            Assert.IsNull(wheel.transform.Find("Hotbar"), "하단 상시 슬롯바는 뺐다");
            Assert.IsFalse(wheel.transform.Find("Wheel").gameObject.activeSelf, "휠은 Tab 을 누르기 전에는 닫혀 있다");
            var toast = (RectTransform)wheel.transform.Find("PickupToast");
            Assert.IsNotNull(toast, "획득 알림 카드");
            Assert.IsFalse(toast.gameObject.activeSelf, "획득 알림은 새 장비를 얻었을 때만 뜬다");
            Assert.AreEqual(new Vector2(1f, 0f), toast.anchorMin);
        }

        [UnityTest]
        public IEnumerator HUD를_제거하면_도형을_해제하고_외부_아이콘을_보존한다()
        {
            var settings = CreateSettings<MoleSkillUiSettings>();
            Canvas[] canvases =
            {
                Build<MoleSkillHud>(settings), Build<HeadlampChargeHud>(settings), Build<LighterFuelHud>(settings),
                Build<FurnitureDriverActionHud>(CreateSettings<FurnitureDriverUiSettings>()),
                Build<QuickSlotWheelUi>(CreateSettings<QuickSlotUiSettings>()),
            };
            var generated = new HashSet<Object>();
            foreach (Canvas canvas in canvases)
                foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
                    if (image.sprite != null && image.sprite != _icon)
                    {
                        generated.Add(image.sprite);
                        generated.Add(image.sprite.texture);
                    }
            Assert.Greater(generated.Count, 0);

            foreach (GameObject root in _roots)
                Object.Destroy(root);
            // OnDestroy 안에서 요청한 스프라이트·텍스처 해제까지 기다린다.
            yield return null;
            yield return null;
            foreach (Object resource in generated)
                Assert.IsTrue(resource == null, "HUD가 만든 스프라이트나 텍스처가 남았습니다.");
            Assert.IsTrue(_icon != null && _icon.texture != null, "외부 아이콘은 HUD의 소유가 아닙니다.");
        }

        [UnityTest]
        public IEnumerator 하단_HP_용량_스태미나_조준점_청소_HUD는_겹치지_않고_자원을_해제한다()
        {
            SanitySystemSettings sanitySettings = CreateSettings<SanitySystemSettings>();
            TheftSettings theftSettings = CreateSettings<TheftSettings>();
            MouthCarrySettings mouthSettings = CreateSettings<MouthCarrySettings>();
            StaminaSettings staminaSettings = CreateSettings<StaminaSettings>();

            // HealthHud 생성·레이아웃 반영.
            var healthRoot = new GameObject("HealthHudOverlapTest");
            healthRoot.SetActive(false);
            _roots.Add(healthRoot);
            SanityNetworkState sanity = healthRoot.AddComponent<SanityNetworkState>();
            Set(sanity, "_settings", sanitySettings);
            HealthHud healthHud = healthRoot.AddComponent<HealthHud>();
            Set(healthHud, "_health", sanity);
            healthHud.enabled = false;
            healthRoot.SetActive(true);
            typeof(HealthHud).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(healthHud, new object[] { sanitySettings, 1f });
            typeof(HealthHud).GetMethod("ApplyLayoutAndVisuals", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(healthHud, new object[] { sanitySettings, 1f });

            // TheftHud 생성 (PlayerTheft·PlayerMouth 는 비활성 참조 자식에 두어 Awake 배선 에러 없이 UI만 검증).
            var theftRoot = new GameObject("TheftHudOverlapTest");
            theftRoot.SetActive(false);
            _roots.Add(theftRoot);
            var theftPlayerRef = new GameObject("InactivePlayerReference");
            theftPlayerRef.SetActive(false);
            theftPlayerRef.transform.SetParent(theftRoot.transform, false);
            PlayerTheft playerTheft = theftPlayerRef.AddComponent<PlayerTheft>();
            Set(playerTheft, "_settings", theftSettings);
            PlayerMouth playerMouth = theftPlayerRef.AddComponent<PlayerMouth>();
            Set(playerMouth, "_settings", mouthSettings);
            TheftHud theftHud = theftRoot.AddComponent<TheftHud>();
            Set(theftHud, "_theft", playerTheft);
            Set(theftHud, "_mouth", playerMouth);
            Set(theftHud, "_settings", theftSettings);
            theftHud.enabled = false;
            theftRoot.SetActive(true);
            typeof(TheftHud).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(theftHud, null);

            // StaminaHud 생성.
            var staminaRoot = new GameObject("StaminaHudOverlapTest");
            staminaRoot.SetActive(false);
            _roots.Add(staminaRoot);
            PlayerStamina playerStamina = staminaRoot.AddComponent<PlayerStamina>();
            Set(playerStamina, "_settings", staminaSettings);
            StaminaHud staminaHud = staminaRoot.AddComponent<StaminaHud>();
            Set(staminaHud, "_stamina", playerStamina);
            staminaHud.enabled = false;
            staminaRoot.SetActive(true);
            typeof(StaminaHud).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(staminaHud, new object[] { staminaSettings, 0.5f });

            // CrosshairUI · CleaningProgressHud 도 캔버스 생성 및 자원 해제를 함께 검증한다.
            var crosshairRoot = new GameObject("CrosshairOverlapTest");
            crosshairRoot.SetActive(false);
            _roots.Add(crosshairRoot);
            CrosshairUI crosshair = crosshairRoot.AddComponent<CrosshairUI>();
            crosshair.enabled = false;
            crosshairRoot.SetActive(true);

            var cleaningRoot = new GameObject("CleaningHudOverlapTest");
            cleaningRoot.SetActive(false);
            _roots.Add(cleaningRoot);
            CleaningProgressHud cleaningHud = cleaningRoot.AddComponent<CleaningProgressHud>();
            cleaningHud.enabled = false;
            cleaningRoot.SetActive(true);
            typeof(CleaningProgressHud).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(cleaningHud, null);

            Rect healthRect = healthHud.CardRect;
            Rect mouthRect = theftHud.GaugeCardRect;
            Rect staminaRect = staminaHud.BackdropRect;

            Assert.IsFalse(healthRect.Overlaps(mouthRect), $"HP({healthRect})와 용량({mouthRect})이 겹쳤다");
            Assert.IsFalse(mouthRect.Overlaps(staminaRect), $"용량({mouthRect})과 스태미나({staminaRect})가 겹쳤다");
            Assert.IsFalse(healthRect.Overlaps(staminaRect), $"HP({healthRect})와 스태미나({staminaRect})가 겹쳤다");
            Assert.Greater(mouthRect.xMin - healthRect.xMax, 200f, "HP와 용량 카드 사이 수평 간격 확보");
            Assert.GreaterOrEqual(staminaRect.yMin - mouthRect.yMax, 10f, "용량 카드 위쪽과 스태미나 사이 수직 간격 확보");

            // 생성된 런타임 스프라이트·텍스처 누수 검사.
            var generated = new HashSet<Object>();
            foreach (GameObject root in _roots)
                foreach (Image image in root.GetComponentsInChildren<Image>(true))
                    if (image.sprite != null)
                    {
                        generated.Add(image.sprite);
                        generated.Add(image.sprite.texture);
                    }
            Assert.Greater(generated.Count, 20, "SDF 런타임 스프라이트가 생성돼야 한다");

            foreach (GameObject root in _roots)
                Object.Destroy(root);
            yield return null;
            yield return null;

            foreach (Object resource in generated)
                Assert.IsTrue(resource == null, "하단·보조 HUD가 만든 스프라이트나 텍스처가 해제되지 않았다");
        }

        private Canvas Build<T>(ScriptableObject settings) where T : MonoBehaviour
        {
            var root = new GameObject(typeof(T).Name);
            root.SetActive(false);
            _roots.Add(root);
            T hud = root.AddComponent<T>();
            Set(hud, "_uiSettings", settings);
            if (hud is MoleSkillHud)
                foreach (string name in new[] { "_detectionOnIcon", "_detectionOffIcon", "_excavationOnIcon", "_excavationOffIcon" })
                    Set(hud, name, _icon);
            if (hud is HeadlampChargeHud || hud is LighterFuelHud)
            {
                var player = new GameObject("InactivePlayerReference");
                player.SetActive(false);
                player.transform.SetParent(root.transform, false);
                if (hud is HeadlampChargeHud)
                {
                    Set(hud, "_headlamp", player.AddComponent<PlayerHeadlamp>());
                    Set(hud, "_onIcon", _icon);
                }
                else
                    Set(hud, "_lighter", player.AddComponent<PlayerLighter>());
            }
            if (hud is QuickSlotWheelUi)
                Set(hud, "_loadout", CreateSettings<QuickSlotLoadout>());
            hud.enabled = false;
            root.SetActive(true);
            Canvas canvas = root.GetComponentInChildren<Canvas>(true);
            // 장비 HUD는 로컬 소유자에서만 지연 생성한다. 표시부 생성만 독립적으로 검사한다.
            if (canvas == null)
            {
                typeof(T).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hud, null);
                canvas = root.GetComponentInChildren<Canvas>(true);
            }
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            return canvas;
        }

        private T CreateSettings<T>() where T : ScriptableObject
        {
            T settings = ScriptableObject.CreateInstance<T>();
            _assets.Add(settings);
            return settings;
        }

        private static void CheckTopRight(Canvas canvas, string path, MoleSkillUiSettings settings, int slot)
        {
            var rect = (RectTransform)canvas.transform.Find(path);
            Assert.AreEqual(Vector2.one, rect.anchorMin);
            Assert.AreEqual(Vector2.one, rect.anchorMax);
            Assert.AreEqual(Vector2.one, rect.pivot);
            Assert.AreEqual(Vector2.one * settings.IndicatorSize, rect.sizeDelta);
            Assert.AreEqual(new Vector2(-settings.RightMargin,
                -settings.TopMargin - slot * (settings.IndicatorSize + settings.VerticalSpacing)), rect.anchoredPosition);
        }

        private static void CheckRing(Canvas canvas, string path, bool clockwise)
        {
            Image ring = canvas.transform.Find(path).GetComponent<Image>();
            Assert.AreEqual(Image.Type.Filled, ring.type);
            Assert.AreEqual(Image.FillMethod.Radial360, ring.fillMethod);
            Assert.AreEqual((int)Image.Origin360.Top, ring.fillOrigin);
            Assert.AreEqual(clockwise, ring.fillClockwise);
            Assert.IsFalse(ring.raycastTarget);
        }

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
}
