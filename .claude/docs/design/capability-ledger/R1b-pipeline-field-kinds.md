# R1b: pipeline action field kinds (arguments, dropdowns, autocomplete)

Built 2026-11-28. Source: `Application/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs` (enum `PipelineActionFieldKind`, 53 members, counted by script) and a Grep of `PipelineActionFieldKind\.\w+` over `server/src` (counts below are textual uses, so they include any mapping or test code in `src`; they are an upper bound for fields declared).

## Result
The pipeline editor is not blind. It has 53 field kinds, and about 40 of them are pickers fed by the channel's own data. Examples: `ObsScene` (6 uses), `TwitchUser` (11), `Giveaway` (6), `Voice` (5), `ViewerDataKey` (5), `MusicPlaylist` (5), `WebhookEndpoint` (4), `Script` (4), `Pipeline` (4), `StreamCategory` (3), `CommandName` (3), `EventName` (3), `Reward`, `TwitchReward`, `PickList`, `Quote`, `Pronoun`, `VtsHotkey`, `ObsHotkey`.
Plain kinds: `Text` 60 uses, `Number` 48, `Enum` 26, `Boolean` 22, `KeyValueMap` 5, `ResourceId` 6.

This corrects my earlier R1b note that the editor had no dropdown values. That note was about the code-script editor and the overlay SDK, not about pipeline actions. I did not re-check the script editor in this pass (`?`).

## What this means for the plan's "arguments, dropdowns and autocomplete" goal
1. **Pipeline side: mostly built.** The gap to find is the 60 `Text` fields (and 6 `ResourceId`): each one is either free text on purpose (a message) or a missing picker (an id typed by hand). Next check: list the 60 by action and field name, and judge each. Not done.
2. **Missing kinds follow the missing actions.** Every REST domain with no action (polls, predictions, schedule, community, moderation lists, analytics, spam, media share) also has no kind. When the action is added, its picker kind is part of the same slice. Kinds that already exist and can be reused: `TwitchUser`, `StreamCategory`, `Reward`, `CommandName`, `EventName`, `Pipeline`, `PipelineName`.
3. **One declaration site for the catalogue.** An action already carries `Fields` with kind, required, templated and a help key. This is the shape option C wants in the one capability catalogue. It supports extending `PipelineActionFieldDescriptor` as the shared argument descriptor, which follows the reuse-first rule, instead of inventing a second one. Decision belongs to R8 (Stoney's gate).
4. **Other surfaces do not read this descriptor.** Whether the script SDK, the overlay SDK and the Stream Deck use `Fields` to build types or dropdowns: not checked (`?`). The `sdk.get_types` and `sdk.get_event_catalog` routes suggest script types are generated from another source.

## The `Text` and `ResourceId` fields, listed (Grep with one line of context, 2026-11-28)
The Grep returned 53 declared `Text` fields across 41 action files, plus 7 hits that are not fields (the descriptor's own mapping, a validator, and comments). So the "60 uses" above is 53 fields. I judged each by field name only. I did not open the action bodies, so every "candidate" below is a lead, not a finding.

| group | fields | judgment |
|---|---|---|
| free text on purpose (messages, reasons, URLs, JSON) | `message` (announce, send_message, send_reply, send_whisper, playlist_add x2), `reason` (ban, timeout, song_ban, grant, deduct), `denied_message`, `text` (tts x2, stage), `template` (shoutout), `title` (stream info), `url` (submit_media, obs), `query` (song_request), `payload_json`, `request_data`, `requests`, `args`, `data`, `segments` | correct as Text. Only message-like fields need the variable and template autocomplete the editor may already give (`Templated` flag exists; not checked which are templated). |
| names of variables or tokens, a reference to something earlier in the pipeline | `target_variable` x6 (permit, unpermit, whitelist x2, tts voice assign x2), `set_var`, `variable`, `name` (set_variable), `dedupe_key` x2, `handle` x2 (sound), `scene_token` x2, `message_id` | candidate for one new kind, `VariableName`, fed by the variables the pipeline defines so far. 15 fields. |
| closed or catalogued values typed by hand | OBS `request_type` x2 and `vendor` (raw requests; R3 counted 149 vendor requests, 86 with no wrapper), TTS `provider`, `share`, `rate`, stream `tags`, stage `color`, media `value`, `requester` (song_clear_requester) | candidates: `ObsRequestType` and `ObsVendor` (a `VtsRequestType` kind already exists, so the pattern is proven), `TtsProvider` or Enum, a colour picker, a tag picker. `requester` should be `TwitchUser`, which 11 other fields already use. `share`, `rate`, `value`: type unknown without reading the action. About 9 fields. |
| new object names | `scene_name`, `source_name` (OBS scene build) | free text is right: the user is creating the name. |

Count correction after an exact count by field name (a Grep with `-B1` and a name tally): there are 58 declared `Text` fields, not 53 (60 textual uses minus the descriptor's mapping line and its `is not (...)` check). By group: 31 free text on purpose (`value` is 4 of them: return_value, set_variable, viewer data, media playback) + 16 variable references + 7 candidate pickers (`request_type` x2, `vendor`, `provider`, `tags`, `color`, `requester`) + 2 new names + 2 I could not place from the name alone (`share`, `rate`) = 58. The table above lists `value` under candidates and counts 53; read it with this correction. The judgment is by name only. The 6 `ResourceId` fields use a lookup validated by `CommandConfigValidator` (`Platform/Pipeline/CommandConfigValidator.cs:51,152`), so a resource id is checked, not typed blind.

## Not checked
Whether each candidate really needs a picker (read each action body). How each picker is fed at runtime (a REST route, the `pipeline_options.get_options` route is the likely one). Number of actions that declare no `Fields` at all.
