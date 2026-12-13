# Widget quality audit — open items

Scope: first-party overlay widgets (`server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets`, 25 `.vue` files on 2026-12-13), pipeline/command authoring ergonomics. Fixed items are deleted (field-name contract, `chat_box.vue` layout, fire-bar samples, `test-run` wiring, step branching UI, helper picker, the dashboard chat colour item of the removed KMP app). Related open work lives in `usability-shortcomings-audit-scope-and-plan.md` (§A3-A7 TTS and helper picker, §B5 widget setup).

## Decided

- **Drop game**: the old RNG-only mechanic is replaced by the SeedlingDrop design (`spec/drop-game.md`, `S-DROP-*` slices in the execution plan). `Games/Catalog/DropGame.cs:53,88` still draws target and seed from `IGameRandom`; skill input, proximity score and leaderboard are in that spec, not here. Open here: `drop_game.vue` shows a plain dot, no numeric proximity score although the server sends `distance`.
- **Multi-file widgets**: the compile pipeline already supports them (`EsbuildWidgetBuildService.BuildVueAsync`, `WidgetVersion.FilesJson`, `Domain/Widgets/Entities/WidgetVersion.cs:37`). First-party widgets still ship as one asset in `WidgetGalleryItem.SourceCode` via `FirstPartyWidgetCatalogueSeeder`.

## Open

1. **Per-widget polish** (lowest urgency, batch): `countdown_timer.vue` has no completion transition; `emote_wall.vue` binds a chat-fragment shape not confirmed populated; `raffle.vue` blank-winner text on an empty round; `sr_queue.vue` and `tts_caption.vue` have no backend DTO (pipeline-only) and the speaker label may show a raw user value, not a display name; schema under-covers colour/position for game widgets; not audited: `lucky_feather.vue`, `media_share.vue`, `raid_recap.vue`, `stage.vue`, `music_player.vue`, `audio.vue`.
2. **Template helper expansion**: text transforms shipped (`{transform.*}`). Missing: math beyond `random.number.<n>`; date/time formatting beyond `time`/`time.utc`/`date`; inline conditional; reading any step output but `last.output`; helpers with arguments still parse per feature instead of the general `{{namespace.key:arg1:arg2}}` grammar (`commands-pipelines.md` §6.3). Re-check `{{stream.viewers}}` is populated (earlier audit: registered, never filled, `TemplateResolver.cs:408`).
3. **Component splitting** (needs the file-set source column on `WidgetGalleryItem` and a seeder that embeds a file set first). Sizes 2026-12-13: `chat_box.vue` 1730, `now_playing.vue` 495, `alerts.vue` 475, `redemption_alert.vue` 272. Proposed splits, each its own slice:
   - `now_playing.vue`: `NowPlayingCard.vue` plus a `useSpotifyConnectDevice.ts` composable (token fetch, SDK loader, player lifecycle), unit-testable without Vue.
   - `chat_box.vue`: extract `ChatFragment.vue` (html/emote/cheermote/mention/link/plain renderers).
   - `alerts.vue` + `redemption_alert.vue`: near-duplicates (queue state, `showNext()` timing, `.card` CSS). Extract `useAlertQueue` plus `AlertCard.vue`.
   - `drop_game.vue` and other game widgets: `useGameRound` plus a shared results board, after the drop-game redesign lands.
   - `poll_prediction.vue`: `useRoundState.ts` plus `RoundBars.vue`.
   - `event_ticker.vue` still holds its own `ALL_EVENTS` list and `money()` helper (the `alerts.vue` copy is gone): one shared source when the alert split happens.
   Small single-file widgets stay as they are.
