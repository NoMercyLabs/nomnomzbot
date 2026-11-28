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
6. **Standing differs by door:** the action sends the triggering user's role, the script bridge always sends `everyone`. The owner changes behavior by standing (caps and censor are read from it; exact rules not read). So the same text can be treated differently depending on the door. A script that wants broadcaster treatment can call `actions.invoke:play_tts` instead of `tts.speak`; what `user.role` holds in a script-triggered run: `?`, not read. This is a candidate for a permission bypass the same shape as the OBS one.
7. **Permission:** REST `tts:voice:test` (test only). Script `tts.speak` is a fixed grant, tier `low` (`ScriptCapabilityBroker.cs:58,60`) with a feature gate. The action has no key; script reach uses `pipelines:write`. Three vocabularies, none equal to `tts:voice:*`.
8. **Idempotency and limits:** the owner has a character cap and a monthly allowance (`TtsCharacterCap.cs`, `TtsMonthlyAllowance.cs`) that apply to every door. REST rate limit policy `WriteExpensive` on the test route only.
9. **Events:** an overlay hears the speak through `TtsSpeakBroadcastHandler` -> `WidgetNotifier.TtsSpeakAsync`. Whether webhooks and scripts can hear "tts spoken": `?`.
10. **Preview:** `CaptureScriptHostBridge` makes the script test-run return the voice the channel would use without speaking. Good: a script preview mode exists for this one capability only.

## Verdict
Same owner, four adapters, three different standing rules, and no REST door for the real capability. Under option C: one `tts.speak` capability (text, voice, speaker, bits, standing as an owner-set value that a caller cannot raise above their own), generated into the REST route, the action and the SDK member. Standing is derived from the acting identity on every door, never fixed by the door.

## Not read
The owner's use of standing (cap and censor rules), `user.role` in a script run, event delivery to webhooks, the bridge's feature gate, `tts_synthesize` and the voice-assignment actions.
