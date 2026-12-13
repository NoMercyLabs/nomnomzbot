# Domain: tts (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`tts_config` 26 routes, `tts_history` 1, `tts_name_pronunciation` 2, `tts_queue` 3, `tts_voice_defaults_admin` 4 = 36 routes) and Grep reads this turn. Status: DRAFT, grouped rows. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline actions (Grep `ActionType =>` with tts, speak, voice, read_aloud): `play_tts`, `tts_synthesize`, `tts_set_voice`, `tts_clear_voice` (4). Script grants: `tts.speak`, `tts.speakSequence` (`ScriptCapabilityBroker.cs:58,60`, tier not captured). Deck: no prefix. Automation: `?`. Plus `read_aloud` (2 REST routes, own domain, separate draft).

## Rule check (plan lines 196-203)
The BYOK key rows marked "W" become `not possible`, reason 3 (secret to untrusted code), for script and pipeline. All other cells stay expose-under-key.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| speak (queue a line to be spoken) | none for plain speak; `test_voice`, `test_overlay` are tests (tts:voice:test) | S `play_tts`, D `tts_synthesize` (synthesize only, role vs speak: not read) | S `tts.speak`, `tts.speakSequence` |
| playback control: pause, resume, skip, clear | 4 routes (tts:playback:control) | M | M |
| queue review: list, approve, reject | 3 routes (tts:queue:review) | M | M |
| channel config: get, update, reset, defaults, options | 5 routes (tts:config:read, write) | M | M |
| BYOK key: set, clear | 2 routes (tts:config:write) | M (W: secret) | M (W: secret) |
| lexicon: list, create, update, delete | 4 routes (tts:config:read, write) | M | M |
| voices: list, import assignments | 2 routes (tts:voice:read, tts:config:write) | M | M |
| per-viewer voice (mod-set): get, set, clear | 3 routes (tts:voice:read, tts:uservoice:write) | S `tts_set_voice`, `tts_clear_voice` (set and clear; get M) | M |
| own voice (viewer sets own): get, set, clear | 3 routes, key (none) | D (same actions act on `target`? not read) | M |
| overlay config get | `get_overlay` | M | M |
| history list | `tts_history.list` (tts:config:read) | M | M |
| name pronunciation get, set | 2 routes (tts:config:read, write) | M | M |
| platform voice defaults (admin): get, set, preview, candidates | 4 routes (platform:defaults:manage) | n/a | n/a |

## Findings
1. **Correction (2026-11-28, `R6-script-reach-correction.md`): script also has `tts.voice.get|set|list` direct (3 more fixed grants) and reaches all 4 TTS actions via `actions.invoke:<type>`.** What it cannot reach: playback control, queue review, config, lexicon, history (no action). Original text follows: speak is the only capability script reaches (2 grants of about 36 routes). Pipeline reaches speak plus voice assignment (4 actions). High: a script cannot pause, skip or clear the TTS queue, approve a held line, or look up a voice.
2. **Playback control is not an action.** Pause, skip and clear TTS exist in REST (4 routes) but a pipeline cannot call them (for example "skip TTS when the streamer says a word"). High.
3. **Own-voice routes carry no key** (`get_own_voice`, `set_own_voice`, `clear_own_voice`: IAM `(none)`). These are viewer self-service; a candidate for the "own data, no key" class from R6. Needs the reason written in `R6-no-key-routes.md` style. Medium.
4. **Plain speak has no REST route**: only tests (`test_voice`, `test_overlay`). A token holder or the dashboard cannot make the bot say text by TTS except the test path. Medium, `?` whether another controller exposes it (read_aloud, 2 routes).
5. **BYOK key set and clear** are secret handling. Proposed `withheld` for script and pipeline: a key must never pass through a pipeline variable or a script log. Needs R6 sign-off.
6. **One key family `tts:*`** plus the admin key `platform:defaults:manage`: clean. `tts:config:read` also guards history and pronunciation reads.
7. **Edge TTS: one voice per request** (memory note): `speakSequence` exists for multiple voices. Same capability, two shapes; check against the speak row in R7.

## Not read
Owner services (`ITtsService`, queue, lexicon), argument names of the four actions, event classes (line queued, spoken, held, rejected), option sources (voice list could feed a dropdown from `GET tts voices`: autocomplete gap, `?`), chat built-ins (`!tts`), `read_aloud` domain, automation reach.
