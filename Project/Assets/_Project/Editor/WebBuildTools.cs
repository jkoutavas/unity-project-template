// WebGL build menu items and batchmode entry point, outputting into Project/WebBuild.
//
// Build and Run starts Unity's local web server and opens the browser.
// Build Only writes the same folder without launching it, ready to serve with
// WebBuildServer or upload to static hosting. Both use the Template WebGL page,
// Gzip compression, Decompression Fallback, and hashed filenames.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace com.heynow.project.Editor {
    public static class WebBuildTools {
        const string MenuRoot = "Tools/WebGL/";
        const string PendingActionKey = "Template.WebBuild.PendingAction";
        const string OutputFolderName = "WebBuild";
        const string TemplateFolderName = "Template";
        const string TemplateName = "PROJECT:" + TemplateFolderName;

        static bool buildInProgress;

        [MenuItem(MenuRoot + "Build and Run (Localhost)", false, 140)]
        public static void BuildAndRun() {
            BeginBuild(true);
        }

        [MenuItem(MenuRoot + "Build Only", false, 141)]
        public static void BuildOnly() {
            BeginBuild(false);
        }

        [MenuItem(MenuRoot + "Open Build Folder", false, 160)]
        public static void OpenBuildFolder() {
            var outputPath = OutputPath();
            if (Directory.Exists(outputPath)) {
                EditorUtility.RevealInFinder(outputPath);
            }
        }

        [MenuItem(MenuRoot + "Open Build Folder", true)]
        public static bool OpenBuildFolderValidate() {
            return Directory.Exists(OutputPath());
        }

        /// <summary>
        /// Batchmode entry point:
        ///   Unity -batchmode -nographics -projectPath Project -buildTarget WebGL \
        ///         -executeMethod com.heynow.project.Editor.WebBuildTools.BuildWebGLBatch
        /// Exits 0 on success, 1 on failure.
        /// </summary>
        public static void BuildWebGLBatch() {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) {
                Debug.LogError("WebGL batch build requires -buildTarget WebGL (active target is "
                    + EditorUserBuildSettings.activeBuildTarget + ").");
                EditorApplication.Exit(1);
                return;
            }
            bool ok = PerformBuild(autoRun: false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        [InitializeOnLoadMethod]
        static void ResumePendingBuildAfterDomainReload() {
            if (SessionState.GetInt(PendingActionKey, 0) == 0) {
                return;
            }
            EditorApplication.delayCall += ResumePendingBuildWhenReady;
        }

        static void ResumePendingBuildWhenReady() {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) {
                EditorApplication.delayCall += ResumePendingBuildWhenReady;
                return;
            }
            var pending = SessionState.GetInt(PendingActionKey, 0);
            SessionState.EraseInt(PendingActionKey);
            if (pending == 0) {
                return;
            }
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) {
                Fail("The build target did not switch to WebGL, so the build was cancelled. Install the Web Build Support module and try again.");
                return;
            }
            PerformBuild(pending == 2);
        }

        static void BeginBuild(bool autoRun) {
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL) {
                SessionState.EraseInt(PendingActionKey);
                PerformBuild(autoRun);
                return;
            }

            SessionState.SetInt(PendingActionKey, autoRun ? 2 : 1);
            Debug.Log("WebGL build: switching the active build target to WebGL. Unity will recompile scripts, then the build continues.");
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(NamedBuildTarget.WebGL, BuildTarget.WebGL)) {
                SessionState.EraseInt(PendingActionKey);
                Fail("Could not switch the active build target to WebGL. Install the Web Build Support module for this editor and try again.");
            }
        }

        static bool PerformBuild(bool autoRun) {
            if (buildInProgress) {
                Debug.Log("WebGL build is already running.");
                return false;
            }
            buildInProgress = true;
            try {
                var scenes = EnabledScenes();
                if (scenes.Length == 0) {
                    Fail("No enabled scenes in File > Build Profiles / Build Settings.");
                    return false;
                }

                var templateIndex = Path.Combine(Application.dataPath, "WebGLTemplates", TemplateFolderName, "index.html");
                if (!File.Exists(templateIndex)) {
                    Fail("The WebGL page template is missing:\n" + templateIndex);
                    return false;
                }

                AssetDatabase.Refresh();
                ApplyWebSettings("before build");

                var outputPath = OutputPath();
                Directory.CreateDirectory(outputPath);

                var options = new BuildPlayerOptions {
                    scenes = scenes,
                    locationPathName = outputPath,
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = autoRun ? BuildOptions.AutoRunPlayer : BuildOptions.None,
                };

                Debug.Log("WebGL build: " + (autoRun ? "Build and Run" : "Build Only") + " -> " + outputPath);
                var report = BuildPipeline.BuildPlayer(options);
                if (report == null || report.summary.result != BuildResult.Succeeded) {
                    var result = report == null
                        ? "no report"
                        : report.summary.result + ", " + report.summary.totalErrors + " errors";
                    Fail("WebGL build failed (" + result + "). See the Console.");
                    return false;
                }
                Debug.Log("WebGL build succeeded: " + outputPath + " ("
                    + (report.summary.totalSize / (1024 * 1024)) + " MB, "
                    + report.summary.totalTime + ")");
                return true;
            } catch (Exception ex) {
                Fail("WebGL build threw an exception: " + ex.Message);
                return false;
            } finally {
                buildInProgress = false;
            }
        }

        static string OutputPath() {
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, OutputFolderName);
        }

        static string[] EnabledScenes() {
            var scenes = EditorBuildSettings.scenes;
            if (scenes == null || scenes.Length == 0) {
                return Array.Empty<string>();
            }
            var paths = new List<string>(scenes.Length);
            for (var i = 0; i < scenes.Length; i++) {
                if (scenes[i].enabled && !string.IsNullOrEmpty(scenes[i].path)) {
                    paths.Add(scenes[i].path);
                }
            }
            return paths.ToArray();
        }

        static void Fail(string message) {
            Debug.LogError("WebGL build: " + message);
            if (!Application.isBatchMode) {
                EditorUtility.DisplayDialog("WebGL Build", message, "OK");
            }
        }

        // Template page + Gzip + Decompression Fallback + hashed filenames.
        // Safe to call repeatedly.
        internal static void ApplyWebSettings(string stage) {
            PlayerSettings.WebGL.template = TemplateName;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = true;

            var settingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settingsAssets != null && settingsAssets.Length > 0 && settingsAssets[0] != null) {
                var serialized = new SerializedObject(settingsAssets[0]);
                var template = serialized.FindProperty("webGLTemplate");
                var compression = serialized.FindProperty("webGLCompressionFormat");
                var fallback = serialized.FindProperty("webGLDecompressionFallback");
                var hashed = serialized.FindProperty("webGLNameFilesAsHashes");
                if (template != null) {
                    template.stringValue = TemplateName;
                }
                if (compression != null) {
                    compression.intValue = (int)WebGLCompressionFormat.Gzip;
                }
                if (fallback != null) {
                    fallback.boolValue = true;
                }
                if (hashed != null) {
                    hashed.boolValue = true;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();

            Debug.Log("WebGL build settings (" + stage + "): template=" + PlayerSettings.WebGL.template
                + ", compression=" + PlayerSettings.WebGL.compressionFormat
                + ", decompressionFallback=" + PlayerSettings.WebGL.decompressionFallback
                + ", nameFilesAsHashes=" + PlayerSettings.WebGL.nameFilesAsHashes);
            if (PlayerSettings.WebGL.template != TemplateName) {
                Debug.LogWarning("WebGL build: Unity did not accept template " + TemplateName
                    + " (read back " + PlayerSettings.WebGL.template + ").");
            }
        }
    }

    // Re-applies the WebGL settings at the start of every WebGL player build so
    // a stale in-memory PlayerSettings cannot overwrite them.
    class WebBuildSettingsGuard : IPreprocessBuildWithReport {
        public int callbackOrder => 1000;

        public void OnPreprocessBuild(BuildReport report) {
            if (report.summary.platform != BuildTarget.WebGL) {
                return;
            }
            WebBuildTools.ApplyWebSettings("build preprocess");
        }
    }
}
