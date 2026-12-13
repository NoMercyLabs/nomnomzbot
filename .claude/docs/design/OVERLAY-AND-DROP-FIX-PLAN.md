# Plan: fix the overlays and `!drop`

Date: 2026-11-27. Status: **partly built (2026-11-28), not deployed.** Local gates passed. Open: overlays other than Chat Box, the lasting off-stream warning, the "OBS could not be moved" notice, the drop render check, real OBS tests, and the live database rollout (needs Stoney's yes on the Chat Box look). Nothing on the live box changed.

## Stoney's answers (verbatim)

> "the permanent scoring stays, but the overlay blocks the stream so it's annoying. and yes. i am taking this plan with me to another session with usage"

- The permanent scores stay. Only the board on the stream goes, because it blocks the stream.
- "Yes" is read as approval of the plan and of the three position points. The questions were asked together.
- The limits in "What approval allows" still apply.

## For the session that builds this

**Rules**

- Never change widget ids. Never change custom widgets. This includes Kitte's "Timer", moehdev's "Chat", BSOD, Feather Alert, Leaderboard, Logo badge, Spotify NowPlaying, Twitch Chat Overlay and the custom Raid Recap.
- Live data is read only until Stoney approves the Chat Box look.
- Send test events only while the channel is offline.
- Do not post chat as Stoney without a yes.
- Deploy only when Stoney asks.
- The old rule "Drop Game uses our own art" was set aside by Stoney with a VETO.

**State at hand-off**

- Branch `master` at `4106500a5`. CI is green.
- The box runs `470a449f6`. Two later fixes are not deployed: the image error status and the widget upgrade retry.
- This plan file is **not committed**.

**Where the code is** (paths under `server/src/`)

| Subject | File |
|---|---|
| Design size added to settings | `NomNomzBot.Infrastructure/Widgets/WidgetService.cs`, `EffectiveSettingsAsync` |
| Design size growth | `NomNomzBot.Infrastructure/Content/Widgets/FirstPartyWidgetObsSizing.cs` |
| Whole-page shrink | `NomNomzBot.Api/Controllers/OverlaySdkController.cs`, `applyFit` |
| Shared theme and page shell | `NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-theme.css`, `NomNomzBot.Api/Controllers/OverlayHostController.cs` |
| OBS resize on a settings change | `NomNomzBot.Infrastructure/Obs/ObsWidgetSourceResizer.cs` |
| OBS add, place and on-stream check | `NomNomzBot.Infrastructure/Obs/ObsOverlayInstallService.cs`, `ObsControlService.cs` |
| Game start and wait time | `NomNomzBot.Infrastructure/Games/LiveGameEngine.cs`, `LiveGameOverlayResolver.cs`, `NomNomzBot.Application/Games/ILiveGame.cs` |
| Late-page replay | `NomNomzBot.Infrastructure/Games/LiveGameSeedProvider.cs` |
| Drop widget and its settings | `NomNomzBot.Infrastructure/Content/Widgets/Assets/drop_game.vue`, `FirstPartyWidgetCatalogue.cs` |
| Drop spec | `.claude/docs/design/spec/drop-game.md` |
| Planned drop slices | `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`, `S-DROP-*` |

Update the drop spec and the slices to match Part C before building it.

**Live ids**

- Kitte's channel: `019f292e-7327-741f-85e1-44ff086a42e8`. Stoney's channel: `019f146e-8303-71ef-b698-18d1098d7d7e`.
- Kitte's Chat Box widget: `019f815a-5a71-763e-a10f-e66386fd237d`. Kitte's Drop Game widget: `01a21e5f-6f10-7bae-92a5-e826c26981e2`.
- An earlier backup table is `_bak_widgets_20261119`. Take a new backup.

**Original game sources:** SeedlingDrop is at github.com/CodingGarden/SeedlingDrop (`client/app.js` is the game). Also see CodingGarden/ChristmasDrop, which has not been read. PixelPlush is at https://www.pixelplush.dev/twitch.html?type=parachute with the code file `parachute.min.js`.

## The request (Stoney, verbatim)

> "plan this out, all of them are illegible on stream, they don't anchor correctly so they move around when resizing or changing other settings. the theming is terrible and they just don't work. kitte had to update her version which worked perfectly because it was also affected by the root css... give me a plan to fix all of them directly in the database"

> "i just typed !drop in her chat and it's not showing, i want a plan, not a chat message"

## Part A: `!drop` in Kitte's chat

### What happened

Times are UTC. Stoney typed all three messages in Kitte's chat.

| Time | Event |
|---|---|
| 19:34:22 | First `!drop`. The server **started** a 90 s round. |
| 19:34:39 | The Drop Game overlay page loaded for the first time. This was 17 s late. |
| 19:34:46 | Second `!drop`. The round was still running. This player was already in it. |
| 19:35:52 | The round ended. |
| 19:36:20 | Third `!drop`. **No new round.** |

- The third `!drop` came 28 s after the end. The default wait is 30 s. It was 2 s too early. The bot said nothing.
- The log window from 3 hours before the check shows one load of this overlay page: the one at 19:34:39.
- One overlay connection closed at 19:40:25 after 345 s. Its start time matches that page load. The match is by time only.

### Causes

1. **Proven in the code:** a round starts even when no overlay page is open. The server only checks that the widget is installed and on, that the game is on, and the 30 s wait. The code comment says the overlay must be shown. The code does not check that.
2. **Proven in the code and times:** a refused `!drop` gives no answer.
3. **The reason nothing showed (Stoney, verbatim):** "kitte did not commit the studio mode transition after loading the source... this is a shortcomming of the bot"
   So the source was loaded in OBS Studio Mode, but it never went to the stream. The page can load and connect while the viewers see nothing.

### What the bot misses

From reading the code:

- The bot can already read whether Studio Mode is on. It can already run the transition.
- It can already ask OBS whether a source is on stream (`GetSourceActive`).
- Adding or placing an overlay does not check any of this. It reports success even when viewers cannot see the overlay.
- The live game does not check it either.

### Steps

1. Test in a real OBS with Studio Mode on: add a source, do not run the transition, and record what OBS answers. Do this once with "duplicate scene" on and once with it off. Not tested yet.
2. After adding or placing an overlay, the bot checks that it is on stream. If it is not, the dashboard says: "Added, but not on stream yet. Run the Studio Mode transition." It has one button: **Send to stream**.
3. The bot never runs the transition by itself. A transition also sends every other change in the preview to the stream.
4. The dashboard shows the same warning on the overlay and on the OBS page for as long as the source is not on stream. A source in a scene that is not live right now is normal, so the text must say which case it is.
5. A game starts only when its overlay is connected and, if the OBS bridge is connected, on stream. Without the bridge, a connected overlay is enough. If the game cannot start, the bot warns the streamer. A dashboard preview does not count.
6. When `!drop` is too early, the bot answers once per wait: "Next drop in 2 s."
7. Each step gets a failing test first.
8. Prove it on the real stream: skip the transition and see the warning. Press **Send to stream**, type `!drop`, and see the parachute.

All of this is bot code. A database change cannot do it. It needs a deploy.

**For Kitte right now:** run the Studio Mode transition. Then type `!drop` again.

## Part B: all overlays

### Cause

This comes from reading the code. Nobody has rendered it yet.

- The server gives each built-in overlay a design size.
- The page then shrinks the **whole** overlay to fit the OBS source.
- More messages, a bigger font or bigger margins make the design size grow. So the overlay shrinks and moves.

Kitte's Chat Box, if the OBS source is 660 x 796 (the real size is not known):

| Messages | Zoom | Text size |
|---|---|---|
| 5 | 0.90 | 23.4 px |
| 8 (Kitte's setting) | 0.58 | 15.2 px |
| 12 | 0.40 | 10.3 px |

Kitte's older version probably broke from this same shared shrink. The shrink also hits old versions. This was not replayed.

Chat Box also has two theme settings that fight each other. Some text has a fixed 12 px size.

### Position and size

Stoney, verbatim:

> "what i want from widgets is to obey their current position and use the anchor + canvas bounding box to get to the new size if it changes"

**Today:** when settings change the size, the bot sends OBS only a new width and height. It never reads where the source sits. So OBS grows it from its own alignment point, not from the widget's anchor. This is read in the code, not tested in OBS.

**New behavior, for each scene that holds the source:**

1. Read the current position, scale, crop and alignment from OBS. Read the canvas size.
2. Find the anchor point of the box as it is on screen now. For `bottom-left`, that is its bottom-left corner.
3. Keep that point exactly where it is. This includes a position that was set by hand.
4. Grow or shrink from that point. Keep the scale that was set by hand.
5. The canvas is the limit. The box never grows past a canvas edge.
6. If the wanted size does not fit, use the room there is. The text does not shrink. Lists show fewer lines.
7. Inside the page, the content sticks to the same anchor.

**Example:** Chat Box has the anchor `bottom-left`. More messages are set. The bottom-left corner stays still. The box grows up. It stops at the top of the canvas.

**Confirmed:**

- The margin setting counts only for the first placement. After that, the OBS position wins.
- A box that already crosses a canvas edge is not moved. It only does not grow further that way.
- Without the OBS bridge, the bot cannot read the position. Then only point 7 works, and the dashboard says so.

**Not checked:** rotated sources, grouped sources and OBS bounding box modes.

This is bot code. It needs a deploy. A database change cannot move or measure an OBS source.

**Tests:** each anchor, a hand-set position, a hand-set scale, a crop, and growth past each canvas edge. Each test fails first. Then prove it in a real OBS.

### Rules every fixed overlay must pass

1. The anchor point stays still, as described above.
2. More messages never shrinks text. Extra lines drop off.
3. At 1080p, chat text and names are 24 px or more. No text is under 18 px.
4. Panels are nearly solid. Text contrast is 4.5:1 or more.
5. There is one theme setting. Chosen colors change panel, text and accent in a clear way.
6. Saved settings keep working.

### How to fix it in the database

Each fixed overlay gets a new widget version that carries its own style and turns the shared shrink off. The server code must compile it. Plain SQL cannot. So: compile once per overlay type, then copy the result to every install.

| Step | Work | Done when |
|---|---|---|
| 1 | Reproduce Chat Box locally with 5, 8 and 12 messages and several source sizes. | Screenshots and measured text sizes exist. |
| 2 | Design Chat Box over the stream screenshot. Use Kitte's 10-09 version as the reference. | **Stoney approves the look.** |
| 3 | Build "Position and size". Test that messages, font and source size never move the anchor point. | The test fails before the fix and passes after it. |
| 4 | Back up the widget and version tables. | The backup row counts match. |
| 5 | Try it on Stoney's channel while offline. Then on Kitte's. | Both look right in OBS. |
| 6 | Do the rest in this order: Alerts and TTS Caption. Then Media Share, Stage and Music Player. Then Raid Recap, Drop Game and the others. | Each type passes the six rules. |
| 7 | Write to all installs while each channel is offline. | Every install points at the new version. |
| 8 | Put the same code in the repo. | A new install gets the fix, and an update does not undo it. |
| 9 | At the next deploy, remove the shrink from the shared code. | The live overlays still pass the six rules. |

**Undo:** point the widget back at its old version.

**Not checked:** how an overlay that is already open learns that it must reload.

### Scope

- 325 live widgets: 311 built-in and 14 custom.
- 49 of them are audio only.
- The other 262 cover 14 visual types. This number includes one Chat Box that runs custom code.
- Custom widgets stay untouched.

## Part C: two Drop Game types

Stoney, verbatim:

> "the drop leaderboard needs to be removed, and the codinggarden dropgame is different from the normal pixelpush dropgame, i need both types to be configurable and themable. share settings and handle split setting options"

### Remove the leaderboard

- Today the Drop Game overlay draws a board with the 5 best landings or winners. It has its own setting, `boardAnchor`.
- Remove the board, its titles and that setting. A saved `boardAnchor` value is ignored.
- Remove the on-screen leaderboard from the planned slice S-DROP-SCORES.
- **Confirmed:** only the board on the stream goes away, because it blocks the stream. Permanent scores stay, and so do the public web scoreboard and the score chat commands.

### The two types

| | Coding Garden (SeedlingDrop) | PixelPlush (Parachute) |
|---|---|---|
| Movement | Starts above the screen at a random place. Steady speed, no gravity. | Physics with gravity and a speed limit. The fall slows low on the screen. |
| Parachute | None in the code that runs. | Yes. It swings. |
| Walls and bumps | Bounces off the side edges and off other drops. | Has walls and physics bodies. Exact bump rules: not read yet. |
| Target | In the middle. | Set by the theme. It can have a set position. Some themes rock it. |
| After a hit | A seedling and name. A higher score makes both bigger. | Set by the theme, with effects such as particles. |
| What drops | A seed, an emoji, an emote or the avatar. | Theme characters and extras such as pets. |

Coding Garden comes from its full source. PixelPlush comes from searches in its minified code, so that column is not complete.

### Settings

There is one Drop Game widget and one form. The widget id and address stay the same. A **Game type** picker is at the top.

| Shared by both | Only for one type |
|---|---|
| Chat command, round length, wait between rounds | How things move: speed, bounce, gravity, wind, parachute |
| Target position and scoring | Which themes are in the list |
| Luck boost | Theme parts, such as clouds and background, or seedling growth |
| Channel points, bits, raids | Extras that only one original has |
| Score in chat, volumes, hide when idle, how long landed items stay | |

How the split works:

1. The form shows the shared settings and the chosen type's settings. The other type's settings are hidden.
2. A type switch keeps both sets of values. A switch back loses nothing.
3. A switch during a round starts after that round.
4. Each type has its own theme choice.
5. The current widget moves to the PixelPlush type, because it uses the parachute theme. Saved settings keep working.
6. The type list for modes and mod commands (queue, group) is decided in step 1. The target is that both types share them.

### Theming

- Each theme belongs to one type. It sets the art, sounds, sizes and name style.
- Both types use the same color and font settings.
- Each type ships with at least one theme: the Coding Garden seed and seedling, and the parachute.
- The six rules from Part B apply to both types.

### Open design point

Bumps between drops change where a drop lands. The server must still decide every score, including the luck boost. So the server must work out the bumps too. This is not designed yet. Step 1 solves it.

### Steps

| Step | Work | Done when |
|---|---|---|
| 1 | Read all of both originals. List every movement rule and setting. Design the server bumps. | Every PixelPlush setting has a place: shared, one type, or skipped with a reason. |
| 2 | Remove the leaderboard. | A test shows no board during or after a round. |
| 3 | Build the type picker and the split form. | A switch and a switch back keep all values. |
| 4 | Build the Coding Garden type. | It plays like the original next to it, and the same seed gives the same result. |
| 5 | Finish the PixelPlush type. | The same check against its original. |
| 6 | Test both on a real stream. | **Stoney approves each one.** |

This is bot code and a new widget version. It needs a deploy.

## Order of work

1. Part A. It stops an overlay from being invisible without a warning.
2. Part C, steps 1 to 3.
3. Part B, steps 1 to 5.
4. Part C, steps 4 to 6.
5. Part B, steps 6 to 9.

## What approval allows

- Local tests and designs start right away.
- Writes to the live database start only after Stoney approves the Chat Box look.
- A deploy happens only when Stoney asks for it.
