# Google Play (Android)

The same game as on iPhone, package **`com.rushingtech.lasttide`** (equal to the iOS bundle id; a Play package name
can never change once uploaded).

## Build

- `ProjectSetup.ApplyAndroidSettings` (run by every build and by LastTide > Set Up Project): IL2CPP, ARM64 only,
  min API 24, target API 36, Application Entry = Activity (AdMob and RevenueCat expect the classic activity), the custom
  main manifest `Assets/Plugins/Android/AndroidManifest.xml` (Unity's Activity template + `POST_NOTIFICATIONS`; Last
  Tide has no deep-link scheme), and the notification small icon `Assets/Art/notification_small.png` registered as
  `icon_0` (drawn by `Tools/art/notification_icon.py`: a white palm on an island over a wave).
- `Tools/android-build.sh` builds the signed App Bundle `android/lasttide.aab` (gitignored) in the running Editor
  through `BuildScript.BuildAndroid(keyProperties, versionCode)`. Use a second worktree so the main Editor stays on iOS:
  `git worktree add ../castaway-android && unity open ../castaway-android --until-ready && ../castaway-android/Tools/android-build.sh`.
- Upload key: `~/.android-keys/lasttide-upload.properties` (`keystore=`, `alias=`, `password=`) and its `.jks`, outside
  the repo. The build reads them, and clears the passwords and the key path from ProjectSettings afterwards. Play App
  Signing re-signs with Google's app signing key. The version code is the commit count (`ANDROID_VERSION_CODE`
  overrides); the version name is `ProjectSetup.AppVersion` (`APP_VERSION` overrides).
- The first Android build runs the External Dependency Manager's Android resolver (AdMob, RevenueCat); it may write
  files under `Assets/Plugins/Android/` (Gradle templates or AARs). Look at what it wrote before committing it.

## What differs from iPhone

| | iPhone | Android |
|---|---|---|
| Purchases | RevenueCat, `appl_` key | RevenueCat, `goog_AOOeCDobDdAhqWkLFcHXTfeSIop` (`RevenueCatStore.GoogleKey`) |
| Rewarded adverts | AdMob unit `…/4749389986` | AdMob app `ca-app-pub-2509790196257770~9631172221`, unit `ca-app-pub-2509790196257770/2008492212`; debug builds use Google's test unit `ca-app-pub-3940256099942544/5224354917`. Play testing tracks run release builds: add testers' hashed device ids to `Ads.TestDevices` |
| Reminders | iOS local notifications | channel `reminders` ("Island reminders"), Android 13+ asks on the first voyage, small icon `icon_0` |
| Rating | Apple's rating sheet | the Play page: `market://details?id=com.rushingtech.lasttide`, else `https://play.google.com/store/apps/details?id=com.rushingtech.lasttide` |
| Sign in with Apple, iCloud save | yes | not shown (purchases stay with the Google account; Restore brings them back) |
| Back button | – | closes the top question, card, panel, build mode, island card, then the map (`Hud.Back`) |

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

- Ads: yes (rewarded only, never shown unasked). The Google Mobile Ads SDK adds the `AD_ID` permission and reads the
  advertising ID even for non-personalised requests: answer the Advertising ID declaration with "Advertising or
  marketing". (To match the iPhone policy line "we don't collect your advertising identifier" instead, remove it in
  the manifest: `<uses-permission android:name="com.google.android.gms.permission.AD_ID" tools:node="remove" />`;
  that is a product decision, not made here.)
- Data safety: purchase history and app user ID (RevenueCat; app functionality); the anonymous play statistics
  (device ID hashed on the device, app interactions, performance; analytics; not linked to the player) to our own
  Cloudflare Worker; AdMob (device or other IDs, approximate location from IP; advertising, fraud prevention);
  all encrypted in transit; deletion: Settings > Delete account (on the device) and the support page.
- Content rating: in-app purchases, and paid random items (the Season premium track's gold chests: say yes to loot
  boxes, as on the App Store).
- Privacy policy URL: `https://mrnickrushing.github.io/castaway/privacy.html` (gh-pages branch).

## Privacy policy (gh-pages `privacy.html`): wording for Android, not yet published

- Your saved game: "... saved on your device and, on iPhone and iPad when you're signed in to iCloud, in your own
  iCloud storage ... On Android the save stays on your device (and in Android's own device backup, if you use it)."
- Sign in with Apple: add "(iPhone and iPad only)".
- Purchases: "In-app purchases are processed by Apple through the App Store on iPhone and iPad, and by Google
  through Google Play on Android. ... (on Android, purchases are also tied to the Google account that made them)".
- Reminders: "On Android 13 and later the game asks before sending reminders."
- Optional adverts: on Android Google also receives the device's advertising ID (unless `AD_ID` is removed, above),
  and the "What we don't do" line about the advertising identifier must then name iPhone only.
- Deleting your data: "On Android, Delete account erases the saved game on the device; purchases stay with your
  Google account."
