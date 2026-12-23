using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Klaxon.Editor
{
    /// <summary>
    /// Cross-platform ship build pipeline for KLAXON:
    /// - Windows x64 (.exe) using Mono2x (cross-compiles cleanly from Intel Mac) -> Builds/Windows/KLAXON.exe + Builds/KLAXON_Win64.zip
    /// - macOS (.app) using IL2CPP + ManagedStrippingLevel.Minimal + Assets/_Project/link.xml -> Builds/macOS/KLAXON.app + Builds/KLAXON_macOS.zip (via ditto!)
    /// Copies steam_appid.txt (480) and README_PLAYTEST.txt cleanly into both packages.
    /// Restores original BuildTarget, ScriptingBackend, and ManagedStrippingLevel after building.
    /// </summary>
    public static class KlaxonBuildPipeline
    {
        public static readonly string[] ShipScenes =
        {
            "Assets/_Project/Scenes/TitleScreen.unity",
            "Assets/_Project/Scenes/StagingLobby.unity",
            "Assets/_Project/Scenes/Phase1_GreyboxTest.unity"
        };

        private const string SteamAppIdFile = "steam_appid.txt";
        private const string WinDir = "Builds/Windows";
        private const string WinExePath = "Builds/Windows/KLAXON.exe";
        private const string WinZipPath = "Builds/KLAXON_Win64.zip";
        private const string MacDir = "Builds/macOS";
        private const string MacAppPath = "Builds/macOS/KLAXON.app";
        private const string MacZipPath = "Builds/KLAXON_macOS.zip";

        [MenuItem("KLAXON/Build/Windows x64 (.exe) [Mono]")]
        public static bool BuildWindowsMono()
        {
            return ExecuteBuild(BuildTarget.StandaloneWindows64, ScriptingImplementation.Mono2x, WinDir, WinExePath, isMac: false);
        }

        [MenuItem("KLAXON/Build/macOS (.app) [IL2CPP]")]
        public static bool BuildMacOsIl2Cpp()
        {
            return ExecuteBuild(BuildTarget.StandaloneOSX, ScriptingImplementation.IL2CPP, MacDir, MacAppPath, isMac: true);
        }

        [MenuItem("KLAXON/Build/Build All (Win64 Mono + macOS IL2CPP)")]
        public static void BuildAll()
        {
            bool winOk = BuildWindowsMono();
            bool macOk = BuildMacOsIl2Cpp();
            Debug.Log($"[KLAXON Build] Build All finished: Win64={winOk}, macOS={macOk}");
            if (!winOk || !macOk)
            {
                throw new InvalidOperationException($"[KLAXON Build] One or more builds failed (Win64={winOk}, macOS={macOk}).");
            }
        }

        private static bool ExecuteBuild(
            BuildTarget target,
            ScriptingImplementation backend,
            string outDir,
            string outLocationPath,
            bool isMac)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            EnsureSteamAppIdAtRepoRoot(projectRoot);
            KlaxonNetPrefabBuilder.RegisterAllPrefabs();
            KlaxonNetPrefabBuilder.ReserializeScenesAndPrefabs(ShipScenes);

            // Remember original editor settings to restore cleanly in finally!
            BuildTarget origTarget = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup origGroup = BuildPipeline.GetBuildTargetGroup(origTarget);
            NamedBuildTarget nbt = NamedBuildTarget.Standalone;
            ScriptingImplementation origBackend = PlayerSettings.GetScriptingBackend(nbt);
            ManagedStrippingLevel origStripping = PlayerSettings.GetManagedStrippingLevel(nbt);

            try
            {
                if (origTarget != target)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, target);
                }

                PlayerSettings.productName = "KLAXON";
                PlayerSettings.SetScriptingBackend(nbt, backend);
                if (isMac)
                {
                    PlayerSettings.SetManagedStrippingLevel(nbt, ManagedStrippingLevel.Minimal);
                }

                string absOutDir = Path.Combine(projectRoot, outDir);
                if (Directory.Exists(absOutDir)) Directory.Delete(absOutDir, recursive: true);
                Directory.CreateDirectory(absOutDir);

                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(ShipScenes[0], true),
                    new EditorBuildSettingsScene(ShipScenes[1], true),
                    new EditorBuildSettingsScene(ShipScenes[2], true)
                };

                var opts = new BuildPlayerOptions
                {
                    scenes = ShipScenes,
                    locationPathName = Path.Combine(projectRoot, outLocationPath),
                    target = target,
                    options = BuildOptions.None
                };

                Debug.Log($"[KLAXON Build] Starting {target} ({backend}) -> {outLocationPath} ...");
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                bool artifactExists = isMac
                    ? Directory.Exists(Path.Combine(projectRoot, outLocationPath))
                    : File.Exists(Path.Combine(projectRoot, outLocationPath));
                bool ok = report.summary.result == BuildResult.Succeeded && report.summary.totalErrors == 0 && artifactExists;
                Debug.Log($"[KLAXON Build] {target} result={report.summary.result}, errors={report.summary.totalErrors}, artifactExists={artifactExists}, size={report.summary.totalSize / (1024f * 1024f):0.0} MB, time={report.summary.totalTime.TotalSeconds:0.0}s");
                if (!ok) return false;

                // Post-build packaging: steam_appid.txt (480) + README_PLAYTEST.txt
                CopySteamAppIdAndReadme(projectRoot, absOutDir, isMac);

                // Archive cleanly
                if (isMac)
                {
                    CreateMacZipWithDitto(Path.Combine(projectRoot, MacAppPath), Path.Combine(projectRoot, MacZipPath), Path.Combine(absOutDir, SteamAppIdFile), Path.Combine(absOutDir, "README_PLAYTEST.txt"));
                }
                else
                {
                    string absZip = Path.Combine(projectRoot, WinZipPath);
                    if (File.Exists(absZip)) File.Delete(absZip);
                    ZipFile.CreateFromDirectory(absOutDir, absZip, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: false);
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[KLAXON Build] Exception during {target}: {ex}");
                return false;
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(nbt, origBackend);
                PlayerSettings.SetManagedStrippingLevel(nbt, origStripping);
                if (EditorUserBuildSettings.activeBuildTarget != origTarget)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(origGroup, origTarget);
                }
            }
        }

        private static void EnsureSteamAppIdAtRepoRoot(string projectRoot)
        {
            string rootPath = Path.Combine(projectRoot, SteamAppIdFile);
            if (!File.Exists(rootPath))
            {
                File.WriteAllText(rootPath, "480\n");
            }
        }

        private static void CopySteamAppIdAndReadme(string projectRoot, string absOutDir, bool isMac)
        {
            string srcAppId = Path.Combine(projectRoot, SteamAppIdFile);
            File.Copy(srcAppId, Path.Combine(absOutDir, SteamAppIdFile), overwrite: true);

            if (isMac)
            {
                string macOsBinDir = Path.Combine(projectRoot, MacAppPath, "Contents", "MacOS");
                if (Directory.Exists(macOsBinDir))
                {
                    File.Copy(srcAppId, Path.Combine(macOsBinDir, SteamAppIdFile), overwrite: true);
                }
            }

            string readme =
@"KLAXON — PLAYTEST INSTRUCTIONS
==============================

1. STEAM P2P (WORLDWIDE — RECOMMENDED, ZERO PORT FORWARDING)
   - Make sure Steam is open & signed in on every player's PC/Mac (uses AppID 480 / Spacewar).
   - Host clicks: HOST STEAM -> enters Staging Lobby -> press F9 (or corner readout) to copy Lobby ID or send Steam Invite.
   - Friends accept Steam Invite (or paste Lobby ID -> click JOIN STEAM).
   - Customize gear in the mirror, buy supplies at the Quartermaster window, toss extra gear into the truck side crate,
     then hold [E] on the red Deploy switch beside the tailgate to roll into Sector 01!

2. DIRECT IP FALLBACK (LAN / TAILSCALE / ZEROTIER / PORT 7770 UDP)
   - Works even with Steam completely closed.
   - Host opens Title Screen -> DIRECT IP -> HOST IP (port 7770 UDP).
   - Friends enter Host IP (or Tailscale/ZeroTier IP) + port 7770 -> JOIN IP.

3. MACOS UNSIGNED APP GATEKEEPER BYPASS
   - First launch: Right-click KLAXON.app -> Open -> Open.
   - Or run in Terminal: xattr -cr KLAXON.app

Controls: WASD Move/Omni-Push | Mouse Look | Q/R Pivot Dolly | Shift Sprint/Handbrake | Ctrl Crouch | Space Jump | F Flashlight (buyable 45R, works on cart!)
          E Interact / Grab Handle | V Crew Micro-Ritual / Cart Bell | J Kalinka Russian Squat Jig (r=26m noise!)
          1-4/Scroll Inventory | LMB Use / Fire Nagant (RMB thumb-cock SA, R check cylinder, NO RELOADS!) | G Drop/Throw Junk Doorstop
          Alt (hold on dolly) Free-Look | Tab Skip Truck Intro | F7 Toggle Watchman (dev) | F9 Net Overlay
";
            File.WriteAllText(Path.Combine(absOutDir, "README_PLAYTEST.txt"), readme);
        }

        private static void CreateMacZipWithDitto(string absAppPath, string absZipPath, string appIdPath, string readmePath)
        {
            if (File.Exists(absZipPath)) File.Delete(absZipPath);
            string parentDir = Path.GetDirectoryName(absAppPath);
            string stageDir = Path.Combine(Path.GetDirectoryName(absZipPath), "_macOS_Stage");
            if (Directory.Exists(stageDir)) Directory.Delete(stageDir, recursive: true);
            Directory.CreateDirectory(stageDir);

            // Stage only shippable files (exclude IL2CPP BackUpThisFolder symbols!) while preserving +x via ditto.
            RunDitto($"\"{absAppPath}\" \"{Path.Combine(stageDir, Path.GetFileName(absAppPath))}\"");
            if (File.Exists(appIdPath)) File.Copy(appIdPath, Path.Combine(stageDir, Path.GetFileName(appIdPath)), true);
            if (File.Exists(readmePath)) File.Copy(readmePath, Path.Combine(stageDir, Path.GetFileName(readmePath)), true);
            RunDitto($"-c -k --sequesterRsrc --keepParent \"{stageDir}\" \"{absZipPath}\"");
            if (Directory.Exists(stageDir)) Directory.Delete(stageDir, recursive: true);
        }

        private static void RunDitto(string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/ditto",
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using Process proc = Process.Start(psi);
            string err = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            if (proc.ExitCode != 0)
            {
                Debug.LogWarning($"[KLAXON Build] ditto ({args}) exited {proc.ExitCode}: {err}");
            }
        }
    }
}
