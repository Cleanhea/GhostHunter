using System;
using System.IO;
using GhostHunter.Core.Scenes;
using GhostHunter.DebugTools;
using GhostHunter.EditorTools;
using NUnit.Framework;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 혼자서 멀티플레이를 검증하는 로컬 테스트 봇(<see cref="LocalTestBotLauncher"/>)과
    /// 다중 프로세스 자동화(<see cref="LocalSessionAutomation"/>)의 씬 허용·지문 검증·로그 요약 규칙을 고정한다.
    /// </summary>
    public sealed class LocalMultiplayerToolsTests
    {
        [Test]
        public void 로컬_자동화는_인게임_로비와_모든_스테이지를_세션_씬으로_인정한다()
        {
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.InGameLobby));
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.Tutorial));
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.Stage1));
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.Stage2));
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.ProtoTypeGame));
            Assert.IsTrue(LocalSessionAutomation.IsSessionScene(SceneId.DinoTest));

            Assert.IsFalse(LocalSessionAutomation.IsSessionScene(SceneId.Bootstrap));
            Assert.IsFalse(LocalSessionAutomation.IsSessionScene(SceneId.Title));
            Assert.IsFalse(LocalSessionAutomation.IsSessionScene(SceneId.Lobby));
            Assert.IsFalse(LocalSessionAutomation.IsSessionScene(SceneId.Result));
        }

        [Test]
        public void 로컬_자동화_호스트_씬_인자는_세션_씬만_허용한다()
        {
            Assert.IsTrue(LocalSessionAutomation.TryParseHostScene("InGameLobby", out SceneId lobby));
            Assert.AreEqual(SceneId.InGameLobby, lobby);

            Assert.IsTrue(LocalSessionAutomation.TryParseHostScene("stage1", out SceneId stage1));
            Assert.AreEqual(SceneId.Stage1, stage1);

            Assert.IsFalse(LocalSessionAutomation.TryParseHostScene("Title", out SceneId fallback));
            Assert.AreEqual(SceneId.ProtoTypeGame, fallback);

            Assert.IsFalse(LocalSessionAutomation.TryParseHostScene("UnknownScene", out _));
        }

        [Test]
        public void 로컬_테스트_봇은_인게임_로비와_스테이지에서_실행을_허용한다()
        {
            Assert.IsTrue(LocalTestBotLauncher.IsBotAllowedScene(SceneId.InGameLobby));
            Assert.IsTrue(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Tutorial));
            Assert.IsTrue(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Stage1));
            Assert.IsTrue(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Stage2));
            Assert.IsTrue(LocalTestBotLauncher.IsBotAllowedScene(SceneId.ProtoTypeGame));

            Assert.IsFalse(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Title));
            Assert.IsFalse(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Lobby));
            Assert.IsFalse(LocalTestBotLauncher.IsBotAllowedScene(SceneId.Result));
        }

        [Test]
        public void 봇_빌드_지문이_같으면_통과하고_씬이나_프리팹이_바뀌면_거절한다()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "gh-bot-stamp-" + Guid.NewGuid().ToString("N"));
            string stampPath = Path.Combine(tempDir, "build-stamp.txt");
            try
            {
                string baseline = LocalTestBotLauncher.BuildFingerprintString(
                    "6000.3.20f1", 13, new[] { "Assets/Scenes/Bootstrap.unity", "Assets/Scenes/InGameLobby.unity" },
                    "prefabs-a", "bootstrap-a", "player-a");
                DateTime builtAt = new(2026, 12, 11, 4, 0, 0, DateTimeKind.Utc);
                LocalTestBotLauncher.WriteBuildStamp(stampPath, baseline, builtAt);

                Assert.IsTrue(LocalTestBotLauncher.TryValidateBuildStamp(
                    stampPath, baseline, out DateTime readBuiltAt, out string okReason));
                Assert.AreEqual(builtAt, readBuiltAt);
                Assert.IsEmpty(okReason);

                string changedPrefabs = LocalTestBotLauncher.BuildFingerprintString(
                    "6000.3.20f1", 13, new[] { "Assets/Scenes/Bootstrap.unity", "Assets/Scenes/InGameLobby.unity" },
                    "prefabs-b", "bootstrap-a", "player-a");
                Assert.IsFalse(LocalTestBotLauncher.TryValidateBuildStamp(
                    stampPath, changedPrefabs, out _, out string mismatchReason));
                Assert.IsNotEmpty(mismatchReason);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void 봇_빌드_지문_파일이_없으면_구버전_빌드로_거절한다()
        {
            string missingPath = Path.Combine(Path.GetTempPath(), "gh-missing-" + Guid.NewGuid().ToString("N"), "build-stamp.txt");
            Assert.IsFalse(LocalTestBotLauncher.TryValidateBuildStamp(
                missingPath, "abc", out _, out string reason));
            Assert.IsNotEmpty(reason);
        }

        [Test]
        public void 봇_로그_요약은_접속_끊김과_핵심_상태_줄만_추출한다()
        {
            string summary = LocalTestBotLauncher.ExtractFailureSummary(new[]
            {
                "Initialize engine version: 6000.3.20f1",
                "[GhAuto] 시작 role=client leaveAfter=-1 returnOnEnd=False botFollow=1",
                "[ConnectionManager] 서버와의 연결이 끊겼습니다. Client-1 disconnected by server.",
                "UnityEngine.Debug:Log (object)",
                "[GhAuto] SessionEnded 수신 phase=Starting",
            });

            StringAssert.Contains("Client-1 disconnected by server.", summary);
            StringAssert.Contains("[GhAuto] SessionEnded 수신 phase=Starting", summary);
            StringAssert.DoesNotContain("Initialize engine version", summary);
        }

        [Test]
        public void 클라이언트_플레이어_탐색은_NetworkManager가_없으면_null을_돌려준다()
        {
            Assert.IsNull(LocalSessionAutomation.FindPlayerNetworkObject(null, 0UL));
        }
    }
}
