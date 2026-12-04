using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LastTide.EditorTools
{
    /// <summary>
    /// One-time project configuration so a fresh clone opens ready to play and build: creates the (empty) main
    /// scene, adds it to Build Settings, and applies the iOS player settings. Runs once on editor load.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        public const string BundleId = "com.rushingtech.lasttide";
        public const string ProductName = "Last Tide";
        /// <summary>CFBundleShortVersionString; must match the App Store Connect version.</summary>
        public const string AppVersion = "1.0.2";
        const string DoneKey = "LastTide.ProjectSetup.v1";

        static ProjectSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode) return;
                if (File.Exists(ScenePath) && EditorPrefs.GetBool(DoneKey + Application.dataPath, false)) return;
                Run();
                EditorPrefs.SetBool(DoneKey + Application.dataPath, true);
            };
        }

        [MenuItem("LastTide/Set Up Project")]
        public static void Run()
        {
            EnsureScene();
            ApplyPlayerSettings();
#if LASTTIDE_URP
            UrpSetup.Run();
#endif
            AppIcon.Generate();
            IncludeShaders();
            AssetDatabase.SaveAssets();
            Debug.Log("[LastTide] Project set up. Open " + ScenePath + " and press Play.");
        }

        /// <summary>Shaders the code finds by name at runtime (Shader.Find) but no asset references. A build only
        /// carries referenced shaders, so without this Shader.Find returns null on device (the map's parchment).</summary>
        public static readonly string[] RuntimeShaders = { "Universal Render Pipeline/Unlit" };

        /// <summary>Adds <see cref="RuntimeShaders"/> to Graphics settings → Always Included Shaders.</summary>
        public static void IncludeShaders()
        {
            var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            bool changed = false;
            foreach (var name in RuntimeShaders)
            {
                var sh = Shader.Find(name);
                if (sh == null) { Debug.LogError("[LastTide] Shader not found: " + name); continue; }
                bool has = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
                if (has) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
                changed = true;
            }
            if (changed) { so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
        }

        public static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.Refresh();
            }
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath))
            {
                scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "Rushing Technologies";
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);
            PlayerSettings.bundleVersion = AppVersion;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.appleEnableAutomaticSigning = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Low);
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.05f, 0.3f, 0.38f);
            // iOS launch screen: the key art, so launch flows into the in-game title splash.
            var launch = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/UI/LoadingArt.jpg");
            if (launch != null)
            {
                PlayerSettings.iOS.SetiPhoneLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundRelative);
                PlayerSettings.iOS.SetiPadLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundRelative);
                PlayerSettings.iOS.SetLaunchScreenImage(launch, iOSLaunchScreenImageType.iPhoneLandscapeImage);
                PlayerSettings.iOS.SetLaunchScreenImage(launch, iOSLaunchScreenImageType.iPadImage);
            }
            ApplyAndroidSettings();
        }

        /// <summary>Google Play: the same package name as the iOS bundle id (it can never change once uploaded), 64-bit
        /// IL2CPP (Play rejects Mono and 32-bit-only builds), the API level Play requires for new apps and updates.</summary>
        public const int AndroidTargetApi = 36, AndroidMinApi = 24;

        public static void ApplyAndroidSettings()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)AndroidMinApi;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)AndroidTargetApi;
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = false; // the HUD's SafeArea keeps clear of cutouts either way
            PlayerSettings.Android.minAspectRatio = 1f;
            PlayerSettings.Android.resizeableActivity = true;     // tablets, foldables, Android 16's large-screen rules
            PlayerSettings.Android.defaultWindowWidth = 1920; PlayerSettings.Android.defaultWindowHeight = 1080;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity; // AdMob and RevenueCat expect the classic activity
            // Play allows 200 MB for the base module; the game's data goes into an install-time asset pack instead
            // (Play Asset Delivery: downloaded with the app, nothing changes for the player).
            PlayerSettings.Android.splitApplicationBinary = true;
            // Assets/Plugins/Android/AndroidManifest.xml: Unity's Activity template plus POST_NOTIFICATIONS (Reminders.cs).
            var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var custom = so.FindProperty("useCustomMainManifest");
            if (custom != null && !custom.boolValue) { custom.boolValue = true; so.ApplyModifiedProperties(); }
            RegisterNotificationIcon();
        }

        /// <summary>The white palm-island silhouette Android shows in the status bar for reminders (Reminders.cs:
        /// "icon_0"; drawn by Tools/art/notification_icon.py).</summary>
        public const string NotificationIcon = "Assets/Art/notification_small.png";

        static void RegisterNotificationIcon()
        {
            var imp = AssetImporter.GetAtPath(NotificationIcon) as TextureImporter;
            if (imp == null) return;
            if (!imp.isReadable || imp.textureCompression != TextureImporterCompression.Uncompressed || imp.mipmapEnabled)
            {
                imp.textureType = TextureImporterType.Default;
                imp.isReadable = true; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(NotificationIcon);
            Unity.Notifications.NotificationSettings.AndroidSettings.RemoveDrawableResource("icon_0");
            Unity.Notifications.NotificationSettings.AndroidSettings.AddDrawableResource("icon_0", tex, Unity.Notifications.NotificationIconType.Small);
        }
    }

    /// <summary>
    /// The app icon, Assets/Art/AppIcon.png: Red Jack's black-sailed ship at sunset, a square crop of the ending still
    /// (art-src/media/ending.png, made by Tools/art/ai_media.py). If the file is missing it paints a plain placeholder.
    /// </summary>
    public static class AppIcon
    {
        public const string Path_ = "Assets/Art/AppIcon.png";

        public static void Generate()
        {
            if (!File.Exists(Path_))
            {
                const int n = 1024;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = x / (float)n, v = y / (float)n;
                        Color c = Color.Lerp(new Color(1f, 0.55f, 0.3f), new Color(0.35f, 0.25f, 0.5f), v);
                        if (Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.42f)) < 0.17f) c = new Color(1f, 0.85f, 0.45f);
                        if (v < 0.42f) c = Color.Lerp(new Color(0.03f, 0.25f, 0.38f), new Color(0.15f, 0.55f, 0.6f), v / 0.42f);
                        if (v < 0.3f && Mathf.Abs(u - 0.5f) < 0.42f - v * 0.6f && v > 0.18f) c = new Color(0.93f, 0.8f, 0.55f);
                        bool mast = Mathf.Abs(u - (0.62f - (v - 0.25f) * 0.25f)) < 0.018f && v > 0.25f && v < 0.75f;
                        bool yard = Mathf.Abs(v - 0.62f) < 0.012f && u > 0.48f && u < 0.72f;
                        if (mast || yard) c = new Color(0.15f, 0.1f, 0.08f);
                        px[y * n + x] = c;
                    }
                tex.SetPixels32(px);
                Directory.CreateDirectory(Path.GetDirectoryName(Path_));
                File.WriteAllBytes(Path_, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(Path_);
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Path_);
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            if (icon != null) AndroidIcons(icon);
        }

        /// <summary>Android 8+ launchers mask "adaptive" icons into their own shape (a plain icon is shrunk onto a white
        /// disc): the ship art is the background layer (the centre two thirds show, still the black-sailed ship), over it
        /// the transparent Assets/Art/AppIconForeground.png. Round (Android 7.1) and legacy icons use the art as it is.
        /// Kinds are found by name so the Editor assembly needs no reference to the Android module.</summary>
        static void AndroidIcons(Texture2D art)
        {
            var target = NamedBuildTarget.Android;
            var fg = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AppIconForeground.png");
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(target))
            {
                string name = kind.ToString(); // e.g. "Adaptive (API 26)", "Round (API 25)", "Legacy"
                bool adaptive = name.Contains("Adaptive");
                if (!adaptive && !name.Contains("Round") && !name.Contains("Legacy")) continue;
                var icons = PlayerSettings.GetPlatformIcons(target, kind);
                foreach (var ic in icons)
                {
                    ic.SetTexture(art, 0);
                    if (adaptive && fg != null) ic.SetTexture(fg, 1);
                }
                PlayerSettings.SetPlatformIcons(target, kind, icons);
                Debug.Log("[LastTide] Android icons: " + name + " x" + icons.Length);
            }
        }
    }
}
