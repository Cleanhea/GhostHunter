using System.Collections;
using System.Reflection;
using GhostHunter.Core.Steam;
using GhostHunter.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GhostHunter.Tests.PlayMode
{
    /// <summary>
    /// 리디자인된 Title·Lobby 씬이 런타임에 예외 없이 초기화되고, 페이드인·
    /// 방 코드 모달(대문자 자동 변환/열기·닫기)·로비 빈 슬롯·멤버 카드 바인딩이 정상 동작하는지 검증한다.
    /// </summary>
    public sealed class TitleLobbyFlowTests
    {
        [UnityTest]
        public IEnumerator Title_씬이_예외_없이_페이드인하고_방_코드_모달이_동작한다()
        {
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;

            MainMenuController ctrl = Object.FindFirstObjectByType<MainMenuController>();
            MenuScreenAtmosphere atmo = Object.FindFirstObjectByType<MenuScreenAtmosphere>();
            Assert.IsNotNull(ctrl);
            Assert.IsNotNull(atmo);

            // 페이드인 후 CanvasGroup alpha == 1 도달.
            var contentGroup = (CanvasGroup)GetField(atmo, "_contentGroup");
            float deadline = Time.unscaledTime + 1.5f;
            while (contentGroup.alpha < 0.99f && Time.unscaledTime < deadline)
                yield return null;
            Assert.AreEqual(1f, contentGroup.alpha, 0.02f, "Title 화면 페이드인이 완료돼야 합니다.");

            // 배경 스케일은 런타임 모션 중에도 1 유지.
            var backdrop = (RectTransform)GetField(atmo, "_backdropRect");
            Assert.AreEqual(Vector3.one, backdrop.localScale);

            // 방 참가 버튼 → 모달 열림 → 소문자 입력 시 대문자 자동 변환 → 취소 시 닫힘.
            var joinBtn = (Button)GetField(ctrl, "_joinRoomButton");
            var joinPanel = (GameObject)GetField(ctrl, "_joinPanel");
            var codeInput = (InputField)GetField(ctrl, "_roomCodeInput");
            var cancelBtn = (Button)GetField(ctrl, "_joinCancelButton");

            joinBtn.interactable = true;
            joinBtn.onClick.Invoke();
            yield return null;
            Assert.IsTrue(joinPanel.activeSelf, "방 참가 클릭 시 JoinPanel 이 열려야 합니다.");

            codeInput.text = "ab48x2";
            yield return null;
            Assert.AreEqual("AB48X2", codeInput.text, "방 코드는 대문자로 자동 정규화돼야 합니다.");

            cancelBtn.onClick.Invoke();
            yield return null;
            Assert.IsFalse(joinPanel.activeSelf, "취소 클릭 시 JoinPanel 이 닫혀야 합니다.");
        }

        [UnityTest]
        public IEnumerator Lobby_씬이_예외_없이_초기화되고_빈_슬롯과_멤버_카드를_바인딩한다()
        {
            yield return SceneManager.LoadSceneAsync("Lobby", LoadSceneMode.Single);
            yield return null;

            LobbyController ctrl = Object.FindFirstObjectByType<LobbyController>();
            MenuScreenAtmosphere atmo = Object.FindFirstObjectByType<MenuScreenAtmosphere>();
            Assert.IsNotNull(ctrl);
            Assert.IsNotNull(atmo);

            var contentGroup = (CanvasGroup)GetField(atmo, "_contentGroup");
            float deadline = Time.unscaledTime + 1.5f;
            while (contentGroup.alpha < 0.99f && Time.unscaledTime < deadline)
                yield return null;
            Assert.AreEqual(1f, contentGroup.alpha, 0.02f, "Lobby 화면 페이드인이 완료돼야 합니다.");

            // 오프라인 단독 로드 시 활성 멤버 0 → 빈 대원 슬롯 4개가 채워지고 시작 버튼은 숨겨진다.
            var listRoot = (Transform)GetField(ctrl, "_memberListRoot");
            var countTxt = (Text)GetField(ctrl, "_memberCountText");
            var startBtn = (Button)GetField(ctrl, "_startButton");
            Assert.AreEqual("0 / 4명", countTxt.text);
            Assert.IsFalse(startBtn.gameObject.activeSelf);

            int activeChildren = 0;
            for (int i = 0; i < listRoot.childCount; i++)
            {
                if (listRoot.GetChild(i).gameObject.activeSelf)
                    activeChildren++;
            }
            Assert.AreEqual(4, activeChildren, "단독 로비에서도 4칸 빈 대원 슬롯이 표시돼야 합니다.");

            // 멤버 카드 템플릿 복제 바인딩(방장 / 준비 완료 / 대기 중) 검증.
            var template = (LobbyMemberEntry)GetField(ctrl, "_memberEntryTemplate");
            LobbyMemberEntry entry = Object.Instantiate(template, listRoot);
            entry.gameObject.SetActive(true);
            entry.Bind(new LobbyMemberInfo(100, "HostPlayer", isOwner: true, isReady: false), null);
            Assert.AreEqual("HostPlayer", ((Text)GetField(entry, "_nameText")).text);
            Assert.AreEqual("방장", ((Text)GetField(entry, "_stateText")).text);
            Assert.AreEqual("H", ((Text)GetField(entry, "_avatarInitial")).text, "아바타를 받기 전에는 이름 첫 글자를 보여 준다.");

            entry.Bind(new LobbyMemberInfo(200, "GuestReady", isOwner: false, isReady: true), null);
            Assert.AreEqual("준비 완료", ((Text)GetField(entry, "_stateText")).text);

            entry.Bind(new LobbyMemberInfo(300, "GuestWait", isOwner: false, isReady: false), null);
            Assert.AreEqual("대기 중", ((Text)GetField(entry, "_stateText")).text);
        }

        private static object GetField(object target, string fieldName)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(fi, $"{target.GetType().Name}.{fieldName} 필드를 찾지 못했습니다.");
            return fi.GetValue(target);
        }
    }
}
