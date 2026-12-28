# In-app purchases

Products are defined in `Assets/Scripts/Core/Session.Store.cs` (`Catalog.Products`). Purchases go through
`Assets/Scripts/Game/Store/StoreService.cs`: RevenueCat on device, a test store (instant fake purchases) in the
Editor and development builds, nothing in a release build until RevenueCat is configured.

| Product id | Type | Price | Contents |
|---|---|---|---|
| lasttide.doubloons.small | Consumable | $0.99 | 120 doubloons |
| lasttide.doubloons.medium | Consumable | $4.99 | 650 doubloons |
| lasttide.doubloons.large | Consumable | $9.99 | 1,400 doubloons |
| lasttide.starter | Non-consumable | $1.99 | 300 doubloons, spear, food, water, bandages, rope, energy |
| lasttide.bigpack | Non-consumable | $2.99 | +10 backpack slots |
| lasttide.ultra | Non-consumable | $4.99 | Survivor's Path Ultra track (golden rewards on every step) |
| lasttide.season | Consumable | $4.99 | Season pass premium for the current four-week season (premium reward on every level, Nanook and Grey) |
| lasttide.captain | Consumable | $19.99 | 3,500 doubloons, cutlass, harpoon, full energy |

To go live:
1. Done: the app exists in App Store Connect (bundle id `com.rushingtech.lasttide`, Apple ID 6832382482).
2. Done 2026-11-09: all eight in-app purchases exist in App Store Connect with en-US names and descriptions, USA
   base prices and every territory (`Tools/appstore/iap.py`, Codemagic `lasttide-iap`; safe to rerun). Each has its
   review screenshot (the SHOP, `docs/appstore/iap_review.png`) and is READY_TO_SUBMIT: they go to review with the
   first app version (pick them on the version page under In-App Purchases).
3. Done 2026-11-09: RevenueCat project **Last Tide** (`bd280fd2`) with the App Store app `appe3954014ef` for the
   bundle id, the team's in-app purchase key (8V5W657NH4, validates purchases) and App Store Connect API key
   (CBXMPCMX4L, imports products and prices), and all eight products imported. Its public Apple SDK key is in
   `RevenueCatStore.ApiKey`. The game buys and restores by product id, so no entitlements or offerings are needed.
4. Before the first sandbox purchase: the Paid Apps Agreement must be active (App Store Connect → Business), then
   buy in a TestFlight build with a sandbox account; the purchase shows under Customers in RevenueCat.
5. The store listing lives in `docs/appstore/listing.json` (subtitle, description, keywords, promotional text, URLs,
   categories, age rating answers) with the screenshots in `docs/appstore/screens/` (iPhone 6.9" 2868x1320 and
   iPad 13" 2752x2064, taken in Play mode with `Tools/store-shot.sh`, headlines by `Tools/art/store_shots.py`). `Tools/appstore/listing.py` (Codemagic
   `lasttide-listing`, LASTTIDE_REF picks the castaway branch) writes them to the version being prepared, sets the
   app free in every territory if it has no price yet, and replaces screenshots only when they changed. The paid
   Season premium track gives gold chests with random contents, so the age rating answers yes to loot boxes.
   It also sets the App Review contact and notes, attaches the newest processed build of the version's number
   (export compliance: no non-exempt encryption) and the TestFlight beta information, and ends with a CHECK of what
   is still open. The contact is personal and this repo is public: it comes from the Codemagic variables
   LASTTIDE_REVIEW_FIRST_NAME / _LAST_NAME / _PHONE / _EMAIL (group `lasttide_review` in the train app).
   App Privacy, published 2026-11-12: purchase history and user ID, linked to the player, app functionality, no
   tracking; for the anonymous play statistics (our own Cloudflare Worker) Identifiers > Device ID, Usage Data >
   Product Interaction and Diagnostics > Performance Data (the frame-rate samples), Analytics, not linked, no
   tracking. Update it if what the game sends changes. Left on the website: tick the eight in-app purchases on the
   version page, then Submit for Review.

Grants are idempotent per App Store transaction; a purchase interrupted by a crash is delivered on the next launch
(`Session.ReconcilePurchases`). One-time products come back with Restore Purchases.
