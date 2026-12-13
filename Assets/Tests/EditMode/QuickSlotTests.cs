using System.Collections.Generic;
using System.IO;
using GhostHunter.Gameplay.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 퀵슬롯 휠 입력 배선, 각도→인덱스 순수 계산(QuickSlotSelection), 아이템 5칸 배치(QuickSlotInventory),
    /// 기본 로드아웃 에셋(맨손 + 드라이버·라이터·배트, 대걸레 없음)을 검증한다.
    /// </summary>
    public sealed class QuickSlotTests
    {
        private const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";
        private const string InputReaderPath = "Assets/Scripts/Gameplay/Player/PlayerInputReader.cs";
        private const string WheelUiPath = "Assets/Scripts/UI/QuickSlotWheelUi.cs";
        private const string LoadoutPath = "Assets/Settings/Gameplay/QuickSlotLoadout_Default.asset";
        private const string UiSettingsPath = "Assets/Settings/Gameplay/QuickSlotUiSettings_Default.asset";

        [Test]
        public void Player_QuickSlot_액션은_Tab키에_바인딩되어_있다()
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            Assert.IsNotNull(actions, $"{InputActionsPath} 를 찾지 못했습니다.");

            InputAction quickSlot = actions.FindAction("Player/QuickSlot", false);
            Assert.IsNotNull(quickSlot, "Player/QuickSlot 액션이 없습니다.");

            bool hasTab = false;
            foreach (InputBinding binding in quickSlot.bindings)
                hasTab |= binding.path == "<Keyboard>/tab";

            Assert.IsTrue(hasTab, "Player/QuickSlot 액션에 Tab 바인딩이 없습니다.");
        }

        [Test]
        public void PlayerInputReader는_세_번째_잠금으로_휠_입력을_제공한다()
        {
            Assert.IsTrue(File.Exists(InputReaderPath), $"{InputReaderPath} 파일이 없습니다.");
            string source = File.ReadAllText(InputReaderPath);

            Assert.IsTrue(source.Contains("SetWheelInputLocked"), "SetWheelInputLocked 가 없습니다.");
            Assert.IsTrue(source.Contains("QuickSlotHeld"), "QuickSlotHeld 프로퍼티가 없습니다.");
            Assert.IsTrue(source.Contains("QuickSlotPressedThisFrame"), "QuickSlotPressedThisFrame 프로퍼티가 없습니다.");
            Assert.IsTrue(source.Contains("QuickSlotReleasedThisFrame"), "QuickSlotReleasedThisFrame 프로퍼티가 없습니다.");
            Assert.IsTrue(source.Contains("WheelGrabHeld"), "휠 안 끌기(WheelGrabHeld) 프로퍼티가 없습니다.");
            Assert.IsTrue(source.Contains("WheelGrabReleasedThisFrame"), "휠 안 끌기 놓기 프로퍼티가 없습니다.");
        }

        [Test]
        public void 퀵슬롯_휠은_로컬_전용이고_RPC를_직접_쓰지_않는다()
        {
            // QS-6 — 칸 배치·표시는 로컬 전용이다. 장착 검증 RPC 는 플레이어 컴포넌트가 소유한다.
            Assert.IsTrue(File.Exists(WheelUiPath), $"{WheelUiPath} 파일이 없습니다.");
            string source = File.ReadAllText(WheelUiPath);

            Assert.IsFalse(source.Contains("[Rpc("), "퀵슬롯 휠 UI 는 RPC 를 직접 쓰지 않습니다(장착은 플레이어 컴포넌트 경유).");
            Assert.IsFalse(source.Contains("NetworkVariable"), "퀵슬롯 휠 UI 는 NetworkVariable 을 쓰지 않습니다(QS-6, 로컬 전용).");
        }

        [Test]
        public void 데드존_안이면_선택없음을_반환한다()
        {
            Assert.AreEqual(-1, QuickSlotSelection.Resolve(Vector2.zero, 4, 24f, -1));
            Assert.AreEqual(-1, QuickSlotSelection.Resolve(new Vector2(5f, 5f), 4, 24f, 2));
        }

        [Test]
        public void 열두시_방향은_0번_슬롯이다()
        {
            int index = QuickSlotSelection.Resolve(new Vector2(0f, 100f), 4, 10f, -1);
            Assert.AreEqual(0, index);
        }

        [TestCase(90f, 1)]  // 3시
        [TestCase(180f, 2)] // 6시
        [TestCase(270f, 3)] // 9시
        public void 시계_방향으로_인덱스가_증가한다(float angleDegrees, int expectedIndex)
        {
            float radians = angleDegrees * Mathf.Deg2Rad;
            Vector2 pointer = new(Mathf.Sin(radians) * 100f, Mathf.Cos(radians) * 100f);

            int index = QuickSlotSelection.Resolve(pointer, 4, 10f, -1);
            Assert.AreEqual(expectedIndex, index);
        }

        [Test]
        public void 슬롯_경계에서_다음_슬롯으로_넘어간다()
        {
            // N=4 → 슬롯 폭 90도, 경계는 45도. 경계 미만은 이전 슬롯, 경계는 다음 슬롯(상한 포함).
            Vector2 justBelowBoundary = AtAngle(44f);
            Vector2 atBoundary = AtAngle(45f);

            Assert.AreEqual(0, QuickSlotSelection.Resolve(justBelowBoundary, 4, 10f, -1));
            Assert.AreEqual(1, QuickSlotSelection.Resolve(atBoundary, 4, 10f, -1));
        }

        [Test]
        public void 삼백육십도_부근에서_0번_슬롯으로_되돌아온다()
        {
            Vector2 pointer = AtAngle(350f);
            Assert.AreEqual(0, QuickSlotSelection.Resolve(pointer, 4, 10f, -1));
        }

        [Test]
        public void 새_로드아웃은_기본적으로_네_슬롯_전부_비어_있다()
        {
            var loadout = ScriptableObject.CreateInstance<QuickSlotLoadout>();
            try
            {
                Assert.AreEqual(4, loadout.SlotCount);
                for (int i = 0; i < loadout.SlotCount; i++)
                    Assert.IsNull(loadout.GetSlot(i), $"슬롯 {i} 는 비어 있어야 합니다.");
            }
            finally
            {
                Object.DestroyImmediate(loadout);
            }
        }

        [Test]
        public void 로드아웃_범위_밖_인덱스는_null을_반환한다()
        {
            var loadout = ScriptableObject.CreateInstance<QuickSlotLoadout>();
            try
            {
                Assert.IsNull(loadout.GetSlot(-1));
                Assert.IsNull(loadout.GetSlot(loadout.SlotCount));
            }
            finally
            {
                Object.DestroyImmediate(loadout);
            }
        }

        [Test]
        public void 맨손_포함_여섯_칸_휠에서_12시는_맨손이고_시계방향으로_1번부터다()
        {
            Assert.AreEqual(0, QuickSlotSelection.Resolve(AtAngle(0f), 6, 10f, -1), "12시 = 맨손");
            Assert.AreEqual(1, QuickSlotSelection.Resolve(AtAngle(60f), 6, 10f, -1));
            Assert.AreEqual(3, QuickSlotSelection.Resolve(AtAngle(180f), 6, 10f, -1));
            Assert.AreEqual(5, QuickSlotSelection.Resolve(AtAngle(300f), 6, 10f, -1));
        }

        [Test]
        public void 새로_가진_아이템은_첫_빈_칸에_들어가고_획득_칸을_알린다()
        {
            var inventory = new QuickSlotInventory();
            var added = new List<int>();

            Assert.IsTrue(inventory.Sync(new[] { 3 }, added));
            CollectionAssert.AreEqual(new[] { 0 }, added, "첫 아이템은 1번 칸(0)");
            Assert.AreEqual(3, inventory.GetItem(0));

            added.Clear();
            Assert.IsTrue(inventory.Sync(new[] { 3, 1 }, added));
            CollectionAssert.AreEqual(new[] { 1 }, added, "다음 아이템은 다음 빈 칸");
            Assert.AreEqual(1, inventory.GetItem(1));

            added.Clear();
            Assert.IsFalse(inventory.Sync(new[] { 1, 3 }, added), "이미 칸이 있는 아이템은 다시 넣지 않는다");
            Assert.IsEmpty(added);
        }

        [Test]
        public void 잠깐_보유가_끊겨도_칸_자리는_예약으로_유지된다()
        {
            var inventory = new QuickSlotInventory();
            inventory.Sync(new[] { 1, 2, 3 }, null);
            Assert.IsTrue(inventory.Move(0, 4), "1번 칸 아이템을 5번 칸으로");

            // 스폰 직후 복제 대기처럼 아무것도 갖지 않은 것으로 보여도 배치는 지워지지 않는다.
            Assert.IsFalse(inventory.Sync(new int[0], null));
            Assert.IsFalse(inventory.Sync(new[] { 1, 2, 3 }, null));
            Assert.AreEqual(1, inventory.GetItem(4), "다시 가지면 원래 자리 그대로");
            Assert.AreEqual(QuickSlotInventory.Empty, inventory.GetItem(0));
        }

        [Test]
        public void 빈_칸이_없으면_갖지_않은_아이템의_예약_자리를_쓴다()
        {
            var inventory = new QuickSlotInventory();
            inventory.Sync(new[] { 10, 11, 12, 13, 14 }, null);
            var added = new List<int>();

            Assert.IsFalse(inventory.Sync(new[] { 10, 11, 12, 13, 14, 15 }, added), "다섯 칸이 모두 찼으면 넣지 못한다");
            Assert.IsTrue(inventory.Sync(new[] { 10, 11, 13, 14, 15 }, added), "12 를 잃으면 그 예약 자리를 쓴다");
            CollectionAssert.AreEqual(new[] { 2 }, added);
            Assert.AreEqual(15, inventory.GetItem(2));
        }

        [Test]
        public void 칸_옮기기는_빈_칸이면_옮기고_차_있으면_맞바꾼다()
        {
            var inventory = new QuickSlotInventory();
            inventory.Sync(new[] { 7, 8 }, null);

            Assert.IsTrue(inventory.Move(0, 3));
            Assert.AreEqual(QuickSlotInventory.Empty, inventory.GetItem(0));
            Assert.AreEqual(7, inventory.GetItem(3));

            Assert.IsTrue(inventory.Move(1, 3), "차 있는 칸에 놓으면 맞바꾼다");
            Assert.AreEqual(8, inventory.GetItem(3));
            Assert.AreEqual(7, inventory.GetItem(1));

            Assert.IsFalse(inventory.Move(0, 2), "빈 칸은 끌 수 없다");
            Assert.IsFalse(inventory.Move(3, 3), "제자리");
            Assert.IsFalse(inventory.Move(-1, 2));
            Assert.IsFalse(inventory.Move(1, QuickSlotInventory.ItemSlotCount));
        }

        [Test]
        public void 칸_배치는_고유_키로_저장하고_모르는_키와_중복은_빈_칸으로_되살린다()
        {
            var ids = new Dictionary<int, string> { [1] = "driver", [2] = "lighter", [3] = "bat" };
            int IndexOf(string id)
            {
                foreach (KeyValuePair<int, string> pair in ids)
                    if (pair.Value == id)
                        return pair.Key;
                return -1;
            }

            var inventory = new QuickSlotInventory();
            inventory.Sync(new[] { 3, 1 }, null);
            inventory.Move(0, 4);
            string[] saved = inventory.ToIds(i => ids[i]);
            CollectionAssert.AreEqual(new[] { "", "driver", "", "", "bat" }, saved);

            var restored = new QuickSlotInventory();
            restored.Restore(saved, IndexOf);
            Assert.AreEqual(1, restored.GetItem(1));
            Assert.AreEqual(3, restored.GetItem(4));

            restored.Restore(new[] { "mop", "bat", "bat", "" }, IndexOf);
            Assert.AreEqual(QuickSlotInventory.Empty, restored.GetItem(0), "삭제된 대걸레 키는 빈 칸");
            Assert.AreEqual(3, restored.GetItem(1));
            Assert.AreEqual(QuickSlotInventory.Empty, restored.GetItem(2), "같은 아이템은 한 칸에만");
        }

        [Test]
        public void 기본_로드아웃은_맨손과_드라이버_라이터_배트이고_대걸레가_없다()
        {
            var loadout = AssetDatabase.LoadAssetAtPath<QuickSlotLoadout>(LoadoutPath);
            Assert.IsNotNull(loadout, $"{LoadoutPath} 를 찾지 못했습니다.");

            Assert.AreEqual(0, loadout.BareHandsIndex, "맨손은 카탈로그 0번");
            int items = 0;
            bool driver = false, lighter = false, bat = false;
            var seenIds = new HashSet<string>();
            for (int i = 0; i < loadout.SlotCount; i++)
            {
                QuickSlotItemDefinition item = loadout.GetSlot(i);
                Assert.IsNotNull(item, $"카탈로그 {i} 번이 비어 있습니다.");
                Assert.IsFalse(item.IsMop, "대걸레는 2026-12-13 퀵슬롯에서 삭제됐다");
                Assert.IsNotNull(item.Icon, $"{item.name} 아이콘이 연결되지 않았습니다.");
                Assert.IsFalse(string.IsNullOrEmpty(item.UseHint), $"{item.name} 조작 설명이 비어 있습니다.");
                Assert.IsTrue(seenIds.Add(item.Id), $"고유 키 {item.Id} 가 겹칩니다.");
                Assert.AreEqual(i, loadout.IndexOfId(item.Id));
                if (!item.IsBareHands)
                    items++;
                driver |= item.IsDriver;
                lighter |= item.IsLighter;
                bat |= item.IsBat;
            }
            Assert.IsTrue(driver && lighter && bat, "드라이버·라이터·야구 배트가 모두 있어야 한다");
            Assert.LessOrEqual(items, QuickSlotInventory.ItemSlotCount, "아이템이 다섯 칸에 다 들어가야 한다");
        }

        [Test]
        public void 기본_UI_설정의_휠은_안쪽이_바깥보다_작다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuickSlotUiSettings>(UiSettingsPath);
            Assert.IsNotNull(settings, $"{UiSettingsPath} 를 찾지 못했습니다.");
            Assert.Less(settings.InnerRadius, settings.OuterRadius);
            Assert.Greater(settings.DeadZoneRadius, 0f);
            Assert.GreaterOrEqual(settings.ToastMargin.y, 0f);
        }

        private static Vector2 AtAngle(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * 100f;
        }
    }
}
