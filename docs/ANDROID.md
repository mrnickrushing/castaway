# Google Play (Android)

The same game as on iPhone, package **`com.rushingtech.lasttide`** (equal to the iOS bundle id; a Play package name
can never change once uploaded).

## Build

- `ProjectSetup.ApplyAndroidSettings` (run by every build and by LastTide > Set Up Project): IL2CPP, ARM64 only,
  min API 24, target API 36, Application Entry = Activity (AdMob and RevenueCat expect the classic activity), the custom
  main manifest `Assets/Plugins/Android/AndroidManifest.xml` (Unity's Activity template + `POST_NOTIFICATIONS`; Last
  Tide has no deep-link scheme), and the notification small icon `Assets/Art/notification_small.png` registered as
  `icon_0` (drawn by `Tools/art/notification_icon.py`: a white palm on an island over a wave).
- `Tools/android-build.sh` builds the signed App Bundle `android/lasttide.aab` (gitignored) with Unity in **batch
  mode** through `BuildScript.BuildAndroid()` (no arguments: `-executeMethod` needs that). Batch mode because the
  dependency resolver AdMob runs before every Android build would otherwise stall an Editor on its "Android
  Auto-Resolution" dialog (auto-resolution and its prompts are off in `ExternalDependencyManagerResolverSettings.asset`;
  it still resolves on build). The script refuses while an Editor has the project open, so build from a second
  worktree and keep the main checkout on iOS:
  `git worktree add ../castaway-android feat/android`, copy `Library/` across to skip the full import
  (`rsync -a --exclude '*.lock' --exclude EditorInstance.json ../castaway/Library/ ../castaway-android/Library/`),
  then `../castaway-android/Tools/android-build.sh` (`UNITY_LOCK=<file>` waits for other batch Unity runs via `flock`).
  The log is `android/build.log`.
- Upload key: `~/.android-keys/lasttide-upload.properties` (`keystore=`, `alias=`, `password=`) and its `.jks`, outside
  the repo. The script passes them to Unity in environment variables; the build clears the passwords, key path and
  alias from ProjectSettings afterwards. Play App Signing re-signs with Google's app signing key. The version code is
  the commit count (`ANDROID_VERSION_CODE` overrides); the version name is `ProjectSetup.AppVersion` (`APP_VERSION`).
- The resolver's output is committed: `Assets/Plugins/Android/mainTemplate.gradle`, `gradleTemplate.properties`,
  `settingsTemplate.gradle` (play-services-ads, UMP, RevenueCat's purchases-hybrid-common, AndroidX) and
  `ProjectSettings/AndroidResolverDependencies.xml`.
- Launcher icon: adaptive (Android 8+) with the ship art as background (the centre two thirds show) under the
  transparent `Assets/Art/AppIconForeground.png`; round and legacy icons are the art itself (`AppIcon.AndroidIcons`).
- First build (2026-12-04, versionCode 197): 15 min, `lasttide.aab` 191 MB (arm64 only). Play allows 200 MB
  for the base module, so the game data ships as an install-time asset pack (`splitApplicationBinary`: base 37 MB
  compressed, `UnityDataAssetPack` 152 MB, downloaded with the app). Signed by the
  upload key (CN=Rushing Technologies). Manifest: min 24, target 36; permissions POST_NOTIFICATIONS, INTERNET,
  ACCESS_NETWORK_STATE, BILLING, WAKE_LOCK and FOREGROUND_SERVICE (both from AndroidX WorkManager in the AdMob SDK),
  the app's own DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION; no AD_ID or ACCESS_ADSERVICES_*.

## What differs from iPhone

| | iPhone | Android |
|---|---|---|
| Purchases | RevenueCat, `appl_` key | RevenueCat, `goog_AOOeCDobDdAhqWkLFcHXTfeSIop` (`RevenueCatStore.GoogleKey`) |
| Rewarded adverts | AdMob unit `…/4749389986` | AdMob app `ca-app-pub-2509790196257770~9631172221`, unit `ca-app-pub-2509790196257770/2008492212`; debug builds use Google's test unit `ca-app-pub-3940256099942544/5224354917`. Play testing tracks run release builds: add testers' hashed device ids to `Ads.TestDevices` |
| Reminders | iOS local notifications | channel `reminders` ("Island reminders"), Android 13+ asks on the first voyage, small icon `icon_0` |
| Rating | Apple's rating sheet | the Play page: `market://details?id=com.rushingtech.lasttide`, else `https://play.google.com/store/apps/details?id=com.rushingtech.lasttide` |
| Sign in with Apple | yes | not shown (purchases stay with the Google account; Restore brings them back) |
| Cloud save | iCloud key-value store | Google Play Games saved game (below) |
| Back button | – | closes the top question, card, panel, build mode, island card, then the map (`Hud.Back`) |

## Google Play Games: sign-in and cloud save

iCloud's job on iPhone is done by a **Play Games Services saved game** on Android: one snapshot named `save` in the
player's own Google account (Google Drive's hidden app folder; no server of ours).

- SDK: `com.google.android.gms:play-services-games-v2:22.1.0`, added by `Assets/Editor/PlayGamesDependencies.xml` (the
  resolver writes it into `mainTemplate.gradle`). No Unity plugin: `Assets/Plugins/Android/PlayCloud.java`
  (`com.rushingtech.playcloud.PlayCloud`) is a small bridge that answers through `UnitySendMessage`, driven by
  `Game/Platform/PlayCloud.cs`. The project id is the string `game_services_project_id` in
  `Assets/Plugins/Android/PlayGames.androidlib` (read by the SDK's `com.google.android.gms.games.APP_ID` meta-data).
- Play Games signs the player in by itself at launch (v2, no button needed); Settings shows the save's state, or a
  SIGN IN row when the player is signed out. `PlayCloud` keeps a small name/value box (`Core/CloudBox.cs`) in the
  snapshot, so `CloudSave` uses it exactly as it uses iCloud's key-value store.
- The snapshot is read over the network a moment **after** launch, so a reinstalled or new phone has already begun a
  new game when it arrives. That game is marked ``CloudSave.Fresh``: it never overwrites the cloud copy, the player is asked
  ("Continue from your saved island?"). Writes go out at most once a minute and when the game goes to the background;
  a write is refused if the snapshot changed since this device last read it (another device), and the player is asked.
- Delete account empties the snapshot.
- Console: Play Games Services project **984788872422** (Cloud project `rushingtech-lasttide-games`, the id is its project
  number), Saved Games on, one Android credential for `com.rushingtech.lasttide` with the **Play app-signing** SHA-1
  `9E:AC:1E:26:28:1B:B9:B2:2D:A9:03:99:5C:DB:8C:3A:54:AB:CB:FF` (so only builds installed from Google Play can sign in: a sideloaded bundle signed with the
  upload key would need a second credential). OAuth consent screen: External, in production since
  2026-12-05 (Branding: home page and privacy policy on `mrnickrushing.github.io`; no logo, so no verification).
- Still a draft: until the Play Games project is **published** (Play Games Services > Publishing) only testers of the
  internal and closed tracks can sign in; everyone else plays on with a device-only save. Its Properties page
  (description, category, icon, feature graphic) is filled in and it shows "Ready to publish": only the Publish click
  is left. Not yet tested on a device (2026-12-05).

## Play Console: in-app products to create

Monetize > Products > **In-app products** (one-time products), ids exactly as in `Catalog.Products`
(`Assets/Scripts/Core/Session.Store.cs`), then import them into the RevenueCat project **Last Tide** under a new
Play Store app (package above, with a Google service account so RevenueCat can validate purchases).

| Product id | Play type | Consumed? | Price (US) | Contents |
|---|---|---|---|---|
| `lasttide.doubloons.small` | In-app product | Consumable | $0.99 | 120 doubloons |
| `lasttide.doubloons.medium` | In-app product | Consumable | $4.99 | 650 doubloons |
| `lasttide.doubloons.large` | In-app product | Consumable | $9.99 | 1,400 doubloons |
| `lasttide.starter` | In-app product | Non-consumable | $1.99 | 300 doubloons, spear, food, water, bandages, rope, energy (once) |
| `lasttide.bigpack` | In-app product | Non-consumable | $2.99 | +10 backpack slots |
| `lasttide.ultra` | In-app product | Non-consumable | $4.99 | Survivor's Path Ultra track |
| `lasttide.season` | In-app product | Consumable | $4.99 | Season pass premium for the current four-week season |
| `lasttide.captain` | In-app product | Consumable | $19.99 | 3,500 doubloons, cutlass, harpoon, full energy |

Google Play has no consumable/non-consumable switch: the app (here RevenueCat) consumes a purchase or not. In
RevenueCat set the three non-consumables' type to Non-consumable, so they aren't consumed and Restore purchases
brings them back on a new phone. No subscriptions.

## Play Console: declarations

- Ads: yes (rewarded only, never shown unasked). The manifest removes the `AD_ID` permission the Google Mobile Ads
  SDK adds, so the game never reads the advertising ID (matching the policy line "we don't collect your advertising
  identifier"): answer the Advertising ID declaration with "No".
- Data safety: purchase history and app user ID (RevenueCat; app functionality); the Play Games player id and the
  saved game kept in the player's Google account (Play Games Services; app functionality); the anonymous play statistics
  (device ID hashed on the device, app interactions, performance; analytics; not linked to the player) to our own
  Cloudflare Worker; AdMob (device or other IDs, approximate location from IP; advertising, fraud prevention);
  all encrypted in transit; deletion: Settings > Delete account (on the device) and the support page.
- Content rating: in-app purchases, and paid random items (the Season premium track's gold chests: say yes to loot
  boxes, as on the App Store).
- Privacy policy URL: `https://mrnickrushing.github.io/castaway/privacy.html` (gh-pages branch).

## Privacy policy (gh-pages `privacy.html`): wording for Android (published 2026-12-05)

- Your saved game: "... saved on your device and, on iPhone and iPad when you're signed in to iCloud, in your own
  iCloud storage ... On Android, when you're signed in to Google Play Games, it is also kept as a saved game in your
  own Google account." (on the page since 2026-12-05)
- Sign in with Apple: add "(iPhone and iPad only)".
- Purchases: "In-app purchases are processed by Apple through the App Store on iPhone and iPad, and by Google
  through Google Play on Android. ... (on Android, purchases are also tied to the Google account that made them)".
- Reminders: "On Android 13 and later the game asks before sending reminders."
- Deleting your data: "On Android, Delete account erases the saved game on the device and in Google Play Games;
  purchases stay with your Google account."
