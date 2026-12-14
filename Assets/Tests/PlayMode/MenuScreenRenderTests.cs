using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Core.Steam;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 타이틀(Title.unity)과 일반 로비(Lobby.unity)를 가짜 Steam 로비(방장·준비·대기 3명)로 띄워 1920×1080 으로 렌더한다.
    /// 환경 변수 <c>GH_MENU_RENDER_DIR</c> 가 있으면 화면마다 PNG 를 남긴다(눈으로 확인용).
    /// 배치 모드에서는 오버레이 캔버스가 그려지지 않으므로 메뉴 카메라 + 렌더 텍스처로 바꿔 찍는다.
    /// </summary>
    public sealed class MenuScreenRenderTests
    {
        private const int Width = 1920;
        private const int Height = 1080;

        private FakeLobby _lobby;
        private Camera _camera;
        private RenderTexture _target;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_lobby != null)
                Services.Unbind<ISteamLobbyService>(_lobby);
            _lobby = null;
            if (_camera != null)
                _camera.targetTexture = null;
            _camera = null;
            if (_target != null)
                Object.Destroy(_target);
            _target = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator 타이틀은_메뉴와_방_참가_창을_그린다()
        {
            yield return LoadMenu("Title", isOwner: false, inLobby: false);
            Texture2D image = Capture("title_main.png");
            Assert.Greater(BrightPixels(image, new RectInt(0, 0, Width / 2, Height)), 2000,
                "왼쪽 단에 제목·메뉴 글자가 보여야 한다");
            Assert.AreEqual(0, ErrorShaderPixels(image), "셰이더 오류(분홍) 픽셀이 없어야 한다");

            var ctrl = Object.FindFirstObjectByType<MainMenuController>();

            // 글자 목록 메뉴: 가리킨 항목만 짙은 띠와 흰 글자로 바뀐다.
            var create = (Button)GetField(ctrl, "_createRoomButton");
            create.GetComponent<MenuButtonPolish>().OnPointerEnter(null);
            float until = Time.unscaledTime + 0.6f;
            while (Time.unscaledTime < until)
                yield return null;
            Capture("title_hover.png");
            create.GetComponent<MenuButtonPolish>().OnPointerExit(null);

            var join = (Button)GetField(ctrl, "_joinRoomButton");
            join.onClick.Invoke();
            yield return null;
            ((InputField)GetField(ctrl, "_roomCodeInput")).text = "k7q2";
            yield return null;
            Capture("title_join.png");
        }

        [UnityTest]
        public IEnumerator 로비에_남은_게스트의_타이틀은_복귀_버튼을_그린다()
        {
            yield return LoadMenu("Title", isOwner: false, inLobby: true);
            Capture("title_return.png");
            var ctrl = Object.FindFirstObjectByType<MainMenuController>();
            Assert.IsTrue(((Button)GetField(ctrl, "_returnToLobbyButton")).gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator 방장_화면은_대원_목록과_시작_버튼을_그린다()
        {
            yield return LoadMenu("Lobby", isOwner: true, inLobby: true);
            Texture2D image = Capture("lobby_host.png");

            var ctrl = Object.FindFirstObjectByType<LobbyController>();
            Assert.IsNotNull(ctrl);
            Assert.Greater(BrightPixels(image, new RectInt(0, 0, Width / 2, Height)), 2000,
                "왼쪽 단에 방 코드·대원 이름 글자가 보여야 한다");
            Assert.AreEqual(0, ErrorShaderPixels(image), "셰이더 오류(분홍) 픽셀이 없어야 한다");
        }

        [UnityTest]
        public IEnumerator 게스트_화면은_준비_버튼을_그린다()
        {
            yield return LoadMenu("Lobby", isOwner: false, inLobby: true);
            Capture("lobby_guest.png");

            // 준비를 누르면 같은 버튼이 "준비 해제" 보조 버튼(어두운 면)으로 바뀐다.
            var ctrl = Object.FindFirstObjectByType<LobbyController>();
            var ready = (Button)GetField(ctrl, "_readyButton");
            ready.onClick.Invoke();
            float until = Time.unscaledTime + 0.6f;
            while (Time.unscaledTime < until)
                yield return null;
            Texture2D image = Capture("lobby_guest_ready.png");

            Text label = ready.GetComponentInChildren<Text>();
            Assert.AreEqual("준비 해제", label.text);
            Color32 face = image.GetPixel(120 + 20, Height - (104 + 572) - 10);
            Assert.Less(face.r, 90, "준비 뒤 버튼 면은 어두운 보조 버튼이어야 한다");
        }

        private IEnumerator LoadMenu(string sceneName, bool isOwner, bool inLobby)
        {
            _lobby = new FakeLobby(isOwner, inLobby);
            Services.Bind<ISteamLobbyService>(_lobby);

            yield return SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            yield return null;

            Canvas canvas = Object.FindFirstObjectByType<Canvas>();
            _camera = Object.FindFirstObjectByType<Camera>();
            Assert.IsNotNull(canvas);
            Assert.IsNotNull(_camera);

            // 캔버스가 배치 모드 화면 크기가 아니라 1920×1080 렌더 텍스처 크기로 배치되게 먼저 붙인다.
            _target = new RenderTexture(Width, Height, 24) { antiAliasing = 1 };
            _camera.targetTexture = _target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 1f;

            // 진입 페이드인을 기다린다.
            float deadline = Time.unscaledTime + 1.5f;
            CanvasGroup group = canvas.GetComponentInChildren<CanvasGroup>(true);
            while (group != null && group.alpha < 0.99f && Time.unscaledTime < deadline)
                yield return null;
            yield return null;

            Canvas.ForceUpdateCanvases();
            foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(true))
                graphic.SetAllDirty();
            yield return null;
        }

        private Texture2D Capture(string fileName)
        {
            Canvas.ForceUpdateCanvases();
            _camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;

            string directory = Environment.GetEnvironmentVariable("GH_MENU_RENDER_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, fileName), image.EncodeToPNG());
            }
            return image;
        }

        private static object GetField(object target, string name) => target.GetType()
            .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(target);

        private static int BrightPixels(Texture2D image, RectInt rect)
        {
            int count = 0;
            foreach (Color pixel in image.GetPixels(rect.x, rect.y, rect.width, rect.height))
                if (pixel.r > 0.8f && pixel.g > 0.8f && pixel.b > 0.78f)
                    count++;
            return count;
        }

        private static int ErrorShaderPixels(Texture2D image)
        {
            int count = 0;
            foreach (Color pixel in image.GetPixels())
                if (pixel.r > 0.9f && pixel.b > 0.9f && pixel.g < 0.1f)
                    count++;
            return count;
        }

        private sealed class FakeLobby : ISteamLobbyService
        {
            private readonly bool _isOwner;
            private readonly bool _inLobby;
            private readonly LobbyMemberInfo[] _members;

            public FakeLobby(bool isOwner, bool inLobby)
            {
                _isOwner = isOwner;
                _inLobby = inLobby;
                _members = new[]
                {
                    new LobbyMemberInfo(100, "밤새는두더지", isOwner: true, isReady: false),
                    new LobbyMemberInfo(200, "hong_ghost", isOwner: false, isReady: true),
                    new LobbyMemberInfo(300, "가구던지기장인", isOwner: false, isReady: false),
                };
            }

            public bool IsSteamReady => true;
            public string LocalName => _isOwner ? "밤새는두더지" : "가구던지기장인";
            public ulong LocalSteamId => _isOwner ? 100UL : 300UL;
            public bool IsInLobby => _inLobby;
            public bool IsLobbyOwner => _isOwner;
            public bool IsGameStarted => false;
            public bool IsGameLoading => false;
            public int ShopBalance => StageShopRules.StartingBalance;
            public ShelfStock Shelf => default;
            public bool TryTakeShelfItem(ulong steamId, ShopItem item) => false;
            public bool TryConsumeCandle(ulong steamId) => false;
            public bool TryGrantStageReward() => false;
            public bool TryAddShopBalance(int amount) => false;
            public bool TryAdjustShopBalance(int delta) => false;
            public bool TrySetShopBalanceForDebug(int balance) => false;
            public MemberGear GetMemberGear(ulong steamId) => MemberGear.Starting;
            public bool TryPurchase(ShopItem item) => false;
            public bool TryRepairDriver(ulong steamId) => false;
            public bool TrySaveDriverDurability(ulong steamId, int durability) => false;
            public int PublishedSettlementCount => 0;
            public bool TryPublishStageSettlement(StageSettlementRecord record) => false;
            public bool TryGetPublishedSettlement(int index, out StageSettlementRecord record)
            {
                record = default;
                return false;
            }
            public string CurrentRoomCode => "K7Q2XM";
            public ulong CurrentHostSteamId => 100UL;
            public string CurrentStageId => string.Empty;
            public int CurrentHostGeneration => 0;
            public bool IsMigratedHostReady => false;
            public bool IsMigratedStageResumed => false;
            public bool TryGetAuthenticatedSteamId(ulong ngoClientId, out ulong steamId)
            {
                steamId = 0;
                return false;
            }
            public void MarkMigratedHostReady() { }
            public void MarkMigratedStageResumed() { }
            public event Action<string> StatusChanged { add { } remove { } }
            public event Action LobbyUpdated { add { } remove { } }
            public event Action HostLobbyReady { add { } remove { } }
            public event Action<ulong> JoinTargetResolved { add { } remove { } }
            public event Action LobbyLeft { add { } remove { } }
            public UniTask CreateLobbyAsync() => UniTask.CompletedTask;
            public UniTask JoinLobbyByCodeAsync(string rawCode) => UniTask.CompletedTask;
            public void OpenInviteOverlay() { }
            public bool TrySetConnectionTarget(ulong hostSteamId) => false;
            public void MarkGameStarted() { }
            public void MarkGameLoading() { }
            public void MarkGameEnded() { }
            public void LeaveLobby() { }
            public void SetLocalReady(bool ready) { }
            public bool AllGuestsReady() => false;
            public IReadOnlyList<LobbyMemberInfo> GetMembers() => _members;
            public UniTask<Texture2D> GetAvatarAsync(ulong steamId) => UniTask.FromResult<Texture2D>(null);
        }
    }
}
