#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GhostHunter.Gameplay.Player;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 퀵슬롯 휠·획득 알림(2026-12-13 개편, 상시 슬롯바는 같은 날 뺌)을 기본 에셋(아이콘 포함)으로 실제 렌더한다. 컴포넌트의 Update 는 끄고 보유·장착·가리킴·끌기
    /// 상태를 주입한 뒤 연출을 수렴시켜 1920×1080 으로 찍는다. 환경 변수 <c>GH_QUICKSLOT_RENDER_DIR</c> 가 있으면 PNG 를 남긴다(눈으로 확인용).
    /// </summary>
    public sealed class QuickSlotHudRenderTests
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const string LoadoutPath = "Assets/Settings/Gameplay/QuickSlotLoadout_Default.asset";
        private const string SettingsPath = "Assets/Settings/Gameplay/QuickSlotUiSettings_Default.asset";

        private readonly List<Object> _objects = new();
        private RenderTexture _target;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object item in _objects)
                if (item != null)
                    Object.Destroy(item);
            _objects.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator 휠은_가진_장비만_채우고_빈_칸을_구분해_그린다()
        {
            var loadout = AssetDatabase.LoadAssetAtPath<QuickSlotLoadout>(LoadoutPath);
            var settings = AssetDatabase.LoadAssetAtPath<QuickSlotUiSettings>(SettingsPath);
            Assert.IsNotNull(loadout);
            Assert.IsNotNull(settings);
            int driver = IndexOf(loadout, item => item.IsDriver);
            int lighter = IndexOf(loadout, item => item.IsLighter);
            int bat = IndexOf(loadout, item => item.IsBat);
            int hands = loadout.BareHandsIndex;

            Camera camera = CreateBackdrop();
            var root = new GameObject("QuickSlotRenderHud");
            _objects.Add(root);
            root.SetActive(false);
            QuickSlotWheelUi hud = root.AddComponent<QuickSlotWheelUi>();
            Set(hud, "_uiSettings", settings);
            Set(hud, "_loadout", loadout);
            root.SetActive(true);
            hud.enabled = false;
            yield return null;

            Canvas canvas = root.GetComponentInChildren<Canvas>(true);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 0.5f;
            // HUD 는 Awake 에서 배치 모드 화면 배율로 글자를 만들었다 — 렌더 텍스처 배율로 다시 굽게 한다(테스트 전용).
            Canvas.ForceUpdateCanvases();
            foreach (UnityEngine.UI.Graphic graphic in root.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                graphic.SetAllDirty();

            // 1) 시작 — 맨손만, 아이템 칸 다섯은 비었다. 휠이 닫혀 있으면 화면에 퀵슬롯이 없다.
            bool[] owned = new bool[loadout.SlotCount];
            Invoke(hud, "ApplyPreviewState", owned, hands, -1f, -1f);
            Settle(hud);
            Texture2D start = Capture(camera, "quickslot_closed_start.png");
            Rect bottomRight = new(Width - 520f, 0f, 520f, 200f);
            Assert.Less(BrightPixels(start, bottomRight), 20, "휠을 닫으면 우하단에 퀵슬롯이 떠 있지 않다");
            OpenWheel(hud, -1, settings);
            Capture(camera, "quickslot_wheel_start.png");
            CloseWheel(hud);

            // 2) 배트 → 드라이버 순서로 획득 — 첫 빈 칸부터 채우고 마지막 획득 알림이 뜬다. 배트를 든다.
            owned[bat] = true;
            Invoke(hud, "ApplyPreviewState", owned, bat, -1f, -1f);
            owned[driver] = true;
            Invoke(hud, "ApplyPreviewState", owned, bat, 0.76f, -1f);
            Settle(hud);
            Texture2D items = Capture(camera, "quickslot_pickup_toast.png");
            Assert.Greater(BrightPixels(items, bottomRight), 200, "새 장비 획득 알림이 우하단에 뜬다");

            // 3) 휠 — 드라이버 칸(2번)을 가리킨다.
            OpenWheel(hud, 2, settings);
            Texture2D hover = Capture(camera, "quickslot_wheel_hover_item.png");
            Rect wheelRect = new(Width * 0.5f - 300f, Height * 0.5f - 300f, 600f, 600f);
            Assert.Greater(AccentPixels(hover, wheelRect), 400, "가리킨 칸이 강조색으로 보여야 한다");

            // 4) 빈 칸(4번)을 가리킨다.
            OpenWheel(hud, 4, settings);
            Capture(camera, "quickslot_wheel_hover_empty.png");

            // 5) 맨손을 가리킨다 + 라이터까지 가진 상태.
            owned[lighter] = true;
            Invoke(hud, "ApplyPreviewState", owned, bat, 0.76f, 0.18f);
            OpenWheel(hud, 0, settings);
            Capture(camera, "quickslot_wheel_hover_hands.png");

            // 6) 1번(배트)을 끌어 5번 칸 위에 둔다.
            OpenWheel(hud, 5, settings, dragFrom: 0);
            Capture(camera, "quickslot_wheel_drag.png");

            // 7) 놓으면 옮겨지고, 슬롯바도 같은 배치를 보여 준다.
            Invoke(hud, "CompleteDrag");
            CloseWheel(hud);
            OpenWheel(hud, -1, settings);
            Capture(camera, "quickslot_wheel_after_move.png");
            var inventory = (QuickSlotInventory)Get(hud, "_inventory");
            Assert.AreEqual(bat, inventory.GetItem(4), "배트가 5번 칸으로 옮겨졌다");
            Assert.AreEqual(QuickSlotInventory.Empty, inventory.GetItem(0), "1번 칸은 비었다");
        }

        private void OpenWheel(QuickSlotWheelUi hud, int hover, QuickSlotUiSettings settings, int dragFrom = -1)
        {
            float angle = hover * 60f * Mathf.Deg2Rad;
            Set(hud, "_isOpen", true);
            Set(hud, "_hoverIndex", hover);
            Set(hud, "_dragFrom", dragFrom);
            Set(hud, "_pointer", hover < 0 ? Vector2.zero
                : new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * settings.OuterRadius * 0.8f);
            ((GameObject)Get(hud, "_wheelRoot")).SetActive(true);
            Settle(hud);
        }

        private void CloseWheel(QuickSlotWheelUi hud)
        {
            Set(hud, "_isOpen", false);
            Set(hud, "_hoverIndex", -1);
            Settle(hud);
        }

        private static void Settle(QuickSlotWheelUi hud)
        {
            for (int i = 0; i < 40; i++)
                Invoke(hud, "Animate", 0.05f);
            Canvas.ForceUpdateCanvases();
        }

        private Camera CreateBackdrop()
        {
            // 어두운 방 한쪽 — 벽·바닥·문틀·밝은 창 정도로 HUD 대비를 본다.
            AddBlock(new Vector3(0f, 1.5f, 4f), new Vector3(12f, 4f, 0.2f), new Color(0.2f, 0.21f, 0.19f));
            AddBlock(new Vector3(0f, -0.05f, 2f), new Vector3(12f, 0.1f, 8f), new Color(0.12f, 0.085f, 0.06f));
            AddBlock(new Vector3(-2.2f, 1.6f, 3.85f), new Vector3(1.4f, 1f, 0.05f), new Color(0.55f, 0.6f, 0.62f));
            AddBlock(new Vector3(1.6f, 1.05f, 3.85f), new Vector3(1.1f, 2.1f, 0.05f), new Color(0.09f, 0.065f, 0.05f));
            AddBlock(new Vector3(-0.4f, 0.45f, 2.6f), new Vector3(1.2f, 0.9f, 0.6f), new Color(0.32f, 0.22f, 0.14f));

            var cameraObject = new GameObject("QuickSlotRenderCamera");
            _objects.Add(cameraObject);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1.5f, -1f), Quaternion.identity);
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.05f;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            // 캔버스가 화면(배치 모드 기본 크기)이 아니라 1920×1080 렌더 텍스처 크기로 배치되게 처음부터 붙여 둔다.
            _target = new RenderTexture(Width, Height, 24) { antiAliasing = 1 };
            _objects.Add(_target);
            camera.targetTexture = _target;
            return camera;
        }

        private void AddBlock(Vector3 position, Vector3 size, Color color)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _objects.Add(block);
            block.transform.position = position;
            block.transform.localScale = size;
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = color };
            _objects.Add(material);
            block.GetComponent<Renderer>().sharedMaterial = material;
        }

        private Texture2D Capture(Camera camera, string fileName)
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            _objects.Add(image);

            string directory = System.Environment.GetEnvironmentVariable("GH_QUICKSLOT_RENDER_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, fileName), image.EncodeToPNG());
            }
            return image;
        }

        private static int BrightPixels(Texture2D image, Rect rect)
        {
            int count = 0;
            foreach (Color32 pixel in Pixels(image, rect))
                if (pixel.r > 200 && pixel.g > 200 && pixel.b > 190)
                    count++;
            return count;
        }

        // 강조색(호박색): 붉고 노란 기가 강하고 파란 기가 약하다.
        private static int AccentPixels(Texture2D image, Rect rect)
        {
            int count = 0;
            foreach (Color32 pixel in Pixels(image, rect))
                if (pixel.r > 150 && pixel.g > 95 && pixel.b < pixel.g * 0.7f && pixel.r > pixel.b + 80)
                    count++;
            return count;
        }

        private static Color32[] Pixels(Texture2D image, Rect rect)
        {
            int x = Mathf.Clamp((int)rect.xMin, 0, image.width - 1);
            int y = Mathf.Clamp((int)rect.yMin, 0, image.height - 1);
            int w = Mathf.Clamp((int)rect.width, 1, image.width - x);
            int h = Mathf.Clamp((int)rect.height + 40, 1, image.height - y);
            Color[] colors = image.GetPixels(x, y, w, h);
            var result = new Color32[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                result[i] = colors[i];
            return result;
        }

        private static int IndexOf(QuickSlotLoadout loadout, System.Func<QuickSlotItemDefinition, bool> match)
        {
            for (int i = 0; i < loadout.SlotCount; i++)
                if (loadout.GetSlot(i) != null && match(loadout.GetSlot(i)))
                    return i;
            Assert.Fail("기본 로드아웃에 필요한 아이템이 없다");
            return -1;
        }

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private static object Get(object target, string name) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

        private static void Invoke(object target, string name, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, name);
            method.Invoke(target, arguments);
        }
    }
}
#endif
