# R5 trace: `tts.speak` (say text aloud)

Built 2026-11-28 from Grep of `tts.speak|RequestSpeakAsync|TtsSpeakRequest` over `server/src`, reads of `TtsConfigController.cs:100-132`, Grep of `PlayTtsAction.cs` (ActionType, fields, request build at lines 461-473) and of `ScriptHostBridge.cs` (lines 627-725).

## One owner, four doors
Owner: `ITtsDispatchService.RequestSpeakAsync(TtsSpeakRequest)`. The request carries text, voice override, bits amount and `CommunityStanding`, which the owner uses for its cap, censor and voice choice (`TtsCharacterCap`, `TtsDispatchService`).

| door | text | standing sent | bits sent | speaker |
|---|---|---|---|---|
| pipeline action `play_tts` (`PlayTtsAction.cs:63`) | field | from variable `user.role` (line 473) | from `user.bits` (line 469) | variables |
| script `tts.speak` (`ScriptHostBridge.cs:635`) | argument | fixed `everyone` (line 676) | 0 | optional Twitch id, optional voice |
| script `tts.speakSequence` (line 699) | segment list | fixed `everyone` (717) | 0 | triggering user |
| chat handler (`ChatMessageHandler.cs:1015`) | viewer message | the viewer's | the message's | the viewer |
| REST `POST .../tts/overlay/test` | fixed sentence | fixed `broadcaster` (119) | 0 | none, key `tts:voice:test` |

## Ten points
1. **One owner:** S.
2. **REST:** **M** for the real capability. The only REST route that speaks is a test route with a hard-coded sentence. There is no `POST tts/speak` with text and voice. A webhook, Stream Deck button or external tool cannot say custom text through the API. (Stream Deck and token `invoke` can reach `play_tts` if it matches their prefix allowlist: `music_` and `obs_` only, so no.)
3. **Name:** D. `tts.speak` (script), `play_tts` (action), `RequestSpeakAsync` (owner), `overlay/test` (REST).
4. **Arguments:** D. The action has 9 fields (text, voice, speaker, an enum and more); the script `tts.speak` takes text plus optional speaker and voice; `speakSequence` takes parts. The script SDK has no field for bits or standing.
5. **Dropdowns:** the action has a `Voice` picker and a `TtsSpeaker` picker (from the options route, dashboard only). The script has none (`R1b-pickers-reach.md`).
6. **Standing differs by door:** the action sends the triggering user's role, the script bridge always sends `everyone`. The owner changes behavior by standing (caps and censor are read from it; exact rules not read). So the same text can be treated differently depending on the door. A script that wants broadcaster treatment can call `actions.invoke:play_tts` instead of `tts.speak`; **Read this turn:** `ScriptActionInvoker.cs:59-79` takes the script's own `variables` object and passes it unchanged to `IOwnerActionService.RunAsync`; `OwnerActionService.cs:160-163` copies every entry into `context.Variables`; `PlayTtsAction.cs:469,473` reads `user.bits` and `user.role` from there. So a script can call `actions.invoke:play_tts` with `{"user.role":"broadcaster","user.bits":"1000"}` and the owner sees broadcaster standing and 1000 bits. This is a confirmed code path, not run. It is the same class as the OBS finding: the caller supplies a value the owner should derive from the acting identity. Any other action that reads `user.*` variables has the same exposure (not counted; R6 follow-up).
7. **Permission:** REST `tts:voice:test` (test only). Script `tts.speak` is a fixed grant, tier `low` (`ScriptCapabilityBroker.cs:58,60`) with a feature gate. The action has no key; script reach uses `pipelines:write`. Three vocabularies, none equal to `tts:voice:*`.
8. **Idempotency and limits:** the owner has a character cap and a monthly allowance (`TtsCharacterCap.cs`, `TtsMonthlyAllowance.cs`) that apply to every door. REST rate limit policy `WriteExpensive` on the test route only.
9. **Events:** an overlay hears the speak through `TtsSpeakBroadcastHandler` -> `WidgetNotifier.TtsSpeakAsync`. Whether webhooks and scripts can hear "tts spoken": `?`.
10. **Preview:** `CaptureScriptHostBridge` makes the script test-run return the voice the channel would use without speaking. Good: a script preview mode exists for this one capability only.

## Verdict
Same owner, four adapters, three different standing rules, and no REST door for the real capability. Under option C: one `tts.speak` capability (text, voice, speaker, bits, standing as an owner-set value that a caller cannot raise above their own), generated into the REST route, the action and the SDK member. Standing is derived from the acting identity on every door, never fixed by the door.

## R6 follow-up: other actions that read `user.*` variables
Source: Grep of `"user.(id|role|bits|login|name|is_*|level)"` over `*Action*.cs`, this turn. The pattern is limited, so these counts are a floor.

Authority or target reads: `SongRequestAction.cs:87` (`user.role`, the requester's role for request rules), `PlayTtsAction.cs:469,473` (`user.bits`, `user.role`), `BanAction.cs:53` and `TimeoutAction.cs:59` (`user.id` as the fallback target when no target parameter is set).
Name only (a label, lower risk): `WhitelistActions.cs:50`, `SubmitMediaAction.cs:71`, `ViewerDataActions.cs:315` (`user.name`).

So 4 actions read an authority or target variable and 3 read a name. Through `actions.invoke` a script supplies all of them. For `ban` and `timeout` the script picks the target anyway. `song_request` and `play_tts` trust the supplied role. Fix shape for R8: the owner builds `user.*` from the acting identity and ignores caller values for those keys.

## Not read
The owner's use of standing (cap and censor rules), which other actions read `user.*` variables, event delivery to webhooks, the bridge's feature gate, `tts_synthesize` and the voice-assignment actions.
