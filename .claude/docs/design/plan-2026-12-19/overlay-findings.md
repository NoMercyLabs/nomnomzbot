# The overlay editor today: what works and what is missing

## The short answer

- The editor can read a real OBS setup and draw it.
- The editor cannot change OBS. It saves nothing.
- The server can already make eight kinds of change in OBS. The page never asks for them.
- So the largest gap is not the canvas. It is the missing link between the canvas and the server.
- After that, three big parts do not exist at all: values per scene, adding any normal OBS source, and a saved scene model.

## How this was checked

- The code was read. Nothing was built, run or clicked.
- One earlier screenshot of the live editor was opened.
- All 15 screenshots of Wissen Studio, the tool of another streamer, were viewed at reduced size.
- Load time causes come from the code. They were not measured.

## Short names for paths

- **VE** is dashboard/src/views/dashboard/visual-editor/components
- **OBS** is server/src/NomNomzBot.Infrastructure/Obs
- **CTRL** is server/src/NomNomzBot.Api/Controllers/V1/ObsController.cs
- **DTO** is server/src/NomNomzBot.Application/Obs/Dtos/ObsLayoutEditDtos.cs
- **PLAN** is the visual-editor-plan.md file in the nnz-visual-editor worktree

## What the words mean

- **Works end to end**: the page does it with real data, and the result is real.
- **Server only**: the bot can do it. The page does not use it.
- **Client only**: the page does it in its own memory. A reload loses it.
- **Sample data**: what you see is not the streamer's own.
- **Absent**: not there.

# Part 1. Status of every capability

## Reading from OBS

- **Scenes and the canvas size**: works end to end, when OBS is reachable and the flag is on. CTRL:108-115, OBS/ObsControlService.cs:929-988, VE/SetupEditor.vue:122-135.
- **Groups with their children**: works end to end. OBS/ObsControlService.cs:960-974.
- **Nested scenes**: works on the canvas. VE/obsFixture.ts:343-380. The layers list cannot open them. VE/LayerRow.vue:101.
- **Transforms**: the server reads position, scale, rotation, bounds and crop. OBS/ObsSceneLayoutParser.cs:181-201. The page does not show the real crop numbers. VE/useSceneLayers.ts:247-251.
- **Filters**: partly. The server reads name, kind and on or off. OBS/ObsControlService.cs:1082-1085. The page keeps only the kind. Filter values are never read.
- **Blend mode**: server only. DTO neighbor ObsLayoutItemDto carries it, and the page ignores it.

## Writing to OBS

- **Move, scale, rotate, crop, bounds**: server only. DTO:21-22 and DTO:50-65.
- **Show or hide an item**: server only. DTO:24-25.
- **Lock or unlock**: server only. DTO:27-28.
- **Layer order**: server only. DTO:30-31.
- **Remove an item**: server only. DTO:33-34.
- **Add a widget to a scene**: server only for this editor. DTO:36-37. The overlays page has its own route that works from the page. dashboard/src/views/dashboard/overlays/components/ObsAddToScene.vue:52-85.
- **Turn a filter on or off**: server only. DTO:39-40.
- **Change a text or color source**: server only. DTO:42-43, OBS/LayoutEditor/ObsInputSettingsPolicy.cs:28-61.
- **Create, rename, copy or delete a scene**: absent from the editor and from the eight edits.
- **Make or undo a group**: absent.
- **Rename a source**: absent.
- **Add, remove, reorder or tune a filter**: absent.
- **Blend mode and scale filter**: absent as edits.
- **Show and hide transitions**: absent as edits.

## Safety around writes

- **Dry run**: server only. DTO:90-94.
- **Reach, so which scenes an edit touches**: server only. DTO:116-130.
- **Is it live now, or in the preview**: server only. DTO:118-120.
- **Roll back after a failure halfway**: absent. The batch stops, and earlier edits stay. CTRL:117-121.

## Live changes coming back from OBS

- **Item added, removed, hidden, locked, reordered**: works end to end. OBS/EventHandlers/ObsDashboardStateForwarder.cs:127-138.
- **Item moved or resized in OBS**: works only after the streamer turns on a high volume event. It is off by default.
- **Switch of scene collection**: the server sends it. The page does not listen. dashboard/src/realtime/obs.ts:208-214.
- **Rename or reorder of a filter**: absent.

## OBS states

- **OBS closed**: sample data, shown as "your saved scene collection".
- **Bridge down**: the same text as OBS closed.
- **OBS never set up**: the same text again.
- **Several scene collections**: server only. CTRL:160-166. The editor has no picker and no name for the loaded one.
- **Studio Mode**: server only. The editor marks neither Preview nor Program.

## Canvas

- **Drag**: client only. VE/SceneCanvas.vue:253-286.
- **Resize with eight handles**: client only. VE/SceneCanvas.vue:289-299.
- **Snap with guides**: client only. dashboard/src/lib/canvas/snap.ts:79-88 and :169-199.
- **Rotate**: drawn, but not editable. VE/SceneCanvas.vue:306-311.
- **Crop**: client only, number fields, and only for captures. VE/InspectorPanel.vue:337-352.
- **Pick several layers**: client only. It links them so they move together. VE/SetupEditor.vue:352-371.
- **Box select, align, distribute**: absent.
- **Keyboard**: only undo and redo. VE/SetupEditor.vue:403-422.
- **Undo**: client only, 200 steps. VE/useSceneLayers.ts:407-423.
- **Zoom and pan**: absent. The canvas only fits itself to the space. dashboard/src/lib/canvas/useCanvasView.ts:23-33.

## Layers

- **Order**: shown only. VE/LayersPanel.vue:82-99.
- **Lock**: shown only. VE/LayerRow.vue:154-158.
- **Hide**: client only.
- **Rename, delete, copy, group, search**: absent.

## Content

- **Add one of your own widgets**: client only. VE/LayersPanel.vue:101-130.
- **Add an image, text, camera, window, browser page or scene**: absent.
- **Widgets on the canvas**: they really run, with sample events. VE/WidgetFrameRun.vue:61-78.
- **Camera, game and window captures**: sample data. VE/CanvasLookView.vue:29-47.
- **Widget settings**: read only here. VE/InspectorPanel.vue:429-439.
- **Values per scene**: absent.
- **Two canvases, wide and vertical**: absent.
- **Saved scenes, sets and placements in the bot**: absent.
- **Code mode**: the code editor opens and can save. VE/WidgetCodeSession.vue:24-44.
- **Visual changes written into code**: absent.
- **Sharing a full scene as a bundle**: absent.
- **Phone**: absent.

# Part 2. Findings

## Trust and wrong data

### OVR-01 [High] The editor saves nothing

- Every change stays in the memory of the page. VE/useSceneLayers.ts:409-411.
- The page says so itself: "Prototype: changes are not saved".
- The server route exists. CTRL:122-134.
- No page code calls that route. The whole dashboard source was searched.
- Needed: a save path with a clear state, such as saving, saved or failed.
- PLAN:10 says a save "should instantly be reflected".

### OVR-02 [High] Another streamer sees Stoney's scenes as their own

- The live setup always loads Stoney's file as its fallback. VE/setups.ts:12-26, VE/SetupEditor.vue:106-112 and :135.
- When OBS is closed, the page calls it "your saved scene collection".
- This would hit any other channel once the flag is on for it.
- The bot keeps no layout per channel, so there is nothing true to show.
- Needed: save the last real layout for each channel, with its date. With none, show an empty state.

### OVR-03 [High] Real streamers' scene names are still in the product

- Yes, they are still bundled. Four files are in git, in the visual-editor fixtures folder.
- The first has 18 scenes and 37 sources.
- The second has 28 scenes, 71 sources and 17 groups.
- The third has 53 scenes and 75 sources.
- Stoney_Eagle has 4 scenes, 40 sources and 25 real widget ids.
- The setup picker shows these people by name to every channel with the flag. Source: visual-editor/i18n/en.json:12-17.
- Needed: made-up setups with the same shapes. Keep real ones out of the product.
- Removing the files does not remove them from the git history. That is a choice for Stoney.

### OVR-04 [High] Stoney's data leaks into another live setup

- Some facts missing from the live read are filled from Stoney's file, matched by source name. VE/layoutFixture.ts:63-69 and :107-122.
- A common name such as "Camera" can match by accident.
- Needed: fill gaps only from the same channel's own data.

### OVR-05 [High] A change in one scene can move something in another scene

- A change is stored under the OBS item number, without the scene name. VE/SetupEditor.vue:314-322, VE/useSceneLayers.ts:352.
- OBS item numbers are unique only inside one scene.
- A widget change is stored under the widget id, so it applies in every scene.
- This must be fixed before saving is turned on. If not, the wrong item moves on stream.

## Real sources and adding things

### OVR-06 [High] You can only add your own widgets

- The add list holds only widgets the channel already has. VE/LayersPanel.vue:101-130.
- There is no image, text, color, camera, window, game, media, browser page or scene.
- The server edit list has no such edit either. DTO:19-44.
- The server can list the source kinds OBS offers. CTRL:81-90. The page does not use it.
- PLAN:176-199 already asks for an "Add source" list.
- Wissen Studio has "Add widget" and "Image" buttons above its layers.

### OVR-07 [High] The camera and the game are sample film

- Captures play two bundled clips. VE/CanvasLookView.vue:29-47 and :71-80.
- A window picture is guessed from the source name. VE/captureLook.ts:36-46.
- A media source shows the camera clip. VE/captureLook.ts:31.
- So you cannot place a frame around your real face.
- The server can take a real picture of one source, at a chosen size. CTRL:540-559.
- That route needs the right to control OBS. CTRL:544. A moderator who may only look cannot get it by default.
- Needed: real still pictures, refreshed at a calm pace, with the sample only as a marked fallback.

### OVR-08 [High] Most sources cannot be set up

- The server accepts settings only for text and color sources. OBS/LayoutEditor/ObsInputSettingsPolicy.cs:28-61.
- File, path and web address fields are refused. OBS/LayoutEditor/ObsInputSettingsPolicy.cs:71-77.
- The refusal is a safety choice. Do not just remove it.
- Needed: a safe way to pick an image, a camera or a window. For example, pick from the bot's own files.
- The page does not even use the text and color writes that exist.

## Scenes and data

### OVR-09 [High] No different values per scene

- A widget has one settings list for all scenes. server/src/NomNomzBot.Domain/Widgets/Entities/Widget.cs:74.
- A streamer cannot make the same chat box large in one scene and small in another.
- PLAN:14 names this need, with a pause scene as the case.
- Wissen Studio has a check box: "Same place and look in every scene". It also offers to add a layer to the scenes that lack it.

### OVR-10 [High] The bot has no model of a scene

- A search of the server found no scene, overlay set or placement entity.
- A widget knows no place, size or layer. Widget.cs:27-120.
- So there is no history, no draft and no restore.
- PLAN:33-39 and :59-65 list these parts. PLAN:293 says they were held back on purpose.
- Needed: decide what OBS owns and what the bot owns. PLAN:76 says OBS is the record for OBS items.

### OVR-11 [Medium] No scene management in the editor

- You can pick a scene to look at. That is all.
- You cannot create, copy, rename, reorder or delete a scene.
- Wissen Studio has New, Duplicate, Rename, Delete and reorder, plus "Go live" on every scene.
- Picking a scene to edit must stay separate from going live. Today it is separate, which is good. VE/SetupEditor.vue:181.

### OVR-12 [Medium] Scene collections are not handled

- The editor does not name the loaded collection and has no picker.
- The server can list and switch them. CTRL:160-166.
- A switch in OBS is sent to the page, but the page does not act on it. OBS/EventHandlers/ObsDashboardStateForwarder.cs:105-109, dashboard/src/realtime/obs.ts:208-214.
- The page then updates only if OBS also says the scene list changed.

### OVR-13 [Medium] No wide and vertical canvas

- The editor knows one canvas.
- Scenes whose name looks vertical are hidden by name. VE/obsFixture.ts:74-81.
- Scenes named with only dashes are hidden too.
- The user gets no sign that scenes are hidden.

### OVR-14 [Medium] A full scene cannot be shared

- Bundles hold widgets, pipelines, sounds, assets and more. server/src/NomNomzBot.Application/Contracts/Marketplace/BundleManifest.cs:28-40.
- There is no scene, set or placement type in that list.
- So a designer cannot give a streamer a complete look.

## Live link with OBS

### OVR-15 [High] Moves made in OBS do not arrive by default

- OBS sends moves only when a high volume event is switched on. server/src/NomNomzBot.Domain/Obs/Entities/ObsEventKinds.cs:36.
- The default leaves it off. server/src/NomNomzBot.Domain/Obs/Entities/ObsConnectionDefaults.cs:29.
- The switch is in the OBS connection form. Its label is "Scene item transforms (high volume)". dashboard/src/views/dashboard/obs/i18n/en.json:190.
- The editor does not say that moves are missing.
- Needed: the editor asks for this event itself, while it is open.

### OVR-16 [Medium] A local change hides a newer change from OBS

- Local changes lie on top of what OBS reports. VE/useSceneLayers.ts:470-472.
- Move a layer here, then in OBS, and you still see your own old place.
- There is no conflict sign.
- This gets worse once saving works, or when two people edit.

### OVR-17 [Medium] Closed, not set up and bridge down look the same

- The page has one "saved" state for all three. VE/obsReadState.ts:36-45.
- The server turns these cases into an empty answer with a success code. CTRL:229-249. So the layout read hides the reason.
- The bot does know the reason. A check route returns the error code. CTRL:207-226.
- The page has no retry button and no link to the OBS page.
- Needed: one clear sentence and one action for each case.

### OVR-18 [Medium] Studio Mode, dry run and reach are not used

- The server can say which scenes an edit touches, and if it is live. DTO:116-130.
- The page never shows it.
- A streamer cannot see that one shared camera sits in many scenes.
- Wissen Studio shows a bar: the scene "is ON AIR: viewers see your changes at once". It has a check box beside it to control that.
- Needed: the same warning, and a way to prepare changes out of sight.

### OVR-19 [Medium] One unreadable scene breaks the full read

- If OBS cannot list one scene, the whole layout read fails. OBS/ObsControlService.cs:1135-1186.
- Needed: show the other scenes and mark the broken one.

### OVR-20 [Medium] A failed save can stay half done

- The batch stops at the first failure. CTRL:117-121.
- Earlier edits stay in OBS. Nothing puts them back.
- The server does report the result of each edit. DTO:99-114.
- Needed: show which edits worked, and offer one undo.

## Canvas

### OVR-21 [Medium] You cannot rotate

- A turned item is drawn turned. VE/SceneCanvas.vue:306-311.
- There is no handle and no number field. VE/InspectorPanel.vue:73.
- Snap, click area and frame use the box without the turn. VE/SceneCanvas.vue:431-436.
- The server accepts rotation. DTO:55.
- Wissen Studio has fields for rotation, opacity, radius and blur.

### OVR-22 [Medium] Crop starts from the wrong numbers

- Crop fields start at zero, not at the real OBS crop. VE/useSceneLayers.ts:247-251 and :360.
- If saved like this, it could remove the streamer's crop.
- Crop exists only for captures, with no handles on the canvas.

### OVR-23 [Medium] Mask and blur are pretend

- They change only the sample picture. VE/InspectorPanel.vue:353-372, VE/CanvasLookView.vue:39-60.
- They are not linked to an OBS filter.
- The server has no edit to add a filter or change its values.

### OVR-24 [Medium] Locked items can be dragged

- The canvas checks only the role of the user. VE/SetupEditor.vue:68-70.
- It does not check the lock from OBS.
- A locked full-screen background is then easy to move by mistake.

### OVR-25 [Medium] Working with several layers is thin

- Shift-click links layers so they move together.
- There is no box select, select all, align, distribute, or resize and delete for a selection.
- The links are lost on reload.

### OVR-26 [Medium] Almost no keyboard

- Only undo and redo work. VE/SetupEditor.vue:403-422.
- Arrow keys do not nudge. Delete, copy, paste and Escape do nothing on the canvas.
- A person who cannot drag can still use the number fields.

### OVR-27 [Medium] No zoom

- The canvas only fits itself to the space. dashboard/src/lib/canvas/useCanvasView.ts:23-33.
- In the screenshot a 2560 by 1440 canvas showed at 38 percent.
- Small text and exact edges are hard to see.

### OVR-28 [Low] Undo misses some actions

- Added widgets and links are outside undo. VE/SetupEditor.vue:279-282, VE/useSceneLayers.ts:411-413.
- An added widget cannot be removed again.

### OVR-29 [Low] A group has no box

- A group has no frame of its own. VE/obsFixture.ts:246-248.
- So you cannot drag or resize the group as one thing.

## Layers and inspector

### OVR-30 [High] The layers list is mostly for looking

- You cannot drag layers into a new order. VE/LayersPanel.vue:82-99.
- The lock is a picture, not a button. VE/LayerRow.vue:154-158.
- There is no rename, delete, copy, group or search.
- The server already accepts order, lock, show and remove.
- Wissen Studio has drag order, a lock and a visibility button on every layer.

### OVR-31 [Medium] Filters that are off look like they are on

- The server sends on or off for each filter.
- The page drops that and shows every filter as on. VE/layoutFixture.ts:64-66, VE/InspectorPanel.vue:161-166.
- It also shows the technical kind, not the name the streamer gave.

### OVR-32 [Medium] Nested scenes do not open in the list

- The canvas draws the inside. The list shows one flat row. VE/LayerRow.vue:101 and :143-165.
- You see something on the canvas that you cannot find in the list.

### OVR-33 [High] You cannot change a widget's settings here

- The inspector shows settings as plain text. VE/InspectorPanel.vue:429-439.
- The real form exists on the overlays page. dashboard/src/views/dashboard/overlays/components/OverlaySettings.vue:35.
- The scripts page already shares that form. So this editor can reuse it too.
- Needed: change a color or text here, and see it on the canvas at once.

### OVR-34 [Medium] Comes-on and leaves effects are missing

- The editor has no show or hide effects for a layer.
- Wissen Studio has "Comes on" and "Leaves", each with a time, a wait and a play button.
- It also links a scene or a layer to a flow with "Create flow". This editor has no link to pipelines.

## Code, people and devices

### OVR-35 [Medium] Visual changes never reach the code

- Code to visual works: the canvas shows the saved build.
- Visual to code is absent. No block or element inside a widget can be edited by hand.
- PLAN:47-57 describes that part. It is a large job of its own.

### OVR-36 [Medium] A moderator gets no reason

- By default a moderator may look, and an Editor may change. Source: ActionDefinitionSeeder.cs:378-401, VE/useEditorAccess.ts:20-46.
- The page hides the fields and the code button. It does not say why. VE/InspectorPanel.vue:299, VE/SetupEditor.vue:535.
- Needed: one line that says who can give the right.

### OVR-37 [Medium] The right to place a widget does not match the save

- The page allows a widget move with the right to edit widgets. VE/useEditorAccess.ts:20-23.
- The save would need the right to control OBS. CTRL:123.
- A person with only the first right would work, then get a refusal.

### OVR-38 [Medium] It does not fit a phone

- Three columns sit side by side, two with a fixed width. VE/SetupEditor.vue:484-492, VE/LayersPanel.vue:66, VE/InspectorPanel.vue:268.
- They have no small-screen layout.
- The drag layer does not stop the browser from scrolling on touch. VE/SceneCanvas.vue:407-416.
- Needed at least: look, hide, show and small moves on a phone.

### OVR-39 [Low] The work is not in the plan or the specs

- A search for "visual editor" found nothing in widgets-chat.md, integrations.md or the execution plan.
- The editor plan lives only in a separate worktree.
- The project rule says the execution plan is the work queue.

# Part 3. Why it loads slowly

### OVR-40 [High] Many heavy things start at once

These are causes in the code, not measured times.

- Every widget gets its own frame, project read, build and runtime. VE/WidgetFrame.vue:28-48, VE/WidgetFrameRun.vue:61-87.
- The Main scene in the bundled file has about 21 bot layers in view.
- A widget waits for both its project and its sample events. VE/WidgetFrame.vue:36-42.
- The layout read is several OBS calls, one after another. OBS/ObsControlService.cs:934-979 and :1035-1066.
- It asks for settings per browser source and filters per source.
- Through the bridge, each batch is a round trip. One that gets no answer can wait 15 seconds. OBS/Bridge/ObsBridgeRoundTrip.cs:37.
- The list waits until the layout is there. VE/SetupEditor.vue:284-286.
- The two sample clips are about 2.2 MB together.
- A picked widget runs a second time in the inspector. VE/WidgetPreviewPanel.vue:77-96.
- Each change in OBS reads the full layout again, after a short quiet time. dashboard/src/realtime/obs.ts:208-257.

What would help:

- Draw the saved boxes and names first. Then fill in the live parts.
- Show a still picture of each widget. Run only the picked one.
- Read one scene first, then the others.
- Change only the moved item, not the full layout.
- Measure first, so the largest cause is fixed first.

# Part 4. What is good and should stay

- Opening the editor changes nothing in OBS. CTRL:105-107.
- The server accepts only a short list of typed edits. DTO:17-44.
- The bot never overwrites a source that is not its own overlay. OBS/ObsWidgetSourceGuard.cs:18-24.
- A widget saved at a new size keeps its place in OBS. OBS/ObsWidgetSourceResizer.cs:24-32. Turned and flipped items are skipped.
- The bot adds overlays at the real canvas size, so they stay sharp. OBS/ObsOverlayInstallService.cs:235-261.
- The add-to-OBS dialog on the OBS page lets you pick a scene for each overlay. dashboard/src/views/dashboard/obs/components/InstallOverlaysDialog.vue:12-13.
- Snap, guides, gap labels and eight handles are a solid base.
- The feature is behind a flag that starts off. server/src/NomNomzBot.Infrastructure/Content/Platform/ClientFlagSeeder.cs:43-50.

# Part 5. A sensible order

- **First, make it safe.** Fix OVR-02, 03, 04, 05, 22 and 24.
- **Second, connect what exists.** Save, order, lock, hide, remove and rotate. That is OVR-01, 15, 18, 21, 30 and 37.
- **Third, make it true.** Real pictures, real filters, clear OBS states. That is OVR-07, 17, 31 and 32.
- **Fourth, make it useful.** Add sources, edit settings, values per scene. That is OVR-06, 08, 09, 10 and 33.
- **Fifth, make it complete.** Two canvases, sharing, effects, phone, and editing inside a widget.
- Do the load time work beside the first step. Start by measuring.

# Part 6. Not checked

- No live run. So "works end to end" means the code path is complete from page to OBS and back.
- No load times were measured.
- It was not checked for which channels the flag is on now.
- Of the marketplace code, only the bundle format file was read.
- The server code for building widgets was not read in full.
- The small text in the Wissen Studio pictures was read at reduced size. Short labels may be slightly off.
- The Wissen Studio pictures show what its screen offers. They do not prove how well it works.
