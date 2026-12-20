# Visual editor: plan (draft 1, 2026-12-13)

Status: design talk with Stoney and Kitty, live, 2026-12-13. Nothing is ordered to build yet.

## 1. What Stoney decided (verbatim sources in memory)

- 12-08: order = overlay sets, visual editor, showcase (free sharing), selling.
- 12-08: "The visual editor is for both a streamer who can't code and for a designer who can't code."
- 12-08: "full compliance with our code editor ... go back and forth ... they need to stay fully linked."
- 12-08: OBS layers (backdrop, camera, front); "saving should instantly be reflected".
- 12-08: use existing OBS plugins (Advanced Masks, Composite Blur); proven in a test OBS 32.2.2.
- 12-12: "drag smaller little Lego pieces into a little widget and then turn it into a code widget. Which still has all the options for changing size, fonts, colors, margins, paddings".
- 12-12: pipeline, code scripts, widget creator in code and visual: "one system under the hood".
- 12-12: Kitty's BRB case: the same chat widget needs other values per scene.
- 12-12: marketplace: browsable, one-click "add to bot, add to overlay", no download and import.
- 12-07: "The only thing that matters is how the user writes the code."
- Kitty's written wishes: being written 2026-12-13. Add them here as section 9.

## 2. What exists today (read 2026-12-13)

We have:
- Widgets as code (Vue, React or plain), with versions, settings and their own overlay token. `Domain/Widgets/Entities/Widget.cs:27-123`.
- Settings forms made from code with `defineSettings`, read without running the widget. `Infrastructure/Widgets/SdkSettingsDeclaration.cs`.
- Field types: on/off, number, text, color, select, multi-select, json, resource picker, show-when. `Application/Widgets/Dtos/WidgetSettingsSchemaDtos.cs:28-60`.
- The code editor in the dashboard, with preview, tests, problems and SDK reference. `dashboard/src/components/code-editor/`.
- A Vue compiler in the browser for the preview. `code-editor/preview/sfc-compile.ts`.
- Canvas size from code with `defineCanvas`. `Infrastructure/Widgets/WidgetCanvasDeclaration.cs`.
- OBS control: 19 actions and the bridge page. `Infrastructure/Obs/`.
- Anchor-aware resize from the OBS scene-item transform. `AnchorResizeCalculator.cs:59-130`.
- Bundles with 12 item types, import and export. `Application/Contracts/Marketplace/BundleManifest.cs`.
- Pipelines as a tree. `dashboard/.../pipelines/components/stepTree.ts`.

We miss:
- Scenes, overlay sets and placements.
- Settings per scene.
- Typed OBS actions for transform, mask and blur. Today only the raw request can do it.
- Scenes, sets and placements in bundles.
- The visual block editor.
- Showcase and sharing permissions.

## 2a. Vue only (Stoney, 2026-12-13)

"we should combine the visual editor with Vue only." Plain HTML widgets stay in the code editor, but the visual editor reads and writes Vue SFCs only. Supporting plain HTML in the visual editor would cost far more work for no gain.

English only for the prototype (Stoney, 2026-12-13): "Let's turn off the translations in Dutch for this mockup work ... We are streaming, we're live, so everyone needs to be able to read it." Dutch keys are added before the branch merges.

## 3. The core decision: one model, code is the truth

Recommendation (Arc):

- **The widget source (a Vue SFC) is the only truth.** The visual editor never stores its own format.
- **Blocks are real Vue components** from one NomNomz block library (`<NnzText>`, `<NnzImage>`, `<NnzStack>`, `<NnzChatList>`, `<NnzAlert>`, `<NnzProgress>`, `<NnzTimer>` ...). The code editor autocompletes the same blocks.
- **The visual editor edits the SFC template as a tree** (Vue's own compiler parses it; we print it back). It understands blocks and plain HTML elements. Anything it cannot edit (a custom `v-for`, script logic) shows as a locked "code block": you can move it, not open it. Nothing is lost on the round trip.
- **Style values become settings.** "Make this configurable" on any style (size, font, color, margin, padding) writes a `defineSettings` field and binds it. The settings form is then generated, like today.
- **Pipelines stay pipelines.** A block event ("on click", "on alert end") can call a pipeline or a script through `actions.invoke`, which exists.

Why: a second format means two truths and a later overhaul. Webflow and Builder.io use this same split (known blocks + opaque code islands).

## 4. New data model (settle before any UI)

- **Scene**: a channel's scene. It links to an OBS scene by name/uuid, optionally. It carries capability tags (Jakob's `takeover`, `ide` case).
- **OverlaySet**: a named group of scenes + widgets + a theme (fonts, colors). It is the thing you share or sell.
- **Placement**: widget, OBS source or nested scene X in scene Y, per canvas: position, scale, rotation, crop, alignment, z-order, visible, filters (mask, blur, stroke, shadow, color). See 5a.
- **Settings resolution**: widget defaults < overlay set theme < scene override. A scene override stores only the keys that differ.
- Both migration sets (Postgres + SQLite).

## 5. OBS link

- Placement save → `SetSceneItemTransform` at once; OBS move → placement update (OBS events already flow).
- Typed actions to add: transform, mask (Advanced Masks), blur (Composite Blur), with "plugin missing" degrade.
- Layers map to OBS scene items in z-order; the camera layer stays an OBS source, never a browser source.
- Proposal P-J1 (Jakob, 2026-12-13, verbatim): "(1) Create a scene called Nomz - this is where all your items managed by nomznomz bot are authoritatively stored. Anything added to other scenes is a *reference* in obs (2) the references on a scene are stored by nomz and nomz is the authority on where those items appear. (3) when nomz adopts something, it moves it to the nomz scene and replaces the original in obs with the reference". Status: proposal under test (Stoney: treat streamer input as proposals and test cases). Arc's view: accept the direction; it removes the "change it in two places" problem and kittE's 46 camera copies. Open points to test: a "reference" is an OBS scene item of the same source (per-scene transform), not a nested Nomz scene (one shared transform); a move made in OBS on an adopted item becomes a Nomz edit, never a snap-back fight (optional OBS item lock); adoption is opt-in per item, shows a dry-run list, backs up the scene collection first and has one-click undo; OBS groups cannot sit in two scenes, so adopting a group needs a rule; source filters are shared across scenes. First test: Stoney's playground scene acts as the Nomz scene. If P-J1 is accepted, it replaces the split below for adopted items.
- Groups (Jakob, 2026-12-13, verbatim): "groups do two things for me. They provide a filter layer independent of the source as was mentioned by the bot, and it's accepted that grouping is genuinely broken in OBS. It could be solved with nested scenes, but nested scenes too deep begin to tax the obs cpu". Design: Nomz offers a group as a layer with its own filters; it maps to one flat nested scene (depth 1), never deep nesting.
- Test OBS (Arc, 2026-12-13): an always-on OBS 32.2.2 container on nnz-devbox with all four setups as scene collections (/home/dev/tools/obs-test). Main-canvas scene counts match the exports (Stoney 4, kittE 53, aaoa_ 16, Jakob 17); vertical-canvas scenes (Jakob 11, aaoa_ 2) are a second canvas, which backs the two-placement decision.
- Principle P-J2 (Jakob, 2026-12-13, verbatim): "I want you to succeed. BUT, think about the hundreds of tiny streamers who hate fighting with OBS. we solve for them first by simplifying the "obs" part". kittE: "With this I agree!!!". Arc's view: accepted as the order of work. The first version serves a small streamer: one camera, one game capture, one Nomz overlay, set up from the dashboard with no OBS knowledge. Power setups (17 groups, 53 scenes) are test cases for later phases, never the first target.
- Source of truth (Jakob asked, 2026-12-13): split by owner. Nomz owns what runs inside its overlay (widgets, their settings, layout inside the browser source). OBS owns its scene items (position, crop, visibility, filters). For a linked OBS item, OBS is the record: Nomz writes the change, then reads OBS back, and a move made in OBS updates Nomz through `SceneItemTransformChanged`. No silent second copy. On reconnect, Nomz re-reads OBS and never pushes stale placements.
- Read-only mode: the OBS link can run read-only (import and mirror, never write). Prototype writes go only to a playground scene.

## 5a. How aaoa_ and Jakob build in OBS (counted from their exports, 2026-12-13)

aaoa_:
- 18 scenes with 103 items. 42 of those items are nested scenes.
- He uses only the Move transition.
- 43 Move filters animate sources per scene.
- 5 Advanced Masks and 2 Composite Blur filters.
- 12 crops, and 37 rotated items.
- Stroke, shadow, color and retro filters.
- Two canvases: horizontal and vertical.
- Everything is sized by scale, not by a bounds box.

Jakob:
- 28 scenes with 236 items. 33 of those items are nested scenes.
- He uses the Fade transition.
- No Move, mask, blur or crop. He has 6 shadow filters and 2 shader filters.
- A vertical twin for every scene.
- 26 media clips stay hidden until the bot shows them.

What it means for the model:
- **Placement = full OBS transform**: position, scale, rotation, crop (4 sides), alignment, z-order. Not just x/y/w/h.
- **Nested scenes are first class**: a placement can hold a scene, not only a widget (Jakob's "Compound Objects", aaoa_'s `[N]` helpers).
- **Per-scene look of the same source is the norm**: aaoa_ moves, masks and blurs the camera per scene with Move. Our scene override must cover transform + mask + blur + filter values, and the change between scenes must animate (drive the Move transition, never fight it).
- **Filters are part of the layout**: mask, blur, stroke, shadow, color, crop filter. The editor shows them on the placement and writes them to OBS; a missing plugin degrades to "not shown".
- **Two canvases**: a placement exists per canvas (horizontal and vertical).
- **Import first**: read an existing scene collection (from OBS via the bridge) into scenes + placements, so nobody rebuilds by hand. Secrets in source URLs are never stored (aaoa_'s export held live tokens).

## 5b. Design and user flow (draft, 2026-12-13, from Stoney's StreamElements screenshot)

StreamElements editor: events and states left, canvas center, flat component list right (hue, saturation, x, y, w, fade in/out), Designer/Code view switch, preview button. Its preview does nothing.

Ours, in the bot's card look (cards with gaps, pill bars):
- Left card: layers tree. Scene, then layers (backdrop, camera, middle, front), then widgets, then blocks. Drag to reorder and nest. Author badge on locked blocks.
- Center: a live canvas. The real widget runs with the channel's real data, and the bottom pill bar fires test events (follow, sub, cheer, raid) so states play on the canvas. Snapping and guides, rulers, the OBS canvas size.
- Right card: inspector in sections: layout (position, size, rotate, crop, auto layout), style (font, color, spacing, border, shadow), mask and blur, data (what the block shows), and "make configurable". A dot marks a value changed in this scene, with "reset to default".
- Top pill: scene switcher, horizontal/vertical toggle, Designer/Code switch (same file, both ways), save state "live in OBS".
- Saving goes to OBS at once; moving a source in OBS moves it here.
- Stoney's corrections, 2026-12-13, verbatim: "when I select an element, its [z-]index changes" (selection never changes stacking; the outline is a separate overlay). "Items need to be able to seamlessly snap to every other position. So being specific about margins and paddings around the container can be done." "the top and the bottom were halved to meet the 32 pixels. So the now playing has a 16 pixel padding top and the queue has a bottom padding of 16 pixels. They need to be able to snap together as a single unit." So: snap to every edge and center of every element and the canvas, on outer box and padded content box, with the gap shown; elements can be linked to move as one unit.
- Not Figma: no pen or vector drawing, no infinite canvas, no pages, no free components system. One fixed canvas, blocks with presets, fewer controls.

## 5c. Three real setups (2026-12-13): what the whole editor must cover

kittE (export cleaned with the OBS share cleaner, 0 secrets left):
- 53 scenes, almost one per game. No nested scenes. 232 items, 45 hidden.
- Her camera sits in 46 scenes as 46 copies, in 5 different positions. One StreamElements overlay sits in 45 scenes.
- Fade, plus swipe, slide and stinger transitions. Chroma key on the VTuber, crop filters.
- Browser sources: StreamElements (4), Stream Stickers, two Google Docs, a Satisfactory calculator.
- Lesson: she rebuilds the same layout per game. She needs shared layers: one camera, one chat, one alert layer, used by every game scene, with a per-scene position only where it differs. A new game scene should be "copy the layout, pick the game capture".

aaoa_: 18 scenes, 42 nested, Move transition with 43 Move filters, masks, blur, crops, 37 rotated items, two canvases. Own overlays (9), Pixelplush, StreamElements. Raid scene filled by hand.

Jakob: 28 scenes, 33 nested ("Compound Objects"), Fade, vertical twins, capability tags in scene names (`[t]` takeover, `[s]`, `[i]` IDE, `[w]` work), 26 bot-driven media clips, his own local apps (8 localhost sources), a speech transcript filter. Firebot does his logic (setup-inventory.md, research folder).

What the editor as a whole needs, from these three:

Triggers and events:
- Stream events: follow, sub, gift, cheer, tip, raid, redemption, chat message, command, first chatter, hype train, goal progress.
- Scene events: scene changed (from and to), scene has a tag, source shown or hidden, stream starting or ending, BRB entered or left.
- Time: countdown end, timer interval, timed lock expired.
- Widget events: a block reports back (win, lost, done), alert finished.
- Speech: streamer speech transcript (Jakob's banned-word game).

Actions:
- OBS: switch scene, show or hide a source, move or scale or crop a placement, play media, set filter (mask, blur, color), fire a Move transition, screenshot.
- Overlay: show an alert, push data into a block, set a block state, play a sound, show a full-screen clip.
- Bot: chat message, refund a redemption with a reason, set or lock a variable with a time limit, add to a counter or currency, call a pipeline or a script.

Inputs (settings form fields), beyond today's types:
- Scene picker, source picker, tag picker, font picker, image and sound and video picker (from channel assets), duration, position anchor, color with opacity, gradient.
- Per-scene override on any input.

Blocks (from all three setups):
- Text, image, alert, timer and countdown, chat (kittE's five).
- Then: progress bar or goal, latest-events labels (the StreamElements screenshot), raid welcome (name and avatar), podium (FIRST!), TTS stage with avatars, stickers.

Editor features:
- Shared layers across scenes, with per-scene position (kittE).
- Nested scenes as a placement (aaoa_, Jakob).
- Scene tags as data, readable by pipelines, so "only on takeover scenes, else refund" is one click (Jakob).
- Import an OBS scene collection through the bridge or a cleaned export file.
- Live canvas with test events; two canvases.

Correction 2026-12-13: OBS groups were missed in the first count (they sit in a separate `groups` list in the export). Jakob has 17 groups (crop and rounding helpers like "Camera - Rounding", "Podium Crop to Places", "Chat 5 Line - Skew"), kittE 3, aaoa_ 0.

Stoney (export + live read): 4 scenes (Starting, Main, Main blur, Ending), 119 items, 5 groups. Group "Widgets" holds 14 bot widgets (Now Playing, SR Queue, Chat, Leaderboard, FeatherEvent, Badge, Emote Wall, Event Ticker, Poll / Prediction, Drop Game, BSOD, and 3 off). Groups "NomzBot" 1 to 4 are one copy per scene of the same 7 sources (Music, Bot Audio, TTS, Bot Control, Media Share, Alerts, Stage): the same copy problem as kittE, a shared-layer case. Composite Blur on the screen capture for "Main blur". Browser sources: api.nomnomz.bot (14), nomnomz.bot (12), CodePen (3).
- Import must read groups as well as scenes. The bot's scene-items endpoint fails on a group today ("The specified source is not a scene. (Is group)"); OBS has GetGroupSceneItemList for this.

## 5d. Setup cleanup step (Stoney, 2026-12-13: "detect and parse the mess ... and offer a cleanup step")

On import (OBS bridge or a cleaned export), the bot reads the setup and offers fixes, each with a preview, one at a time, never automatic:
- Repeated sources: the same source copied into many scenes (kittE: camera in 46 scenes, overlay in 45). Offer: one shared layer, used by all those scenes; the few different positions become per-scene positions (kittE: 5).
- Same layout, different game: scenes that are equal except the game capture (kittE: one group of 26, one of 7). Offer: one layout, and each game scene only picks its game.
- Dead weight: sources hidden in every scene they are in (kittE: 18). Offer: remove, or keep as a bot-driven source (Jakob's hidden clips are deliberate, so ask).
- Sources in no scene, empty scenes (kittE: 0 of each).
- Secrets in source links: warn and move them out (aaoa_'s export).
Every fix is applied through OBS with an undo (the old scene collection is backed up first).

## 5e. Every OBS source type, real or mocked (Stoney, 2026-12-13)

Stoney, verbatim: "you need to mock real OBS sources. So a real camera source, a real browser source, a real window capture, and everything that OBS supports should be mocked for real or used directly from OBS and moved over to the visual editor. And then we can make a box and we can assign it through a configuration. This is a browser source, or this is a whatever source, to anything that OBS supports." He sent OBS's Windows Add Source list as the reference.

The catalog is OBS's own list (Windows names), each mapped to its kind id per platform. Ground truth: the test OBS answered GetInputKindList (Linux, 13 kinds, scratchpad obs-input-kinds.json with defaults) and the four setups use 20 kinds.
- Application Audio Capture: wasapi_process_output_capture, sck_audio_capture. No box; an audio strip with a moving meter.
- Audio Input Capture: wasapi_input_capture, coreaudio_input_capture, pulse_input_capture, alsa_input_capture. Audio strip.
- Audio Output Capture: wasapi_output_capture, coreaudio_output_capture, pulse_output_capture. Audio strip.
- Browser: browser_source. A bot widget runs live with sample events; any other page shows a page frame with its host name (no live iframe).
- Color: color_source, color_source_v3. Its real color and size.
- Display Capture: monitor_capture, screen_capture, xshm_input, pipewire screen. A desktop mock (wallpaper, taskbar, windows).
- Game Capture: game_capture. The game loop (Wing It!).
- Image: image_source. A picture at its real size.
- Image Slide Show: slideshow, slideshow_v2. Pictures that change on its interval.
- Media: ffmpeg_source. A looping clip.
- Scene: scene. Its own items, drawn nested (aaoa_ builds almost everything this way).
- Text (GDI+) and Text (FreeType 2): text_gdiplus, text_ft2_source(_v2). The real text with its font, size and color.
- Video Capture Device: dshow_input, macos-avcapture(-fast), av_capture_input, v4l2_input, pipewire-camera-source. The camera loop (Tears of Steel).
- VLC Video: vlc_source. A looping clip.
- Window Capture: window_capture, xcomposite_input. An app window mock with the window's title (Spotify, Chrome, Claude, ...), never the game loop.
- Group: group. Its items.
- Plugin kinds (for example spout_capture for Spout2 and VTuber apps): a labeled poster with the plugin name.

A box you assign: "Add source" opens this same list; the new box takes a type, and the inspector's "Source type" select changes it to any other type, showing that type's settings (from OBS's defaults). Later, with the OBS bridge, a box can show the real source from OBS (GetSourceScreenshot frames).

## 5f. Event widgets fire on a trigger, not in a loop (Stoney, 2026-12-13)

Stoney, verbatim: "Not everything needs to be permanently running. So things that only fire when a user triggers it should not repeat over and over. That should get a normal trigger."

- Always-on widgets (chat, now playing, ticker, leaderboard, goals) show sample state and may keep updating.
- Event-fired widgets (alerts, TTS caption, Lucky Feather, confetti, stickers, drop game, Media Pop) stay idle. The inspector gives the selected one a Test button per sample event. One click plays it once, then it goes idle.
- Stoney, verbatim: "No, we don't need a new field on the server. That's nonsense. We are mocking. ... the only thing that we need is loop on or loop off." So: a "Loop samples" switch per item in the inspector, UI only, no server field. Loop off by default.

## 5g. Click picking: small widgets first, full-screen widgets out of the cycle (Stoney, 2026-12-13, confirmed: "I should not have to fight over which widget I want to click. If the full screen widgets have a large area that are not covered by small widgets, then the small widgets should have their individual cycle.")

Stoney, verbatim (voice): "my full screen widgets have the whole center of my overlay available for that cycle specifically. So my individual components that can be filtered out for this click cycle should be excluded. ... The small widgets should be selectable on their own, and only the small widgets should cycle when they have overlap."

Arc's reading: a click hits what is drawn under the pointer, not the empty box around it. Full-canvas items (alerts layer, confetti, stage) join the click cycle only where nothing smaller is under the pointer. Repeated clicks cycle only among items that really overlap at that point. The layers list still reaches everything.

## 6. Marketplace

- New bundle item types: `scene`, `overlay_set`, `block` (a reusable block a designer made).
- Install = one click: creates widgets, scenes, placements, and (when OBS is linked) the OBS sources.
- Sharing needs a permission list per item first (a shared widget acts as the streamer).

## 7. Phases (each one ships on its own)

1. **Model**: Scene, OverlaySet, Placement, scene overrides, API + tests. No editor yet.
2. **Scene overrides in today's form**: Kitty's BRB case solved with the existing settings form.
3. **Scene import + placement editor**: read the OBS scene collection into scenes and placements; drag, scale, rotate, crop, mask per scene, both canvases, live to OBS both ways, Move transition aware.
4. **Block library**: the Vue components, typed in the code editor, previewed.
5. **Visual block editor**: tree edit of the SFC, style panel, "make configurable".
6. **Overlay sets in bundles** + one-click install into bot and OBS.
7. **Showcase** (free sharing), then **selling**.

Phases 1 and 2 also fix things streamers have now. Phase 5 is the big one.

## 8. Open questions for Stoney and Kitty

1. Is "code is the truth, with locked code blocks the visual editor can't open" OK for Kitty?
2. Which blocks does Kitty want first? (Proposal: text, image, box/stack, chat list, alert, progress bar, timer.)
3. Must the visual editor do animations (enter/exit, keyframes), or only layout and style at first?
4. Per-scene overrides: only settings and position, or also show/hide parts inside a widget?
5. Vertical canvas (Jakob's `V -` scenes): one placement per canvas, or a separate scene?
6. Is the canvas a free canvas (absolute) or a layout canvas (rows/columns like Figma auto layout)? Proposal: both, auto layout inside a widget, absolute for placements in a scene.

## 9. Kitty's wishes

Kitty in chat, 2026-12-13, verbatim:
- "Ah, right! And that can then be added to the overlay" (a block-built widget goes on the overlay).
- "Okay cool! The examples given are actually already blocks I was typing up. So text, images, alerts, timers and chat." (answers question 2: first blocks are text, images, alerts, timers, chat).

- "The code blocks should indeed be locked if they are from a user that didn't make the block. If it is the user that made the block, it should either allow it to be opened, or point to where it can be edited. A indication of who made it should also be visible in the editor, but not in the actually block it self." (answers question 1: lock depends on authorship; own blocks open or link to the code editor; author shown in the editor UI, never rendered in the block).

- "As for the animations, I am not sure if I *want* that in the first version, as I don't use them. I think it would be nice, yes, but since I don't use it my self, I find it hard to answer that my self." (question 3: Arc decision, animations not in the first version; the block model keeps room for enter/exit animations later, and aaoa_'s Move transition use is the reference when they come).

- "As for the widgets them self: I think having to show or hide parts within a widget within a scene is kind of defeating the purpose of it all. While it would allow for customization of each widget within a scene, it will also become a hassle to maintain as a streamer. So only allow for settings and position within a scene." (answers question 4: a scene override holds settings and placement only, never per-part visibility inside a widget).

- "I don't understand the vertical canvas question, so I would need some explanation on that. As for the last question, that is okay for me." (answers question 6: auto layout inside a widget, free placement in a scene; question 5 explained, decision below).
- Question 5, Arc decision: one scene, two placements (horizontal and vertical) per widget; the vertical one starts copied from the horizontal one and can be moved on its own.

- "Also my main issue with SE is that I need to click the settings open, to change the settings. I want to click the element and change the settings, without looking for it first." (rule: selecting an element on the canvas or in the layers tree opens its settings in the inspector at once; no expand step, no search).

- "The idea was to have a scene per game, with game specific context and overlays" (so the cleanup must keep per-game extras: shared base layout + a per-game layer on top, not one flat layout).

- "Btw, I do have all the stream elements assets downloaded as well..." (her StreamElements overlay assets are available for an import test).

Jakob (theCodeDrift) in chat, 2026-12-13, verbatim: "How do you transition the camera position? websockets?" "So you add the camera in nomnomz and associate it with a device in OBS, and then nomz can control it?" "because that does get past the 'I have to change things in two places' hurdle" "you can emulate it with spout2 and veadeotube" "or vnyan/vbridger/vtubestudio". kittE: "You can use VNyan on itch". (Design: the camera is a placement in the bot bound to an OBS source; VTuber apps feed it through Spout2 or their own OBS source.)

- Jakob: "You can even just use a media source as the 'camera' for testing. In theory you can associate anything in the visual editor with an object inside of obs" "Well, anything except its own overlay. That'd be a really awkward loop" "How does the visual editor support embedded content (youtube / twitch) which are often in iframes? ... The answer might actually be to add the browser source into obs and then hand control of it to nomz" "the live player instead of the clips". Design: any OBS source can be a placement (never the bot's own overlay source, guard the loop); embeds become an OBS browser source the bot places and controls; the editor canvas shows them as a poster frame, not a live embed.
- Jakob: "hopefully not player.twitch(dot)tv because that sends ads on livestream. Context - when I raid out, I show a 'preview' of where we are going which is that raid target's live stream" "'real twitch embed' is the problem ... it sprays ads everywhere even if you have turbo" "I think being able to associate an item in OBS with the nomnomz bot is really powerful. It gets you close to a 'single scene' setup where your whole OBS is managed by the nomz overlay". Design: a raid-target preview uses the Helix live thumbnail (refreshed) or a recent clip, never the anonymous embed player.
- Stoney: preview content for game and camera = cheap looping test videos (FFmpeg test sources, a sample clip), with clipping, masking and effects on the camera.

(her full notes still to add)

## Stoney 2026-12-14 (verbatim, with a screenshot of the Starting scene)
"so i am still missing widgets, the initial load time is way too long. and my scenes are not 100% matched to my real obs setup. i am also still missing the widget preview sidebar we have in the code editor screen, when switching to editing code we should transform the page to be the code editor. so in a way both pages should be a merged page. i will leave this up to you on what the most efficient way to do this is, but i am expecting proper code and small building blocks to reuse and composables and api's for everything."

## 10. Release gate and the one server deploy (Arc, 2026-12-14)

Release gate, before any push:
- G1. The visual editor sits behind the platform flag `visual-editor`. A flag that does not exist is off, so every channel is off by default; Stoney turns it on for his channel with an override on the admin Feature flags page. Off means: no nav entry, the route sends you to the overlays page, and the editor-only server endpoints answer FEATURE_DISABLED.
- G2. A fresh-eyes quality pass on everything the branch changes that shows with the flag off (overlays code editor, Media Pop placement, code-editor preview and fire tabs, the Vite plugin, the shared canvas blocks, the OBS service). Every finding fixed or written down with a reason.
- G3. Speed measured on a production build, branch against master, for opening a widget in the code editor from the overlays page. The branch must not be slower than master. The dev server number is reported apart, because Vite dev serves hundreds of unbundled modules.

The one server deploy. The source-of-truth decision in section 5 holds: for a linked OBS item, OBS is the record; the editor writes to OBS and reads OBS back. So the server surface is OBS reads, typed OBS writes and live change events. Everything the next editor phases need goes in this deploy:
- S1. Client flags read: `GET /channels/{channelId}/client-flags` answers the evaluated state of an allow-list of client-visible flags (first entry `visual-editor`). No other flag key leaves the server.
- S2. Scene layout (built): add each source's filters (name, kind, enabled, index) so the saved collection is no longer needed for filters.
- S3. Input kinds: `GET obs/input-kinds` answers OBS's kind list with each kind's default settings, for the "Add source" list and the source-type select (5e).
- S4. Screenshots: the existing source-screenshot request takes an optional width, height and compression quality, so the canvas can ask for small frames. Same permission as today (`obs:control`): a hidden capture can show private screen content.
- S5. Live layout changes: the dashboard forwarder also sends item moves (`SceneItemTransformChanged`, coalesced per item to at most one per 100 ms), item added, removed and reordered, input added, removed and renamed, filter added and removed, as one `sceneLayout` change kind. The dashboard refreshes the layout read on it. Moves arrive only when the connection's event mask has the transform bit; the editor tells the streamer how to turn it on, the bot never changes the mask on its own.
- S6. Typed layout edits: `POST obs/scene-layout/edits` takes a list of typed edits, run as one OBS batch that stops at the first failure, and answers per-edit results plus the layout read back. Edits: set transform, show or hide, lock, set order, remove item, add a bot widget as a browser source (the server builds the address with the token; the client never sees it), set filter on or off, and set input settings for non-browser inputs through a per-kind allow-list of keys (text, font, color, size; never a URL or a file path). Permission: the same action as today's scene-item writes. Flag-gated.

kittE's use case (section 11) adds two things to S6, so the first write deploy already carries them:
- Reach. Each edit result names the scenes it reaches through nested scenes and groups (cycle guard, depth 16), and says whether it reaches the scene in Program, and in Studio Mode the scene in Preview. The editor shows "this change is live now" before the streamer applies it.
- Dry run. `dryRun: true` validates every edit and answers the reach with zero writes. A test proves the edit batch never carries a Program or Preview scene switch.

Not in this deploy, on purpose: the bot-side Scene / OverlaySet / Placement model (section 4). Its open questions (section 8) are Stoney's and Kitty's, and a schema built on guesses is the expensive kind of change.

## Stoney 2026-12-14, later (verbatim, voice)
"It may be the developer mode that makes the thing so slow, but it's still super slow. It does not pass the quality bar. Like the designer is not anywhere near finished. So this should be a feature flag, 100%. It should not be enabled by default because it's not ready. If you want to make pushes to the live server, then there is no way in hell that I'm letting you do that without a true and proper quality pass on everything that is shown without this feature flag. So that includes whatever you touched with this change. So if you do want to make this change, you will do it right. And you will hide the visual editor behind a feature flag. Make sure that you did not duplicate code, that you structured the code correctly, that the code is still safe, that my users are still safe, and that I'm not risking a broken server. Because right now I am looking at my logo overlay in the code editor directly from overlays, and it's not showing. So, it took a very long time. Never mind, I spoke too soon. It just took a very long time. So we have some degraded performances on dev. And it may be the server, it may be the browser, it may be the insane amount of assets that are not bundled. Either way, it is not according to my standards yet. So before we actually make a push, we correctly do the thing right, and we look ahead to what we need. So if we are going to make a backend change, we are going to prepare for what we're going to need for the visual editor. Because I am not going into, oh wait, we forgot about this response from the server. Oh, we need to wait another 45 minutes because we need to make a new deploy. That's not efficient enough. We need to think about this. So please do the thinking as my CTO arc and do this right."

## 11. kittE's OBS use case (2026-12-14, her document "OBS_use_case_Emmily_1.md", Dutch, translated)

Her setup:
- One main control scene nests other scenes: Starting Soon, Starting Soon with Timer, Ending, BRB, a games group, and Unity.
- A template scene is copied once per game.
- One camera source is reused in many scenes, with a different position per scene. The "46 cameras" are 46 placements of one device, not 46 devices.
- She uses Studio Mode. She knows that editing a nested scene (for example Unity) also changes it live in Program, and sometimes she wants that.
- Today her bot command switches straight to the standalone Ending scene, instead of showing the Ending layer inside the control scene. That is a bot command issue, not an editor issue (execution plan: S-OBS-NESTED-SCENE-COMMAND).
- She does not want the bot to switch live scenes on its own, ever, without her explicit command.

Her use cases:
- UC-01: keep the nested composition exactly as it is.
- UC-02: one shared camera, with a transform per scene.
- UC-03: an explicit difference between Preview, Program and the transition.
- UC-04: a non-destructive export that shows what is created, reused or changed before anything is written.
- UC-05: no autonomous scene switches.
- UC-06: support every OBS structure (nested scenes, groups, shared sources).

How the design answers them:
- UC-01, UC-02 and UC-06: the scene layout read (S2) carries nested scenes, groups and shared sources as OBS has them; the editor never flattens them.
- UC-03: every edit answers its reach (section 10, S6): which scenes it touches, and whether it is live in Program or in Preview.
- UC-04: dry run (section 10, S6) shows each change before any write.
- UC-05: the edit batch never switches the Program or Preview scene; a test proves it.
