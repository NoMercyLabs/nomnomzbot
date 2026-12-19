# The overlay editor: gaps, design and build order

The order of the slices stands in `../SHORTCOMINGS-EXECUTION-PLAN.md`. Where this file and the plan differ, the plan wins. The decisions at the end are settled in the plan.

## The short answer

- The editor can look at an OBS setup. It cannot change one.
- Of 84 needs: 11 are there, 39 are partly there, 34 are missing.
- The biggest win is close. The server can already move, hide, lock, order and remove layers. No page uses it.
- The first slices make the editor safe. Then it saves. Then it can add things.
- There are 25 slices. They cover all 40 findings, and 28 of the 34 missing needs. The other 6 wait, each with a reason.
- There are 3 decisions for Stoney. They are in part 6.

## How this was checked

- Read: the two inventory files, the plan, all 15 Wissen Studio pictures, and the code.
- Not run: no build, no test, no browser, no real OBS. Speed was not measured.
- "Have" means the code is there. It does not mean it was seen working.

## Short names for paths

- **VE** is dashboard/src/views/dashboard/visual-editor/components
- **PAGE** is dashboard/src/views/dashboard/visual-editor
- **OBS** is server/src/NomNomzBot.Infrastructure/Obs
- **SVC** is OBS/LayoutEditor/ObsLayoutEditorService.cs
- **CTRL** is server/src/NomNomzBot.Api/Controllers/V1/ObsController.cs
- **DTO** is server/src/NomNomzBot.Application/Obs/Dtos/ObsLayoutEditDtos.cs
- **LAY** is server/src/NomNomzBot.Application/Obs/Dtos/ObsSceneLayoutDtos.cs
- **SEED** is server/src/NomNomzBot.Infrastructure/Content/Identity/ActionDefinitionSeeder.cs
- **PLAN** is .claude/docs/design/visual-editor-plan.md, in the nnz-visual-editor worktree
- OVR numbers are in overlay-findings.md. REQ numbers are in over-needs.md.

# Part 1. Every need: have, partly or missing

## Connect and read

- REQ-01 One-step OBS connection: **partly**. There is a check route that gives the reason. CTRL:207-226. There is no guided link from this page.
- REQ-02 Read the whole collection: **partly**. One canvas only. LAY:16-20, OVR-13.
- REQ-03 Show the real setup, with look-only mode: **partly**. A fallback shows Stoney's data. OVR-02, OVR-17.
- REQ-04 Cleanup of the mess: **missing**.
- REQ-05 Guided first setup: **missing**.
- REQ-06 No secrets from source links: **have**. LAY:40-41, OBS/LayoutEditor/ObsInputSettingsPolicy.cs:71-77.

## Scenes

- REQ-07 List, reorder, new, copy, rename, delete: **partly**. Pick only. OVR-11.
- REQ-08 Show on air and preview: **partly**. The page knows the live scene. The list does not show it. VE/SetupEditor.vue:194-196.
- REQ-09 "Go live" on a click: **partly**. The server has it. CTRL:252. This page has no button.
- REQ-10 New game scene from a layout: **missing**. OVR-11.
- REQ-11 Scene tags, and a scene as a layer: **partly**. The canvas draws the inside. The list does not open it. No tags. OVR-32.
- REQ-12 Transition choice per scene: **partly**. Only one choice for all scenes. CTRL:151, CTRL:456.

## Layers

- REQ-13 Drag to reorder: **partly**. Server only. DTO:30, OVR-30.
- REQ-14 Eye and lock: **partly**. Server only for real saves. DTO:24-28, OVR-30.
- REQ-15 Up, down, remove: **partly**. Server only. DTO:30-34, OVR-30.
- REQ-16 Add widget, image or any source: **partly**. Own widgets only. OVR-06.
- REQ-17 Type label: **partly**. An icon, no word. VE/LayerRow.vue:152.
- REQ-18 "Shared" badge: **missing**.
- REQ-19 Group as a layer: **partly**. It has no box of its own. OVR-29.
- REQ-20 Backdrop, Middle, Front: **missing**.

## Canvas

- REQ-21 Canvas the size of OBS: **have**. VE/SetupEditor.vue:560-574.
- REQ-22 Real picture of each source: **partly**. The server can take one. CTRL:540-559. The canvas shows sample film. OVR-07.
- REQ-23 Move, resize, rotate, with a label: **partly**. No rotate. OVR-21.
- REQ-24 Snap with the gap shown: **have**. VE/SceneCanvas.vue:194-221.
- REQ-25 Selecting never changes stacking: **have**. VE/SceneCanvas.vue:384.
- REQ-26 A click picks the small item: **have**. VE/pick.ts:52-82.
- REQ-27 Zoom, fit, minimap, rulers: **partly**. Fit only. OVR-27.
- REQ-28 Safe area and small-screen view: **missing**.

## Inspector

- REQ-29 Click opens settings: **partly**. They are text only. OVR-33.
- REQ-30 Name, place, size, rotate, crop: **partly**. Four number fields. VE/InspectorPanel.vue:73, OVR-21, OVR-22.
- REQ-31 Opacity: **missing**.
- REQ-32 Corner radius: **missing** for real OBS items. The mask changes only the sample. OVR-23.
- REQ-33 Cover, contain, stretch: **partly**. The server accepts the box fields. DTO:57-60. No control.
- REQ-34 Mirror: **partly**. The server accepts the scale. DTO:53. No control.
- REQ-35 Changed dot and reset: **partly**. Reset works on local changes only. VE/InspectorPanel.vue:276-284.
- REQ-36 Same place in every scene: **missing**. OVR-09.
- REQ-37 Pick a real OBS source: **missing**. OVR-06.
- REQ-38 Mask by shape, source or gradient: **missing**. OVR-23.
- REQ-39 Blur: **missing** for real items. OVR-23.
- REQ-40 Shadow, stroke, color, chroma key: **missing**.
- REQ-41 Filters on and off: **partly**. The server can. DTO:39. The page shows all as on. OVR-31.
- REQ-42 Blend mode: **partly**. It is read, not shown. LAY:54.
- REQ-43 Text style: **partly**. The server accepts text settings. OVR-08, OVR-33.

## Motion, sound and content

- REQ-44 Comes on and leaves: **missing**. OVR-34.
- REQ-45 Glide between scenes: **missing**.
- REQ-46 Move without a scene switch: **missing**.
- REQ-47 Level and mute: **partly**. On the OBS page only. CTRL:312, CTRL:325.
- REQ-48 Real channel data in a widget: **partly**. The canvas uses sample events. VE/WidgetFrame.vue:33-38.
- REQ-49 Open a widget's code: **have**. VE/SetupEditor.vue:583-588.
- REQ-50 Make a style value a setting: **missing**. OVR-35.
- REQ-51 Own settings per scene: **missing**. OVR-09.
- REQ-52 Block library: **missing**. OVR-35.
- REQ-53 Countdown for scenes: **missing**. It is the open row S-OVL-SCENES, at .claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md:206.
- REQ-54 Embeds and raid previews: **missing**.
- REQ-55 Sources that are not boxes: **partly**. Drawn, but you cannot add them. OVR-06.

## Test

- REQ-56 Fire a test event: **have**. VE/InspectorPanel.vue:399-418.
- REQ-57 Idle until fired, with a loop switch: **have**. VE/InspectorPanel.vue:419-425.
- REQ-58 Test button on a flow trigger: **partly**. This is pipeline editor work. See pipeline-findings.md.
- REQ-59 Text legibility check: **missing**.
- REQ-60 Alert flash and volume check: **missing**.

## Save and stay safe

- REQ-61 On-air banner: **partly**. The server knows. DTO:122-130. The page is silent. OVR-18.
- REQ-62 "Show changes at once" switch: **missing**. OVR-18.
- REQ-63 Saved state: **missing**. OVR-01.
- REQ-64 Undo and redo: **partly**. Local steps only, and some are missed. OVR-28.
- REQ-65 An edit never switches scene: **have**. SVC:25.
- REQ-66 Do not fight OBS: **partly**. OVR-15, OVR-16.
- REQ-67 Warn about a missing plugin: **missing**.
- REQ-68 OBS stats and loss: **partly**. Server route only for this page. CTRL:144, OVR-17.

## Two canvases and sharing

- REQ-69 Wide and vertical place: **missing**. OVR-13.
- REQ-70 One toggle between them: **missing**. OVR-13.
- REQ-71 Default vertical crop: **missing**.
- REQ-72 Share a whole set: **missing**. OVR-14.
- REQ-73 Dry run on install: **partly**. There is a dry run for layout edits only. DTO:94-97.
- REQ-74 Block author and lock: **missing**.
- REQ-75 Permission list per shared item: **missing**.

## People, keys and speed

- REQ-76 Editors and above change OBS: **have**. CTRL:123, SEED:383.
- REQ-77 A role for scripts and overlays: **partly**. The rights are separate. SEED:383-401. The page mixes two of them. OVR-37.
- REQ-78 No private picture without the right: **have**. CTRL:544.
- REQ-79 Keyboard: **partly**. Undo and redo only. OVR-26.
- REQ-80 Shortcuts panel: **missing**.
- REQ-81 Phone view: **missing**. OVR-38.
- REQ-82 Opens fast: **partly**. Not measured. OVR-40.
- REQ-83 Fast moves, batched reads: **partly**. The server batches. SVC:280-316. The page sends nothing.
- REQ-84 Never block while OBS is away: **partly**. It shows the wrong data then. OVR-02.

**Count: 84 of 84 judged. Have 11. Partly 39. Missing 34.**

# Part 2. The data model to settle first

Settle this on paper before saving is built. The tables come in slice OE-08.

## The main rule

- OBS owns what OBS shows: place, size, crop, order, show, lock, filters.
- The bot owns what OBS cannot know: meaning, links, theme and own settings per scene.
- The bot never pushes a stored place to OBS when OBS connects again. It reads first.
- This follows PLAN:76. It does not follow the proposal that Nomz owns every place (PLAN:72).

## What the bot stores

**Overlay set.** One per OBS scene collection.
- Name, and the OBS collection name.
- Theme: fonts and colors.
- A revision number.

**Scene.** A scene inside a set.
- The lasting OBS id of the scene, plus the last known name.
- Its order in Nomz, and its tags.
- Today the layout sends only a name. LAY:31-35. So a rename breaks every link.

**Placement.** One layer in one scene.
- Which canvas: wide or vertical. Have this field from day one, even if only wide is used.
- What it shows: a widget, an OBS source or a nested scene.
- The OBS item number, as a hint only. It is unique only inside one scene.
- Its level: backdrop, middle or front.
- A link: "same place in every scene".
- The last place read from OBS, with a date. This is a copy, not the truth.

**Scene override.** Own widget settings in one scene.
- Only the keys that differ.
- Settings only. The position is already separate per scene in OBS.
- No "hide this part of the widget". That was decided. PLAN:252.
- The order is: widget default, then set theme, then scene override. The last one wins. PLAN:64.

**Package.** A set that can be shared.
- Set, scenes, placements, theme, and the widgets they use.
- No tokens, no file paths, no device ids.
- A camera becomes an empty slot: "Pick your camera".

## What is only read from OBS

- Live scene and preview scene.
- Place, crop, order, show, lock, blend and filters.
- Transitions, collections and stats.
- Pictures. They are never stored. CTRL:540-543.

## The hard part: one widget, two looks

- The same widget in two scenes uses one browser source today. OBS/ObsOverlayInstallService.cs:184-213.
- One browser source is one page. One page can show only one set of settings.
- Widget pages do not know their scene. A search of the server and dashboard code found no use of the OBS scene events in a page.
- So a widget with own settings in a scene needs its own browser source there.
- The address of that source carries the placement id. The server builds the address, as it does now. server/src/NomNomzBot.Infrastructure/Widgets/WidgetService.cs:2090-2091.
- Both the join and the settings push must use that id. Today both know only the widget. server/src/NomNomzBot.Api/Hubs/OverlayHub.cs:201-243, server/src/NomNomzBot.Api/Hubs/WidgetNotifier.cs:152-163.
- The address reader must keep working for old addresses. OBS/Recovery/ObsWidgetSourceAddress.cs:28-40.
- Cost: one more page in OBS.
- Risk: double sound. Alerts and music must play from one page only.
- Widgets without own settings keep their one shared source. Nothing changes for them.

## What breaks if this is done late

- Without lasting ids, a saved change can move the wrong item. OVR-05.
- Without lasting ids, a rename in OBS loses tags, links and overrides.
- Without the placement id, OBS sources must be replaced later.
- Without the canvas field, every placement must be converted later.
- Packages made in an old shape may not install.
- There is no true thing to show when OBS is closed. OVR-02.
- Every table needs both migration sets: Postgres and SQLite.

# Part 3. The first version that is really useful

Think of a small streamer. They have one PC, one camera, one game and one evening to set it up.

## What they can do

- Open the editor and see their own OBS scenes. Never someone else's.
- Start with five scenes: Starting, Chatting, Game, Be right back, Ending.
- Make a new game scene by copying a layout, then picking the game.
- Add a widget, an image, a text, a camera, a game or a window.
- Move, resize, turn and crop. It saves to OBS.
- Order, hide, lock and remove layers.
- Change a widget's text and colors in the same page.
- Keep one layer in the same place in every scene, with one check box.
- Give the chat other settings in one scene. This is the pause scene case.
- See their real camera and game while they place a frame.
- Know when a scene is on air.
- Undo.

## Which slices

- Step one, safe and saving: OE-01 to OE-07. This is useful for a person who already has scenes.
- Step two, the full first version: OE-08 to OE-16. This is useful for a person who starts with nothing.
- The flag stays off for other channels until OE-01 to OE-05 are done.

## What it leaves out

- The vertical canvas.
- Blur, masks and other filter effects.
- Motion: comes on, leaves and glide.
- The cleanup of old messy setups.
- Sharing a full set.
- Editing parts inside a widget by hand. The settings form and the code view are there.
- A phone layout.

## What to learn from Wissen Studio

- Keep: the scene list, "Go live" per scene, the on-air bar, plain words in the inspector, and the check box for every scene.
- Do not copy: the flow with wires. One now-playing flow in the pictures has 11 wires. They carry title, artist and cover by hand.
- In Nomz a widget already knows its data. The user never connects an output to an input.

# Part 4. Saving safely while live

## One way to save

- Every save goes through the typed edit route. CTRL:122-134.
- The page never talks to OBS directly.
- An edit never switches the scene. SVC:25.
- "Go live" is a separate button with its own route. CTRL:252.

## Say what a change reaches

- The server can do a dry run. It tells which scenes a change reaches, and if it is live. DTO:94-97, DTO:122-130.
- The bar says: "Game is on air. Viewers see your changes."
- A shared layer says: "This also changes Chatting and Ending."
- One gap: adding a widget whose source already exists reports only its own scene. OBS/LayoutEditor/ObsLayoutReach.cs:39. Fix this in OE-03.

## At once, or wait

- The scene is not on air: save at once.
- The scene is on air: hold the changes. Show one main button, "Apply".
- A switch, "Show changes at once", turns the waiting off. The editor remembers the choice.
- If a scene goes on air while you drag, the next change is held.
- A shared layer counts as on air when any scene it reaches is on air.

## Save rhythm

- One drag is one save, when the pointer goes up.
- Typing in a field saves after a short pause, or on Enter.
- The save state is always in view: Saving, Saved, Not saved, or OBS is away.
- Not saved keeps the change on the canvas. It offers "Try again".
- OBS is away: the change is not sent later by itself. The streamer must press Apply.

## Undo

- Undo is a new save with the old values.
- The server reads the old values just before it writes.
- If OBS changed that layer since then, the editor asks first.
- A removed layer comes back with its old place, order and lock. Its item number is new.
- This works only when the source still has another place in OBS. OBS throws a source away when its last place is removed. Then its settings and filters are gone.
- So for the last place the main choice is "Hide". "Remove" is the second choice, and it says: "You cannot undo this."
- In an OBS group, nothing can be added or removed. The obs-websocket protocol allows this only in scenes. The button says so.
- Undo works for saved changes, not only for local ones.

## When half of it fails

- The batch stops at the first failure. Earlier edits stay. SVC:225-257.
- The page says what worked and what did not.
- It offers one button: "Put it back".

## When two people edit

- Each edit carries the values the page started from.
- If OBS has other values now, the server refuses that edit and sends the new values.
- The page asks: "Keep mine" or "Use the one from OBS".

# Part 5. One system under the hood

## One widget, one set of facts

- A widget is one Vue file, one settings list and one id.
- The visual editor, the code editor and the pipelines all use that id.
- No part keeps its own copy.

## What one change does

- **A setting changes.** Every open overlay gets it, without a reload. This works today. WidgetService.cs:526-537.
- **The code is saved.** It becomes a new version. The canvas shows that build.
- **A style changes on the canvas.** It is written into the Vue file, as a new version, through the same save. WidgetService.cs:1182. This comes in OE-23.
- **A layer is used by a pipeline.** The inspector shows "Used by", with a link to each one.
- **A widget is deleted.** The warning names the pipelines first. The check exists. WidgetService.cs:573-628.
- **A layer or scene is renamed here.** The warning names the pipelines that use the old name. This is new.

## From the canvas to a pipeline

- Every layer gets one button: "React to this".
- It asks one question: "When what happens?" For example: a raid.
- It asks a second question: "What must it do?" For example: show this layer for 10 seconds.
- The new pipeline opens with the trigger and the layer filled in.
- The user picks no outputs, no inputs and no ids.

## From a pipeline to the canvas

- A pipeline can already show an OBS source or switch a filter. The steps are in OBS/PipelineActions.
- There is no step "move this layer". Add it on the same edit service, so both use the same safety rules.
- The layer picker shows the same names and pictures as the layers list.

## From OBS to a pipeline

- Every OBS event can start a pipeline today. OBS/EventHandlers/ObsEventTriggerSource.cs:22-58.
- So "when this scene goes on air" needs no new engine. It needs a clear button.

## Shared parts

- One settings form, used on the overlays page and here. dashboard/src/views/dashboard/overlays/components/OverlaySettings.vue:35-113.
- One set of words for saving, undo and "on air" in all three editors.
- One list of test events.

# Part 6. Decisions for Stoney

There are three. Everything else is decided in this file.

**Decision 1. Real streamers in the git history.**
- The scene names of three other streamers, and your own, are in four files in the product. OVR-03.
- OE-01 removes them from the product.
- They then still exist in the git history.
- Removing them there rewrites shared history. That breaks every open branch and clone.
- Recommended: remove from the product only, unless one of the streamers asks for more. I did not check whether the files are already public on GitHub.

**Decision 2. What happens by default when the scene is on air.**
- Choice A: hold the changes until you press Apply.
- Choice B: show every change at once, as Wissen Studio does in the pictures.
- Recommended: A. A wrong drag is then never on stream. One switch turns it into B.

**Decision 3. An extra browser source for a widget with own settings in one scene.**
- It makes one more source in the streamer's OBS.
- Without it, the same widget cannot look different in two scenes.
- Recommended: yes, only for widgets that have own settings in that scene, and say so before it is made.

# Work

Rules for every slice:
- It stays behind the flag visual-editor. The flag is off by default. server/src/NomNomzBot.Infrastructure/Content/Platform/ClientFlagSeeder.cs:43-50.
- A contract change also updates server/openapi/v1.json and dashboard/src/api/schema.d.ts.
- New words go in PAGE/i18n/en.json and PAGE/i18n/nl.json.
- "New" before a path means the file does not exist yet.
- Page tests go in PAGE/__tests__. Server tests go in server/tests/NomNomzBot.Infrastructure.Tests/Obs.

## Order with the pipeline editor

Both designs change some of the same files. This order stops clashes. The same order is in `spec/pipeline-editor.md`.

- The pipeline examples and the "new pipeline" window: PE-17, then PE-21. OE-18 comes after PE-21 and does not touch them.
- OBS/ObsControlService.cs: OE-02, OE-15, PE-14, OE-10, OE-11, OE-22. One at a time.
- The words of the actions, dashboard/src/i18n/schema: PE-02, PE-05, PE-15, then OE-18.
- server/openapi/v1.json and dashboard/src/api/schema.d.ts: one slice at a time lands. The next one makes them again. Never merge them by hand.
- Migrations: OE-08 and the pipeline slices PE-01, PE-06, PE-10, PE-12, PE-16, PE-18 and PE-19. One at a time, on both sides.

## Step one: safe and saving

### OE-01 An honest start
- **After it:** you see only your own setup, or a clear sentence that says why there is none. A moderator reads why they can only look.
- **Contract:** the layout answer also gives the reason OBS is away, and the collection name.
- **Files:** VE/setups.ts, VE/SetupEditor.vue, VE/layoutFixture.ts, VE/obsFixture.ts, VE/obsReadState.ts, VE/LayersPanel.vue, VE/InspectorPanel.vue, the four files in PAGE/fixtures (removed), new made-up test data in PAGE/__tests__/fixtures, LAY, CTRL, SVC, .claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md.
- **Depends on:** nothing. Decision 1 does not block it.
- **Done when:** a search of the product code and the built files finds no real streamer setup. A test for each OBS state shows its own sentence and one button. Hidden vertical scenes are mentioned with their count.
- **Size:** M

### OE-02 Every change knows its scene
- **After it:** a change in one scene never moves a layer in another scene. A locked layer stays put. Crop starts from the real numbers.
- **Contract:** the layout sends a lasting id for each scene and source. obs-websocket sends them since version 5.4.0, as sceneUuid and sourceUuid. Keep the name as fallback for older ones.
- **Files:** LAY, OBS/ObsSceneLayoutParser.cs, OBS/ObsControlService.cs, VE/useSceneLayers.ts, VE/SetupEditor.vue, VE/SceneCanvas.vue, VE/InspectorPanel.vue, VE/layoutFixture.ts.
- **Depends on:** OE-01.
- **Done when:** a test has two scenes that both hold item number 5. Moving one leaves the other. A locked item does not drag. A source with crop 100 shows 100.
- **Size:** M

### OE-03 Move, resize, turn and crop are saved in OBS
- **After it:** you drag a layer, and OBS shows it there. A bar tells you when the scene is on air. You choose "at once" or "Apply".
- **Contract:** the edit carries the values it started from, and the server refuses when OBS changed. The reach of an existing shared widget is correct.
- **Files:** DTO, SVC, OBS/LayoutEditor/ObsLayoutReach.cs, OBS/LayoutEditor/ObsLayoutEditValidator.cs, OBS/LayoutEditor/ObsLayoutEditRequests.cs, new dashboard/src/api/obsLayoutEdits.ts, new VE/useLayoutSave.ts, new VE/OnAirBar.vue, VE/SetupEditor.vue, VE/SceneCanvas.vue, VE/InspectorPanel.vue, VE/useSceneLayers.ts, VE/useEditorAccess.ts.
- **Depends on:** OE-02. Decision 2 sets only the default.
- **Done when:** one drag sends one save. On air, nothing is sent before Apply. Both "Saved" and "Not saved" are tested. A person without obs:control cannot drag. The pretend mask and blur are gone until OE-19. One look with a test OBS proves the new place.
- **Size:** L

### OE-04 Undo what was saved
- **After it:** undo puts OBS back. A half failed save can be put back with one button.
- **Contract:** the edit result also gives the old values. A new edit puts a removed item back.
- **Files:** DTO, SVC, OBS/LayoutEditor/ObsLayoutEditRequests.cs, OBS/LayoutEditor/ObsLayoutEditValidator.cs, dashboard/src/api/obsLayoutEdits.ts, VE/useLayoutSave.ts, VE/useSceneLayers.ts, VE/SetupEditor.vue.
- **Depends on:** OE-03.
- **Done when:** tests prove undo for move, add, link, and remove of a source that has another place. Removing the last place offers "Hide" first and says that it cannot be undone. A remove inside a group is refused with a reason. A batch that fails at edit 3 can undo edits 1 and 2. Undo asks first when OBS changed.
- **Size:** M

### OE-05 Moves made in OBS show up here
- **After it:** you move a layer in OBS, and the editor follows. When you both changed it, the editor asks.
- **Contract:** the server asks OBS for move events while an editor is open, and stops after. The protocol allows this inside an open connection, with the Reidentify message. I found no use of it in the server code, so it is new work in both connection kinds. The streamer's own setting is not changed.
- **Files:** OBS/Transport/DirectObsTransport.cs, server/src/NomNomzBot.Api/Hubs/OBSRelayHub.cs, OBS/EventHandlers/ObsDashboardStateForwarder.cs, dashboard/src/realtime/obs.ts, VE/SetupEditor.vue, VE/useSceneLayers.ts.
- **Depends on:** OE-03.
- **Done when:** a test with the default settings gets a move event while the editor is open, and none after it closes. A collection switch loads the new scenes. An older local change does not hide a newer place.
- **Size:** M

### OE-06 A layers list that works
- **After it:** you drag layers in order. You hide, lock, rename, remove and search them. You open a nested scene. You switch a filter on or off.
- **Contract:** one new edit: rename a source. One new read: which pipelines use this layer or scene. The level label is worked out from the order until OE-08 can store it.
- **How:** build the "used by" read on the scanner that exists: server/src/NomNomzBot.Infrastructure/Commands/PipelineStepReferenceScanner.cs. Widgets and sounds use it already. Do not write a second one. OE-11 and OE-18 use the same read.
- **Files:** CTRL, server/src/NomNomzBot.Infrastructure/Commands/PipelineStepReferenceScanner.cs, server/src/NomNomzBot.Application/Commands/Services/IPipelineStepReferenceScanner.cs, dashboard/src/api/obs.ts, DTO, OBS/LayoutEditor/ObsLayoutEditRequests.cs, OBS/LayoutEditor/ObsLayoutEditValidator.cs, OBS/ObsWriteRequests.cs, VE/LayersPanel.vue, VE/LayerRow.vue, VE/layerRows.ts, VE/layoutFixture.ts, VE/InspectorPanel.vue.
- **Depends on:** OE-03, OE-04.
- **Done when:** each button has a test that checks the edit sent. A filter that is off looks off and has its own name. A layer in 4 scenes shows "shared, 4 scenes". A source used by a pipeline gives a warning before rename. Order also works with the keyboard.
- **Size:** M

### OE-07 Change the settings of the widget you clicked
- **After it:** you click a widget, change a color or text, and see it on the canvas.
- **Contract:** none.
- **Files:** VE/InspectorPanel.vue, VE/settingRows.ts, VE/WidgetFrame.vue, VE/WidgetFrameRun.vue, dashboard/src/views/dashboard/overlays/components/OverlaySettings.vue, dashboard/src/views/dashboard/overlays/components/SettingsForm.vue.
- **Depends on:** OE-03, for the save state and the on-air rule.
- **Done when:** a test changes one value and checks the saved settings and the canvas. No second settings form exists.
- **Size:** S

## Step two: the full first version

### OE-08 The bot remembers your scenes
- **After it:** OBS is closed, and you still see your own last layout, with its date.
- **Contract:** new tables for set, scene, placement and scene override. New route to read the last layout.
- **Files:** new OverlaySet.cs, OverlayScene.cs, OverlayPlacement.cs and OverlaySceneOverride.cs in server/src/NomNomzBot.Domain/Obs/Entities, new configurations in OBS/Persistence, server/src/NomNomzBot.Infrastructure/Platform/Persistence/AppDbContext.cs, new migration in server/src/NomNomzBot.Infrastructure/Platform/Persistence/Migrations, new migration in server/src/NomNomzBot.Migrations.Sqlite/Migrations, new OBS/LayoutEditor/OverlaySetService.cs, LAY, CTRL, dashboard/src/api/obs.ts, VE/obsReadState.ts, VE/SetupEditor.vue.
- **Depends on:** OE-02, OE-05.
- **Done when:** a test renames a scene in OBS, and its tags and level stay. A test connects again, and nothing is written to OBS. Another channel cannot read the set. No token or file path is stored. Both migration sets pass.
- **Size:** L

### OE-09 Add a widget, an image, a text or a color
- **After it:** one "Add" button puts these in the scene. No file path is asked.
- **Contract:** new edits for text and color sources. An image comes from the channel's own files, shown by a small image widget. So the server still refuses disk paths.
- **Files:** DTO, SVC, OBS/LayoutEditor/ObsInputSettingsPolicy.cs, OBS/ObsWriteRequests.cs, new VE/AddLayerDialog.vue, VE/LayersPanel.vue, server/src/NomNomzBot.Infrastructure/Content/Widgets/FirstPartyWidgetCatalogue.cs, dashboard/src/api/obsLayoutEdits.ts.
- **Depends on:** OE-04, OE-06. The countdown comes from the open row S-OVL-SCENES.
- **Done when:** each kind has a test from click to OBS edit. Undo removes it. A path or web address in the request is still refused. A countdown widget can be added.
- **Size:** M

### OE-10 Add your camera, game or window
- **After it:** you pick your camera from a list of names. You pick cover, contain, stretch or mirror.
- **Contract:** a new edit makes the source. A new read gives the choices OBS offers. The server accepts only a choice from that list.
- **How:** OBS gives the list of cameras or windows only for a source that exists. So the server first makes the source, hidden. Then it reads the list. The person chooses, and the source is shown. Cancel, or closing the page, removes the hidden source.
- **Files:** DTO, CTRL, SVC, OBS/LayoutEditor/ObsInputSettingsPolicy.cs, OBS/ObsControlService.cs, server/src/NomNomzBot.Application/Obs/Services/IObsControlService.cs, OBS/ObsWriteRequests.cs, VE/AddLayerDialog.vue, VE/InspectorPanel.vue, VE/sourceFit.ts.
- **Depends on:** OE-09.
- **Done when:** cancel leaves no hidden source behind. While you choose, viewers see nothing, also when the scene is on air. A camera already in OBS is offered first, so no second camera source is made. A choice that is not in the list is refused. Mac and Linux source kinds work too. Audio-only sources are in the list, not on the canvas.
- **Size:** L

### OE-11 Make and manage scenes
- **After it:** you make, copy, rename, order and remove scenes. You press "Go live". You make a new game scene from a layout and pick the game.
- **Contract:** new scene routes: copy, rename and remove. "Go live" uses the route that exists.
- **What OBS cannot do:** the protocol has no request to copy a scene and none to order scenes. A copy is made by hand: make a scene, copy each item into it, then set order, lock, blend and scene filters. The order is kept in Nomz only. The page says: "OBS keeps its own order."
- **Files:** CTRL, server/src/NomNomzBot.Application/Obs/Services/IObsControlService.cs, OBS/ObsControlService.cs, OBS/ObsWriteRequests.cs, OBS/LayoutEditor/OverlaySetService.cs, new VE/ScenesPanel.vue, new VE/NewSceneDialog.vue, VE/SetupEditor.vue, dashboard/src/api/obs.ts.
- **Depends on:** OE-08, OE-10.
- **Done when:** a test proves that picking a scene never changes the live one. The live scene cannot be removed. A copy uses the same shared sources, not new ones. If a copy fails halfway, the half scene is removed. A scene with a group says what is not copied. Rename and remove name the pipelines that use the scene. On air and preview are shown in words.
- **Size:** L

### OE-12 Same place in every scene
- **After it:** one check box keeps a layer in the same place everywhere. You can add it to the scenes that miss it.
- **Contract:** the placement stores the link. One save writes all linked scenes as one batch.
- **Files:** server/src/NomNomzBot.Domain/Obs/Entities/OverlayPlacement.cs, OBS/LayoutEditor/OverlaySetService.cs, SVC, DTO, VE/InspectorPanel.vue, VE/useLayoutSave.ts.
- **Depends on:** OE-08.
- **Done when:** a test moves one layer in three scenes with one save and one undo. A scene where it stands elsewhere is named before it changes. The on-air rule looks at all linked scenes.
- **Size:** M

### OE-13 Other settings in this scene
- **After it:** the chat has big text in the pause scene and small text in the game scene. A dot marks each changed value. One click resets it.
- **Contract:** the overlay address may carry a placement id. The join and the settings push use it. The id is optional: an address without it shows the widget with its own settings.
- **Files:** server/src/NomNomzBot.Domain/Obs/Entities/OverlaySceneOverride.cs, server/src/NomNomzBot.Infrastructure/Widgets/WidgetService.cs, server/src/NomNomzBot.Api/Hubs/OverlayHub.cs, server/src/NomNomzBot.Api/Hubs/WidgetNotifier.cs, server/src/NomNomzBot.Api/Hubs/Broadcasters/WidgetBuildLifecycleHandler.cs, server/src/NomNomzBot.Api/Controllers/OverlaySdkController.cs, OBS/ObsOverlayInstallService.cs, OBS/Recovery/ObsWidgetSourceAddress.cs, VE/InspectorPanel.vue, dashboard/src/views/dashboard/overlays/components/OverlaySettings.vue.
- **Depends on:** OE-07, OE-08, decision 3.
- **Done when:** a test joins two pages of one widget, and each gets its own settings. A later change of the default still reaches the keys that were not changed. A sound plays once, not twice. An old address still works.
- **Size:** L

### OE-14 See your real camera and game
- **After it:** you place the frame around your real face.
- **Contract:** none. The picture route exists.
- **Files:** new VE/useSourcePictures.ts, VE/CanvasLookView.vue, VE/captureLook.ts, VE/SceneCanvas.vue, dashboard/src/api/obsControl.ts.
- **Depends on:** OE-02.
- **Done when:** pictures are asked only for layers in view, at canvas size, at a calm pace. They stop when the page is hidden. A person without the right sees a marked sample. A source that gives no picture says so.
- **Size:** M

### OE-15 It opens fast
- **After it:** the canvas is there quickly, also with a big collection. One broken scene does not stop the rest.
- **Contract:** the layout marks a scene that could not be read.
- **Files:** OBS/ObsControlService.cs, LAY, VE/WidgetFrame.vue, VE/WidgetFrameRun.vue, VE/SceneCanvas.vue, VE/SetupEditor.vue, dashboard/src/api/widgets.ts.
- **Depends on:** OE-01. It can run beside the other slices.
- **Done when:** the opening time on a production build is measured before and after, with a made-up setup of 50 scenes. Only the scene in view loads its widgets. A test with one broken scene still shows the others.
- **Size:** M

### OE-16 A first setup for a new streamer
- **After it:** you connect OBS, pick a look, pick your camera and game, and have five working scenes.
- **Contract:** one route that makes the set. It does a dry run first.
- **Files:** new VE/FirstSetup.vue, CTRL, OBS/LayoutEditor/OverlaySetService.cs, dashboard/src/api/obs.ts, dashboard/src/views/dashboard/obs/ObsView.vue.
- **Depends on:** OE-09, OE-10, OE-11, OE-12.
- **Done when:** an empty test OBS gets five scenes with one camera source in total. A second run makes nothing double. An OBS with scenes of its own keeps them all. The live scene does not change.
- **Size:** L

## Step three: easier and richer

### OE-17 Keys, zoom and several layers
- **After it:** you nudge with arrows, zoom in, select many layers, and align them. A group moves as one thing. Safe area lines help with placing.
- **Contract:** none.
- **Files:** VE/SetupEditor.vue, VE/SceneCanvas.vue, VE/useSceneLayers.ts, VE/obsFixture.ts, VE/boxLabels.ts, dashboard/src/lib/canvas/useCanvasView.ts, dashboard/src/lib/canvas/snap.ts, new VE/ShortcutsPanel.vue.
- **Depends on:** OE-04, OE-06.
- **Done when:** every key has a test and is in the shortcuts panel. Keys do nothing while you type in a field. Holding an arrow key makes one save. Every action also works without a mouse.
- **Size:** M

### OE-18 React to this
- **After it:** you click a layer, pick "When there is a raid" and "Show this for 10 seconds", and it works.
- **Contract:** a new pipeline step: move a layer. The "used by" read comes from OE-06. Opening a filled-in pipeline comes from PE-21.
- **Files:** new VE/ReactDialog.vue, VE/InspectorPanel.vue, VE/ScenesPanel.vue, new OBS/PipelineActions/ObsMoveLayerAction.cs, dashboard/src/i18n/schema/en.json, dashboard/src/i18n/schema/nl.json.
- **Depends on:** OE-06, OE-11, and PE-21 in `spec/pipeline-editor.md`.
- **Done when:** a test makes the pipeline, fires a test raid, and sees the layer shown and then hidden. The user fills in no id and no port. "Used by" lists the new pipeline.
- **Size:** M

### OE-19 Effects that are real
- **After it:** you set opacity, round corners, blur, shadow, blend mode and green screen with sliders.
- **Contract:** new edits to add, tune and remove a filter. A read of the filter kinds OBS has.
- **What OBS can do:** OBS itself has opacity, color, and chroma key filters. Blend mode is a setting of the layer. Round corners, blur and shadow on a camera or game need a plugin that the streamer installed. On a Nomz widget they need no plugin, because the widget page draws them.
- **Files:** DTO, SVC, OBS/LayoutEditor/ObsLayoutEditValidator.cs, new OBS/LayoutEditor/ObsFilterSettingsPolicy.cs, OBS/ObsWriteRequests.cs, CTRL, VE/InspectorPanel.vue, VE/CanvasLookView.vue, VE/paintAreas.ts.
- **Depends on:** OE-04, OE-06, OE-14.
- **Done when:** undo restores the old filter values. A missing plugin gives one sentence with its name, and the control is off. A filter on a shared source says which scenes it changes. The streamer's own filters are not touched.
- **Size:** L

### OE-20 Use it on a phone
- **After it:** away from the PC, you look at a scene, hide a layer, mute a source, or go live.
- **Contract:** none.
- **Files:** VE/SetupEditor.vue, VE/LayersPanel.vue, VE/InspectorPanel.vue, VE/SceneCanvas.vue, VE/ScenesPanel.vue, new VE/PhoneEditor.vue.
- **Depends on:** OE-06, OE-11.
- **Done when:** a look at 390 pixels wide shows no sideways scroll. Every button is big enough to touch. A swipe scrolls the page and moves no layer.
- **Size:** M

### OE-21 Comes on, leaves and glides
- **After it:** a Nomz widget fades or slides in, waits, and leaves. With the Move plugin, a camera or image can do it too, and a layer in two scenes can glide.
- **What OBS cannot do:** the protocol has no request for the show and hide effect of a layer, and none to make a transition. So the editor cannot set the OBS effect itself.
- **Contract:** a widget gets settings for how it comes and leaves. Its own page plays them. For other sources, the edit makes a Move filter, only when the plugin is there. Glide needs a Move transition that the streamer already made in OBS. The editor can only choose it. If there is none, it shows how to make one.
- **Files:** DTO, SVC, OBS/ObsWriteRequests.cs, OBS/LayoutEditor/ObsLayoutEditValidator.cs, new VE/MotionSection.vue, VE/InspectorPanel.vue, VE/SceneCanvas.vue, VE/WidgetFrameRun.vue, server/src/NomNomzBot.Infrastructure/Widgets/WidgetService.cs.
- **Depends on:** OE-07, and OE-19 for the plugin notice and the filter edits.
- **Done when:** the play button shows the effect on the canvas only. Without the plugin, a camera has no motion controls, and one sentence says why. A widget has them always. The streamer's own Move settings stay as they were.
- **Size:** L

### OE-22 Wide and vertical
- **After it:** one toggle shows the vertical canvas, with its own places.
- **Contract:** the layout sends more than one canvas. The placement field from OE-08 is used.
- **Files:** LAY, DTO, OBS/ObsCanvas.cs, OBS/ObsControlService.cs, OBS/LayoutEditor/ObsLayoutMap.cs, VE/obsFixture.ts, VE/SetupEditor.vue, VE/SceneCanvas.vue.
- **What is known:** obs-websocket 5.7.0 and later lists canvases, and takes a canvas id on scene and layer requests. It gives no live scene for an extra canvas. So the editor cannot know what is on air there. It treats every vertical scene as on air.
- **Depends on:** OE-08. First prove that the vertical plugin shows up in that canvas list.
- **Done when:** with an older OBS, the toggle is off and says which version is needed. A move on one canvas leaves the other as it was. Scenes are found by canvas, not by their name.
- **Size:** L

### OE-23 Edit the inside of a widget by hand
- **After it:** you click a text inside a widget, change its style, or add a block. The Vue file changes with it.
- **Contract:** none for the first part. The author and lock of a block need a stored field in the widget version.
- **Files:** new VE/BlockInspector.vue, new dashboard/src/components/code-editor/visual/sfcEdits.ts, VE/WidgetFrameRun.vue, VE/WidgetCodeSession.vue, dashboard/src/components/code-editor/editorHost.ts, server/src/NomNomzBot.Infrastructure/Widgets/WidgetService.cs.
- **Depends on:** OE-07.
- **Done when:** a style change alters only that part of the file. Hand-written code and comments stay. A part made by code says "Edit this in code". One click makes a value a setting. Split it in three when it starts: style, make it a setting, blocks.
- **Size:** L

### OE-24 Share a whole look
- **After it:** a designer shares a set. A streamer sees what it will make, picks a camera, and installs it.
- **Contract:** new bundle kinds for set and scene. The bundle version goes up. Old bundles still install.
- **Files:** server/src/NomNomzBot.Application/Contracts/Marketplace/BundleManifest.cs, server/src/NomNomzBot.Infrastructure/Marketplace/BundleConventions.cs, server/src/NomNomzBot.Infrastructure/Marketplace/BundleExportService.cs, server/src/NomNomzBot.Infrastructure/Marketplace/BundleImportService.cs, OBS/LayoutEditor/OverlaySetService.cs, new VE/InstallSetDialog.vue.
- **Depends on:** OE-12, OE-13, OE-16.
- **Done when:** a test exports and installs on another channel with the same result. The package holds no token, path or device id. Each item lists what it may do before install. A failed install leaves nothing half made.
- **Size:** L

### OE-25 Clean up a messy setup
- **After it:** the editor finds the same source made many times. It offers one fix at a time, with undo.
- **Contract:** a read that lists the repeats. Fixes use the edits that exist.
- **Files:** new OBS/LayoutEditor/ObsSetupCleanup.cs, CTRL, new VE/CleanupPanel.vue, dashboard/src/api/obs.ts.
- **Depends on:** OE-04, OE-08, OE-12.
- **Done when:** a made-up setup with 46 camera items of one camera source gives no false alarm. Different camera sources for one device are found. Each fix shows before and after. Nothing is fixed without a click.
- **Size:** M

## Later, with the reason

- REQ-38 Mask by shape, source or gradient. It needs plugins and helps experienced users. Round corners are in OE-19.
- REQ-46 Move without a scene switch. Step one is the "move a layer" step in OE-18. The full form with Move filters is for experienced users.
- REQ-54 Embeds and raid previews. This is a widget, not a part of the editor.
- REQ-59 Text legibility check. It is helpful, but nobody is blocked without it.
- REQ-60 Alert flash and volume check. This belongs to the alerts page.
- REQ-71 Default vertical crop. It needs OE-22 first.

# Where everything goes

## Findings

- OVR-01: OE-03
- OVR-02: OE-01 and OE-08
- OVR-03: OE-01
- OVR-04: OE-01
- OVR-05: OE-02
- OVR-06: OE-09 and OE-10
- OVR-07: OE-14
- OVR-08: OE-09 and OE-10
- OVR-09: OE-12 and OE-13
- OVR-10: OE-08
- OVR-11: OE-11
- OVR-12: OE-01 for the name, OE-05 for the switch
- OVR-13: OE-01 for the notice, OE-22 for the canvas
- OVR-14: OE-24
- OVR-15: OE-05
- OVR-16: OE-05
- OVR-17: OE-01
- OVR-18: OE-03
- OVR-19: OE-15
- OVR-20: OE-04
- OVR-21: OE-03
- OVR-22: OE-02
- OVR-23: OE-03 removes the pretend controls, OE-19 makes real ones
- OVR-24: OE-02
- OVR-25: OE-17
- OVR-26: OE-17
- OVR-27: OE-17
- OVR-28: OE-04
- OVR-29: OE-17
- OVR-30: OE-06
- OVR-31: OE-06
- OVR-32: OE-06
- OVR-33: OE-07
- OVR-34: OE-18 and OE-21
- OVR-35: OE-23
- OVR-36: OE-01
- OVR-37: OE-03
- OVR-38: OE-20
- OVR-39: OE-01
- OVR-40: OE-15

**40 of 40 findings have a slice.**

## Missing needs

- REQ-04: OE-25
- REQ-05: OE-16
- REQ-10: OE-11
- REQ-18, REQ-20: OE-06
- REQ-28, REQ-80: OE-17
- REQ-31, REQ-32, REQ-39, REQ-40, REQ-67: OE-19
- REQ-36: OE-12
- REQ-37: OE-10
- REQ-44, REQ-45: OE-21
- REQ-50, REQ-52, REQ-74: OE-23
- REQ-51: OE-13
- REQ-53: OE-09, with S-OVL-SCENES
- REQ-62, REQ-63: OE-03
- REQ-69, REQ-70: OE-22
- REQ-72, REQ-75: OE-24
- REQ-81: OE-20
- Later: REQ-38, REQ-46, REQ-54, REQ-59, REQ-60, REQ-71

**34 of 34 missing needs are placed: 28 in a slice, 6 later.**

## Needs that are partly there

- OE-01: REQ-03, REQ-84, and the connection loss of REQ-68
- OE-03: REQ-08, REQ-23, REQ-30, REQ-61, REQ-77, REQ-83
- OE-04: REQ-64
- OE-05: REQ-66
- OE-06: REQ-13, REQ-14, REQ-15, REQ-17, REQ-41
- OE-07: REQ-29, REQ-48
- OE-08: REQ-02
- OE-09: REQ-16, REQ-43
- OE-10: REQ-33, REQ-34, REQ-55
- OE-11: REQ-07, REQ-09, REQ-11
- OE-13: REQ-35
- OE-14: REQ-22
- OE-15: REQ-82
- OE-16: REQ-01
- OE-17: REQ-19, REQ-27, REQ-79
- OE-18: REQ-58, together with the pipeline editor work
- OE-19: REQ-42
- OE-20: REQ-47
- OE-24: REQ-73
- Later: REQ-12. One transition for all scenes works today, on the OBS page.

**39 of 39 partly needs are placed: 38 in a slice, 1 later.**

# Not proven yet

- If the lasting ids stay the same after OBS restarts, or after a collection is imported on another PC. OE-02 must check this first.
- What the vertical canvas plugin sends. OE-22 must check this first.
- How fast the page opens on a production build. OE-15 measures it.

# Review

A second reader tried to break this design. Nothing was run, and no real OBS was used. The code was read, and the full obs-websocket protocol text was searched.

## What was checked

- Every finding marked High was opened in the code, plus others. All are true, except one part of OVR-04.
- The counts were made again by a script: 40 of 40 findings, and 84 needs: 11 have, 39 partly, 34 missing. All are placed.
- Every file path exists, or is made by an earlier slice.
- The reader opened 2 of the 15 Wissen Studio pictures. They match the text.

## What was wrong and is now changed

- OVR-04 is smaller than written. The editor fills in Stoney's own data only when an old bot leaves a field out. A current bot always sends it. OE-01 still removes it.
- OE-21 promised show and hide effects that OBS does not let us set. It now uses the widget page, or the Move plugin.
- OE-04 promised undo for every remove. For the last place of a source that is not possible.
- OE-11 promised to order and copy scenes as if OBS can. Order lives in Nomz only. A copy is made in steps.
- OE-19 did not say that round corners, blur and shadow need a plugin on normal sources.
- OE-18 waited for PE-21, and PE-21 waited for OE-18. PE-21 is now first. OE-18 no longer changes the pipeline window.
- The "used by" read came too late for the warnings in OE-06 and OE-11. It is now in OE-06.

## What was added

- The version for lasting ids: obs-websocket 5.4.0. The version for canvases: 5.7.0.
- OE-10: make the source hidden first, then read the list of cameras.
- OE-05: the message that changes which events OBS sends.
- OE-06: reuse of the scanner that exists.
- An order with the pipeline editor.

## What stays uncertain

- That OBS throws a source away with its last place. This is how OBS is known to work. It was not tested here.
- How a scene copy handles a group.
- If the Move plugin can do both coming and leaving well for a camera. Its settings were not read.
- If the Aitum vertical plugin shows up as an OBS canvas.
