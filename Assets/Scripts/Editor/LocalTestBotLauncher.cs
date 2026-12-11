using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GhostHunter.Core;
using GhostHunter.Core.Networking;
using GhostHunter.Core.Scenes;
using GhostHunter.Systems.Steam;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace GhostHunter.EditorTools
{
    /// <summary>에디터 Host에 실제 Local 클라이언트 프로세스를 붙이는 개발 전용 메뉴.</summary>
    [InitializeOnLoad]
    public static class LocalTestBotLauncher
    {
        private const string MenuRoot = "GhostHunter/로컬 테스트 봇/";
        private const string BootstrapScenePath = "Assets/Scenes/Bootstrap.unity";
        private const string NetworkPrefabsAssetPath = "Assets/DefaultNetworkPrefabs.asset";
        private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        private const string ExecutableName = "GhostHunter.exe";
        private const string BuildStampFileName = "build-stamp.txt";
        private const int MaxBots = 3;
        private const double MonitorIntervalSeconds = 0.5;

        private sealed class RunningBot
        {
            public Process Process;
            public int Slot;
            public string LogPath;
        }

        private static readonly List<RunningBot> Bots = new();
        private static int _nextSlot = 1;
        private static double _nextMonitorAt;

        static LocalTestBotLauncher()
        {
            AssemblyReloadEvents.beforeAssemblyReload += StopBots;
            EditorApplication.quitting += StopBots;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            EditorApplication.update += MonitorBots;
        }

        /// <summary>에디터 호스트가 봇을 붙일 수 있는 씬(인게임 로비·스테이지).</summary>
        public static bool IsBotAllowedScene(SceneId scene) => scene == SceneId.InGameLobby || scene.IsStage();

        [MenuItem(MenuRoot + "1. 개발 빌드 만들기", priority = 100)]
        public static void BuildClient()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[LocalTestBot] 빌드는 Play 모드를 끈 상태에서 실행하세요.");
                return;
            }

            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                Debug.LogError("[LocalTestBot] 현재 런처는 Windows 개발 빌드만 지원합니다.");
                return;
            }

            string[] scenes = GetEnabledBuildScenes();
            if (scenes.Length == 0 || scenes[0] != BootstrapScenePath)
            {
                Debug.LogError("[LocalTestBot] Build Settings의 첫 활성 씬이 Bootstrap이어야 합니다.");
                return;
            }

            string executable = ExecutablePath;
            Directory.CreateDirectory(Path.GetDirectoryName(executable));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = executable,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[LocalTestBot] 개발 빌드 실패: {report.summary.result}, "
                    + $"errors={report.summary.totalErrors}");
                return;
            }

            WriteBuildStamp(BuildStampPath, ComputeProjectFingerprint(), DateTime.UtcNow);
            Debug.Log($"[LocalTestBot] 개발 빌드 완료: {executable}");
        }

        [MenuItem(MenuRoot + "2. 봇 1명 추가", priority = 101)]
        public static void LaunchOne() => Launch(1);

        [MenuItem(MenuRoot + "3. 봇 2명 추가", priority = 102)]
        public static void LaunchTwo() => Launch(2);

        [MenuItem(MenuRoot + "4. 실행한 봇 종료", priority = 103)]
        public static void StopBots()
        {
            for (int i = Bots.Count - 1; i >= 0; i--)
            {
                Process bot = Bots[i].Process;
                try
                {
                    if (!bot.HasExited)
                        bot.Kill();
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[LocalTestBot] 봇 종료 중 오류: {exception.Message}");
                }
                finally
                {
                    bot.Dispose();
                }
            }
            Bots.Clear();
            _nextSlot = 1;
        }

        private static void Launch(int count)
        {
            if (!EditorApplication.isPlaying
                || !Services.TryGet(out IConnectionService connection)
                || !Services.TryGet(out ISceneFlow sceneFlow)
                || connection.Mode != TransportMode.Local
                || !connection.IsHost
                || !IsBotAllowedScene(sceneFlow.Current)
                || NetworkManager.Singleton == null
                || !NetworkManager.Singleton.IsHost)
            {
                Debug.LogError("[LocalTestBot] 에디터에서 Bootstrap Play → F1 접속 HUD → Local → Host로 "
                    + "인게임 로비 또는 스테이지에 입장한 뒤 실행하세요.");
                return;
            }

            string executable = ExecutablePath;
            if (!File.Exists(executable))
            {
                Debug.LogError("[LocalTestBot] 개발 빌드가 없습니다. 먼저 '1. 개발 빌드 만들기'를 실행하세요.");
                return;
            }

            string currentFingerprint = ComputeProjectFingerprint();
            if (!TryValidateBuildStamp(BuildStampPath, currentFingerprint, out DateTime builtUtc, out string mismatchReason))
            {
                Debug.LogError($"[LocalTestBot] 봇 개발 빌드가 현재 프로젝트와 맞지 않습니다 ({mismatchReason}). "
                    + "NGO 접속이 거절되므로 Play 모드를 끄고 'GhostHunter > 로컬 테스트 봇 > 1. 개발 빌드 만들기'를 다시 실행하세요.");
                return;
            }

            if (HasNewerProjectAssets(builtUtc, out string newestAsset))
            {
                Debug.LogWarning($"[LocalTestBot] 마지막 봇 빌드({builtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}) 이후 "
                    + $"변경된 파일({newestAsset})이 있습니다. 변경 사항을 봇에 반영하려면 '1. 개발 빌드 만들기'를 다시 실행하세요.");
            }

            PruneExited(reportUnexpectedExit: false);
            if (Bots.Count + count > MaxBots)
            {
                Debug.LogError($"[LocalTestBot] 봇은 최대 {MaxBots}명까지 실행할 수 있습니다.");
                return;
            }

            string logFolder = Path.Combine(Path.GetDirectoryName(executable), "Logs");
            Directory.CreateDirectory(logFolder);
            for (int i = 0; i < count; i++)
            {
                int slot = _nextSlot++;
                string logPath = Path.Combine(logFolder, $"bot-{slot}.log");
                var start = new ProcessStartInfo(executable)
                {
                    Arguments = "-batchmode -nographics -transport=local -gh-auto=client "
                        + $"-gh-bot-follow={slot} -gh-quit-on-end -gh-quit-after=900 "
                        + $"-logFile \"{logPath}\"",
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };

                try
                {
                    Process bot = Process.Start(start);
                    if (bot == null)
                        throw new InvalidOperationException("프로세스 시작 결과가 없습니다.");
                    Bots.Add(new RunningBot
                    {
                        Process = bot,
                        Slot = slot,
                        LogPath = logPath,
                    });
                    Debug.Log($"[LocalTestBot] 봇 {slot} 시작 PID={bot.Id}, 로그={logPath}");
                }
                catch (Exception exception)
                {
                    Debug.LogError($"[LocalTestBot] 봇 {slot} 시작 실패: {exception}");
                }
            }
        }

        private static void MonitorBots()
        {
            if (Bots.Count == 0)
                return;

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextMonitorAt)
                return;
            _nextMonitorAt = now + MonitorIntervalSeconds;
            PruneExited(reportUnexpectedExit: EditorApplication.isPlaying);
        }

        private static void PruneExited(bool reportUnexpectedExit)
        {
            for (int i = Bots.Count - 1; i >= 0; i--)
            {
                RunningBot entry = Bots[i];
                if (!entry.Process.HasExited)
                    continue;

                if (reportUnexpectedExit)
                {
                    int exitCode = entry.Process.ExitCode;
                    string detail = ExtractFailureSummaryFromFile(entry.LogPath);
                    string suffix = string.IsNullOrEmpty(detail) ? string.Empty : $"\n{detail}";
                    Debug.LogError($"[LocalTestBot] 봇 {entry.Slot} 프로세스가 종료되었습니다 (exit={exitCode}). "
                        + $"로그: {entry.LogPath}{suffix}");
                }

                entry.Process.Dispose();
                Bots.RemoveAt(i);
            }

            if (Bots.Count == 0)
                _nextSlot = 1;
        }

        /// <summary>
        /// NGO 접속 호환성에 영향을 주는 구성(Unity 버전, 프로토콜 버전, 빌드 씬 순서,
        /// NetworkPrefabsList, Bootstrap NetworkConfig, Player 프리팹)의 지문을 계산한다.
        /// </summary>
        public static string BuildFingerprintString(
            string unityVersion,
            int netProtocolVersion,
            IEnumerable<string> enabledScenes,
            string networkPrefabsHash,
            string bootstrapHash,
            string playerPrefabHash)
        {
            var sb = new StringBuilder(256);
            sb.Append("unity=").Append(unityVersion ?? string.Empty).Append('\n');
            sb.Append("protocol=").Append(netProtocolVersion).Append('\n');
            sb.Append("scenes=").Append(string.Join("|", enabledScenes ?? Array.Empty<string>())).Append('\n');
            sb.Append("prefabs=").Append(networkPrefabsHash ?? string.Empty).Append('\n');
            sb.Append("bootstrap=").Append(bootstrapHash ?? string.Empty).Append('\n');
            sb.Append("player=").Append(playerPrefabHash ?? string.Empty);
            return ComputeSha256Hex(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static void WriteBuildStamp(string stampPath, string fingerprint, DateTime builtUtc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(stampPath));
            string content = $"fingerprint={fingerprint}\nbuiltUtc={builtUtc.ToString("O", CultureInfo.InvariantCulture)}\n";
            File.WriteAllText(stampPath, content, Encoding.UTF8);
        }

        public static bool TryValidateBuildStamp(
            string stampPath,
            string expectedFingerprint,
            out DateTime builtUtc,
            out string mismatchReason)
        {
            builtUtc = default;
            mismatchReason = string.Empty;

            if (!File.Exists(stampPath))
            {
                mismatchReason = "빌드 지문 파일이 없는 이전 개발 빌드입니다";
                return false;
            }

            string storedFingerprint = null;
            foreach (string line in File.ReadAllLines(stampPath, Encoding.UTF8))
            {
                if (line.StartsWith("fingerprint=", StringComparison.Ordinal))
                    storedFingerprint = line.Substring("fingerprint=".Length).Trim();
                else if (line.StartsWith("builtUtc=", StringComparison.Ordinal))
                    DateTime.TryParse(line.Substring("builtUtc=".Length).Trim(), CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out builtUtc);
            }

            if (string.IsNullOrEmpty(storedFingerprint)
                || !string.Equals(storedFingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                mismatchReason = "빌드 씬 목록·네트워크 프리팹·Player 프리팹·Bootstrap 설정 중 변경된 항목이 있습니다";
                return false;
            }

            return true;
        }

        /// <summary>봇 로그 텍스트에서 접속 거절·오류 원인을 한눈에 볼 수 있게 핵심 줄만 뽑는다.</summary>
        public static string ExtractFailureSummary(IEnumerable<string> lines)
        {
            if (lines == null)
                return string.Empty;

            var relevant = new List<string>(6);
            foreach (string raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                string line = raw.Trim();
                if (line.StartsWith("[ConnectionManager]", StringComparison.Ordinal)
                    || line.StartsWith("[GhAuto]", StringComparison.Ordinal)
                    || line.Contains("disconnected by server", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("Exception:", StringComparison.Ordinal)
                    || line.Contains("[Netcode] [Disconnect", StringComparison.Ordinal))
                {
                    if (relevant.Count >= 6)
                        relevant.RemoveAt(0);
                    relevant.Add("  " + line);
                }
            }

            return string.Join("\n", relevant);
        }

        private static string ExtractFailureSummaryFromFile(string logPath)
        {
            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
                return string.Empty;

            try
            {
                using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var lines = new List<string>();
                while (!reader.EndOfStream)
                    lines.Add(reader.ReadLine());
                return ExtractFailureSummary(lines);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ComputeProjectFingerprint()
        {
            string projectRoot = ProjectRoot;
            return BuildFingerprintString(
                Application.unityVersion,
                SteamLobbyManager.NetProtocolVersion,
                GetEnabledBuildScenes(),
                ComputeFileSha256Hex(Path.Combine(projectRoot, NetworkPrefabsAssetPath)),
                ComputeFileSha256Hex(Path.Combine(projectRoot, BootstrapScenePath)),
                ComputeFileSha256Hex(Path.Combine(projectRoot, PlayerPrefabPath)));
        }

        private static bool HasNewerProjectAssets(DateTime builtUtc, out string newestRelativePath)
        {
            newestRelativePath = string.Empty;
            if (builtUtc == default)
                return false;

            string projectRoot = ProjectRoot;
            DateTime latest = builtUtc;
            foreach (string folder in new[] { "Assets/Scripts", "Assets/Scenes", "Assets/Prefabs" })
            {
                string full = Path.Combine(projectRoot, folder);
                if (!Directory.Exists(full))
                    continue;

                foreach (string file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;

                    DateTime modified = File.GetLastWriteTimeUtc(file);
                    if (modified > latest)
                    {
                        latest = modified;
                        newestRelativePath = Path.GetRelativePath(projectRoot, file);
                    }
                }
            }

            return !string.IsNullOrEmpty(newestRelativePath);
        }

        private static string[] GetEnabledBuildScenes() => EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();

        private static string ComputeFileSha256Hex(string path)
        {
            if (!File.Exists(path))
                return "missing";
            return ComputeSha256Hex(File.ReadAllBytes(path));
        }

        private static string ComputeSha256Hex(byte[] data)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(data);
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static void HandlePlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
                StopBots();
        }

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static string ExecutablePath => Path.GetFullPath(Path.Combine(
            ProjectRoot, "Build", "LocalBots", ExecutableName));

        private static string BuildStampPath => Path.Combine(Path.GetDirectoryName(ExecutablePath), BuildStampFileName);
    }
}
