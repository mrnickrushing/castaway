#if UNITY_IOS
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
using System.IO;

namespace LastTide.EditorTools
{
    /// <summary>
    /// The app's capabilities in the exported Xcode project: Sign in with Apple, iCloud key-value storage (the
    /// save) and Game Center (Lookout.cs), in LastTide.entitlements with the team and bundle written out (the TestFlight job stamps them onto an
    /// unsigned archive with an ad-hoc signature, which doesn't expand $(TeamIdentifierPrefix)). The bundle id has
    /// both capabilities enabled on App Store Connect (Tools/appstore/capabilities.py), so the App Store profile made
    /// at export carries them. Reminders are local notifications and need no capability.
    /// </summary>
    public sealed class IosCapabilities : IPreprocessBuildWithReport
    {
        public const string Entitlements = "LastTide.entitlements";
        public int callbackOrder { get { return 0; } }

        /// <summary>The game asks for notification permission on the first voyage, not at launch.</summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS) return;
            Unity.Notifications.NotificationSettings.iOSSettings.RequestAuthorizationOnAppLaunch = false;
            Unity.Notifications.NotificationSettings.iOSSettings.AddRemoteNotificationCapability = false;
        }

        [PostProcessBuild(100)]
        public static void OnPostProcessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string team = PlayerSettings.iOS.appleDeveloperTeamID;
            string bundle = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);

            var ent = new PlistDocument();
            ent.root.CreateArray("com.apple.developer.applesignin").AddString("Default");
            ent.root.SetString("com.apple.developer.ubiquity-kvstore-identifier", team + "." + bundle);
            ent.root.SetBoolean("com.apple.developer.game-center", true);       // Lookout.cs: boards and feats
            ent.root.CreateArray("com.apple.security.application-groups").AddString(AppGroup);     // the widget reads what the game leaves
            ent.WriteToFile(Path.Combine(path, Entitlements));

            var projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            string main = proj.GetUnityMainTargetGuid();
            proj.AddFile(Entitlements, Entitlements);
            proj.SetBuildProperty(main, "CODE_SIGN_ENTITLEMENTS", Entitlements);
            // Sign in with Apple's native half lives in UnityFramework.
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "AuthenticationServices.framework", true);
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "GameKit.framework", false);
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "WidgetKit.framework", true);   // LastTideShorewatch.swift
            AddWidget(proj, main, path, team, bundle);
            proj.WriteToFile(projPath);
        }

        public const string AppGroup = "group.com.rushingtech.lasttide";
        const string Widget = "TidesWidget";

        /// <summary>The home-screen widget (Editor/TidesWidget~/TidesWidget.swift): its own target, embedded in the app,
        /// sharing the app group. Its version numbers must match the app's or the store refuses the upload.</summary>
        static void AddWidget(PBXProject proj, string main, string path, string team, string bundle)
        {
            string dir = Path.Combine(path, Widget);
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(UnityEngine.Application.dataPath, "Editor/TidesWidget~/TidesWidget.swift"), Path.Combine(dir, "TidesWidget.swift"), true);

            var info = new PlistDocument();
            info.root.SetString("CFBundleDevelopmentRegion", "en");
            info.root.SetString("CFBundleDisplayName", "Last Tide");
            info.root.SetString("CFBundleExecutable", "$(EXECUTABLE_NAME)");
            info.root.SetString("CFBundleIdentifier", "$(PRODUCT_BUNDLE_IDENTIFIER)");
            info.root.SetString("CFBundleInfoDictionaryVersion", "6.0");
            info.root.SetString("CFBundleName", "$(PRODUCT_NAME)");
            info.root.SetString("CFBundlePackageType", "XPC!");
            info.root.SetString("CFBundleShortVersionString", PlayerSettings.bundleVersion);
            info.root.SetString("CFBundleVersion", PlayerSettings.iOS.buildNumber);
            info.root.CreateDict("NSExtension").SetString("NSExtensionPointIdentifier", "com.apple.widgetkit-extension");
            info.WriteToFile(Path.Combine(dir, "Info.plist"));

            var ent = new PlistDocument();
            ent.root.CreateArray("com.apple.security.application-groups").AddString(AppGroup);
            ent.WriteToFile(Path.Combine(dir, Widget + ".entitlements"));

            string ext = proj.AddAppExtension(main, Widget, bundle + ".tides", Widget + "/Info.plist");
            proj.AddFileToBuild(ext, proj.AddFile(Widget + "/TidesWidget.swift", Widget + "/TidesWidget.swift"));
            proj.AddFile(Widget + "/" + Widget + ".entitlements", Widget + "/" + Widget + ".entitlements");
            proj.SetBuildProperty(ext, "CODE_SIGN_ENTITLEMENTS", Widget + "/" + Widget + ".entitlements");

            // Apple's required-reason list: both sides touch the app group's defaults (reason 1C8F.1).
            const string Defaults = "NSPrivacyAccessedAPICategoryUserDefaults", Shared = "1C8F.1";
            var privacy = new PlistDocument();
            privacy.root.SetBoolean("NSPrivacyTracking", false);
            privacy.root.CreateArray("NSPrivacyTrackingDomains");
            privacy.root.CreateArray("NSPrivacyCollectedDataTypes");
            var use = privacy.root.CreateArray("NSPrivacyAccessedAPITypes").AddDict();
            use.SetString("NSPrivacyAccessedAPIType", Defaults);
            use.CreateArray("NSPrivacyAccessedAPITypeReasons").AddString(Shared);
            privacy.WriteToFile(Path.Combine(dir, "PrivacyInfo.xcprivacy"));
            proj.AddFileToBuild(ext, proj.AddFile(Widget + "/PrivacyInfo.xcprivacy", Widget + "/PrivacyInfo.xcprivacy"));

            string frameworkPrivacy = Path.Combine(path, "UnityFramework/PrivacyInfo.xcprivacy");
            if (File.Exists(frameworkPrivacy))
            {
                var fp = new PlistDocument();
                fp.ReadFromFile(frameworkPrivacy);
                var types = fp.root["NSPrivacyAccessedAPITypes"] != null ? fp.root["NSPrivacyAccessedAPITypes"].AsArray() : fp.root.CreateArray("NSPrivacyAccessedAPITypes");
                PlistElementArray reasons = null;
                foreach (var t in types.values)
                    if (t.AsDict()["NSPrivacyAccessedAPIType"].AsString() == Defaults) reasons = t.AsDict()["NSPrivacyAccessedAPITypeReasons"].AsArray();
                if (reasons == null) { var d = types.AddDict(); d.SetString("NSPrivacyAccessedAPIType", Defaults); reasons = d.CreateArray("NSPrivacyAccessedAPITypeReasons"); }
                bool has = false;
                foreach (var r in reasons.values) has |= r.AsString() == Shared;
                if (!has) reasons.AddString(Shared);
                fp.WriteToFile(frameworkPrivacy);
            }
            proj.SetBuildProperty(ext, "DEVELOPMENT_TEAM", team);
            proj.SetBuildProperty(ext, "CODE_SIGN_STYLE", "Automatic");
            proj.SetBuildProperty(ext, "SWIFT_VERSION", "5.0");
            proj.SetBuildProperty(ext, "IPHONEOS_DEPLOYMENT_TARGET", "15.0");
            proj.SetBuildProperty(ext, "TARGETED_DEVICE_FAMILY", "1,2");
            proj.SetBuildProperty(ext, "GENERATE_INFOPLIST_FILE", "NO");
            proj.SetBuildProperty(ext, "LD_RUNPATH_SEARCH_PATHS", "$(inherited) @executable_path/Frameworks @executable_path/../../Frameworks");
        }
    }
}
#endif
