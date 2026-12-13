#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GhostHunter.Core;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 드릴카 아이템 선반(2026-12-13 플레이어 크기로 교체 + 외곽선·라벨)을 실제 드릴카 프리팹으로 띄워 플레이어 눈높이(1.2m)에서 찍는다.
    /// 선반이 눈높이 아래에 있어 상자가 보이는지, 외곽선이 그려지는지 잰다. <c>GH_SHELF_RENDER_DIR</c> 가 있으면 PNG 를 남긴다.
    /// </summary>
    public sealed class DrillCarShelfRenderTests
    {
        private const int Width = 1600;
        private const int Height = 900;
        private const string DrillCarPath = "Assets/Prefabs/Map/DrillCar.prefab";
        private const float EyeHeight = 1.2f;

        private readonly List<Object> _objects = new();
        private FakeShop _shop;
        private RenderTexture _target;
        private AmbientMode _ambientMode;
        private Color _ambient;

        [SetUp]
        public void SetUp()
        {
            _ambientMode = RenderSettings.ambientMode;
            _ambient = RenderSettings.ambientLight;
            // 스테이지 실내처럼 어둡게 — 밝은 기본 앰비언트로는 "잘 안 보임"을 잴 수 없다.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.06f, 0.07f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_shop != null)
                Services.Unbind<IStageShopService>(_shop);
            foreach (Object item in _objects)
                if (item != null)
                    Object.Destroy(item);
            _objects.Clear();
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambient;
            yield return null;
        }

        [UnityTest]
        public IEnumerator 선반은_눈높이_아래에서_진열품을_외곽선과_라벨로_보여준다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DrillCarPath);
            Assert.IsNotNull(prefab);
            GameObject car = Object.Instantiate(prefab);
            _objects.Add(car);

            _shop = new FakeShop(new ShelfStock(2, 3, 1, 1));
            Services.Bind<IStageShopService>(_shop);
            var shelfHost = new GameObject("ShelfHost");
            _objects.Add(shelfHost);
            DrillCarItemShelf shelf = shelfHost.AddComponent<DrillCarItemShelf>();
            yield return null;
            yield return null;

            Assert.IsTrue(shelf.FoundShelfSurface, "새 선반의 칸을 찾아야 한다");
            Transform shelfMesh = car.transform.Find("DrillCar_ItemShelf");
            Assert.IsNotNull(shelfMesh, "플레이어 크기 선반");
            Bounds bounds = shelfMesh.GetComponent<Renderer>().bounds;
            Assert.LessOrEqual(bounds.size.y, 1.5f, "선반 높이가 플레이어 키 수준이다");
            float floor = bounds.min.y;
            Vector3 stack = shelf.Anchor;
            Assert.Less(stack.y - floor, EyeHeight - 0.2f, "진열 칸이 눈높이 아래다");

            DrillCarShelfItem[] items = Object.FindObjectsByType<DrillCarShelfItem>(FindObjectsSortMode.None);
            Assert.AreEqual(2 + 3 + 1 + 1, items.Length, "재고만큼 진열한다");
            foreach (DrillCarShelfItem item in items)
            {
                Transform outline = item.transform.Find("Outline");
                Assert.IsNotNull(outline, $"{item.name} 외곽선");
                if (item.Item != ShopItem.BaseballBat)
                    Assert.IsNotNull(item.transform.Find("Label"), $"{item.name} 앞면 라벨");
                Assert.Less(item.transform.position.y - floor + 0.06f, EyeHeight, $"{item.name} 이 눈높이 아래에 있다");
            }

            // 진열 앞에 선 플레이어 눈 — 선반 정면(+X)에서 살짝 내려다본다.
            Vector3 front = new(stack.x + 1.45f, floor + EyeHeight, stack.z);
            Camera camera = CreateCamera(front, stack + Vector3.up * 0.15f);
            Texture2D overview = Capture(camera, "shelf_overview.png");
            Assert.Greater(Count(overview, IsOutline), 300, "호박색 외곽선이 보여야 한다");
            Assert.Greater(Count(overview, IsBright), 600, "라벨 아이콘·조명 띠가 보여야 한다");

            camera.transform.position = new Vector3(stack.x + 0.85f, floor + EyeHeight, stack.z - 0.35f);
            camera.transform.LookAt(stack + new Vector3(0f, 0.12f, -0.2f));
            Capture(camera, "shelf_close.png");

            // 조준 강조 — 라이터를 조준한 것처럼 흰 굵은 외곽선.
            shelf.enabled = false;
            var materials = (Dictionary<ShopItem, Material>)typeof(DrillCarItemShelf)
                .GetField("_outlineMaterials", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shelf);
            materials[ShopItem.IronLighter].SetColor("_OutlineColor", Color.white);
            materials[ShopItem.IronLighter].SetFloat("_OutlineWidth", 0.014f * 1.7320508f);
            camera.transform.position = front;
            camera.transform.LookAt(stack + Vector3.up * 0.15f);
            Capture(camera, "shelf_aimed_lighter.png");

            // 옆으로 멀리서 — 선반 크기가 드릴카 실내에 맞는지.
            camera.transform.position = new Vector3(stack.x + 2.6f, floor + EyeHeight, stack.z + 2.6f);
            camera.transform.LookAt(new Vector3(stack.x, floor + 0.7f, stack.z));
            Capture(camera, "shelf_room.png");
        }

        private Camera CreateCamera(Vector3 position, Vector3 lookAt)
        {
            var cameraObject = new GameObject("ShelfRenderCamera");
            _objects.Add(cameraObject);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.fieldOfView = 75f;
            camera.nearClipPlane = 0.05f;
            camera.transform.position = position;
            camera.transform.LookAt(lookAt);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            _target = new RenderTexture(Width, Height, 24);
            _objects.Add(_target);
            camera.targetTexture = _target;
            return camera;
        }

        private Texture2D Capture(Camera camera, string fileName)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            _objects.Add(image);

            string directory = Environment.GetEnvironmentVariable("GH_SHELF_RENDER_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, fileName), image.EncodeToPNG());
            }
            return image;
        }

        private static bool IsOutline(Color32 p) => p.r > 170 && p.g > 110 && p.b < p.g * 0.75f && p.r > p.b + 90;

        private static bool IsBright(Color32 p) => p.r > 200 && p.g > 200 && p.b > 180;

        private static int Count(Texture2D image, Func<Color32, bool> match)
        {
            int count = 0;
            foreach (Color32 pixel in image.GetPixels32())
                if (match(pixel))
                    count++;
            return count;
        }

        private sealed class FakeShop : IStageShopService
        {
            public FakeShop(ShelfStock shelf) => Shelf = shelf;
            public bool IsAvailable => true;
            public bool CanManage => false;
            public int Balance => 0;
            public ShelfStock Shelf { get; }
            public ulong LocalMemberKey => 1UL;
            public IReadOnlyList<ShopMember> GetMembers() => Array.Empty<ShopMember>();
            public MemberGear GetMemberGear(ulong memberKey) => MemberGear.Starting;
            public bool TryPurchase(ShopItem item) => false;
            public bool TryRepairDriver(ulong memberKey) => false;
            public bool TryGetMemberKey(ulong ngoClientId, out ulong memberKey)
            {
                memberKey = 0;
                return false;
            }
            public bool TrySaveDriverDurability(ulong memberKey, int durability) => false;
            public bool TryTakeShelfItem(ulong memberKey, ShopItem item) => false;
            public bool TryConsumeCandle(ulong memberKey) => false;
            public void ServerGrantStageReward() { }
            public bool ServerAddStolenMoney(int amount) => false;
            public bool ServerTryAdjustBalance(int delta) => false;
            public bool TrySetBalanceForDebug(int balance) => false;
            public event Action Changed { add { } remove { } }
        }
    }
}
#endif
