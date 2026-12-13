# Economy and engagement

Channel points economy, rewards, giveaways, engagement, games, quotes and pronouns.

Round 4 cut (2026-12-13): entity, event, signature, DTO, route, DI and dependency listings that only restate code are replaced by code pointers. Decisions and open items stay.

## economy

Per-channel currency, viewer balances, append-only ledger, earning rules, store/catalog redemptions, savings jars, mini-games, economy leaderboards. Schema source: locked schema `2026-06-16-database-schema.md` Domain K (plus L leaderboards, O journal/consent, Q sequences).

Code map (all exist):
- Entities: `server/src/NomNomzBot.Domain/Economy/`; events `Domain/Economy/Events/EconomyEvents.cs` (journaled `EventType` is the CLR class name, see `DomainEventTypeRegistry`).
- Contracts: `Application/Economy/Services/` (`ICurrencyConfigService`, `ICurrencyAccountService`, `ICurrencyEarningService`, `ICatalogService`, `IGameService`, `IAgeConsentService`, `ISavingsJarService`, `IEconomyLeaderboardService`); DTOs `Application/DTOs/Economy/`.
- Implementations `Infrastructure/Economy/` (handlers, projection `CurrencyBalanceProjection`, pipeline actions `grant_currency`, `deduct_currency`, `check_balance`, `play_game`, `jar_contribute` in `PipelineActions/`). Services and actions bind by convention scan; no manual DI.
- Routes: `Api/Controllers/V1/` `CurrencyController`, `CatalogController`, `GamesController`, `SavingsJarsController`, `EconomyLeaderboardsController`, `GameSessionsController`; contract in `server/openapi/v1.json`.
- Gate-2 floors: `ActionDefinitionSeeder` (`Infrastructure/Content/Identity/`) is the authority, not any table here.

Conventions that bind: `BroadcasterId` is `Guid`; amounts `long`; fallible ops return `Result<T>`; append-only tables use `long` identity; `TenantPosition` comes from `ITenantSequenceAllocator` in the ledger transaction; JSON columns use Newtonsoft; the CSPRNG (`RandomNumberGenerator`, never `System.Random`) rolls game outcomes.

### Open items

- **S-WALLET-UNIQUE (open).** Accounts are meant to be one per human per channel (`Unique(BroadcasterId, ViewerUserId)`). `CurrencyAccountConfiguration` declares a plain non-unique index (checked 2026-09-30, not re-checked); two concurrent first touches can create two wallets. Fix needs a unique index plus a duplicate-merge migration in both migration sets.
- **S023-remaining (open).** The entity has `ViewerTwitchUserId:string(50)` and no `ViewerProvider`. Target shape is `ViewerExternalUserId` + `ViewerProvider` (PII-hash, last-touched platform identity, never a second account key). Not re-checked this round.
- **Owner question (open).** `economy:account:adjust` seeds at Moderator (design said Broadcaster). A moderator can mint or burn any viewer's currency. Refresh the floors from the seeder when settled.
- Seeded floors differ from the old design table: Editor owns config/earning-rule/catalog/leaderboard-config writes and jar update/delete; LeadModerator owns refund; `economy:games:write` is Broadcaster; jar read/create/invite/withdraw/history and `consent:*` seed at Everyone (service checks are the real gate).

### Settled behavior worth keeping

- **Balance / projection split.** `CurrencyAccountService.AppendAsync` writes `Balance` and `LastActivityAt` synchronously with one atomic compare-and-set (`Balance + amount >= 0` or `<= MaxBalance`; zero rows means `INSUFFICIENT_FUNDS`, `MAX_BALANCE_EXCEEDED` or `CONCURRENCY_CONFLICT`). `CurrencyBalanceProjection` alone owns `LifetimeEarned`, `LifetimeSpent` and `LastAppliedStreamPosition` (the idempotence mark; a replay at or below the mark changes nothing; `ResetAsync` zeroes it). `GetBalanceAsync` reads the column only and returns 0 with no wallet.
- **Gambling is fun-money only (Decision).** The bet currency cannot be bought or cashed out, so it is not regulated gambling and there is no mandatory 18+ gate. `GameConfig.Requires18Plus` is an optional, off-by-default per-game toggle (decisions-resolved; `GameService.cs`). Gambling games default `IsEnabled=false`.
- **18+ gate when on (Decision).** Precedence: affirmative `ConsentRecords(age_18_gambling)`; account age at or above `Age18AccountYears` (default 7, floor 5 = Twitch minimum signup age 13 + 5; monotonic, no TTL; `AppSetting` `economy/age18_account_years`); Twitch `staff|admin|global_mod` (revocable, re-checked). Affiliate, Partner and broadcaster type are never signals. Fail closed to `AGE_CONSENT_REQUIRED`. Inferences live in the K.8 `ViewerAgeConsent` cache only, never in the `ConsentRecords` ledger. Age is regular personal data, not special-category.
- **Jars.** Every mutation enforces the accepted-membership predicate (cross-tenant RLS guard) before any balance change; partners never exceed `WithdrawalCap` / `MaxWithdrawalPerChannel`.
- **Music bump redeems** are ordinary `CatalogItem` rows (`music_queue_jump` sink with a `PipelineId`), opt-in, off by default; `music.md` §3.8 / §3.11 own the rest. No always-on paid lane.
- **No repositories.** Services query `IApplicationDbContext` and wrap multi-writes in `IUnitOfWork`. One economy-specific explicit DI line: `ITenantSequenceAllocator` (`Infrastructure/EventStore/TenantSequenceAllocator.cs`, provider branch inside the class).
- Cross-tenant `SavingsJar*` isolation: Postgres adds the membership-predicate RLS interceptor; SQLite relies on the EF query filter.
- Period-close and watch-time accrual run on `BackgroundService` + `PeriodicTimer`, guarded by `IRunOnceGuard`.

### Decisions (resolved)

1. `BroadcasterId` is `Guid` across the economy; never weaken it to `string` (`ITenantScoped.cs:16`).
2. Ledger PII protection is row-level `[PII-hash]` / `[PII-scrub]`, not per-event crypto-shred; erasure goes through the shared GDPR subsystem (decisions doc #10).
3. A game's category never lifts its gambling cooldown floor (Arc, 2026-10-19; `GameService.cs:83`). `GameConfigDto.CooldownFloorSeconds` carries it, so the dashboard never hard-codes it. Server refusal messages are English only; the dashboard translates by `ErrorCode`.

## rewards

Twitch channel-point custom rewards: local `Rewards` row, `Redemptions` queue read model, EventSub redemption to pipeline trigger, manageable vs read-only lifecycle. Closes gap B7 / M1.

Code map (all exist): `Domain/Rewards/`, `Application/Rewards/Services/` (`IRewardService`, `IRedemptionTimerService`), `Infrastructure/Rewards/` (`RewardService`, `RedemptionTimerService`, `RewardRedemptionProjection`, `WatchStreakProjection`, `EventHandlers/`, `PipelineActions/` with `redemption_fulfill` and `redemption_refund`, `Jobs/`), `Api/Controllers/V1/RewardsController.cs`. Gate-2 keys: `reward:read`, `reward:manage`, `reward:sync`, `reward:redemption:fulfill`, `reward:redemption:refund`.

### Decisions (resolved)

1. **`IsManageable`** (migration `AddRewardIsManageable`, 2026-07-06) is a new boolean beside the unchanged, unrelated `IsPlatform`. Twitch only lets the creating `client_id` update, delete or fulfil a reward, so a Twitch-facing write to a read-only reward is `FORBIDDEN`; reacting always works. Manageability is derived from Helix `only_manageable_rewards=true` membership.
2. **Take control** (`RecreateUnderBotAsync`) recreates an equivalent reward under the bot client and re-points the same local row. A title conflict parks the request (`PendingMigrationRequestedAt`, `MIGRATION_PENDING_EXTERNAL_REMOVAL`); the next import completes it.
3. **Helix first.** A managed create or update mirrors to Twitch before the local row is written; never persist a managed row whose Twitch create failed.
4. **`Redemptions` is a journal-folded, mutable read model** keyed `(BroadcasterId, RedemptionId)`; Twitch owns the points. The `.update` topic is folded and broadcast, not dropped.
5. **No auto-fulfill setting.** Resolution is a pipeline step, the dashboard, a redemption timer or Twitch's own queue.
6. **Discovery is three paths:** bulk import (also background, throttled by `Channel.RewardsSyncedAt`, 6 h), onboarding seed (`RewardSeedOnOnboardingHandler`), EventSub lifecycle (`RewardLifecycleHandler`). No redemption-time auto-stub.
7. **Redemption handler order:** local kill switch (`Reward.IsEnabled=false` stops everything), timer, then first of bound pipeline, inline `PipelineJson`, `Response` text, generic event response.
8. **One service, one controller.** Fulfil and refund are separate action keys so a moderator can work the queue.
9. **Timers** (`TimerDurationSeconds`, 24 h ceiling): remaining time is clock-derived, never tick-decremented; completion fulfils best-effort; `RedemptionTimerExpiryService` ticks every 2 s.
10. **Blast radius** of a reward delete counts `Redemptions` and `RedemptionTimers` by `TwitchRewardId` (S-CONSEQ); the dashboard must render it before confirm.
11. **Watch streaks** (`WatchStreak`, `WatchStreakProjection`, event response `engagement.watch_streak`) and the extra Twitch topics (automatic rewards, custom Power-ups, `channel.bits.use`, `reward.paused|resumed|enabled|disabled` responses on a real flip only) are built; see `Infrastructure/Rewards/EventHandlers/`.
12. `GET /rewards/leaderboard` returns the top 50 chatters by message count (`Points` is the message count, not channel points).
13. Progressive scopes: reacting needs `channel:read:redemptions`; managing needs `channel:manage:redemptions`, requested progressively.

## giveaways

Code map (all exist): `Application/Giveaways/` (`IGiveawayService`, `IGiveawayCodePoolService`), `Infrastructure/Giveaways/`, `Api/Controllers/V1/GiveawaysController.cs` and `GiveawayCodePoolsController.cs` (routes `giveaways`, `giveaways/code-pools`). Domain G tables G.6-G.10 (`Giveaway`, `GiveawayEntry`, `GiveawayWinner`, `GiveawayCodePool`, `GiveawayCode`). Pipeline actions `open_giveaway`, `draw_giveaway`, `enter_giveaway`. Gate-2 keys `giveaways:read`, `giveaways:write` (Moderator), `giveaways:codes:write` (Broadcaster).

### Open items

- **S065-remaining (open).** Not built: (1) the announce-mode chat line when a giveaway is drawn (`GiveawayDrawnEvent` fires, nothing speaks); (2) the first-party `giveaway` overlay widget (entrant count, draw spin, winner reveal) via `IWidgetNotifier`. As-built check 2026-09-30, not re-checked.

### Decisions (binding, built)

- D1 Two entry modes: `keyword` (viewers type the keyword while open) and `active_viewers` (draw from recently active chatters).
- D2 One active giveaway per channel (`GIVEAWAY_ALREADY_ACTIVE`).
- D3 Eligibility is opt-in, default everyone (`EligibilityJson`: follower, sub, watch minutes, account age, community standing).
- D4 Sub-luck weighting default off. The broadcaster never wins; mods are excluded only with `ExcludeModerators`.
- D5 Four prize modes: `announce`, `currency` (fixed or `PrizeFromPot`, ledger `earn_giveaway`; entry cost is `spend_giveaway`), `pipeline`, `code_pool`.
- D6 Codes are secrets: `GiveawayCode.CodeCipher` is AEAD via `IFieldCipher`, listed masked, delivered to the winner by direct message through `IPlatformDirectMessageSender`; plaintext only through the Broadcaster-gated reveal route.
- D7 Optional claim window; unclaimed winners become `forfeited` and can be re-rolled (`RedrawAsync`, excludes all prior winners; sweep guarded by `IRunOnceGuard`).
- D8 Pipeline and redemption driven (the three actions above); in-chat keyword entry is matched by the engine's keyword listener, not a per-giveaway command.
- Draw is one `IUnitOfWork` transaction with a CSPRNG weighted by `TicketCount`. Both `/blast-radius` and both `DELETE` routes are `[DestructiveAction(HasCountedBlastRadius = true)]`.
- Tests must prove: eligibility rejection with reason, dedup, `MaxEntriesPerUser`, `INSUFFICIENT_FUNDS`, exact distinct winners, pot credit equals the sum of `EntryCost`, unique unused codes, ciphertext at rest.

## engagement

Auto-greeting and loyalty triggers. Code map (all exist): `Application/Engagement/` (`IEngagementService`), `Infrastructure/Engagement/` (`EngagementChatActivityHandler`), `Api/Controllers/V1/EngagementController.cs` (`engagement/config`, keys `engagement:read` / `engagement:write`, Moderator). Domain G.11 `EngagementConfig`, G.12 `ViewerEngagementState`.

### Decisions (binding, built)

- D1 Trigger kinds: `engagement.first_time_chatter`, `engagement.returning_chatter`, `engagement.watch_streak` (bot-detected from chat) and `engagement.modiversary` (relayed from Twitch, no internal user id).
- D2 Pure triggers: no greeting policy here; the bound pipeline acts. Fields surface as `{{engagement.*}}` / `{{viewer.*}}`.
- D3 Self-contained streak counter `ViewerEngagementState.ConsecutiveStreams` (no analytics dependency): +1 when seen in the stream right after the previous one, else reset to 1; milestones in `StreakMilestones` fire `WatchStreakMilestoneEvent`.
- D4 Dedup once per viewer per stream (`LastGreetedStreamSessionId`), per-channel `GreetCooldownSeconds`; every trigger is off by default.
- Live-only: the three chat-detected moments fire only while a stream covers the message (`ILiveWindowResolver`); muted or shadowbanned chatters are skipped.
- Tests must prove: first-ever message fires once and creates the row; first message of a new stream fires returning; milestone fires; disabled trigger is a fast no-op.

## drop-game

Decided 2026-10-08, extended 2026-11-27. Owner words are in `owner-words.md` (2026-10-07, 2026-11-25, 2026-11-27). Benchmark: `benchmarks/drop-game.md`. Replaces plan item S082. Items marked "default, owner may change" are open in `questions.md`.

Code map: game `Infrastructure/Games/` (`DropGame`, `Catalog/DropBumpSimulation.cs`), engine in the live-games section, overlay widget `drop_game`, rules in `GameConfig.ConfigJson` (`GameService.cs:59`). Run tests under the slice names S-DROP-* in the execution plan.

### Decisions (built unless marked)

- **Split.** `DropGame` (server) owns spawn, seed, landing, score, luck, modes, payout. A theme pack (data, `pack.json`, widget-gallery kind `drop-pack`) owns art, sounds, anchors, motion. The overlay only animates and scales to a 1920x1080 stage. The server reads only a pack's `kind` and `stage`. Shipped pack `parachute`; `eagle-nest` is prepared by S-DROP-PACK-EAGLE (open). Pack swap pushes `pack.changed` and never reloads.
- **Server-seeded landing.** Per drop the server draws a 64-bit CSPRNG seed (`IGameRandomizer.NextUInt64`), runs splitmix64/xoshiro256** (integer math) for spawn, sway, wind and landing offset `u` in [-1, 1], applies luck, then `landingX = reflect(target + u * spread)` (fold off the edges, never clamp). The overlay builds a cosmetic path from the seed and is forced through `spawnX` at t=0 and `landingX` at t=`flightMs`. The persisted row keeps seed and `landingX`, so a test can replay a drop. No server physics loop (rejected: 60 Hz simulation, no fairness gain). Measured 2026-11-26 (`DropCostTests`, 100,000 drops): 0.21 us CPU flight, 10.0 us frame JSON, 157-byte frame; cost is linear and negligible.
- **Rules (`DropRules`)** all configurable with in-code defaults, validated on save: `mode` (single, group, queue, raid), `spread` 960, `target_x` random, `win_radius` 10% of spread, `flight_ms` 8000, `payout_multiplier` 2, `luck`, `physics` (wind 0.4, sway 0.5, collisions off).
- **Round cycle (owner decision 2026-11-27).** No round runs until the first chat `!drop`, which opens a round and flies at once. The round stays open `round_s` (default 90), every viewer drops once, drops are free, and the round closes itself and sends the results frame. `!drop` opens nothing until `restart_cooldown_s` (default 30) has passed. A round opens only when the channel has an overlay showing `drop_game` and the game is on (placing the widget is the opt-in). No "is open" or summary chat line. Engine: `LiveGameManifest.AutoStartOnInput`, `LiveGameTiming`, `LiveGameEngine.TryAutoStartAsync`. Other modes: `queue` (`!queuedrop`, `!startdrop`, `!resetdrop` refunds), `raid` (`raid_window_s`, 30). Triggers: chat command, redemption (`redeem_cost`, `redeem_group_cost`), cheer (`cheer_min_bits`).
- **Luck is channel data, never a key in code.** `luck.sources[]` is empty by default, each `{label, kind: storage|record|role, key, path, boost 0..1, badge}`. At drop time matching boosts add up, capped by `luck.max_boost` (0.6); `u' = u * (1 - boost)`. The frame carries `boosted:true` and badges so the effect is visible. A bundle that owns a stored value adds and removes its own source (Lucky Feather bundle: `feather.holder`, boost 0.25).
- **Reload state.** The overlay keeps no authority; on connect it calls hub method `GetDropState` and resumes mid-air from `serverNow`, `seed` and `startedAt` (`GameSession.StateJson`).
- **PixelPlush settings parity** (read 2026-10-08, pixelplush.dev parachute form): every setting maps to a key in one `WidgetSettingsSchemaProvider` form saved on the `drop_game` `GameConfig` (`pack_id`, `show_background`, `show_foreground`, `hide_until_drop` default on, `announce_enabled`, `announce_template`, `cheer_min_bits`, `chat_enabled`, `command` `!drop`, `sound_volume` 25, `notification_volume` 25, `redeem_*_cost`, `landed_ttl_s` 90, `restart_cooldown_s`, `round_s`, `raid_window_s`, `target_x`, `default_image`). Not doing: the paid premium theme market. Labels come from locale keys.
- **Scores (S-DROP-SCORES, S-DROP-BOARD).** Every landed drop is stored (score to 2 decimals, viewer, channel, time) across streams, both migration sets. Public scoreboards per streamer and global, readable without sign-in (Recent 12 h, 24 h, Weekly, Monthly, All time). Chat commands `!droptop`, `!drophigh`/`!dropbest`, `!droplow`/`!dropworst`, `!droprecent`, 2 s cooldown. Mod commands and every PixelPlush setting land in S-DROP-CONFIG. Status of each S-DROP-* slice: see the execution plan, not re-checked here.
- **No on-stream leaderboard** (2026-11-27): the overlay draws no board or board title; a saved `boardAnchor` is never read. **Game type** setting `gameType` is `seedlingdrop` (Coding Garden) or `parachute` (PixelPlush, default when missing); shared keys plus type-prefixed keys `<gameType>_<name>` (`pack_id` legacy key kept for PixelPlush, `seedlingdrop_pack_id`); `showWhenKey`/`showWhenValue` drive the form; widget ids never change.
- **Straight-down fix.** Frames reach the overlay intact; the cause was the landing spread plus no bump physics. `DropBumpSimulation` (`Infrastructure/Games/Catalog/`) is a pure integer function: a drop landing within `SizeTenths` of a resting drop is pushed to `rest +- SizeTenths` (tie by bit 0 of `seed XOR roundSeed`), reflected off the edges; the round seed is the session id as 32 hex digits, two halves XOR-ed; `DropGame` runs it over all drops of the round and the last result is `landingX`. Contract binds the C# only; no TypeScript port.
- Tests: same seed and rules give the same `landingX`; luck mean distance lower for holders (10,000 drops, boost 0.25) and boost 0 equals no holder; E2E pack swap mid-flight; E2E overlay reload mid-flight.

## live-games

Stateful, multi-participant, overlay-driven games (the session layer above economy's instant `IGameService.PlayAsync`). Engine built. Games built: Drop (`drop_game`), Raffle (`raffle`). Heist and Crash were removed 2026-11-26 (owner words in `owner-words.md`); a new game must give the player a real choice during the round. Remaining candidates: Battle Royale, Trivia, Bingo (tier 1) and Marble Race, Plinko, Wheel, Horse Race (tier 2, art-gated); none built (not checked beyond the catalog dir `Infrastructure/Games/Catalog/`).

Code map: `Application/Games/ILiveGame.cs`, `Application/Games/Services/ILiveGameEngine.cs`, `Infrastructure/Games/LiveGameEngine.cs`, `GameSessionsController`, economy methods `StakeLiveGameEntryAsync` / `SettleLiveGameAsync` / `RefundLiveGameAsync` (contracts `Application/DTOs/Economy/LiveGameEconomyContracts.cs`).

### Decisions (binding, built)

1. A game is a drop-in `ILiveGame` class found by assembly scan: a new game is one class, one overlay widget and one default `GameConfig`, with zero engine or core edits.
2. One generic engine (`ILiveGameEngine` + `LiveGameRunner` hosted service) runs lobby, ticks, resolution and crash recovery.
3. Config reuses `GameConfig` keyed by `GameType == ILiveGame.GameKey`; no new config table.
4. Currency stays economy's: live games never post ledger entries directly.
5. Overlay output reuses `IWidgetEventNotifier.SendWidgetEventAsync(broadcasterId, widgetId, "game.<phase>", data)`.
6. A round starts through the `start_live_game` action or the dashboard; in-session input goes through one generic subscription.
7. At most one non-terminal session per channel (`SESSION_ALREADY_ACTIVE`).
8. Fun-money only; the same optional 18+ gate applies to `Category=gambling`.
9. Crash-safe: state snapshots to `GameSession.StateJson` on each transition; an `IRunOnceGuard` sweep cancels non-terminal sessions on startup and refunds entry-fee debits.
10. Schema: K.9a `GameSession` and `GamePlay.GameSessionId` (nullable).

## shared-game-platform (discovery notes, not a locked design)

Discovery interview of 2026-11-05 (16 rounds) about letting other channels and outside developers host games on NomNomzBot. Round-by-round narrative is cut. This is not a spec: no implementation, spec or schema work starts from here. Stoney's words are in `owner-words.md` (2026-11-05, open ecosystem and the ambitious-default rule).

### Settled in the interview

- **Open ecosystem (Decision).** Cross-deployment, open to anyone, not only other NomNomzBot instances; NomNomzBot becomes a game provider others build on.
- **Ambitious default (Decision).** When no hard technical or security reason picks the safe option, pick the ambitious one.
- **Referee model.** An outside client can only propose actions, never write state directly. Developer registration is client-credentials style (any Twitch streamer can register as a developer); the referee model decides what they may do once in.
- **Round 9.** Game logic has one entry point plus separately named lifecycle hooks (host-offline, participant-revoked).
- **Round 10.** Credential scope is per client, Keycloak-shaped.
- **Round 11.** Per-viewer identity assertion is trusted, scoped by blast radius.
- **Round 12.** No lighter onboarding tier; hosting a game is a feature of being a NomNomzBot broadcaster.
- **Round 13.** Three-tier read model confirmed (public, signed-in, credentialed write).
- **Rounds 6, 7, 16.** Game logic runs as a real scaffolded runtime specced for WASM (Wasmtime turned on, agreed), not a hand-migration of single scripts; the existing Live Games engine was checked and is the base (see live-games above).
- **Round 14.** MVP is internal first, starting from kittE's hairball hot-potato idea; her game was checked against the dev database in round 15.

### Still open

- Hard-wall mechanism for blast-radius containment: how a per-game credential is scoped, checked and isolated at the data layer (a leaked credential must reach only that one game). Not designed.
- How far Scripts and Pipelines can go for a streamer to author full game rules, including lifecycle hooks. Unanswered.
- Avatar and presence across channels needs a cross-channel viewer identity answer.
- First slice not confirmed; re-propose it against the confirmed open-ecosystem shape.
- Rounds 6 to 16 conclusions above are carried from section headings and were not re-read line by line this round; read the git history of this file (commit before 2026-12-13) for the full interview before acting on any of them.

## quotes

Code map: `Application/Quotes/Services/IQuoteService.cs`, `Infrastructure/Quotes/QuoteService.cs`, `Api/Controllers/V1/QuotesController.cs`; domain G.5 `Quote`.

Decisions (built): D1 per-channel numbers `#1, #2, ...` allocated by `ITenantSequenceAllocator`, never reused (a soft-deleted row keeps its number); D2 `!quote` is a toggleable built-in (no arg random, `<n>`, mod-gated `add`, `edit`, `del`); D3 quote-of-the-day rides the `post_quote` pipeline action on a timer; D4 the only schema change is G.5 `Quote`.

## pronouns

Code map: `Application/Identity/Services/IPronounProvider.cs`, `Infrastructure/Content/Identity/PronounSeeder.cs`, `Api/Controllers/V1/PronounsController.cs`. Source API (verified 2026-06-23): alejo.io Twitch pronouns v1 (`https://api.pronouns.alejo.io/v1`, no auth; catalog `GET /pronouns`; per-user `GET /users/{login}`, 404 means unset).

Decisions (built):
- D1 Pluggable `IPronounProvider`; `AlejoPronounProvider` ships (named `AlejoHttpClient`, Polly 10 s timeout and retries); one provider is bound.
- D2 R.1 `Pronouns` stays the grammar source; `PronounSeeder` (`ISeeder`, Order 10) upserts the alejo catalog by `Name`, falls back to a bundle when the fetch fails, and always seeds the combination pronouns (`he/they`, `she/they`, `he/she`).
- D3 Per-viewer resolve is lazy on chat activity, skipped when `Users.PronounManualOverride` is true, with a 24 h `IMemoryCache` cooldown set before the lookup (a 404 is cached like a hit); unset stays null and falls back to neutral they/them.
- D4 The primary pronoun drives grammar (`{{user.subject}}` etc.); primary plus alt drive the `{{user.pronouns}}` badge via `UserPronounDisplay.Format`.
- D5 Self-service set in the dashboard (`ManualOverride=true`); `PronounId` and `AltPronounId` are `[PII-S9]` (GDPR Art. 9) and nulled on erasure (`ErasureService`). A self-service write does not consult `ConsentService` (the user's own explicit act).
- D6 Only schema change is `Users.AltPronounId` (`int?`, FK to `Pronouns.Id`). A `set_pronoun` action covers moderator-set pronouns.


