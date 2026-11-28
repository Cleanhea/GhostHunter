using System.Linq;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>입 운반 순수 규칙·설정 원문 값·입력 바인딩 → docs/project/theft-system.md §3·§5.</summary>
    public sealed class MouthCarryRulesTests
    {
        private const string SettingsPath = "Assets/Settings/Gameplay/MouthCarrySettings_Default.asset";
        private const string InputPath = "Assets/InputSystem_Actions.inputactions";

        [TestCase(10, 0, false, BiteDecision.Swallow)]
        [TestCase(100, 0, false, BiteDecision.Swallow)]
        [TestCase(30, 70, false, BiteDecision.Swallow)]
        [TestCase(31, 70, false, BiteDecision.NoSpace)]
        [TestCase(100, 1, false, BiteDecision.NoSpace)]
        [TestCase(101, 0, false, BiteDecision.Drag)]
        [TestCase(101, 90, false, BiteDecision.Drag)]
        [TestCase(5, 0, true, BiteDecision.BusyDragging)]
        public void 물기_판정은_원문_표를_따른다(int item, int used, bool dragging, BiteDecision expected)
        {
            Assert.AreEqual(expected, LootRules.DecideBite(item, used, 100, dragging));
        }

        [Test]
        public void 끌기로_지정하면_크기와_상관없이_끈다()
        {
            Assert.AreEqual(BiteDecision.Drag, LootRules.DecideBite(1, 0, 100, false, mustDrag: true));
            Assert.AreEqual(BiteDecision.BusyDragging, LootRules.DecideBite(1, 0, 100, true, mustDrag: true));
        }

        [Test]
        public void 가구마다_지정한_값이_자동_값보다_먼저다()
        {
            // 지정 없음 → 자동 용량·무게·가격.
            LootMetrics auto = LootRules.ResolveFurniture(LootCarryMode.Auto, 0, -1, 0, 56, 2, 100, 25, 50);
            Assert.AreEqual(56, auto.Capacity);
            Assert.AreEqual(2, auto.Weight);
            Assert.AreEqual(5, auto.Price);
            Assert.IsFalse(auto.MustDrag);

            // 입으로 지정 → 자동 용량이 커도 최대 용량으로 자른다.
            LootMetrics mouth = LootRules.ResolveFurniture(LootCarryMode.Mouth, 0, -1, 0, 1042, 15, 100, 25, 50);
            Assert.AreEqual(100, mouth.Capacity);
            Assert.AreEqual(BiteDecision.Swallow, LootRules.DecideBite(mouth.Capacity, 0, 100, false, mouth.MustDrag));

            // 끌기로 지정 → 작아도 끈다. 가격은 끄는 가구 값.
            LootMetrics drag = LootRules.ResolveFurniture(LootCarryMode.Drag, 0, -1, 0, 9, 1, 100, 25, 50);
            Assert.IsTrue(drag.MustDrag);
            Assert.AreEqual(10, drag.Price);
            Assert.AreEqual(BiteDecision.Drag, LootRules.DecideBite(drag.Capacity, 0, 100, false, drag.MustDrag));

            // 직접 넣은 용량·무게·가치가 먼저.
            LootMetrics manual = LootRules.ResolveFurniture(LootCarryMode.Auto, 40, 7, 3, 999, 99, 100, 25, 50);
            Assert.AreEqual(40, manual.Capacity);
            Assert.AreEqual(7, manual.Weight);
            Assert.AreEqual(3, manual.Price);
            Assert.AreEqual(BiteDecision.Swallow, LootRules.DecideBite(manual.Capacity, 0, 100, false, manual.MustDrag));
        }

        [TestCase(0, 1f)]
        [TestCase(1, 0.97f)]
        [TestCase(10, 0.7f)]
        [TestCase(20, 0.4f)]
        [TestCase(50, 0.4f)]
        public void 무게_1점당_3퍼센트_최대_60퍼센트_감속(int weight, float expected)
        {
            Assert.AreEqual(expected, LootRules.SpeedMultiplier(weight, 0.03f, 0.6f), 0.0001f);
        }

        [TestCase(0, 0)]
        [TestCase(29, 0)]
        [TestCase(30, 1)]
        [TestCase(59, 1)]
        [TestCase(60, 2)]
        [TestCase(89, 2)]
        [TestCase(90, 3)]
        [TestCase(100, 3)]
        public void 볼은_30_60_90_단계에서만_부푼다(int used, int stage)
        {
            Assert.AreEqual(stage, LootRules.CheekStage(used, 30, 60, 90));
        }

        [Test]
        public void 자동_용량은_부피에_비례하고_최솟값이_있다()
        {
            Assert.AreEqual(1, LootRules.CapacityFromVolume(0f, 250f, 1));
            Assert.AreEqual(25, LootRules.CapacityFromVolume(0.1f, 250f, 1));
            Assert.AreEqual(250, LootRules.CapacityFromVolume(1f, 250f, 1));
            Assert.AreEqual(10, LootRules.WeightFromMass(40f, 0.25f));
        }

        [Test]
        public void 가구_가격은_정신력_금액표_안에서_고른다()
        {
            Assert.AreEqual(2, LootRules.FurniturePrice(10, 25, 50, 100));
            Assert.AreEqual(3, LootRules.FurniturePrice(40, 25, 50, 100));
            Assert.AreEqual(5, LootRules.FurniturePrice(100, 25, 50, 100));
            Assert.AreEqual(10, LootRules.FurniturePrice(300, 25, 50, 100));
            foreach (int capacity in new[] { 1, 26, 51, 101 })
                CollectionAssert.Contains(LootRules.Prices, LootRules.FurniturePrice(capacity, 25, 50, 100));
        }

        [Test]
        public void 부피는_꺼진_콜라이더도_정의로_잰다()
        {
            var root = new GameObject("VolumeProbe");
            try
            {
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(0.5f, 1f, 2f);
                box.enabled = false;
                var child = new GameObject("Child").AddComponent<BoxCollider>();
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = new Vector3(0f, 1f, 0f);
                child.size = new Vector3(0.5f, 1f, 2f);
                // 두 상자를 감싸는 상자: 0.5 × 2 × 2.
                Assert.AreEqual(2f, LootRules.MeasureVolume(root.transform, root.GetComponentsInChildren<Collider>(true)), 0.0001f);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void 물린_점은_스냅_시간_동안_입까지_당겨_올라온다()
        {
            Vector3 bite = new(0f, 0.2f, 2f);
            Vector3 mouth = new(0f, 0.8f, 0.3f);
            Assert.AreEqual(bite, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 0f));
            Assert.AreEqual(mouth, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 1f));
            Assert.AreEqual(mouth, FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 3f), "스냅 뒤에는 입에 붙어 있다");
            Vector3 half = FurnitureGrabTarget.DragAnchorTarget(bite, mouth, 0.5f);
            Assert.AreEqual(((bite + mouth) * 0.5f).z, half.z, 0.0001f);
        }

        [Test]
        public void 설정_에셋은_원문_값을_쓴다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<MouthCarrySettings>(SettingsPath);
            Assert.IsNotNull(settings, SettingsPath);
            Assert.AreEqual(100, settings.MouthCapacity);
            Assert.AreEqual(0.03f, settings.SpeedPenaltyPerWeight, 0.0001f);
            Assert.AreEqual(0.6f, settings.MaxSpeedPenalty, 0.0001f);
            Assert.AreEqual(30, settings.CheekStage1);
            Assert.AreEqual(60, settings.CheekStage2);
            Assert.AreEqual(90, settings.CheekStage3);
            Assert.AreEqual(2f, settings.SpitRepeatInterval, 0.0001f);
        }

        [Test]
        public void 물기는_F_뱉기는_R_헤드라이트는_G이고_휠_회전은_없다()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            Assert.IsNotNull(asset, InputPath);
            InputActionMap map = asset.FindActionMap("Player", true);
            Assert.IsNull(map.FindAction("RotateFurniture"));
            Assert.IsNull(map.FindAction("RotateFurnitureMode"));
            Assert.AreEqual("<Keyboard>/f", KeyboardPath(map.FindAction("Bite", true)));
            Assert.AreEqual("<Keyboard>/r", KeyboardPath(map.FindAction("Spit", true)));
            Assert.AreEqual("<Keyboard>/g", KeyboardPath(map.FindAction("Headlamp", true)));
            foreach (InputAction action in map.actions.Where(a => a.name != "Bite"))
                Assert.IsFalse(action.bindings.Any(b => b.path == "<Keyboard>/f"), $"{action.name} 이 F 를 쓴다");
        }

        private static string KeyboardPath(InputAction action)
            => action.bindings.First(b => b.path.StartsWith("<Keyboard>")).path;
    }
}
