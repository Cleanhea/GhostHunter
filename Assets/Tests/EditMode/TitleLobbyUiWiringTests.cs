using System.Linq;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 타이틀(Title.unity)·일반 로비(Lobby.unity) 런칭 UI 배선, 배경 스프라이트 임포트,
    /// 스케일 1 규칙, Missing Script 0건, 모달/템플릿 초기 비활성 상태, 미니멀 규칙(무채색·그림자 없음)을 검증한다.
    /// </summary>
    public sealed class TitleLobbyUiWiringTests
    {
        private const string TitleScenePath = "Assets/Scenes/Title.unity";
        private const string LobbyScenePath = "Assets/Scenes/Lobby.unity";
        private const string TitleBgPath = "Assets/Sprite/UI/T_Title_Background.png";
        private const string LobbyBgPath = "Assets/Sprite/UI/T_Lobby_Background.png";

        [TestCase(TitleBgPath)]
        [TestCase(LobbyBgPath)]
        public void 배경_키아트가_고화질_스프라이트로_임포트되어_있다(string assetPath)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            Assert.IsNotNull(sprite, $"{assetPath} 가 Sprite 로 임포트되지 않았습니다.");

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.IsNotNull(importer);
            Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
            Assert.IsFalse(importer.mipmapEnabled, "UI 배경은 밉맵을 꺼 선명도를 유지해야 합니다.");
        }

        [Test]
        public void Title_씬_런칭_UI가_누락_없이_배선되어_있다()
        {
            WithScene(TitleScenePath, scene =>
            {
                AssertCommonMenuScene(scene, TitleScenePath, TitleBgPath, expectedTitleLayout: true);

                MainMenuController ctrl = FindComponent<MainMenuController>(scene);
                Assert.IsNotNull(ctrl, "Title 씬에 MainMenuController 가 없습니다.");

                var so = new SerializedObject(ctrl);
                foreach (string prop in new[]
                {
                    "_createRoomButton", "_joinRoomButton", "_settingsButton", "_quitButton",
                    "_returnToLobbyButton", "_joinPanel", "_roomCodeInput",
                    "_joinConfirmButton", "_joinCancelButton", "_statusText", "_uiAudio",
                })
                {
                    Assert.IsNotNull(so.FindProperty(prop)?.objectReferenceValue,
                        $"MainMenuController.{prop} 가 배선되지 않았습니다.");
                }

                var joinPanel = (GameObject)so.FindProperty("_joinPanel").objectReferenceValue;
                Assert.IsFalse(joinPanel.activeSelf, "JoinPanel 은 초기 비활성 상태여야 합니다.");

                var returnBtn = (Button)so.FindProperty("_returnToLobbyButton").objectReferenceValue;
                Assert.IsFalse(returnBtn.gameObject.activeSelf, "ReturnToLobbyButton 은 초기 비활성 상태여야 합니다.");
            });
        }

        [Test]
        public void Lobby_씬_런칭_UI가_누락_없이_배선되어_있다()
        {
            WithScene(LobbyScenePath, scene =>
            {
                AssertCommonMenuScene(scene, LobbyScenePath, LobbyBgPath, expectedTitleLayout: false);

                LobbyController ctrl = FindComponent<LobbyController>(scene);
                Assert.IsNotNull(ctrl, "Lobby 씬에 LobbyController 가 없습니다.");

                var so = new SerializedObject(ctrl);
                foreach (string prop in new[]
                {
                    "_roomCodeText", "_statusText", "_memberCountText", "_startHintText",
                    "_memberListRoot", "_memberEntryTemplate", "_emptySlotTemplate",
                    "_copyCodeButton", "_inviteButton", "_readyButton", "_readyButtonLabel",
                    "_startButton", "_leaveButton", "_readyButtonPolish", "_startButtonPolish",
                })
                {
                    Assert.IsNotNull(so.FindProperty(prop)?.objectReferenceValue,
                        $"LobbyController.{prop} 가 배선되지 않았습니다.");
                }

                var entryTpl = (LobbyMemberEntry)so.FindProperty("_memberEntryTemplate").objectReferenceValue;
                Assert.IsFalse(entryTpl.gameObject.activeSelf, "MemberEntryTemplate 은 초기 비활성 상태여야 합니다.");

                var emptyTpl = (GameObject)so.FindProperty("_emptySlotTemplate").objectReferenceValue;
                Assert.IsFalse(emptyTpl.activeSelf, "EmptySlotTemplate 은 초기 비활성 상태여야 합니다.");

                var soEntry = new SerializedObject(entryTpl);
                foreach (string prop in new[] { "_avatarImage", "_avatarInitial", "_nameText", "_stateText" })
                {
                    Assert.IsNotNull(soEntry.FindProperty(prop)?.objectReferenceValue,
                        $"LobbyMemberEntry.{prop} 가 배선되지 않았습니다.");
                }
            });
        }

        private static void AssertCommonMenuScene(Scene scene, string scenePath, string expectedBgPath, bool expectedTitleLayout)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            Assert.IsNotEmpty(roots);

            foreach (GameObject root in roots)
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.GetComponent<Canvas>() == null)
                        Assert.AreEqual(Vector3.one, t.localScale, $"{scenePath} 의 {t.name} 스케일은 (1,1,1) 이어야 합니다.");
                    Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject),
                        $"{scenePath} 의 {t.name} 에 Missing Script 가 있습니다.");
                }
            }

            Assert.IsNotNull(FindComponent<Camera>(scene), $"{scenePath} 에 Camera 가 없습니다.");
            Assert.IsNotNull(FindComponent<EventSystem>(scene), $"{scenePath} 에 EventSystem 이 없습니다.");

            Canvas canvas = FindComponent<Canvas>(scene);
            Assert.IsNotNull(canvas, $"{scenePath} 에 Canvas 가 없습니다.");
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            Assert.IsNotNull(scaler);
            Assert.AreEqual(new Vector2(1920f, 1080f), scaler.referenceResolution);

            Transform art = canvas.transform.Find("Backdrop/Art");
            Assert.IsNotNull(art, $"{scenePath} 에 Backdrop/Art 가 없습니다.");
            Image artImg = art.GetComponent<Image>();
            Assert.IsNotNull(artImg);
            Sprite expectedBg = AssetDatabase.LoadAssetAtPath<Sprite>(expectedBgPath);
            Assert.AreSame(expectedBg, artImg.sprite, $"{scenePath} 배경 스프라이트가 {expectedBgPath} 여야 합니다.");
            Assert.AreEqual(Vector2.zero, artImg.rectTransform.anchorMin, "배경 Art 는 풀-스트레치여야 합니다.");
            Assert.AreEqual(Vector2.one, artImg.rectTransform.anchorMax, "배경 Art 는 풀-스트레치여야 합니다.");

            MenuScreenAtmosphere atmo = FindComponent<MenuScreenAtmosphere>(scene);
            Assert.IsNotNull(atmo, $"{scenePath} 에 MenuScreenAtmosphere 가 없습니다.");
            var soAtmo = new SerializedObject(atmo);
            Assert.AreEqual(expectedTitleLayout, soAtmo.FindProperty("_isTitleLayout").boolValue);
            Assert.IsNotNull(soAtmo.FindProperty("_backdropRect").objectReferenceValue);
            Assert.IsNotNull(soAtmo.FindProperty("_scrimImage").objectReferenceValue);
            Assert.IsNotNull(soAtmo.FindProperty("_contentGroup").objectReferenceValue);

            // 메뉴 화면은 무채색 평면 UI 다(2026-12-14 미니멀 개편): 글자 그림자·테두리 효과 없이,
            // 씬에 놓인 그래픽은 회색 계열 색만 쓴다(배경 키아트는 스프라이트 색이라 흰색 틴트).
            Assert.IsEmpty(canvas.GetComponentsInChildren<Shadow>(true), $"{scenePath} 글자에 그림자·외곽선을 쓰지 않습니다.");
            foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(true))
            {
                Color c = graphic.color;
                float spread = Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b);
                Assert.Less(spread, 0.05f, $"{scenePath} 의 {graphic.name} 색 {c} 에 채도가 있습니다 — 무채색만 씁니다.");
            }

            Assert.IsNotNull(FindComponent<MenuUiAudio>(scene), $"{scenePath} 에 MenuUiAudio 가 없습니다.");
            Assert.Greater(canvas.GetComponentsInChildren<MenuButtonPolish>(true).Length, 0,
                $"{scenePath} 에 MenuButtonPolish 가 배선된 버튼이 없습니다.");
        }

        private static T FindComponent<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<T>(true))
                .FirstOrDefault();

        private static void WithScene(string scenePath, System.Action<Scene> body)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedHere = !scene.isLoaded;
            if (openedHere)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                body(scene);
            }
            finally
            {
                if (openedHere && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
