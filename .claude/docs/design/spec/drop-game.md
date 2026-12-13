# Spec: Drop Game (generic logic, theme packs, server-seeded landing)

**Status:** decided 2026-10-08. Builds on `live-games.md` (engine, `ILiveGame`, `GameSession`) and `widgets-overlays.md` (row 12, `drop_game`). Replaces plan item S082. Benchmark: `benchmarks/drop-game.md` (every slice below comes from a row there).
**Owner words (2026-10-07):** "i like the drop game to be interchangable with other assets or versions, so make the logic generic and configurable and make the assets responsive and dynamically changable. for example i like a birds nest with an eagle that drops 'meat' (the user) to the nest... this is not now but needs to be prepared for" / "give the lucky feather holder more drop luck" / "look at PixelPush for their config options to see what we can onboard" / "do we calculate the random path with a seed or something? how do you intend to do this server side and how much would this cost saas?"

**Owner words (2026-11-27), verbatim:** "i told you to look at the source from godinggarden, and it does not work. the game needs to have a continuous cycle, the game is active for 90 (configurable) seconds and everyone can drop if they want, the game automatically closes after the 90 seconds after the first !drop command and then waits for the first new !drop command  (with a configurable rate limit before it can start again). the scores need to be counted across all streams to get a publicly accessible scoreboard per streamer and globally. everyone on twitch is familiar with https://www.pixelplush.dev/ so take what they do and apply our seeded luck option and make sure all their configuration options are there. as it stands using !drop does nothing in my overlay"

Items marked "default, owner may change" are open in `questions.md`; the default ships until the owner answers.

## 1. Split: game logic, theme pack, overlay

| Part | Owns | Never owns |
| --- | --- | --- |
| `DropGame` (`ILiveGame`, server) | spawn, seed, landing, score, luck, modes, payout | any pixel, image name, sound or colour |
| Theme pack (data) | art, sounds, anchors, motion style, labels | any rule, odds or payout |
| Overlay widget `drop_game` | animate a path from a seed, draw the pack, scale to the stage | deciding where a drop lands |

The logic reads only a `DropRules` record from `GameConfig.ConfigJson`; the pack is chosen by id and never read by the server except for its manifest `kind` and `stage` size. A new pack therefore needs no server edit and no new `ILiveGame`.

## 2. Server-seeded landing (answers: seed? server side? cost?)

Decision: yes, a seed. The server decides the result. The client only animates.

Per drop, in `DropGame.OnInputAsync`:

1. Draw a 64-bit `seed` from the CSPRNG (`IGameRandomizer`, new member `NextUInt64`). Production stays CSPRNG; tests use a fixed fake, so the same input gives the same seed.
2. Run a seeded generator (splitmix64 to seed xoshiro256**, integer math only) over the seed to get: spawn x, sway phases, wind gusts, and the landing offset `u` in [-1, 1].
3. Apply luck (section 6) to `u`, then `landingX = reflect(target + u * spread)`: a landing past 0 or 100 is folded back off the edge, never clamped (clamping piled landings on the edge). A `spread` setting below 10 is raised to 10. Score = `100 * (1 - |landingX - target| / halfWidth)` clamped to 0..100 (S-DROP-SCORING). The spawn is kept at least 20 track units sideways from the landing (section 11).
4. Send one frame `{kind:"drop", dropId, seed, spawnX, landingX, score, hit, startedAt, flightMs, user, image, boosted}` to the overlay.

The client builds its path from `seed` (cosmetic sway and wind only) and is forced through `spawnX` at t=0 and `landingX` at t=flightMs: path(t) = lerp(spawnX, landingX, ease(t)) + sway(seed, t) * envelope(t), with envelope(0) = envelope(1) = 0. A float difference between C# and TypeScript can only change the sway, never the landing. The client never reports a result back. Chat and payout use the server number.

Replay: the persisted row holds `seed`, config snapshot id and `landingX`. A test re-runs the generator from the seed and must get the same `landingX` (this is the audit and bug-report tool).

Measured per drop (2026-11-26, `DropCostTests`, 100,000 drops, release-agnostic debug test run): seeded flight 0.21 us CPU, frame JSON write 10.0 us CPU, wire frame 157 bytes. The table below is the older design estimate; the CPU and bytes rows are replaced by this line (both come in under the estimate).

Cost per drop (design estimate):

| Item | Value | How derived |
| --- | --- | --- |
| In-flight state in memory | about 200 bytes | seed 8 B, user id 16 B, name about 16 B, image ref about 40 B, times 16 B, landing 4 B, plus object overhead |
| Wire frame | about 250 bytes JSON | one frame per drop, one per round result |
| CPU on the server | about 20 microseconds | one PRNG init and about 8 draws (under 2 us), JSON write about 5 us, hub send about 10 us |
| Persisted row (`GamePlay`) | about 150 bytes | seed, landing, score, stake, payout |
| Server physics loop | none | the server does not simulate frames |

At 100 channels x 50 drops per hour = 5,000 drops/hour = 1.4 drops/second:
- CPU: 1.4 x 20 us = about 28 us per second, which is 0.003% of one core.
- Memory: a flight lasts about 8 s, so about 11 drops in flight = about 2 KB for all channels.
- Egress: 5,000 x 250 B = 1.25 MB/hour = 30 MB/day = about 0.9 GB/month.
- Storage: 5,000 x 150 B = 750 KB/hour = 18 MB/day = 6.6 GB/year; keep detail rows 90 days (about 1.6 GB), then keep only a per-player best score.
- Money: the increment is below the noise of the base host. The drop game needs no extra server, no tick loop and no extra service. The cost grows in a straight line with drops; 10x the drops is 10x of the numbers above, still not a sizing factor.
- Rejected: simulating physics on the server at 60 Hz. It costs a tick loop per channel and gives no fairness gain, because the outcome is already server-decided.

SaaS note: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. The numbers above apply equally to a self-hosted box.

## 3. Game rules (all configurable, `DropRules`)

Stored in `GameConfig.ConfigJson` (`drop_game` row, `GameService.cs:59`). All keys have in-code defaults and are validated on save; none is baked into the pack.

| Key | Meaning | Default | In PixelPlush |
| --- | --- | --- | --- |
| `mode` | single, group, queue, raid | single | yes (see section 5) |
| `spread` | half width of the landing range, in stage units | 960 | no |
| `target_x` | fixed target position, or `random` | random | yes |
| `win_radius` | stage units counted as a hit | 10 percent of spread | no (score only) |
| `flight_ms` | drop time from spawn to land | 8000 | no |
| `payout_multiplier` | existing column | 2 | no |
| `luck` | section 6 | see there | no |
| `physics` | wind amount, sway amount, collisions on/off | wind 0.4, sway 0.5, collisions off | partly (PenguinDrop windyFloat) |

## 4. Theme packs

A pack is a folder (or gallery bundle) with `pack.json` plus assets. It is a widget-gallery item of kind `drop-pack` (first-party packs ship in the repo; community packs go through gallery review like any widget).

`pack.json`:
- `id`, `name`, `version`, `kind: "drop"`, `author`, `license`, `credits[]`.
- `stage`: reference stage `{w:1920, h:1080}`. All coordinates are in stage units.
- `motion`: `carrier` = `attached` (parachute on the item), `flyover` (a carrier crosses and releases), or `none` (item falls bare); `releaseAt` for flyover; `sway`, `windSensitivity`.
- `slots` (each: `src` svg or png @2x, `anchor`, `size`, optional `z`):
  - `background`, `foreground` (optional layers; PixelPlush BACKGROUND and CLOUDS map here)
  - `carrier` (parachute, eagle)
  - `payload` (frame the viewer image sits in: a plain circle, a piece of meat)
  - `target` (grass target, nest) with `hitbox` = the scoring band
  - `landed` (what remains: seedling that grows with score, a catch in the nest) with `growWithScore`
  - `effects[]` (splash, feathers) and `sounds{ spawn, land, hit, miss }`
- `labels`: name tag style, font, colour tokens.

Shipped packs:
1. `parachute` (default): carrier `attached` parachute, payload = viewer image, target = grass band, landed = seedling that grows with score. This is the SeedlingDrop and PixelPlush Parachute shape.
2. `eagle-nest` (prepared by S-DROP-PACK-EAGLE): carrier `flyover` = an eagle that enters from the side, flies to the server's `spawnX` and releases; payload = meat shape holding the viewer image; target = nest at `target_x`; landed = meat in the nest, a miss = meat falls past with a small splash or thud. Same rules, same frames, different `pack.json` and art. No server code differs.

Swap: the channel setting `pack_id` changes in the dashboard. The server pushes `pack.changed {packId, manifestUrl}` over the existing widget event channel. The overlay preloads the new manifest and assets in the background and swaps at the next idle moment (no drop in flight); no reload and no new browser-source URL. A pack that fails to load keeps the old one and reports the error to the dashboard inbox. Pack assets are served through the widget asset route; an uninstalled pack falls back to `parachute`.

## 5. Responsive assets and play modes

Responsive: the overlay draws into the stage (1920x1080 units) and scales by `min(width/1920, height/1080)` (fit) or `max(...)` (fill, a pack setting). A `ResizeObserver` rescales live; there is no pixel constant in the widget code. Text uses stage units. SVG is preferred; PNG must be @2x. Check: a 1280x720 and a 3840x2160 browser source show the same layout.

Round cycle (owner decision 2026-11-27, replaces the old `single` and `group` modes):
- No round runs. The first chat `!drop` opens a round by itself and that drop flies at once. No mod starts it.
- The round stays open `round_s` seconds (default 90). Every viewer may drop once in it. Each drop flies at once. A drop is free.
- The round closes by itself `round_s` after the first drop and the results frame is sent.
- After it closes, a `!drop` opens nothing until `restart_cooldown_s` (default 30) has passed. The next `!drop` after that opens the next round.
- A round opens only when the channel has an overlay that shows the `drop_game` widget, and the `drop_game` game is on. Placing the widget is the opt-in: the `drop_game` row is seeded on, and a channel seeded before the game existed gets the row on first use.
- The self-started round posts no "is open" and no summary line in chat. Scores in chat come from `announce_enabled` and the score commands (section 10).
- Engine: `LiveGameManifest.AutoStartOnInput`, `LiveGameTiming` (`round_s`, `restart_cooldown_s`), `LiveGameEngine.TryAutoStartAsync` under a per-channel start gate.

Other modes (`mode`):
- `queue`: mods use `!queuedrop` to collect and `!startdrop` to release (PixelPlush parity); `!resetdrop` cancels and refunds.
- `raid`: a raid starts a group round for `raid_window_s` (default 30).
- Triggers: chat command (`command`, default `!drop`), channel-point redemption (`redeem_cost`, group variant `redeem_group_cost`), bit cheer (`cheer_min_bits`). Drop arguments: emoji, `me` (avatar), channel emote. The server builds the image URL itself from fixed patterns only: the viewer's Twitch profile image, the Twitch emote CDN for an emote fragment of the message, and twemoji for an emoji. A viewer can never supply a URL, so there is no fetch proxy and no SSRF surface. (Decision 2026-11-27, replaces "the server fetches and caches the image": the overlay runs in the streamer's OBS, never in a viewer's browser, so a cache protected no viewer, and the chat and feather overlays already load the same CDN images.) The frame carries `image: { src, round }`; null means the pack's own payload art.

## 6. Luck boost (any stored value, Lucky Feather is one example)

Stoney, 2026-11-25, verbatim: "And the lucky feather is specific for my channel. So there needs to be a universal way to assign a certain stored value to increase the seed's chance of landing. Whatever, figure it out."

The boost is channel data, never a number or a key in code. No channel gets a luck source by default.

- Setting `luck.sources[]`, empty by default. Each entry is `{ label, kind, key, path, boost, badge }`:
  - `kind: "storage"`: a channel storage key (the store scripts and bundles write, `IScriptStorage`), and `path` is the JSON path in that value to a viewer id or a list of viewer ids. Example: the Lucky Feather bundle stores `feather.holder`, path `$.userId`.
  - `kind: "record"`: the viewer has a `Record` row of type `key` (optional `path` and expected value in its `Data`).
  - `kind: "role"`: the viewer has a platform role (`vip`, `subscriber`, `moderator`) or sub tier `key`.
  - `boost` 0 to 1. `badge` is an optional image ref drawn on the payload.
- A bundle that owns a stored value adds its own source on install and removes it on uninstall. Installing the Lucky Feather bundle adds `{label:"Lucky Feather", kind:"storage", key:"feather.holder", path:"$.userId", boost:0.25, badge:feather}`. That is how Stoney's channel gets it, and any channel that installs the bundle gets the same. Any streamer can add or edit an entry by hand in the drop settings form.
- Rule: at drop time the engine checks every source for the dropping viewer, adds the matching boosts, and caps the sum at `luck.max_boost` (default 0.6). The seeded offset is pulled toward the target: `u' = u * (1 - boost)`. The seed and RNG stream are unchanged, so replay stays exact (the persisted row holds `boostApplied` and the matched source labels).
- The frame carries `boosted:true` and the matched badges; the overlay draws them on the payload so the effect is visible to everyone (rule: consequences are visible).

## 7. State after an overlay reload (seed provider)

The overlay keeps no authority. On connect (and on every reconnect) it calls hub method `GetDropState`. The server answers from the live session snapshot (`GameSession.StateJson`, `live-games.md` D9):
`{serverNow, packId, target, rules, flying:[{dropId, seed, spawnX, landingX, startedAt, flightMs, user, image, boosted}], landed:[{dropId, user, image, landingX, score}]}`. There is no on-stream leaderboard (section 11); scores live in section 10.
The client sets its clock offset from `serverNow`, recomputes each flying path from its `seed` at `t = serverNow - startedAt` (so the animation resumes mid-air at the right place), and redraws `landed`. Landed items persist for `landed_ttl_s` (default 90, PixelPlush refresh timer) or until `!cleardrop`. The seed is the state: nothing else has to be stored in the browser.

## 8. Settings mapped from PixelPlush

Source: Parachute Drop setup form, https://www.pixelplush.dev/twitch.html?type=parachute (read 2026-10-08).

| PixelPlush name | Meaning | PixelPlush default | Ours (key) |
| --- | --- | --- | --- |
| Twitch channel name | which channel the overlay serves | empty | yes (implicit: the widget is per channel) |
| Choose game | which game | Parachute Drop | yes (`drop_game` is one game; others are other `ILiveGame`s) |
| Choose theme | visual set | first in list | yes (`pack_id`) |
| Background | draw the backdrop | on | yes (pack slot `background`, `show_background`) |
| Clouds | draw the clouds | on | yes (pack slot `foreground`, `show_foreground`) |
| Hide until drop | overlay invisible when idle | off | yes (`hide_until_drop`, default on, matches drop_game.vue) |
| Score in chat | post the score to chat | off | yes (`announce_enabled`) |
| Chat announcement message format | text with USERNAME and POINTS | "USERNAME landed for POINTS!" | yes (`announce_template`, ours uses template variables, never a bare token) |
| Bit cheers | bit cheer starts a drop | off | yes (`cheer_min_bits`) |
| Enable drop via chat | allow the chat command | on | yes (`chat_enabled`) |
| Chat command | the command word | !drop | yes (`command`) |
| Sound volume | effects volume 0-100 | 25 | yes (`sound_volume`) |
| Notification volume | alert volume 0-100 | 25 | yes (`notification_volume`) |
| Channel point cost | redemption price | 0 (off) | yes (`redeem_cost`) |
| Channel point cheers | redemption cost, cheer variant | 0 | yes (`redeem_cheer_cost`) |
| Channel point group drop | redemption cost, group | 0 | yes (`redeem_group_cost`) |
| Refresh timer (secs) | landed items stay this long | 90 | yes (`landed_ttl_s`) |
| Time til ready (secs) | wait before the next round can open | 0 | yes (`restart_cooldown_s`, default 30) |
| (round length) | how long a round stays open | n/a | yes (`round_s`, default 90) |
| Raid drop timer (secs) | raid starts a drop | 0 (off) | yes (`raid_window_s`) |
| Group drop only | no single drops | off | yes (`mode = group`) |
| Set target pos (screen %) | fixed target position | empty (random) | yes (`target_x`) |
| Character picker (cake icons) | choose the dropped item | first | partly (`default_image`; per drop the viewer picks with arguments) |
| Premium add-on and bundle price | paid themes | n/a | no (paid theme market is not-doing, benchmark row) |

All of these live in one dashboard settings form built from the generic settings schema (`WidgetSettingsSchemaProvider`), saved to the `drop_game` `GameConfig`. Wording of labels comes from locale keys, not from code.

## 10. Scores across streams and public scoreboards (S-DROP-SCORES, S-DROP-BOARD)

- Every landed drop is stored with its score (2 decimals, PixelPlush shape), the viewer, the channel and the time. It is kept across streams. Both migration sets get the change.
- Public scoreboard per streamer and one global board, readable without sign-in. Periods: Recent 12 h, Recent 24 h, Weekly, Monthly, All time.
- Chat score commands: `!droptop`, `!drophigh` / `!dropbest`, `!droplow` / `!dropworst`, `!droprecent` (24 h). Cooldown 2 s.
- Mod commands from PixelPlush (`!queuedrop`, `!startdrop`, `!resetdrop`, `!cleardrop`) and every PixelPlush setting in section 8 land in S-DROP-CONFIG.

## 11. Game types, no on-stream board, spread of the drops (Step 2 of the overlay fix, 2026-11-27)

**Owner words (Stoney):** "the landing does not feel random, they all seem to land straight down"; remove the on-stream Drop leaderboard; one Drop Game widget with two types, Coding Garden and PixelPlush.

**Leaderboard removed.** The overlay draws no board, no board title ("Nailed it.", "Nobody hit it.", "Called off.") and no `boardAnchor`. A saved `boardAnchor` value is never read; it stays in the stored settings and does nothing. Kept: permanent scores (section 10), the public scoreboard page and API, the score chat commands, `announce_enabled`.

**Game type.** The widget setting `gameType` is `seedlingdrop` (Coding Garden) or `parachute` (PixelPlush). A missing value means `parachute`: the widget that exists today is PixelPlush. Widget ids do not change. The server logic, the frames and the scoring are the same for both types; only the overlay drawing and the type settings differ.

| Key | Shown for | Meaning | Default |
| --- | --- | --- | --- |
| `gameType` | both | the type picker | `parachute` |
| `hideAfterMs` | both | how long the finished round stays on screen | 12000 |
| `accentColor` | both | accent colour | channel colour |
| `pack_id` | PixelPlush | the PixelPlush theme pack. Legacy unprefixed key, kept so saved settings keep working | `parachute` |
| `seedlingdrop_pack_id` | Coding Garden | the Coding Garden theme pack | `seedlingdrop` (a Coding Garden round never loads a parachute pack) |

Rules: one settings dictionary. Shared keys plus type-prefixed keys (new per-type keys are named `<gameType>_<name>`). The form shows the shared keys and the chosen type's keys (`showWhenKey` / `showWhenValue` on a schema field). A field that is hidden keeps its saved value, so a switch to the other type and back loses nothing. The overlay pins the type when a round opens; a switch made during a round applies when that round has ended. Each type has its own theme (the `data-game-type` attribute on the widget root selects it). Open item: the server does not read widget settings, so the pin lives in the overlay for now; a server-side pin needs the type in the `round_open` frame (follow-up with Step 4).

**Why drops looked straight down (found with tests).** Frames reach the overlay intact: `LiveGameSeedProvider` replays the stored `round_open` and newest drop payloads unchanged (a reloaded page only gets those two frames, so it shows only the newest drop). The causes were in the numbers: spawn and landing were independent, so many drops travelled under 20 track units sideways (a slant that reads as vertical over a long fall); a landing past an edge was clamped, so with a target near an edge a large share of landings sat exactly on 0 or 100; a saved `spread` of 1 puts every landing on the target. Fix in `DropFlight.Compute` and `DropGame.Spread`: when the spawn is closer than `MinTravel` (20) to the landing, draw 3 of the seeded stream redraws it uniformly from `[0, landing - 20]` and `[landing + 20, 100]` (no spike of drops at exactly the minimum travel); the overlay falls back to a fixed 25 unit offset if a frame has no usable `spawnX`; landings reflect off the edges; `spread` has a floor of 10. Same seed still gives the same path. Both game types share the rule.

**Server-side bump simulation (built in Step 4a, 2026-11-28).** `DropBumpSimulation` (`Infrastructure/Games/Catalog/`) is a pure function. The network read of github.com/CodingGarden/SeedlingDrop was not part of this pass; the rules are the ones in this section, kept in named constants, and any rule read later from the original only changes the constants or one branch.
- Contract (no TypeScript port is built: the server frame carries the resolved result, so the overlay never re-simulates; the contract binds the C# only): integer maths only. Positions are tenths of a track unit (0..1000). Time is 60 Hz ticks: a drop falls `FallTicks` = 180 (3000 ms), a bumped drop reaches its seeded landing at `BumpTick` = 135 (2250 ms). Milliseconds are `ticks * 1000 / 60`, truncated. `SizeTenths` = 60 (6 units), `MaxBumps` = 8.
- Input: the round's drops in arrival order (`seed`, `spawn`, seeded `landing` from `DropFlight`, luck boost already applied). The game has no clock, so the arrival order is the arrival (one drop per `ArrivalGapTicks` = 60); no time-based collision exists.
- Rule: a drop landing within `SizeTenths` of a drop that already rests is pushed to `rest +- SizeTenths`, away from it (an exact tie goes right when bit 0 of `seed XOR roundSeed` is 1, else left), reflected off the edges (period 2000, integer), and checked again, at most `MaxBumps` times. If it still overlaps, it rests at the free spot nearest its seeded landing (scan outward in steps of one tenth, the lower x first at each distance; free = at least `SizeTenths` from every resting drop). The first drop is never moved. The same drops in another order can rest elsewhere.
- Round seed: the session id as 32 hex digits (no dashes), first 16 and last 16 as two 64-bit big-endian numbers, XOR-ed (`DropBumpSimulation.RoundSeed`).
- Score: `DropGame` runs the simulation over all drops of the round on each drop and takes the LAST result. The FINAL position is `landingX`, `landed`, the stored `drop:<user>` value, the distance and the score. This replaces the old statement that the bump never changes `landingX`. The seeded landing stays in the frame as `rawLandingX`. The round's inputs are kept in the state bag key `dropInputs` (`seed,spawn,landing;...` in tenths).
- Frame fields (all additive, the old overlay ignores them): `rawLandingX`, `bumped`, `flightMs` (3000), `path` = `[{t, x}]` (2 waypoints, 3 when bumped: spawn at t 0, seeded landing at 2250, final at 3000; x in track units).
- Tests: `DropBumpSimulationTests` pins hand-worked vectors (round seed 0, landings 500/500/530 give 500/440/560; tie direction; edge reflection 20/20 gives 20/80; path waypoints; round seed hashing) plus property tests (inside 0..1000, deterministic, order dependence, no overlap with room to spare). `DropGameTests` covers the bumped frame and the score from the final position.

**Coding Garden renderer (built in Step 4b, 2026-11-28).** The original `client/app.js` (CodingGarden/SeedlingDrop, branch `master`) was read. The overlay does NOT re-simulate bumps: the server frame carries the resolved `path`, so the TypeScript port of `DropBumpSimulation` and its golden file are dropped from the plan (nothing in the page needs them). The `seedlingdrop` type is the same `drop_game.vue` with its own pack (`DropPacks/seedlingdrop/`, default of `seedlingdrop_pack_id`; no carrier, no sway) and follows `path` at a steady fall (`flightMs`).

| Original rule | Where |
|---|---|
| Drop = seed image, or emoji / `me` avatar / emote picture (via image proxy) | per-drop frame `image`; seed art otherwise |
| Random x spawn, y -200, velocity y 2..7, x +-10, no gravity | server `spawnX` + `path`; steady linear fall over `flightMs` |
| Side-edge bounce (velocity.x flips) | server `DropBumpSimulation` edge reflection, in `landingX`/`path` |
| Drop-vs-drop AABB bump (swap x velocity) | server bump (rest +- 6 units); shown by the waypoint at 2250 ms |
| Landing on the page bottom; target is the page middle, score by distance, 0 outside | server score from the final `landingX`; target marker (grass) at `target` |
| Seedling grows after landing, height score x 1.5 px, name font score/100 x 2.5 rem | pack `growWithScore`, `growMs` 1500; name `max(24, score x 0.4)` px |
| Names outlined | pack label tag `outline` |
| Leader board, high-score server, per-user lock, 90 s removal | skipped: board is removed by decision; scores/locks are server-side; `hideAfterMs` hides the round |

Six rules: names are at least 24 px, no text under 18 px, outline contrast >= 4.5:1 and no board DOM are asserted by `dashboard/scripts/drop-render-check.mjs` (4 themes, plus the PixelPlush type and a mid-round switch).

**Server-side game type pin (built in Step 4a).** `LiveGameEngine.StartAsync` reads the drop widget's `gameType` setting once, through `ILiveGameOverlayResolver.ReadSettingAsync`, into the round state bag (`gameType`) before the game opens. `DropGame` puts it in the `round_open` frame (`gameType`; `parachute` when missing or not one of `parachute` / `seedlingdrop`). A settings change during the round does not touch the bag, so the round, the late-page replay in `LiveGameSeedProvider` (it replays the stored open frame) and every drop keep the type; the next round reads the setting again. `drop_game.vue` prefers the frame's `gameType` over its local pin. Renderers for both types are Step 4b/4c.
**PixelPlush settings from minified code.** The PixelPlush rules were read from minified code. A rule or setting that cannot be read with confidence is skipped, with the reason recorded next to it in the slice that skips it; nothing is guessed.

## 9. Testing rules for the slices

- Seed: same seed and rules give the same `landingX` in C# (unit). No TypeScript port exists (the frame carries the resolved `landingX` and `path`); the render check asserts the drawn path ends at `landingX`.
- Luck: with boost 0.25, over 10,000 seeded drops the mean distance of a holder is lower than a non-holder by the expected factor; boost 0 gives identical results to no holder.
- Pack swap: an E2E swaps `parachute` to `eagle-nest` with a drop in flight; the flight completes in the old pack, the next drop uses the new one, no reload happens.
- Reload: an E2E reloads the overlay mid-flight and the drop resumes at the computed position.
