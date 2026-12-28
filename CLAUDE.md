# Last Tide: working notes for coding agents

Shipwreck island survival for iPhone (landscape), Unity **6000.0.85f1**, URP 17. Genre reference: Last Day on Earth
style "walk into the green ring and the action happens" gathering, crafting and base building. Own art, names and
setting only.

- `Assets/Scripts/Core` (no Unity dependency): `Content` (items, recipes, camp structures, harvest nodes, tuning),
  `Session` (survival meters, harvesting, building by delivering materials, crafting jobs, combat damage, death and
  the lost backpacks, one per fall, chest, rain catcher; rewards wait until they fit (`Fits`), paid-for items that
  don't fit wait in `State.waiting` and drop in by themselves), `Quests` (the survival guide), `GameState` (the save).
- `Assets/Scripts/Game`: everything visual is built from code at runtime (`GameRoot` boots in the empty
  `Assets/Scenes/Main.unity`). `World/Island` (height function, terrain mesh, sea), `World/WorldBuilder` (places
  everything from a fixed seed; harvest keys like `palm#12` must stay stable between launches), `World/Spots`
  (rings: `NodeSpot`, `SiteSpot`, `BagSpot`), `World/Models` (procedural models until drop-in art exists in
  `Resources/Models/<Category>/<id>`), `Actors/` (castaway rig and controls, boars), `UI/Hud*` (joystick, meters,
  guide card, labels over rings, backpack, crafting, chest).
- The wider game (`Core/World.cs` content, `Core/Session.World.cs` rules): levels and XP, energy that refills in real
  time (`World.EnergyMax`, `EnergyEvery`), doubloons, eight locations on the archipelago map (SAIL fast for energy or PADDLE
  for free in real time; level gates; loot grows back `Refresh` seconds after leaving), radio distress calls that send
  the castaway to rescue a survivor at a location (`SignalDef`), and the trading post (`OfferDef`, doubloons only, no
  real-money purchases yet). Locations are their own islands: `Island.Configure(location)` reshapes the height
  function by `Biome`, `WorldBuilder.PopulateZone` places the landmark, loot, survivor and enemy dens; harvest keys are
  prefixed `<location>:`. `Map/MapView` is the 3D map (own camera at `MapView.Origin`), `UI/Hud.Map|Radio|Offers` its
  screens. Enemies (`Actors/Enemy`, `EnemyBody`): boar, giant crab, viper, Red Jack's raiders.
- Art: `Tools/art/ai_assets.py` (castaway: Higgsfield multi-image 3D with rigging, ~35 credits; boar and palm: Tripo,
  12 each) then Blender import; the castaway's work poses are driven bone by bone in `Actors/ArtRigs.cs`.
  `Tools/art/sheets.py` makes a whole grid of icons or postcards in one image (2.75 credits) and cuts it into
  `Resources/UI/Items` and `Resources/UI/Places`. `Tools/art/audio.py` turns the takes in `art-src/audio` into
  `Resources/Audio/*.ogg`. Credits are the user's money: ask before spending, check `higgsfield account transactions`.
- Story: `Core/Story.cs` (chapters, scenes keyed by the guide step they open), played by `UI/Hud.Story.cs`. The arc
  ends with Red Jack (boss enemy `redjack` at the Pirate Camp) and sailing his ship (`ShipSpot`) on the Last Tide.
- Purchases: see `docs/STORE.md`. Doubloon spends: refill energy, rush a journey or a craft, recover the lost backpack.
  Help and settings: `UI/Hud.Help.cs`.
- Base (`Core/Content.Base.cs`, `Core/Session.Base.cs`): pockets (first 5 backpack slots, kept on passing out), clothes and
  armour (`GearSlot`), split/sort/drop, station levels and upgrades, crafting several at once ("hand" recipes anywhere),
  free building on the camp grid (`PieceDef`, `PieceState`; floors, edge walls, objects; storage boxes), the Survivor's
  Path (step rewards claimed on the free track and the Ultra track). Backpack friction (`UI/Hud.Bag.cs`): green QUEST tabs on what the
  current step uses (`Hud.QuestNeeds`, `Quest.Item` for gathering steps), FULL / "2 LEFT" under BAG, MAKE ROOM
  (`Session.MakeRoom`: tops up stacks, stores spare materials at home), TO POCKETS / TO BACKPACK (`Session.MoveSlot`),
  and leaving home with under 3 free slots asks STORE & GO / GO ANYWAY. UI: `Hud.Panels` (inventory + station/storage),
  `Hud.Blueprints`, `Hud.Build` (grid, ghost, rotate/confirm), `Hud.Path`. Piece models: `World/Pieces.cs`; icons for
  things without painted art are rendered at runtime (`UI/ModelIcons.cs`; each render is trimmed to what was drawn so it
  fills its tile like the painted icons).
- Free models: `Tools/art/free_assets.py` (Kenney kits, Quaternius characters, CC0, see `CREDITS.md`) converts them
  with `Tools/blender/free_import.py` to vertex-coloured FBX in `Models/Free` and `Models/People`, drawn with
  `Materials.Kit` (VertexLit without the uv2 surface channel those meshes don't have). Prefer these over paid AI art.
- Night and the field HUD (`Core/Session.Night.cs`, `App/DayNight.cs`): a 12-minute day (`Session.DayLength`, the last
  third is night); `DayNight` drives sun/moon, ambient, fog, `_NightGlow` and a night colour-grading Volume (the map is
  always drawn by day). At night and while sneaking, enemy aggro range scales by `AggroScale`. Sailors' bags
  (`LootSpot`, node `lootbag`) roll 2-4 items from the location loot into a loot window (`Hud.OpenLoot`). Biscuit the dog
  (`Actors/Pet.cs`, quest step `dog`, `PetSpot` on Driftwood Shore) follows and bites (`Session.PetDamage`). Level
  rewards wait until claimed from LEVEL UP! (`ClaimLevelRewards`). HUD (LDoE style): name/health top-left, quest card
  with fold, radar minimap (`Hud.Minimap`), hand/weapon/target/sneak/AUTO buttons (`Hud.Panels`), XP bar at the bottom.
  The map is a parchment chart with ink sketches; water is cut smoothly where it ends (`MapView.BuildSea`).
- Season and events (`Core/Season.cs` content and tuning, `Core/Session.Season.cs` rules, `UI/Hud.Season.cs`): four-week
  seasons from `Season.EpochDay`; every XP point is a season point (plus three free daily takes); 30 levels, each with a free
  and a premium reward (`lasttide.season` buys premium for the current season only). Events run on a 14-day cycle
  (`EventDef.StartDay/Days`), each counting one stat through `Session.Tally` ("kill:boar", "kill:raider", "gather:wood",
  "gather:fish", "loot", "craft", "nightkill") with three milestones. Days turn at local midnight (`UtcOffsetSeconds`).
  Rewards include supply crates and gold chests (`OpenCrate`, the inventory's OPEN) and companions (`pet_<id>` items unlock
  `Season.Pets`; `Pet.FitHeight` sizes the free animal models by their skeleton). `Hud.ShowRewards` is the reward card.
- Photoscanned art (Poly Haven + ambientCG, CC0, free): `Tools/art/polyhaven.py` packs the six terrain layers
  (grass, leaf litter, dirt, sand, rock, pebbles; height maps normalised so the height blend stays soft) and imports
  models through `Tools/blender/scan_import.py` (sets split into `<id>_a`, `_b`...; rocks/logs rebaked onto a clean
  low-poly mesh; plants keep alpha leaf cards, two-sided; trees whose leaves are separate cards get thinned), then
  `slim` (drop unused pieces, cap maps at 1024, normals to JPG). Output: `Resources/Models/Scan/<piece>.fbx` + `.json`
  (one material slot per submesh) + `tex/`. `ModelRegistry.ScanFor` swaps kit models for scans everywhere; camp
  structures are built from scans in `Models.ScanStructure` (sail lean-to from the ship's sailcloth, stone fire ring,
  table with tools; `Span` lays a pole between two points whatever axis it was modelled along). `GrassField` draws
  GPU-instanced grass clumps by `Island.GrassAmount`. Budgets: trees ~22k tris, rocks 1-4k, plants 1-3k; check
  `UnityEditor.UnityStats.triangles` (about 1.2M at the default zoom) after adding art.
- Far detail: any model with an `<id>_far` next to it (Scan or Trees category) gets a LODGroup in `ModelRegistry.Spawn`
  (full detail above 0.6 of screen height; `GameRoot` sets lodBias 1). A far model's JSON slots must follow **its own** submesh order in Unity, not the near model's (the exporter reorders them; the jungle once drew trunks with leaves). `island_tree_02_far` (6k tris, shares the near
  tree's textures through its JSON slot names) and `Trees/palm_far` keep every island near 1.2M tris (was ~1.95M).
- Play statistics (`App/Telemetry.cs` -> the Cloudflare Worker `lasttide-stats` in `Tools/stats-worker`, D1 database
  `lasttide-stats`; deploy and query with wrangler, see its README): Session.started/paused, Guide.stepReached,
  Progress.levelUp, Travel.arrived, Survival.passedOut, Camp.built, Island.planFound, Island.improvementBuilt,
  Performance.sample (every 5 min), each with step/level/location/day/minutes played. The player is a random id hashed
  on the device; no IPs are stored; events older than a year are deleted daily. TestFlight/debug builds are marked
  test (`Plugins/iOS/LastTideEnv.mm`). Off in the Editor (`Telemetry.Recent` keeps the last events to inspect) and
  when the player turns it off in Settings; Delete account gives a new id and keeps a "no". Privacy policy: gh-pages
  `privacy.html`.
- Tests: build sessions with `TestGame.New()` (fixed clock, seeded dice) so a run never depends on the machine's clock
  or luck.
- Phone performance (`App/FrameBudget.cs`, device only): the 3D view renders at most ~2000 px across (URP
  `renderScale`) and drops 0.05 at a time to 0.6 while frames run long, back up after 20 steady seconds; Settings'
  Battery saver runs at 30 fps (PlayerPrefs `lt_battery_saver`, per device). SSAO is half resolution. Measured
  2026-11-10: home ~0.9M tris / 321 batches, the other islands 0.27-0.51M.
- Look by island and hour (`App/DayNight.cs`): each island has its own day grade and haze (`DayNight.Looks`: Palm
  Grove lush green, Limestone Ridge pale glare, Smuggler's Cave cold teal, the Pirate Camp smoky orange...), blended by
  daylight; a golden-hour volume builds from phase 0.5 to 0.61 and night closes in 0.63-0.7 (gameplay night still starts
  at 2/3); dawn is pink. The sun never drops under 20 degrees by day. Wet sand: a darker glossy band above the waterline
  with a lapping edge (`Terrain.shader`). Every landfall opens low on the landmark against the sky
  with the island's name (`CameraRig.Landfall`, `Hud.PlaceName`), a new game on the wreck (`CameraRig.Opening`), HUD hidden (`OnVista`), then glides to the
  castaway; it waits for loading, movies and scenes, so check new scenery from down there too. Each location's beach has its own set pieces
  (`WorldBuilder.BeachDressing`: own dice, after `PlanSpot`) and its own grass tone (`Island.GrassHue`: rgb, alpha = dryness; terrain and blades).
  The default zoom is 11 m on phones, 13 on tablets (`CameraRig.DefaultDistance`).
  Phones plant 65% of the grass (iPads 80%, `FrameBudget.GrassScale`), cast shadows to 32 m, and drop SSAO if frames
  still run long at the lowest render scale.
- Look: ACES tonemapping, HDRI reflections (`Resources/Sky`), SSAO (radius 0.4), shadows to 50 m; the sea refracts
  the opaque texture with depth absorption and caustics (`Water.shader`, needs URP opaque + depth textures). Never add
  a negative lift to the grading: it crushes the night to black.
- Building animations (`World/BuildAnim.cs`): `Assembly` drops a camp structure's parts in, in child order, as
  deliveries pay for them (`SiteSpot`), inside a driftwood scaffold (`Models.Pole`) that topples when it's done; the
  ghost outlines only the parts still to come. Build-mode pieces play `Appear` (floors settle, walls rise with hammer
  taps, objects drop and squash) and `Crumble` when taken down; `BuildFx` has dust, chips, sparks and the busy look of
  a station with a craft running. Build a structure's parts in the order they'd go up (poles before the ridge).
- Loading and movies: `UI/LoadingScreen.cs` covers launch (`GameRoot.Start` builds the island a step at a time behind
  it, `_ready` holds `Update` until then) and landfall after a voyage (`EnterArrived`). It always shows the Rushing
  Technologies logo (`Resources/UI/Brand/rushingtech.png`, cut from the master `Tools/brand/rushingtech_logo.png` by
  luminance; every game's loading screen carries it). Story movies: `SceneDef.Movie` names a clip that `UI/Cinema.cs`
  plays once (flag `movie_<id>`) before the scene's lines, full screen with sound, a SKIP button and the chapter title;
  ambience/music duck via `Sfx.Duck`. Clips and the loading art come from `Tools/art/ai_media.py` (Higgsfield: still,
  review, then video; paid) -> `install` writes `StreamingAssets/Videos/<id>.mp4`, the still to `Resources/UI/Cinematics`
  (shown until the first frame or if the clip can't play) and VP8 copies in `Library/EditorVideos` (the Linux Editor
  can't decode H.264). Needs the `com.unity.modules.video` package.
- Playtesting: `Game/Debug/PlayBot.cs` (editor only) plays the whole guide from a new game: it walks the stick to
  `GuideArrow.GoalPosition` along an A* path (slopes, water, obstacles), fights with auto-attack, sails, skips movies and
  taps through story cards; menu steps call the same Session method as the button. Every shortcut is logged as `GRANT`.
  Drive it from the CLI: delete the save, enter Play mode, `LastTide.Game.PlayBot.Begin(3)`, read `PlayBot.Report(40)`.
  `PlayBot.Visit(loc, phase)` lands on an island at a time of day for screenshots; `PlayBot.Heal = false` for fair fights.
  Balance check (2026-11-09): an iron harpoon + the hide set beats Red Jack and his raiders with health to spare.
- Landmarks are photoscanned where possible (`Models.ScanCave`, `ScanPirateCamp`, `ScanRuins`); the cliffs are
  one-sided scans, so their faces must look at the player (yaw 0). Red Jack's palisade stands straight `palisade_log`s
  (`dead_tree_trunk` cut to 300 tris by `Tools/blender/lod.py`, sharing its textures through the JSON slot name). The terrain's rock layer is Poly Haven `lichen_rock`.
- Island outlines differ by biome (`Island.Shore`): Driftwood Shore is a long sandbar, the lighthouse sits on a point
  running north, Red Jack's ship lies in a bay on the pirate island, Limestone Ridge has a second peak, Palm Grove a
  lagoon (`Island.Lagoon`; scenery checks `Island.Height` so nothing floats in it). Keep noise inputs off whole
  numbers: Unity's Perlin is flat on the lattice and drew a straight seam across the terrain. Location islands land a few metres above
  the waterline with the raft at the water's edge (`Island.RaftAt`); the ground noise is offset per island (`_gx`, `_gz`).
- First session: the guide arrow leads until the castaway is 2.4 m from the goal, and a bobbing green chevron
  (`GuideArrow` beacon) stands over the goal within 22 m; the hatchet is named over it from afar, and on the hatchet
  step only its ring shows. Build steps list every material as have/need ("Wood 4/6 · Stone 0/5", `Hud.Tally`); the
  quest card swells when a step completes. Level rewards open by themselves after two calm seconds (`Hud.AutoLevelUp`).
  A felled palm leaves the scanned `tree_stump_01`; gulls roost at night; the trading post button is the painted chest.
- The guide (quest card + green arrow) always says what to do next: build steps short of a material name it ("need 6
  Wood", or "craft 2 Rope (CRAFT)") and the arrow leads to a node that yields it, or its ingredients, then the station;
  crafting steps (`Quest.Craft`) list missing ingredients, then "ready: tap CRAFT". When a hunt target is all dead, the
  arrow leads toward the next den but stops 30 m short (dens only refill with the castaway over 26 m away).
- Trips and pacing: `Core/Session.Trip.cs` logs a trip from landing away until home (`State.trip`: finds, kills, XP,
  doubloons, falls; recipes learned and survivors rescued as a diff), then `State.lastTrip` waits for the HUD's BACK AT
  card (`UI/Hud.Trip.cs`: FOUND, DEFEATED, FOUND PLAN, NEW CAMP IMPROVEMENT, ISLAND REWARD, NOW YOU CAN from `Session.NowPossible`, NEXT; the PlayBot closes it).
  `Session.Settled` (shelter built and day 2, or level 3) gates the season button, gift, the shop "+"s and the map's
  RADIO/TRADE/SHOP (`UI/Hud.Pacing.cs`, `_later`), with a toast when they appear. In a new game the field buttons also come one at a time, each at the guide
  step that first uses it (`PaceButtons`, `When`): half the iPhone players left the old first screen of 17 buttons before taking a step. Nothing is held back
  from a settled save or away from home. Weather starts at level 5 (`Session.SkyTurns`).
- Island rewards (`Core/Content.Islands.cs`, `Core/Session.Islands.cs`, `UI/Hud.Islands.cs`, models in
  `World/IslandModels.cs`): each location has a material found only there (its own node, its sailors' bags, a 30% drop
  from its creatures), a plan picked up once near its landmark (node `plan`, flag `plan_<location>`, a story card) and
  the permanent camp improvement it teaches (`perk_*`: a workbench recipe built once, no item; `ApplyPerk` sets the
  flag and the rules read `FoodScale`, `RegenScale`, `HungerScale`, `NightAggro`, `SailScale`, the weir's extra fish
  and the chest's `ChestBrace` slots). `WorldBuilder.PlanSpot` always draws its position so the island layout stays
  the same once the plan is taken. The map's island panel shows an "Own:" line; CRAFT has a Camp tab.
  Built improvements stand at camp (`World/CampPerks.cs`: honey table and salt barrel by the fire, the signal lamp lit on
  its post, the lime bucket by the shelter, the weir in the shallows off the raft), appearing with the build sound.
  Their models and icons use free scans where one fits (`IslandModels.ScanNode`, `IconArt`, `Put`): the Sketchfab skep
  (CC0), fishing net and planks (CC BY), Poly Haven's cannon, clay pot, bowl, wine barrel, lantern, chest and table;
  What the castaway holds (hatchet, pickaxe, hammer, spear, harpoon, cutlass, club) are scans stood upright in the
  hand by their shape (`SurvivorArt.HeldScan`; those meshes are imported readable, see `Editor/ArtImport.cs`).
  net cord is a scanned rope coil (tarred), brass a pair of ship's portholes; the limewash, weir and sail pictures and
  the hull wreckage are put together from the plank texture, sailcloth and driftwood (`BuiltIcon`, `PieceModels.PlankMesh`). The camp's sea chest, rain catcher and
  radio (`Models.ScanStructure`), the spring and tide pools (`Models.ScanPool`: scanned stones round the sea's own
  water shader over a dark bed), the sailors' bags (a burlap sack) and the storage box, chest, furnace, table and chair
  pieces (`PieceModels.ScanPiece`) are scans too. Floors, walls, the bed and the
  dog house are boxes mapped with a tileable scanned plank texture (`PieceModels.Planked`, `Materials.Planks`,
  `Resources/Textures/Planks*.jpg` from `polyhaven.py surfaces`; the normal map needs the import rule in
  `Editor/ArtImport.cs` or vertical faces go black); the pier's deck uses it too (`Models.PierDeck`); blanket, kennel roof and flag are the ship's sailcloth
  (`Models.SailSheet`), torch and flag poles scanned driftwood. Nodes are named over their ring, gold on
  the radar, and worked with the tool they need.
- Combat feedback (`App/CombatFx.cs`, `UI/Hud.Combat.cs`): enemies telegraph each strike for `EnemyDef.Windup` seconds
  (they stop, crouch, a red ring of reach 2.1 m fills under them, red "!" overhead); stepping out of reach makes them
  miss ("DODGED"). Hits play a hit-stop (`CombatFx.HitStop`, keeps the bot's timeScale) and a weapon sound
  (`CombatFx.Impact`: slash/stab/chop/mine/hit); being hit shakes the camera, pops the damage and shows a red arc
  toward the attacker. Amber "!" on noticing, grey "?" when sneaking alone kept one from noticing, DANGER + a red
  vignette when two or more are after the castaway within 25 m, and the held weapon's condition bar under its button.
- Fight reach is measured along the ground (`Enemy.Nearest`, enemy attack, Biscuit's bite): 3D distance stalled fights
  on slopes. The drowned smugglers (5 dens, back in 40 s) and the cave/camp barrels (rum) feed the late story steps.
- First-run tutorial (`UI/Hud.Tutorial.cs`, step in `GameState.tutorial`): after the intro, in the castaway's own voice
  (portrait cut from the key art by `Tools/art/coach_art.py`, which also draws the Font Awesome hand): walk, the green
  ring, the guide card, BAG, the campfire's ring, the meters, CRAFT, the first fight, then an "I CAN DO THIS" card.
  `Shaders/Spotlight.shader` dims round a hole (rounded over a button, round over a ring in the world); NEXT steps hold
  the world (`Hud.Blocking`), the rest let it run and advance when the thing is done; SKIP ends it; saves past the hunt
  never see it; the PlayBot skips it (`Hud.SkipTutorial`). Steps waiting on the guide hide meanwhile.
- Story cards use `Resources/UI/Story/<key>.jpg` (16:9, from `ai_media.py story`), else the small map painting.
- Realistic people (Sketchfab, CC BY; `Tools/art/sketchfab.py` keeps uid/author/role and writes `CREDITS.md`; the
  in-game credits are in `UI/Hud.Help.cs`): `Tools/blender/cast_import.py` renames each rig to the Unreal mannequin's
  core bones, stands it up from its bones (some rest poses lie down), decimates and packs maps into
  `Resources/Models/Cast/<id>.fbx|json|tex` (Humanoid, `Editor/ArtImport.cs`). All of them share one clip set,
  `Cast/moves.fbx` (Quaternius Universal Animation Library, CC0, slimmed by `cast_moves.py`; clips baked by body
  orientation), played through a Playables mixer (`Actors/HumanMotion.cs`, no AnimatorController). `CharacterArt`
  maps the game's clip names (Idle/Walk/Run/Sword/HitReact/Death/Wave/Duck) onto them; the castaway (`SurvivorArt`)
  walks/jogs/sprints by speed, crouch-walks when sneaking, kneels to build, and keeps the bone-aimed work poses on top.
  Cast: castaway (player; dressed like the story paintings, cream linen shirt, red sash, brown breeches, by
  `Tools/blender/cast_recolour.py`, which `sketchfab.py cast castaway` reruns), captain (Red Jack), hunter (raiders), mara, tomas, ned, revna, smuggler/smuggler2. Only
  CC BY/CC0 originals: no fan art of other games/films. Sketchfab glbs sometimes lack their textures (both animated
  boars did): render a preview before using one.
- Realistic animals (`Tools/art/sketchfab.py creature`, `Tools/blender/creature_import.py`, Generic rigs in
  `Resources/Models/Creatures`): the giant crab plays its own scuttle clip faster with its pace and rears to strike; the
  viper (a CC0 snake scan, thickened by `girth`) has no usable clip, so `Actors/CreatureArt.cs` bends its ~100 spine
  bones into a travelling S and raises the neck to strike. Props from Sketchfab go through `sketchfab.py prop` into
  `Models/Scan` and are reached through `ModelRegistry.ScanFor` (the rowboat, also beached on Driftwood Shore and tied
  up at the pier; the lighthouse, turned by `WorldBuilder.LighthouseYaw` so its door faces the beach; the log raft
  that leaves every island). `scan_import.py` honours glTF's metallicFactor and gives specular-gloss materials a plain
  finish (their maps aren't metallic/roughness). The iron veins are a Sketchfab ore scan; gulls (`World/Gulls.cs`, a
  rigged low-poly gull whose wings `CreatureArt.Wings` beats) circle each island's shore.
- Scans import Z-up with a -90° X rotation on their root: turn them with `Quaternion.Euler(0, yaw, 0) * t.rotation`,
  never by assigning a fresh rotation (that lays every fern, table and cliff on its side). The pets (shiba, husky, fox, wolf) are realistic:
  `Tools/art/pets.py` (Higgsfield side-view concept, Tripo 3D, ~19 credits each) then `Tools/blender/pet_rebind.py`
  skins the mesh onto the pet's Quaternius skeleton (rest pose warped to the new body's landmarks; bone heat, or a voxel
  remesh proxy's weights when heat fails), so every Quaternius clip still plays. The originals are kept in
  `art-src/pets/<id>_quaternius.fbx`; rebinding always starts from them.
- Camera (`App/CameraRig.cs`): pinch or the mouse wheel zooms 6-32 m; the pitch flattens from 50° (18 m and out) to 26°
  close up; where a hill or crest would come between them the camera swings up over it (`CameraRig.Clear` samples
  the sight line), quickly up and slowly back. Zoomed in (under 13 m) with a foe within 7 m (or locked), it aims 40% of
  the way toward it and looks down at least 46°, so the foe shows over the castaway's shoulder. Only fingers that came down on the open
  view pinch (walking + tapping attack never zooms); two landing within 0.25 s pinch even if one took the stick
  (`Hud.ReleaseStick`). No zooming while the map or a blocking card is up.
- Trees, bushes, roofs and towers (over 1.3 m) between the camera and the castaway, the foe being fought, or the build
  ghost switch to shadows-only while they block the view; only the node or site being worked stays drawn (`App/SeeThrough.cs`, ticked by `CameraRig`; bounds rays, no shader change, so the scans' URP Lit
  variants stay as they are). The HUD canvas uses `Expand` from 1920x1080: an iPad gets 1920x1440 and the panels fit.
  Phones (`UIKit.Phone`: under 4 in tall; in the Editor a Game view wider than 1.9:1) grow every `UIKit.Label` toward
  44 units by best fit (`UIKit.SetSize`, never below the size asked for), scale the field HUD by 1.2 (`GrowHudOnPhones`),
  and lay Help out as a scrolling page (`UIKit.Scroller`). Check new screens at 1800x830 as well as 1440x1080.
- App Store listing: `docs/appstore/listing.json` + `screens/`, written by `Tools/appstore/listing.py` (Codemagic
  `lasttide-listing` in the train app); see `docs/STORE.md`. Both stores' pictures: `Tools/art/store_shots.py` (raw shots in `art-src/store`).
- Accounts (`Game/Platform`): Sign in with Apple (`AppleAccount`, lupidan package; links RevenueCat purchases, names
  the castaway), the save in the player's iCloud key-value store (`CloudSave` + `Plugins/iOS/LastTideCloud.mm`; no
  server; `Core/CloudRules`: a new phone adopts it, a newer save from another device is offered, never overwritten;
  each upload carries a counter (`CloudMeta.Seq`) so the order never depends on two phones' clocks; a reinstall waits
  for iCloud's first sync (`CloudSave.Known`) before uploading; Back on the offer means "decide later", and keeping a
  newer cloud save asks REPLACE IT first),
  local reminders (`Reminders`, `Session.ReminderPlan`; permission asked on the first voyage), Settings rows for all
  of it plus Name and Delete account (erases iCloud + local, signs out). `Editor/IosCapabilities.cs` writes
  `LastTide.entitlements` with literal ids; the bundle id's capabilities come from `Tools/appstore/capabilities.py`.
- Rating (`UI/Hud.Rate.cs`): once, at a happy moment (LEVEL UP! claimed or the BACK AT card closed, level 4+, settled),
  "Enjoying Last Tide?" RATE IT (Apple's own sheet, `Device.RequestStoreReview`) / NO THANKS; either answer stops it for
  good on that device (PlayerPrefs `lt_rate_asked`). Settings has a Rate row to the App Store review page.
- Adverts (`Core/Session.Ads.cs` rules, `Game/Platform/Ads.cs`, Google AdMob through `com.google.ads.mobile`, added as a
  Swift package by the dependency manager): rewarded only, never shown unasked. `Hud.ConfirmOrWatch` adds a green FREE
  button under three doubloon purchases (refill energy: +50; recover the backpack; finish a voyage with under ten
  minutes to go), five a day (`AdsPerDay`), requests non-personalised (`npa`), SDK started only once `Settled`. The
  App ID is in `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`; debug and TestFlight builds use Google's test
  unit (`Telemetry.TestBuild`), App Store builds `Ads.LiveUnit`. In the Editor an advert counts as watched at once. The reward is granted the moment it's
  earned, not when the advert closes; the daily caps (adverts, season takes) never refill when the clock goes back.
- Android / Google Play (`docs/ANDROID.md`): package `com.rushingtech.lasttide`, IL2CPP ARM64, API 24-36, Activity entry,
  custom main manifest (`Plugins/Android`, POST_NOTIFICATIONS), signed bundle by `Tools/android-build.sh` (Unity batch mode, from a second worktree; upload key in
  `~/.android-keys`, never in the repo or ProjectSettings). Android-only code is `#if UNITY_ANDROID && !UNITY_EDITOR`
  (AdMob unit, RevenueCat `goog_` key, notification channel + `icon_0`, the Play page for ratings); Settings hides
  Sign in with Apple and iCloud there and says Google Play (`Hud.OnAndroid`); the back button closes the top thing (`Hud.Back.cs`).
  The cloud save on Android is a Google Play Games saved game (`Platform/PlayCloud.cs` + `Plugins/Android/PlayCloud.java`,
  behind the same `CloudSave` calls as iCloud). It arrives after launch, so a game begun before it was seen is
  `CloudSave.Fresh` and never overwrites it: the player is asked.
- UI kit (`Resources/UI/Kit`, painted by `Tools/art/ui_kit.py`, procedural and Last Tide's own): lagoon-blue sailcloth
  (`canvas`, tiled), a driftwood frame with brass corners (`frame`, sliced), a worn greyscale `button` the game tints,
  the round brass `close`, brass-edged `card`s, the sand tile every item lies on (`UIKit.Slot`), the wooden sign for a screen's name (`UIKit.Title`). `UIKit.Sheet(panel)` dresses a full-screen panel (every panel calls
  it after creating itself), `UIKit.Card` a tile, `UIKit.Button` uses the kit sprite and turns any "Close"/"X" into
  the round close; import rules (borders, no mips) in `Editor/ArtImport.cs`. Disabled buttons grey out; USE/SPLIT/DROP
  are off with nothing picked (`Hud.InvButtonStates`). The corner badge is the castaway's face (`Hud.CoachSprite`)
  with a level tab, over a dark plate behind the name and meters.
- Effects and life (audit wave 5): enemies flash bright when struck (`Enemy.Flash`, a property block on their
  renderers), kick up sand, and heavy blows and kills kick the camera; weapons leave a pale streak through the fast
  part of a swing (`SurvivorArt.Trail`); chopping throws chips and shakes leaves from the crown (`BuildFx.Leaves`),
  mining throws sparks and grit; what's picked up arcs into the BAG button (`Hud.FlyToBag`). Torches, the pirate fire
  and the lighthouse lantern flicker (`Flicker.On(light)`; the campfire and signal lamp drive their own). Fireflies
  round the campfire after dark (`FxKind.Fireflies`, additive `Materials.Additive`); little crabs on the wet sand that
  scuttle off when the castaway comes near (`World/BeachCrabs.cs`, own dice, scenery only); the sea glitters along
  the sun's path (`Water.shader`). Foliage (`Shaders/Foliage.shader`, made by `ModelRegistry.Foliage`): palms, the
  scans' cut-out leaf slots (never the cast: their cut-out slots are whole bodies) and the grass are lit on both faces
  with light through the leaf and sway in the wind (the shadow and depth passes sway too); alpha coverage is kept in
  the small mipmaps. The pets are realistic textured meshes on their Quaternius skeletons (`Tools/art/pets.py`).
  `island_tree_02_far` keeps a third of the leaf cards whole, grown 1.5x (`Tools/blender/lod.py ... --cards leaves 0.3
  1.5`; a plain collapse decimation melts flat cards and left the far trees bare). Fire (`Flames`): an upward cone of
  stretched additive licks; `LastTide/Additive` has `_Boost` because particle colours clamp at 1.
- Shaders in `Resources/Shaders` (`LastTide/VertexLit`, `Terrain`, `Water`, `Foliage`, `Ring`, `Ghost`, `Additive`).

## Verify every change in the real Editor

```bash
unity pipeline install --project-path .     # once per clone (local dev tool, never commit it)
unity open . --until-ready
Tools/unity-recompile.sh
Tools/unity-test.sh                          # EditMode tests: in the open Editor (leaves Play mode first), else batch mode
Tools/unity-capture.sh out.png 8
Tools/core-test.sh                           # Core tests without Unity (finds a .NET 8 SDK; /usr/bin/dotnet is 6.0)
```

In the Editor: WASD walks, F9 deletes the save.

## Before committing

- Keep `com.unity.pipeline` out of `Packages/manifest.json`; don't commit `Packages/packages-lock.json` or
  `ProjectSettings/Packages/com.unity.pipeline/`.
- Recompile with 0 errors, tests passing, Play mode with 0 Console errors. Commit `.meta` files.

## iPhone builds

App Store Connect app "Last Tide", Apple ID 6832382482, bundle `com.rushingtech.lasttide`, team PH4AKDQ4Q7.
`Tools/ios-export.sh` exports the Xcode project and uploads it as the public `ios-latest` release asset. The App Store
Connect API key lives only in the Codemagic app **train** (variable group `ios_credentials`; Codemagic can't copy secure
values), so Last Tide's jobs run there from the train repo's branch `codemagic/lasttide`: `lasttide-testflight`
(downloads the export, numbers the build after the latest TestFlight one, signs, uploads) and `lasttide-iap`
(`Tools/appstore/iap.py`, creates the in-app purchases; safe to rerun). This repo's `codemagic.yaml` has the same
workflows for the day the key is added to the castaway app. The plan has Mac mini M2 machines only; a Mac can take
several minutes to free up. Only send TestFlight builds when asked.

- **Both sign-ins on iPhone and Android** (one at a time; Settings shows the phone's own first, `Hud.AccountRows`).
  Apple on Android: `AppleAccount` (`UNITY_ANDROID` part) opens Apple's page for the Services ID
  `com.rushingtech.lasttide.signin`, state/nonce hashed from a key in PlayerPrefs `apple.bottle.key`; the stats worker's
  `/v1/account/bottle` checks the token, trades the code for a refresh token, holds both ten minutes (D1 `apple_bottles`,
  migration `Tools/stats-worker/migrations/0001_apple_bottles.sql`), the browser comes back through `lasttide://bottle`
  (manifest) and the game uncorks at `/v1/account/uncork`. Delete account revokes it with the refresh token
  (`Telemetry.DropAppleWeb` -> `/v1/account/apple-web`, kept through the PlayerPrefs wipe, retried at launch).
  Google on iPhone: `GoogleSignIn.PhoneClient` (iOS OAuth client), `Plugins/iOS/LastTideGoogleShore.mm`
  (ASWebAuthenticationSession, polled from `PlatformServices.Update`), PKCE. RevenueCat log in/out runs one at a time.
  Worker tests: `node --test` in `Tools/stats-worker`.
- **Sign in with Google (Android, optional)**: `Platform/GoogleSignIn.cs` + `Plugins/Android/IslandGoogle.java`
  (Credential Manager; the answer is posted back to Unity's thread through its SynchronizationContext; libraries
  in `Editor/GoogleSignInDependencies.xml`). It files purchases under the Google account in the store.
  `ServerClient` is the OAuth web client "Last Tide sign-in (web)" in Google Cloud project
  `rushingtech-lasttide-games`. Delete signs out of it. The stats worker's `/v1/account/apple` needs the secrets
  `APPLE_SIGNIN_TEAM`, `APPLE_SIGNIN_KEY_ID`, `APPLE_SIGNIN_P8`; `/v1/account/erase` deletes an install's statistics.

- **Tides** (`Core/Session.Tides.cs`, tests `TidesTests`, UI `UI/Hud.Tides.cs`): the day's **bottle** on the home beach
  (`BottleWaiting`, `OpenBottle`, node `bottle#0`, placed last in the home populate); the **trading post** turns its stock
  over each rotation (`OffersNow`: four packs from `World.Offers` + `Tides.Stock`, one of `Tides.Rare`, and `mat_<ingredient>`
  from an island already reached); **weather** by the real hour (`Sky`, `ForcedSky` for tests; `DayNight` dims and
  `App/Rain.cs` falls; rain brings fish, a storm doubles finds and edges raiders); **moonlit pools** (`moonpool`, stand only
  at night, placed after `PlanSpot` so no key moves); **companions' jobs** (`PetJob`: carry, finds, watch; never fighting
  strength); the **journal** (island pages and the 14 **feats**, `Tides.Feats`, which `Lookout` also reports; each pays
  doubloons once); **trip grades** (`TripGrade` on the BACK AT card); the **week's tide** after Red Jack (`Tide`).
- **Island Watch widget** (iOS home screen, small and medium): `Session.Shore()` (Core `ShoreReport`) → `Platform/Shorewatch.Post`
  on pause → `Plugins/iOS/LastTideShorewatch.swift` writes it to the app group `group.com.rushingtech.lasttide` → the widget
  `Editor/TidesWidget~/TidesWidget.swift` (the `~` keeps Unity from compiling it) reads it. `Editor/IosCapabilities.AddWidget`
  adds the target (`com.rushingtech.lasttide.tides`) at export. Keep ShoreReport's field names and the Swift `Shore` in step.

## Rules the December 2026 bug hunt left behind (`BugHuntTests` holds them)

- **Payments** (`Session.Store`): every BUY has its own marker with the ids already on the store's list (`IStore.Known`), so a payment is found whatever the
  phone's clock says; `State.paid` notes each delivery. An island that replaces another takes what was paid for along (`CarryPurchases`: cloud save, KEEP THIS
  ONE, START OVER). A second Season Pass is refused, and pays doubloons if it arrives anyway.
- **Clocks**: any new saved real time or day number must be added to `RepairClock` (`Session.World`), or it stands still when a wrong clock is set right.
- **Cloud** (`CloudSave.KnownCopies`): only a copy this device took, kept over or wrote may be written over; a bigger counter alone proves nothing.
- **Panels** are rebuilt on `_dirty`, but never under a finger that is pressing a button (`Hud.TrackFingers`); never destroy a button between press and release.
- **Cards must fit**: the phone canvas is 1080 high. A blocking card scales itself (`Hud.Trip` `fit`), or its only button can end up off the screen.
- `UpdateStory` waits for the radio and for cards; toasts and speech wait for scenes. The hand button stops as soon as its ring is the one stood in: obstacles keep
  the castaway away from most centres. Doorways leave 1.6 m free.
- The water needs the depth texture copied after the opaques (`LastTideRenderer`, `m_CopyDepthMode: 0`), or the sea turns solid when a slow phone drops its AO.

## The flow of a new game (`FlowTests` hold it)

- **The first minute**: movie, one line, a 3 s arrival shot with the stick already on screen, then the hatchet. Two stone piles stand between the beach and the camp. No tutorial line stops
  the game; lines that only explain go by themselves. A finished station doesn't pop its panel open (`Hud.JustBuilt`). The hand button walks to what the guide asks for within 32 m, so tapping
  only that button plays the opening: keep it so.
- **`GameState.pace`** 2 = a game begun since this change: extras (season, trading post, journal, shop) wait for Old Tomas (`Settled`), the first morning is six minutes longer. Older saves keep 0.
- **`Session.Aside`** (`Session.Errands.cs`) is what the guide card says and the arrow shows between the story's steps: the bottle, a call to tune in to, and while the story waits for a level the
  next island plan, improvement or workshop. A new level gate must go into `LevelGate`.
- Experience pays exploring (first landing 40, plan 50, improvement 80) above woodcutting (2). At camp everything pays from the storage too (`CountAll`, `Pay`), and a harvest that doesn't fit goes into it.
- **`WhileAway`**: four real hours away regrow the home island and fill the rain catcher. It never takes anything.
- A blow after a dodge lands half as hard again (`Player.Dodged`).
- When a cost goes down, a save may already have paid the old one: `CanDeliver`/`Deliver` finish such a blueprint.
