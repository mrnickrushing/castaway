# Last Tide play statistics

The game (`Assets/Scripts/Game/App/Telemetry.cs`) POSTs batches of anonymous events to this Worker, which checks them
and stores them in the D1 database `lasttide-stats` (`schema.sql`). Nothing can be read over HTTP; query with wrangler
(logged in to the Rushing Technologies Cloudflare account: `npx wrangler login`).

```bash
cd Tools/stats-worker
npx wrangler deploy                                   # after editing worker.js
npx wrangler d1 execute lasttide-stats --remote --command "SELECT type, COUNT(*) FROM events WHERE test = 0 GROUP BY type"
```

Useful queries (`test = 0` leaves out TestFlight and debug builds):

```sql
-- The funnel: how many players reached each guide step (where they stop is where the count drops).
SELECT step_index, step, COUNT(DISTINCT user) AS players FROM events
WHERE test = 0 AND type = 'Guide.stepReached' GROUP BY step_index ORDER BY step_index;

-- The furthest step each player got to, and how many stopped there.
SELECT last, COUNT(*) AS players FROM (SELECT user, MAX(step_index) AS last FROM events WHERE test = 0 GROUP BY user)
GROUP BY last ORDER BY last;

-- Passing out, by step and island.
SELECT step, location, COUNT(*) FROM events WHERE test = 0 AND type = 'Survival.passedOut' GROUP BY step, location ORDER BY 3 DESC;

-- Frame rate by device model.
SELECT model, ROUND(AVG(value), 1) AS fps, COUNT(*) FROM events WHERE type = 'Performance.sample' GROUP BY model ORDER BY 2;

-- The shop: opened, started, completed, cancelled and failed purchases by product.
SELECT type, json_extract(payload, '$."Purchase.product"') AS product, COUNT(*) FROM events
WHERE test = 0 AND (type LIKE 'Purchase.%' OR type = 'Shop.opened') GROUP BY type, product ORDER BY product, type;

-- Why purchases fail.
SELECT json_extract(payload, '$."Purchase.reason"') AS reason, COUNT(*) FROM events
WHERE test = 0 AND type = 'Purchase.failed' GROUP BY reason ORDER BY 2 DESC;

-- Rewarded adverts by reward: offered, asked for, watched, left unfinished, none ready.
SELECT json_extract(payload, '$."Ad.reward"') AS reward, type, COUNT(*) FROM events
WHERE test = 0 AND type LIKE 'Ad.%' GROUP BY reward, type ORDER BY reward, type;

-- Settings switches: how often each is turned off and on.
SELECT json_extract(payload, '$."Settings.name"') AS name, json_extract(payload, '$."Settings.on"') AS turned_on, COUNT(*) FROM events
WHERE test = 0 AND type = 'Settings.changed' GROUP BY name, turned_on ORDER BY name;

-- The first-run tutorial: players reaching each step, and where they skip it.
SELECT type, COALESCE(json_extract(payload, '$."Tutorial.step"'), json_extract(payload, '$."Tutorial.at"')) AS step, COUNT(DISTINCT user)
FROM events WHERE test = 0 AND type IN ('Tutorial.step', 'Tutorial.skipped') GROUP BY type, step ORDER BY type, 3 DESC;

-- Errors by message and where they happened, newest builds first.
SELECT version, json_extract(payload, '$."Error.message"') AS message, json_extract(payload, '$."Error.at"') AS at, COUNT(*), COUNT(DISTINCT user)
FROM events WHERE type = 'Error.caught' GROUP BY version, message, at ORDER BY version DESC, 4 DESC;

-- Players per day.
SELECT substr(received, 1, 10) AS day, COUNT(DISTINCT user) FROM events WHERE test = 0 GROUP BY day ORDER BY day;
```

Events (every one also carries the app version, device, and where the game stands: step, level, island, day, minutes):

| Event | Extra keys | When |
|---|---|---|
| `Session.started`, `Session.paused` | `Session.firstLaunch` | a sitting begins or the app goes to the background |
| `Guide.stepReached`, `Progress.levelUp`, `Travel.arrived` | `Guide.previous`, `Travel.from` | progress |
| `Survival.passedOut`, `Camp.built`, `Island.planFound`, `Island.improvementBuilt` | `Camp.structure`, `Island.plan`, `Island.improvement` | play |
| `Performance.sample` (value = fps) | `Performance.fps`, `.renderScale`, `.batterySaver`, `.screen` | every five minutes |
| `Tutorial.step`, `Tutorial.skipped` | `Tutorial.step`, `Tutorial.from` / `Tutorial.at` | the first-run tutorial moves on (step `Done`: finished), or SKIP |
| `Shop.opened` | | the shop opens |
| `Purchase.started`, `.completed`, `.cancelled`, `.failed` | `Purchase.product`, `Purchase.delivered`, `Purchase.reason` | a real-money purchase (product id only: no price, no receipt) |
| `Purchase.restorePressed`, `Purchase.restored` | `Purchase.count` | Restore purchases |
| `Purchase.reconciled` | `Purchase.count` | purchases delivered late (the app closed mid-purchase, Ask to Buy) |
| `Ad.offered`, `Ad.requested`, `Ad.rewarded`, `Ad.unfinished`, `Ad.unavailable` | `Ad.reward`, `Ad.paid`, `Ad.why` | rewarded adverts |
| `Settings.changed` | `Settings.name` (sound, music, vibration, batterySaver, statistics, reminders), `Settings.on` | a Settings switch (statistics: only turning it on can be counted) |
| `Share.opened`, `Rate.prompted`, `Rate.settingsTapped` | | Tell a friend (the share sheet was asked for), the store's rating prompt asked for (the store decides whether it shows), Settings > RATE |
| `Account.signedIn`, `Account.signedOut` | `Account.provider` (apple, google, playGames) | sign-in in Settings |
| `Account.deleted` | | Delete account (sent under the new anonymous id) |
| `Cloud.adopted`, `Cloud.offered`, `Cloud.choice` | `Cloud.level`, `Cloud.kept` (cloud, local) | the iCloud / Google Play Games save |
| `Reminders.permission`, `Reminders.opened` | `Reminders.granted` | the notification permission answer; the game opened from a reminder |
| `Error.caught` | `Error.message` (first 100 characters), `Error.at` (first stack line; e-mail addresses, long ids and home folder names are blanked out) | an unhandled exception: each message once a sitting, ten at most |

Limits: 50 events per request, 64 KB per body, 40 payload keys; a malformed batch is refused whole (422). A daily
cron deletes events older than a year. No IP addresses or request headers are stored.
