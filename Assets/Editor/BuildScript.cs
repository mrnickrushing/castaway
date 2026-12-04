using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LastTide.EditorTools
{
    /// <summary>
    /// Command-line build entry points (used by Codemagic):
    ///   Unity -batchmode -quit -projectPath . -executeMethod LastTide.EditorTools.BuildScript.BuildIos
    /// Produces an Xcode project in ./ios which is then signed and archived on the Mac build machine.
    /// BuildAndroid writes the signed Google Play App Bundle android/lasttide.aab (Tools/android-build.sh).
    /// You can also run it from the editor menu on Windows (needs the iOS Build Support module).
    /// </summary>
    public static class BuildScript
    {
        public const string IosOutput = "ios", AndroidOutput = "android/lasttide.aab";

        [MenuItem("LastTide/Build iOS Xcode Project")]
        public static void BuildIos()
        {
            ProjectSetup.EnsureScene();
            ProjectSetup.ApplyPlayerSettings();
            // The time scale is a project setting the play bot changes; a build must ship at real time.
            Time.timeScale = 1f;
#if LASTTIDE_URP
            UrpSetup.Run();
#endif
            AppIcon.Generate();
            ProjectSetup.IncludeShaders();

            var buildNumber = Environment.GetEnvironmentVariable("BUILD_NUMBER");
            if (!string.IsNullOrEmpty(buildNumber)) PlayerSettings.iOS.buildNumber = buildNumber;
            var version = Environment.GetEnvironmentVariable("APP_VERSION");
            if (!string.IsNullOrEmpty(version)) PlayerSettings.bundleVersion = version;
            // On CI, Codemagic applies the fetched App Store profile (xcode-project use-profiles);
            // the project only needs the team.
            var team = Environment.GetEnvironmentVariable("APPLE_TEAM_ID");
            if (!string.IsNullOrEmpty(team)) PlayerSettings.iOS.appleDeveloperTeamID = team;

            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = IosOutput,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[LastTide] iOS build " + report.summary.result + " in " + report.summary.totalTime + ", " + report.summary.totalErrors + " errors");
            // A post-process failure (e.g. a platform module installed while the Editor was open) can still
            // report Succeeded, so errors count as a failure too.
            bool ok = report.summary.result == BuildResult.Succeeded && report.summary.totalErrors == 0;
            if (!ok) Debug.LogError("[LastTide] iOS build failed");
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Google Play: a signed App Bundle in android/lasttide.aab (Tools/android-build.sh). The upload key never
        /// lives in the repo: it comes from a properties file outside it (keystore=, alias=, password=; the script
        /// passes ~/.android-keys/lasttide-upload.properties) or from the environment (ANDROID_KEYSTORE,
        /// ANDROID_KEYSTORE_PASSWORD, ANDROID_KEY_ALIAS). Play re-signs with the app signing key it keeps (Play App
        /// Signing). The version code must grow with every upload (ANDROID_VERSION_CODE or the argument).
        /// </summary>
        public static void BuildAndroid(string keyProperties, int versionCode)
        {
            var props = System.IO.File.ReadAllLines(keyProperties).Where(l => l.Contains("="))
                .ToDictionary(l => l.Substring(0, l.IndexOf('=')).Trim(), l => l.Substring(l.IndexOf('=') + 1).Trim());
            Environment.SetEnvironmentVariable("ANDROID_KEYSTORE", props["keystore"]);
            Environment.SetEnvironmentVariable("ANDROID_KEYSTORE_PASSWORD", props["password"]);
            Environment.SetEnvironmentVariable("ANDROID_KEY_ALIAS", props.ContainsKey("alias") ? props["alias"] : "upload");
            Environment.SetEnvironmentVariable("ANDROID_VERSION_CODE", versionCode.ToString());
            try { BuildAndroid(); }
            finally { Environment.SetEnvironmentVariable("ANDROID_KEYSTORE_PASSWORD", null); }
        }

        [MenuItem("LastTide/Build Android App Bundle")]
        public static void BuildAndroid()
        {
            ProjectSetup.EnsureScene();
            ProjectSetup.ApplyPlayerSettings();
            Time.timeScale = 1f; // the play bot changes it; a build ships at real time
#if LASTTIDE_URP
            UrpSetup.Run();
#endif
            AppIcon.Generate();
            ProjectSetup.IncludeShaders();

            var code = Environment.GetEnvironmentVariable("ANDROID_VERSION_CODE");
            int vc;
            if (!string.IsNullOrEmpty(code) && int.TryParse(code, out vc)) PlayerSettings.Android.bundleVersionCode = vc;
            var version = Environment.GetEnvironmentVariable("APP_VERSION");
            if (!string.IsNullOrEmpty(version)) PlayerSettings.bundleVersion = version;

            var keystore = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE");
            var pass = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASSWORD");
            bool signed = !string.IsNullOrEmpty(keystore) && System.IO.File.Exists(keystore) && !string.IsNullOrEmpty(pass);
            PlayerSettings.Android.useCustomKeystore = signed;
            if (signed)
            {
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = pass;
                PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS") ?? "upload";
                PlayerSettings.Android.keyaliasPass = pass;
            }
            else Debug.LogWarning("[LastTide] Android build is signed with the debug key: Google Play will refuse it");

            EditorUserBuildSettings.buildAppBundle = true;
#pragma warning disable 618 // deprecated for UnityEditor.Android.UserBuildSettings.DebugSymbols, which needs the Android module's assembly
            EditorUserBuildSettings.androidCreateSymbols = AndroidCreateSymbols.Public; // symbols.zip for Play's crash reports
#pragma warning restore 618
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AndroidOutput));
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = AndroidOutput,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
            BuildReport report;
            try { report = BuildPipeline.BuildPlayer(options); }
            finally
            {
                // The passwords and the key's path stay out of ProjectSettings.asset (Unity keeps the last ones it was given).
                PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasPass = "";
                PlayerSettings.Android.keystoreName = PlayerSettings.Android.keyaliasName = "";
                PlayerSettings.Android.useCustomKeystore = false;
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[LastTide] Android build " + report.summary.result + " in " + report.summary.totalTime + ", " + report.summary.totalErrors + " errors, versionCode " + PlayerSettings.Android.bundleVersionCode);
            bool ok = report.summary.result == BuildResult.Succeeded && report.summary.totalErrors == 0;
            if (!ok) Debug.LogError("[LastTide] Android build failed");
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }
    }
}
