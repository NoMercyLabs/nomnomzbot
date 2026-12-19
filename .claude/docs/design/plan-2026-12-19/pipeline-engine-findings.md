# Pipeline engine: what it can and cannot pass between steps

Read-only code study. No build, test or live run was done. Each claim comes from reading code.

Short names for paths, all under `server/src`:

- INF is `NomNomzBot.Infrastructure`.
- APP is `NomNomzBot.Application`.
- API is `NomNomzBot.Api`.
- DOM is `NomNomzBot.Domain`.
- ENGINE is `INF/Platform/Pipeline/PipelineEngine.cs`.
- VALIDATOR is `INF/Platform/Pipeline/CommandConfigValidator.cs`.
- REGISTRY is `APP/Abstractions/Templating/TemplateHelperRegistry.cs`.
- DASH is `dashboard/src/views/dashboard/pipelines`.

## 1. The answer first

- The engine does not need wires. Every step reads and writes one shared set of named values.
- The editor cannot offer those values well, because the actions do not say what they write.
- There are 132 actions. None declares its results with a name, plain label, type and sample.
- 3 of 132 declare only the name of a value they write.
- About 24 of 132 write named values. Most of those names are known only inside the C# code.
- The save check refuses many of those real names. A user cannot save `{payout}` after the game step. See ENG-01.
- The trigger side is better than it looks. The bot already has a list of sample data for every main trigger. It serves code scripts only. Pipelines do not use it. See ENG-10.
- The dashboard has no control to edit a condition. A new "if" block has no condition, and the user cannot add one. See ENG-20.
- The smallest change is to describe what exists, not to rebuild the engine. See section 9.

## 2. Most important defects

**ENG-01. The save check refuses values that steps really write.**

- The check accepts three groups of names: the helper list, the engine's own names, and names from fields marked as "declares a variable" (VALIDATOR:126-150, 278-284).
- Only three fields have that mark: `check_balance.set_var`, `pick_from_list.variable` and `set_variable.name`.
- Those marks are at `INF/Economy/PipelineActions/CheckBalanceAction.cs:34`, `INF/PickLists/PipelineActions/PickFromListAction.cs:57` and `INF/Platform/Pipeline/CoreActions/SetVariableAction.cs:26`.
- `play_game` writes `outcome`, `payout`, `net` and `balance` (`INF/Economy/PipelineActions/PlayGameAction.cs:90-93`).
- I searched every helper file for those names. I found no entry for them.
- So a message such as "You won {payout}" fails with `UNKNOWN_TEMPLATE_HELPER` (VALIDATOR:104-115).
- The same gap holds for: `giveaway.winners`, `session_id`, `obs.response`, `obs.screenshot`, `obs.last_error`, `vts.response`, `vts.last_error`, `tts.audioUrl`, `tts.durationMs`, `tts.voiceId`, `scene.token`, `raid.fires_at_utc_ticks`, `user.found`, `user.avatar`, `user.display_name`.
- It also holds for trigger data: `timer.name`, `webhook.*`, `payload.*`, and `event.*` after a wait.
- Conditions are not checked, so the names do work there.
- Proof status: read from code. A test that saves such a pipeline should confirm it first.

**ENG-02. A pipeline cannot save the names of its own inputs.**

- A pipeline can declare typed inputs (`APP/Commands/Dtos/PipelineInputs.cs:17-27`).
- The create path checks the steps and the inputs apart from each other (`INF/Commands/PipelineService.cs:160-166`).
- The validator gets only the steps (`PipelineService.cs:632-643`). It never sees the input names.
- The dashboard treats those names as known (`DASH/WorkbenchView.vue:297-305`). So the editor says fine and the save says no.
- An input works only if its name also exists in the helper list, or if a step sets it.

**ENG-03. "Wait for event" does not wait in a pipeline without blocks.**

- Pipelines with no block use a separate, older path (ENGINE:264-272).
- That path never looks at the "suspended" result (ENGINE:934-983). Only the block path does (ENGINE:1834-1843).
- So the steps after the wait run at once.
- The existing event test puts the wait inside a loop, so it does not catch this (`server/tests/NomNomzBot.Infrastructure.Tests/Platform/Pipeline/WaitForEventProductionWiringTests.cs`).

**ENG-04. "Not" is ignored in a pipeline without blocks.**

- The older path stores `negate` in the settings (ENGINE:1316).
- It then returns the plain result without turning it around (ENGINE:1007-1027).
- The block path does turn it around (ENGINE:1901-1902, 1957).

**ENG-05. The role condition always passes after a save.**

- The condition reads `min_role` or `role` (`INF/Platform/Pipeline/UserRoleCondition.cs:31-35`). Without them it asks for "viewer".
- The save keeps only operator, left, right and not (`PipelineService.cs:407-422`).
- The engine rebuilds only those fields (ENGINE:1960-1976).
- So "moderators only" lets every viewer through. This is a safety defect.

**ENG-06. The chance condition is always 50 percent after a save.**

- It reads `chance` or `percent` (`INF/Platform/Pipeline/CoreActions/RandomCondition.cs:28-48`).
- The save drops both, for the same reason as ENG-05.

**ENG-07. A switch or a repeat over a list does not read `{name}`.**

- These blocks accept `{{name}}` with two braces, or the bare name (ENGINE:2082-2097).
- The rest of the product uses one brace.
- The editor marks the switch value as a template field (`DASH/components/stepFields.ts:344`). A picked `{user.role}` is then compared as plain text and never matches.

**ENG-08. A changed pipeline loses its waiting runs.**

- Each save deletes all steps and gives each step a new id (`PipelineService.cs:353-367`).
- A waiting run remembers the old id (ENGINE:495). After the save it finds no step to continue from.
- The same fact blocks stable references to a step's result. See ENG-61.

**ENG-09. `lookup_user` replaces the person who started the run.**

- It writes the found person into `user.id` (`INF/Identity/PipelineActions/LookupUserAction.cs:36, 83`).
- Later steps that read `{user.id}` now mean the other person.
- If nobody is found, `user.id` becomes empty (`LookupUserAction.cs:83`).

## 3. Triggers and their data

**ENG-10. Sample data per trigger already exists.**

- `ITriggerSampleSource` gives one realistic sample with all variables (`APP/Contracts/CustomCode/TriggerSampleContracts.cs:19-39`).
- A catalog collects every source (`INF/Platform/Eventing/TriggerSampleCatalog.cs:17-36`).
- The samples are built by the same code as the live trigger. The command sample calls the live builder (`INF/Chat/EventHandlers/ChatCommandSampleSource.cs:45-51`). The timer sample does too (`INF/Commands/Jobs/TimerSampleSource.cs:35-41`).
- A resolver finds which triggers start a given pipeline: commands, chat triggers, timers, rewards, webhooks and events (`INF/CustomCode/CodeScriptTriggerResolver.cs:105-150`).
- One route lists the samples, on the code scripts controller (`API/Controllers/V1/CodeScriptsController.cs:269-291`).
- The pipeline editor does not call it. I found no use of it in the dashboard outside the generated schema file.
- A sample has names and values. It has no plain label and no value type.

**ENG-11. Chat command.**

- Data: user, user.id, user.name, platform, role, bits, message, target, args, args.count and args.1, args.2 and so on (`INF/Chat/EventHandlers/ChatMessageHandler.cs:2023-2049, 2081-2103`).
- Described: yes, by a sample. No labels or types.

**ENG-12. Chat trigger, a word or pattern in chat.**

- Data: the same as a command. The arguments are the whole message (`ChatMessageHandler.cs:1777-1818`).
- Described: through the command sample (`CodeScriptTriggerResolver.cs:136-138`).

**ENG-13. Stream event.**

- There are 52 event kinds in the preset list (`APP/Commands/Services/EventResponsePresetCatalog.cs`, presets from line 55).
- They cover follow, sub, gift, cheer, raid, poll, prediction, hype train, reward, ads, clip, ban, moderator, stream state, first chat, watch streak, voice, supporters, OBS and VTube Studio.
- Each preset lists its exact variable names. This is machine-readable.
- The run also gets `event.name` (`INF/Platform/Eventing/EventResponseExecutor.cs:632-674`).
- The helper route can narrow its list to one event (REGISTRY:144-173).
- The workbench never sends the event type. `StepInspector.vue:198-206` does not pass it to the fields. So the user always sees the widest list.

**ENG-14. Reward redemption.**

- Data: reward, reward.id, redemption.id, cost, input and the user fields (`INF/Rewards/EventHandlers/RewardRedeemedHandler.cs:613-630`).
- Described: yes, by a preset and by a sample source.

**ENG-15. Timer.**

- Data: timer.name and timer.message (`INF/Commands/Jobs/TimerService.cs:467-478`). The channel is the actor.
- Described: by a sample. The names are not in the helper list, so the save refuses them. See ENG-01.

**ENG-16. Incoming webhook.**

- Data: webhook.event_type, webhook.provider, webhook.provider_event_id and payload fields (`INF/Webhooks/EventHandlers/InboundWebhookVariables.cs:19, 34-36`).
- Described: by a sample. The payload names depend on the sender.
- The save refuses the names. See ENG-01.

**ENG-17. Voice word, giveaway, schedule and sub-pipeline.**

- Voice word: voice.word, voice.count, voice.sticker (`INF/Commands/VoiceTriggerPipelineTriggerSource.cs:43-49`). Described by the preset list.
- Giveaway prize: only the winner as the actor. No extra data, such as the giveaway title (`INF/Giveaways/GiveawayFulfillment.cs:242-252`). Not described.
- Scheduled run: the values captured when it was planned (`INF/Commands/ScheduledPipelineService.cs:421`). Not described.
- Sub-pipeline: its declared inputs. Described with name, type, required, default and description. This is the best contract in the system.

**ENG-18. One pipeline has no real list of triggers.**

- A table for triggers exists (`DOM/Commands/Entities/PipelineTrigger.cs:25-49`).
- I found no code that writes a user's trigger into it. I found no route to add one.
- Today many separate things point at one pipeline: a command, a timer, a reward and so on.
- That does give several triggers per pipeline. The pipeline itself does not show or own them.
- The "what uses this" route covers commands, chat triggers, timers and events only (`PipelineService.cs:505-523`). It misses rewards, webhooks, giveaways, schedules and other pipelines.
- Deleting a pipeline clears the same four links only (`PipelineService.cs:462-473`).

**ENG-19. Several triggers means several sets of data.**

- If a command and a raid start one pipeline, `{viewers}` exists only for the raid.
- A missing value must be shown as "only when started by a raid". No contract says this today.

## 4. Conditions

**ENG-20. The editor cannot add or edit a condition.**

- The details panel shows the condition as text only (`DASH/components/StepInspector.vue:236-240`).
- A new step gets `condition: null` (`DASH/components/newSteps.ts:40`).
- Only two ready-made recipes contain a condition (`DASH/components/recipes.ts:79, 161`).
- So "if" and "repeat while" are not usable from an empty pipeline.
- This alone explains much of "incapable of being useful".

**ENG-21. Three condition kinds exist. None describes itself.**

- Comparison, chance and role (`APP/Abstractions/Pipeline/ICommandCondition.cs:14-18`).
- The catalog sends only the type name (`API/Controllers/V1/PipelinesController.cs:169-174`).
- It does not send fields, operators, labels or value types.
- The compare operators are: equal, not equal, greater, less, at least, at most, contains, starts with, ends with (`INF/Platform/Pipeline/CoreActions/ComparisonCondition.cs:37-173`).

**ENG-22. The engine can do "all of these" and "any of these". The save cannot.**

- The engine walks groups with and, or and not (ENGINE:1877-1958).
- The wire shape holds one condition (`APP/Abstractions/Pipeline/PipelineStepDefinition.cs:17-64`).
- The save writes one row (`PipelineService.cs:407-422`).

## 5. Actions: 132 of 132

How to read this list:

- Each line gives the action, its settings, and what it writes for later steps.
- "Pick" means the setting has a real picker.
- "Writes nothing" means no named value. The step still sets `last.output`.
- Line numbers point to the action type in the file.

**ENG-30. Counts, from a text scan of the action files.**

- The scan found 233 settings.
- 73 have a picker kind.
- 24 are a fixed choice, 21 are a switch, 48 are a number.
- 63 are plain text. 2 are text lists and 2 are name-and-value maps.
- Shared helper code can shift these counts by a few.
- Settings have no label, no default value, no minimum or maximum, and no accepted value type in the contract (`APP/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs:219-232`).
- The dashboard makes the label from the setting name (`DASH/components/stepWords.ts:88-94`). It already tries to read a minimum and maximum that the bot never sends (`stepFields.ts:351-361`).

**ENG-31. Chat, 5 actions** (`INF/Chat/PipelineActions`)

- announce (`AnnounceAction.cs:51`): message text, color choice. Writes nothing.
- send_message (`SendMessageAction.cs:27`): message text, sender choice, reply target choice, rich reply switch. Writes nothing.
- send_random_message (`SendRandomMessageAction.cs:30`): list of messages. Writes nothing.
- send_reply (`SendReplyAction.cs:25`): message text. Writes nothing.
- send_whisper (`SendWhisperAction.cs:41`): pick person, message text. Writes nothing.

**ENG-32. Flow and data, 14 actions**

- In `INF/Platform/Pipeline/CoreActions`:
- set_variable (`SetVariableAction.cs:19`): name text, value text. Writes the chosen name. Name declared.
- stop (`StopAction.cs:19`), break (`BreakAction.cs:22`), continue (`ContinueAction.cs:23`): no settings.
- wait (`WaitAction.cs:29`): milliseconds, seconds. Two units for one idea.
- wait_for_event (`WaitForEventAction.cs:52`): pick event, time limit. Writes `event.*` after it wakes. Not declared.
- run_pipeline (`RunPipelineAction.cs:57`): pick pipeline, mode choice, arguments text, named values map, wait switch. Writes `call.result` when inline (`:138`).
- return_value (`ReturnValueAction.cs:25`): value text.
- In other folders:
- run_code (`INF/CustomCode/PipelineActions/RunCodeAction.cs:29`): pick script. Writes any names the script sets (`:72`). Not declared.
- pick_from_list (`PickFromListAction.cs:42`): pick list, variable name text. Writes the chosen name. Name declared.
- set_counter and adjust_counter (`INF/Commands/PipelineActions/CounterActions.cs:27, 83`): pick counter, number. Write `count.<name>` (`:71, :135`).
- schedule_pipeline (`SchedulePipelineAction.cs:39`): pick pipeline, pick command, pick action, values map, delay, duplicate key text. Writes nothing.
- send_webhook (`INF/Webhooks/PipelineActions/SendWebhookAction.cs:35`): pick endpoint, pick event type. Writes nothing.

**ENG-33. Viewer data and people, 9 actions**

- set_viewer_data, adjust_viewer_data, clear_viewer_data (`INF/ViewerData/PipelineActions/ViewerDataActions.cs:40, 123, 205`): pick key. The first two also take a value and pick a person. They write `viewer.data.<key>` (`:105, :192`).
- lookup_user (`LookupUserAction.cs:48`): pick person. Writes found, id, login, display name and avatar (`:81-85`).
- permit (`PermitAction.cs:37`): target text, pick role, minutes. unpermit (`UnpermitAction.cs:33`): target text, pick role.
- whitelist and unwhitelist (`WhitelistActions.cs:145, 237`): target text, standing choice on the first.
- set_pronoun (`SetPronounAction.cs:52`): pick person, pick pronoun.
- The last five write nothing.

**ENG-34. Moderation, 4 actions** (`INF/Moderation/PipelineActions`)

- ban (`BanAction.cs:24`) and warn (`WarnAction.cs:24`): pick person, reason text.
- timeout (`TimeoutAction.cs:24`): pick person, duration, reason text.
- delete_message (`DeleteMessageAction.cs:22`): message id text.
- All write nothing.

**ENG-35. Economy, games, giveaways, billing, 11 actions**

- check_balance (`CheckBalanceAction.cs:27`): variable name text, minimum. Writes the chosen name. Name declared.
- deduct_currency (`DeductCurrencyAction.cs:29`) and grant_currency (`GrantCurrencyAction.cs:28`): amount, reason text. Write `balance` (`:79` and `:78`).
- jar_contribute (`JarContributeAction.cs:28`): pick jar, amount. Writes nothing.
- play_game (`PlayGameAction.cs:29`): pick game, bet. Writes outcome, payout, net, balance.
- start_live_game (`LiveGamePipelineActions.cs:28`): pick game. Writes session_id and status (`:61-62`). cancel_live_game (`:73`): no settings.
- open_giveaway, draw_giveaway, enter_giveaway (`GiveawayActions.cs:31, 74, 130`): pick giveaway. The draw writes giveaway.winners (`:117`).
- require_tier (`INF/Billing/PipelineActions/RequireTierAction.cs:36`): tier choice, refusal text. Writes nothing.

**ENG-36. Music playback, 23 actions** (`INF/Music/PipelineActions/MusicControlActions.cs`)

- No settings: music_play (157), music_pause (179), music_play_pause (204), music_next (245), music_previous (272), music_toggle_shuffle (724), music_cycle_repeat (799), music_save_track (917), music_unsave_track (977), music_toggle_saved (1022), music_follow_artist (1227), music_unfollow_artist (1269).
- Pick: play_track_once track (310), music_transfer_device device (842), music_add_to_playlist (1088) and music_remove_from_playlist (1162) playlist.
- Number: music_set_volume (383), music_volume_up (457), music_volume_down (506), music_volume_mute (564), music_seek (640).
- Switch or choice: music_set_shuffle (683), music_set_repeat (759).
- All write nothing. "Like this song" cannot tell the next step which song.

**ENG-37. Song requests and playlist, 15 actions** (same folder)

- playlist_add (`PlaylistAddAction.cs:70`): pick playlist, pick track, two message texts.
- song_request (`SongRequestAction.cs:44`): search text. song_queue (`SongQueueAction.cs:35`): maximum.
- song_request_favorite (`SongRequestFavoriteAction.cs:80`): pick person. Writes four music.favorite values (`:245-248`). They are in the helper list (REGISTRY:834-849).
- song_ban (`SongBanAction.cs:40`): reason. song_clear_requester (`SongClearRequesterAction.cs:32`): person as text.
- song_volume (`SongVolumeAction.cs:36`): number.
- No settings: song_current (`SongCurrentAction.cs:32`), song_pause (`SongPauseAction.cs:36`), song_resume (`SongResumeAction.cs:36`), song_previous (`SongPreviousAction.cs:31`), song_skip (`SongSkipAction.cs:33`), song_wrong (`SongWrongAction.cs:74`), song_queue_open and song_queue_close (`SongQueueOpenCloseActions.cs:31, 71`).
- All but the favorite write no named value.

**ENG-38. OBS, 22 actions** (`INF/Obs/PipelineActions`)

- Audio and media, in `ObsAudioMediaActions.cs`: obs_input_mute (24), obs_input_volume (72), obs_media (121), obs_hotkey (169), obs_refresh_browser (200), obs_screenshot (231), obs_save_replay (273). Inputs, sources and hotkeys are picks.
- obs_screenshot writes obs.screenshot (`:265`).
- Scenes, in `ObsSceneActions.cs`: obs_switch_scene (23), obs_set_preview_scene (54), obs_set_source (85), obs_filter (155), obs_transition (206). All names are picks.
- Build, in `ObsSceneBuildActions.cs`: obs_create_scene (25) name text. obs_add_browser_source (63) pick scene, name text, address text, size, two switches.
- obs_show_nested_scene (`ObsShowNestedSceneAction.cs:31`): pick nested scene, visible switch, target choice.
- Outputs, in `ObsOutputAndRawActions.cs`: obs_recording (26), obs_streaming (65), obs_replay_buffer (99), obs_virtual_cam (133). One choice each.
- Raw: obs_request (167) writes obs.response (`:205`). obs_request_batch (239) and obs_call_vendor (320). All settings are free text. These are expert steps.
- A failed OBS step writes obs.last_error (`ObsActionBase.cs:163`).

**ENG-39. Sound, speech, media and stage, 12 actions**

- play_sound (`PlaySoundAction.cs:33`): pick clip, volume, two switches, handle text. stop_sound (`StopSoundAction.cs:26`): handle text, all switch.
- play_tts (`PlayTtsAction.cs:84`): nine settings. Voice and speaker are picks. Provider, share, rate and scene token are text. Writes tts.durationMs and tts.voiceId (`:302-305`).
- tts_synthesize (`TtsSynthesizeAction.cs:45`): text, pick voice, rate, pitch, switch. Writes tts.audioUrl, tts.durationMs, tts.voiceId (`:247-249`).
- scene_reserve (`SceneReserveAction.cs:35`): maximum hold. Writes scene.token (`:67`). scene_release (`SceneReleaseAction.cs:28`): token text.
- tts_set_voice and tts_clear_voice (`TtsVoiceAssignmentActions.cs:36, 111`): pick voice on the first, target text.
- show_media (`INF/MediaPop/ShowMediaAction.cs:52`): pick asset, addresses, fit and motion choices, numbers.
- media_playback (`MediaPlaybackAction.cs:32`): command choice, value text. submit_media (`SubmitMediaAction.cs:33`): address text.
- stage_effect (`INF/Stage/StageEffectAction.cs:42`): preset choice, text, duration, strength, color as text.

**ENG-40. Stream, rewards, Discord, quotes and widgets, 11 actions**

- set_stream_info (`SetStreamInfoAction.cs:51`): title text, pick category, tags text, pick language, label choices.
- shoutout (`ShoutoutAction.cs:97`): pick person, two cooldown numbers, three switches, template text.
- start_raid (`StartRaidAction.cs:81`): pick channel, two numbers. Writes raid.fires_at_utc_ticks (`:235`). wait_until_raid_fires (`WaitUntilRaidFiresAction.cs:39`): no settings.
- redemption_fulfill and redemption_refund (`RedemptionFulfillAction.cs:33`, `RedemptionRefundAction.cs:33`): no settings.
- send_discord_message (`SendDiscordMessageAction.cs:53`): pick server, pick channel, four texts. Returns the message id as output. send_discord_notification (`SendDiscordNotificationAction.cs:32`): choice, duplicate key text.
- post_quote (`PostQuoteAction.cs:33`): pick quote. Writes quote (`:72`).
- show_raid_recap (`ShowRaidRecapAction.cs:59`): no settings. widget_event (`WidgetEventAction.cs:36`): pick widget, pick event, data as raw text.

**ENG-41. VTube Studio, 6 actions** (`INF/Vts/PipelineActions/VtsActions.cs`)

- vts_load_model (109), vts_trigger_hotkey (140), vts_set_expression (171): one pick each.
- vts_move_model (213): six settings. vts_color_tint (276): four color numbers and a pick.
- vts_request (334): pick request, raw text. Writes vts.response (`:375`).
- A failed step writes vts.last_error (`:101`).

The headings group the actions for reading. The groups add up to 132. The scan found 133 type lines. One is a test wrapper (`CapturingCommandAction.cs:38`).

**ENG-42. Text settings that should be a picker.**

- A person typed as text: permit, unpermit, whitelist, unwhitelist, tts_set_voice, tts_clear_voice, song_clear_requester.
- A color typed as text: `send_discord_message.embed_color` and `stage_effect.color`.
- A fixed set typed as text: `play_tts.provider`, `play_tts.share`.
- A link to an earlier step typed as text: `play_sound.handle`, `stop_sound.handle`, `scene_token`.
- A list typed as text: `set_stream_info.tags`.
- Raw data typed as text: `widget_event.data`. It should be one row per field of the widget's event.

**ENG-43. Useful steps that are missing.**

- No cooldown step or condition. The spec lists the cooldown condition as unbuilt (`.claude/docs/design/spec/pipelines-commands.md:167`).
- No "create clip" step. Only shoutout has a clip switch.
- No "get song" step that gives title, artist, cover and link as values. song_current has no named results.
- No "set widget values" step. widget_event sends one event.

## 6. How values flow

**ENG-50. One flat set of text values.**

- Every value is text (`APP/Abstractions/Pipeline/PipelineExecutionContext.cs:52`). No numbers, yes/no or lists.
- This is good for an editor without wires. Any later step can read any earlier value.

**ENG-51. The result of a step lives for one step only.**

- The engine writes last.success, last.output and last.error after every step (ENGINE:953-960, 1811-1818).
- The next step overwrites them.
- Two steps of the same kind also overwrite each other. Two game steps share one `{payout}`.

**ENG-52. Branches.**

- All branches share the same values. Nothing is local.
- A value set only in "then" is missing after the block when "otherwise" ran.
- The save check accepts it anyway. It also accepts a value used before the step that writes it (VALIDATOR:126-150).
- The dashboard is better on order. It offers only earlier steps (`DASH/components/stepChain.ts:84-104`). But it also offers values from the other branch.

**ENG-53. Loops.**

- A loop sets loop.index, loop.item, loop.previous_item and loop.count (ENGINE:2184-2188).
- A loop inside a loop overwrites the outer values.
- The editor does not offer these names. They are not in the helper list. A typed `{loop.item}` gets an "unknown" note, while the save accepts it (VALIDATOR:128).
- A list is split on commas only (ENGINE:2115-2125). An item with a comma breaks into two.
- "Repeat N times" takes a fixed number, not a value from an earlier step.
- Limits: 1000 rounds and 5 minutes per run (ENGINE:46, 64).

**ENG-54. Sub-pipelines.**

- Inline runs share the values of the caller (ENGINE:1400-1518). Inputs stay behind after the call.
- One text result comes back as call.result.
- A pipeline cannot declare what it returns.
- A failed inner pipeline shows only "run_pipeline inline call failed" (ENGINE:1495-1499). The real reason is lost.
- A wait inside an inner pipeline ends it early and reports success (ENGINE:1487-1501 has no check for it).
- A separate run gets its own values. Its result does not come back (`RunPipelineAction.cs:142-227`).
- Depth limit is 8 (ENGINE:63).

**ENG-55. Waiting for an event.**

- The wait matches on the event name only (ENGINE:718-726). It cannot ask for "the same viewer".
- After the wait, the data is under `event.<name>` (ENGINE:728-735).
- A run that continues loses the message id and redemption id (ENGINE:594-602). A refund after a wait may then have nothing to refund.

## 7. Runs, checks and limits

**ENG-56. Dry run.**

- Four actions run for real: set_variable, stop, pick_from_list and check_balance (`INF/Platform/Pipeline/PipelineTestRunService.cs:53-61`).
- All others are recorded, not run. Their values are never set.
- So a later step shows the raw `{payout}`. A condition on it takes the wrong branch.
- return_value, run_pipeline, break and counters are also only recorded. A loop with a break runs to its limit.
- With a sample per declared result, a dry run could fill in believable values.

**ENG-57. Test run.**

- A test can use the draft graph, or one step alone (`PipelineTestRunService.cs:116-148`).
- A live test runs the real actions. Only one at a time per pipeline (`:151-156`).
- The caller must supply the trigger values. The user cannot say "test as a raid".
- The sample catalog from ENG-10 solves this. Code scripts already do it.

**ENG-58. What comes back per step.**

- A test returns a trace row: step id, type, changed values with old and new, output, error, branch, rounds (`APP/Abstractions/Pipeline/PipelineTraceCollector.cs:31-60`).
- The editor already draws this on the canvas (`DASH/components/stepRun.ts:41-60`).
- It lacks the filled-in settings and the duration.
- Switch, random and try blocks add no row for the chosen path (ENGINE:1978-2048, 2255-2427).

**ENG-59. The run history says less.**

- It keeps step number, action, success, duration and error (`APP/Commands/Dtos/PipelineExecutionDtos.cs:47-54`).
- It has no step id. The editor cannot show a past run on the blocks.
- It does not say which trigger started the run. It stores only a broad kind (ENGINE:2628-2634).
- Steps after a wait are not recorded (ENGINE:540-703).
- Output is left out on purpose, for privacy (ENGINE:2547-2548). Keep that rule.

**ENG-60. Checks at save time.**

- Checked: 100 steps at most, known action, banned keys, known names in text, id shape (VALIDATOR:230-291).
- The check stops at the first problem. It gives no step id.
- Not checked by the bot: required settings, choices, number ranges, conditions, block settings, loops of pipelines that call each other.
- Block steps are skipped (`PipelineService.cs:632-643`).
- The dashboard checks required settings and choices itself (`stepFields.ts:392-425`).

**ENG-61. Permissions, cooldowns and parallel runs.**

- Rights are on the page: read, write and validate (`PipelinesController.cs:137, 226, 270, 292`).
- Role and cooldown live on the command or chat trigger (`DOM/Commands/Entities/Command.cs:110-112`, `ChatTrigger.cs:79-80`). Not on the pipeline or a step.
- A direct run skips both, by the owner's decision of 2026-10-19 (`pipelines-commands.md:252`).
- A channel has a cap on parallel runs. Extra runs fail at once and do not queue (ENGINE:223-251).
- There is no "run one at a time" setting per pipeline.
- A step has no on or off switch. The save always writes "on" (`PipelineService.cs:403`).

## 8. Pick a value from plain words: what exists and what is missing

**Exists today**

- One shared set of values. No engine change is needed to pass data.
- A helper route with key, description and sample (`APP/Abstractions/Templating/TemplateHelperDto.cs:20`).
- Narrowing to one event (REGISTRY:144-173).
- Sample data for each main trigger (ENG-10).
- A code path that finds which triggers start a pipeline (ENG-10).
- A field that can show values from earlier steps (`TemplateField.vue:62-63, 105-115`).
- A search panel with groups (`HelperPanel.vue:49-52`).
- Typed inputs for sub-pipelines.
- One small example of the goal: a button with a plain name that inserts `{input}` (`stepFields.ts:229-235`).

**Missing in the contract**

- **ENG-70.** Actions do not declare results.
- **ENG-71.** A helper has no plain label, no value type and no group. The panel groups by the first part of the code name (`templatePlaceholders.ts:83-85`).
- **ENG-72.** Trigger data has no labels and no types. Pipelines cannot ask for it.
- **ENG-73.** A setting does not say which type it accepts. The editor cannot hide values that do not fit.
- **ENG-74.** A value has no fixed link to its step. Two equal steps collide.
- **ENG-75.** Step ids change at each save.
- **ENG-76.** Nothing says where a value is sure to exist: always, only in this branch, only inside this loop, only for this trigger.
- **ENG-77.** Conditions and block settings do not describe themselves.
- **ENG-78.** A pipeline does not declare its result.
- **ENG-79.** Number, picker and map settings cannot take a value the same easy way. A map row is a plain input (`DASH/components/MapField.vue:98, 106`). A number setting is a number box.

## 9. The smallest additive change

All steps add fields. Old clients and saved pipelines keep working.

**ENG-80. Step 1: let an action declare its results.**

- Add one list to `ICommandAction`, empty by default: `Outputs`.
- Each entry has: name, label key, type, sample.
- Types: text, number, yes/no, list, person, picture, link.
- Add an optional "name comes from this setting" for the three actions that let the user choose the name.
- Fill it for the 24 actions that write values, and for wait_for_event.
- Send it in the catalog beside `Fields`.
- A test must compare the declared names with the names the action really writes.

**ENG-81. Step 2: let the save check use that list.**

- `CollectDeclaredVariables` also adds the declared results, the pipeline's inputs and the trigger names.
- This repairs ENG-01 and ENG-02. It needs no change in the engine.

**ENG-82. Step 3: give pipelines the trigger data that exists.**

- Add one read route for a pipeline: "which values can this pipeline start with".
- Use the existing resolver and sample catalog.
- Return per trigger: trigger name, and per value a name, label key, type and sample.
- Mark a value as "always" when every trigger has it.

**ENG-83. Step 4: add label, type and group to the helper route.**

- Three optional fields on `TemplateHelperDto`.
- The editor then shows "Viewer's name, for example Stoney_Eagle" and never `{user.name}`.

**ENG-84. Step 5: keep step ids at save, and write each result under its step.**

- Keep the id that the client sends, if the id already belongs to this pipeline.
- After each step, also write each declared result as `steps.<id>.<name>`.
- Keep the old names too.
- The picker stores the step form. So two game steps no longer collide, and moving a step keeps the link.
- The same change repairs waiting runs (ENG-08).

**ENG-85. Step 6: describe conditions.**

- Give `ICommandCondition` the same `Fields` list as actions. Send it in the catalog.
- Store the full condition settings, not only left, operator and right. This repairs ENG-05 and ENG-06.
- Later, allow a group with "all" or "any". The engine is ready.

**ENG-86. What the editor then does.**

- Each setting has a "Use a value" button.
- The list has plain groups: From the trigger, From step 2 Play a game, From this repeat, About the stream.
- Each row shows the label and an example.
- A chosen value shows as a chip in the text, not as code.
- Only values that fit the setting show first.
- A value from another branch shows "only if step 3 ran".
- The user never sees an input side or an output side.
- The editor works out order and branch from the tree. The bot does not need to send it.

**Order of work**

- First repair ENG-01 to ENG-07. They break simple pipelines now.
- Then build the condition editor, ENG-20.
- Then steps 1 to 4. They give most of the picker.
- Then step 5. It needs care, because it touches the save.

## 10. Wissen Studio: every Flows feature in the 15 screenshots

6 of the 15 pictures show Flows: 035920b0, 569e8948, 7aae90dc, 9235e6c9, a51cca3a and c7960c31.
The other 9 show Scenes. They have two links to flows.
One top corner is hidden behind the camera picture in all Flows pictures.

**Page and tabs**

- **ENG-100. Tabs for open flows.** Take in a simpler form. A "recent" list is enough. A tab row adds a second navigation.
- **ENG-101. "Live" or "Pending" badge per flow.** Take. The user sees at once whether viewers get this version.
- **ENG-102. Edit first, then deploy.** The blue button is mostly hidden. The end of the word "Deploy" and a count of 1 are visible. Take. It is the safest way to edit while live. Our save goes live at once.
- **ENG-103. "Saved, revision 339" and autosave.** Take in a simpler form. Show "Saved". Keep older versions behind one menu. Autosave is safe only with ENG-102.
- **ENG-104. Undo and redo.** Already present (`WorkbenchView.vue:549-564`). Keep.
- **ENG-105. "All flows" menu with a count, and a plus for a new flow.** Take. It saves a trip to the list page.
- **ENG-106. Rename or switch from the title menu.** Take in a simpler form. Use the title itself. The menu content is not visible.
- **ENG-107. Status line: live version, owner, bot, connection, problems, runs, errors.** Take in a simpler form. Show "2 problems" and "Last run: fine". The rest belongs elsewhere.

**Library**

- **ENG-110. Step library on the left, with groups and counts.** Take. Seen groups: Chat 14, Twitch events 23, AI and knowledge 6, Spotify 7, and his own game.
- **ENG-111. Triggers and actions in one library, with a color and icon per kind.** Take in a simpler form. Keep the colors. Put triggers in their own "When this happens" place at the top.
- **ENG-112. Search, with the slash key.** Take. But search must know other words. His search for "commands" found two wrong items and not "Command".
- **ENG-113. Drag a step from the library.** Take, next to a click. A block list makes the drop place clear.
- **ENG-114. Collapse the library.** Take. It gives room on a small screen.
- **ENG-115. Keyboard shortcut list.** Keep. The workbench already has named shortcuts.

**Canvas**

- **ENG-120. Free canvas with wires.** Leave. The owner decided on a block list.
- **ENG-121. Input and output ports.** Leave. One "Now playing" step shows 16 outputs. His widget flow needs 11 wires for 4 steps.
- **ENG-122. Separate wires for order and for data.** Leave the wires. Take the idea: order comes from the list, data comes from the value picker.
- **ENG-123. "Hide unused" and "Show all ports".** Leave. It repairs a problem that we do not create. The picker shows the common values first, with "more" below.
- **ENG-124. Color per value type.** Take in a simpler form. Use a small icon and word in the picker: text, number, yes or no, person.
- **ENG-125. Open a group value, such as "+ user".** Take. Show "Viewer" first. Open it for name, id and role.
- **ENG-126. Type a fixed value straight into an input.** Take. Each setting accepts a typed value or a picked value.
- **ENG-127. Canvas and List switch.** Take the list only. It shows that he needed a list too. The list itself is not in a picture.
- **ENG-128. Group.** Take in a simpler form. A named, foldable section. It must not change the run.
- **ENG-129. Layout and Clean up.** Leave. A list is always tidy.
- **ENG-130. Zoom, fit, small map, hand and pointer tools.** Leave. A list scrolls. A foldable outline is enough.
- **ENG-131. Note button.** The middle tool looks like a note. Take in a simpler form. One note per step.
- **ENG-132. Empty state: "Start your flow. Add a trigger".** Take. One clear first step. Ready-made recipes go below it.
- **ENG-133. Red delete button beside the layout tools.** Leave. It is too close to harmless buttons. Delete belongs in the step menu with undo.

**Step cards**

- **ENG-140. Own name per step, such as "No song" or "Playing?".** Take. It also makes the value picker clear: "From No song". Our step has no name field today (`PipelineStepDefinition.cs:17-64`).
- **ENG-141. Summary under the name, such as "channel, 5s" or "!song".** Take. The main setting is readable without opening the step.
- **ENG-142. "Test event" button on the trigger.** Take. This is his best feature for learning. Our sample catalog can feed it. See ENG-10.
- **ENG-143. Three-dot menu per step, duplicate and delete in the panel.** Take. Ours has duplicate, copy, paste and remove already.
- **ENG-144. Who acts: Bot, Broadcaster, Spotify or Studio.** Take in a simpler form. Show it only when it is not the bot.
- **ENG-145. Extra ways out: done, empty, error, ready, cooling down.** Take in a simpler form. Offer "If this fails" and "If nothing was found" as optional lanes. Our try block covers failure only.

**Settings panel**

- **ENG-150. Settings panel on the right.** Keep. Ours has it.
- **ENG-151. Command settings inside the flow: prefix, name, aliases, roles, allowed ids, needs an argument.** Take. The user sets the trigger where the flow is. Roles and people must be pickers. His are text boxes.
- **ENG-152. Chat message filters: phase, contains, ignore commands.** Take "contains" and "ignore commands". Leave "phase". It is a technical word.

**Step kinds**

- **ENG-160. Cooldown step, per channel or per viewer.** Take. We have none. See ENG-43. It needs a "still cooling down" lane.
- **ENG-161. Role gate.** Take. Use our role condition after ENG-05 is repaired.
- **ENG-162. Text match.** Take as a condition, not as a step.
- **ENG-163. Format text.** Leave as a step. Our message fields mix text and values directly. This removes 4 wires.
- **ENG-164. Parse arguments, prepare chat text, message parts.** Take in a simpler form. Show "first word", "second word" and "everything after" as values of the command.
- **ENG-165. Now playing and Next track with title, artist, album, cover, link, length, progress.** Take. It is the clearest case for declared results. See ENG-43 and ENG-80.
- **ENG-166. Set widget state, with one input per widget field.** Take. Show one row per widget field, with the value picker. His row shows a raw widget id. Ours must show the widget name.
- **ENG-167. Create clip, with id and link as results.** Take. We have no such step.
- **ENG-168. Timer trigger every 5 seconds to refresh a widget.** Leave for widgets. Our widgets should get song changes by themselves. Keep timers for chat and reminders.
- **ENG-169. Several triggers on one canvas.** Take. It matches the owner's decision. See ENG-18.
- **ENG-170. Chat notice, chat removed, chat settings changed, shared chat changed.** Take as events, when the event list misses them. Low priority.
- **ENG-171. AI and knowledge steps.** Leave for now. It is a new product choice, not an editor need.
- **ENG-172. Transfer currency.** Take in a simpler form. Today it needs two steps: deduct and grant. The grant step has no person setting (`GrantCurrencyAction.cs:28`).

**Links from Scenes to Flows**

- **ENG-180. "Create scene flow" under the scene list.** Take. It starts a pipeline with the trigger "when this scene goes live".
- **ENG-181. "Create flow" on a selected layer.** Take. It starts a pipeline with that layer already picked. This links the overlay editor and the pipeline editor.

## 11. What I did not prove

- I ran nothing. ENG-01 to ENG-08 each need a failing test before a fix.
- I did not read the spec's whole webhook design against the code.
- The content of his List view, Group, title menu and deploy panel is not visible in the pictures.
