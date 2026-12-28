# One channel, many platforms: design and migration plan (WP-DOC-239)

Written 2026-12-28 from w-n18 at 49a142cdb. Read only: nothing was built, and the live database was not opened.
Nothing found makes D1 impossible. It needs three answers from Stoney (section 12).
"Run" means one builder run. The run counts are estimates, not measurements.

## 1. The target

1. A **Channel** is the streamer's one channel. Its id is the `BroadcasterId` in every table. One owner has one.
2. A **PlatformConnection** is one platform under that channel: platform, the id there, name, live state. At most one per platform.
3. An **origin** is where something came from: the channel plus the platform. `ChannelOrigin(ChannelId, Platform)`.
4. Channel plus platform names exactly one connection, so an origin always finds its chat. No connection id is needed in the tables.
5. No origin means the bot itself: a timer, a schedule, or a button for all chats.
6. An **account** is a person on one platform: `PlatformAccount(Platform, Id)`. A bare number is never an account.
7. A **viewer** is one person (`User`) with one or more accounts (`UserIdentity`).
8. Settings, points, music, overlays and OBS belong to the channel. There is one set.
9. Rights, live state, tokens, limits and rewards belong to one platform.
10. No service asks "what is the main channel". The entrance already answered it.

## 2. What is there today

- `PlatformConnection` has a row only for channels that went through `ChannelOnboardingWriter`. It points to its own `Channel` row, so a Kick connection hangs on the Kick channel. It has no login name, no state and no unique (ChannelId, Provider).
- Second `Channel` rows come from one class, `PlatformChannelProvisioner`. Three places use it: `KickEventSubscriptionWorker`, `YouTubeLiveChatPollWorker`, `ArrivalChannelService`.
- `AuthService` (line 609) and `ChannelService` (lines 905 and 976) make Twitch channels.
- Tokens already sit mostly right: Kick and YouTube connect on the main channel (`IntegrationConnection.BroadcasterId`).
- `ConfigOwner` only knows a Twitch main. A streamer with YouTube and Kick but no Twitch still has two sets of settings today.
- 279 event classes. 41 have a `Provider` field, but in some it means a music or speech service. 48 carry a text user id without a platform.
- `ITenantScoped` stands on 135 entity classes by my script. The 145 in the brief is another count. 32 more tables name a channel without it, `Channel` itself included (section 4.5).
- `IgnoreQueryFilters` stands on 653 lines. Many are right (admin, erasure, purge). Only those that reach the main channel go away.

## 3. The entrance

### 3.1 One block

`IChannelEntrance` in `Application/Abstractions/Channels`, built in `Infrastructure/Platform`:
- `FromPlatformAsync(platform, externalChannelId)` gives a `ChannelOrigin`, or nothing when unknown or when the bot left.
- `FromChannelIdAsync(id)` gives a `ChannelOrigin?` for an id from outside. An old linked id gives the main channel plus its platform.

It reads `PlatformConnections` only, through the memory of `ChannelRegistry`. `PlatformConnection.FormerChannelId` holds the id of the old linked row. That one column keeps old addresses, keys and links working, and we keep it for good.

### 3.2 Per kind of entrance

- **Chat message and platform event, Twitch.** The EventSub translators give (twitch, broadcaster id). `TwitchIdentityResolver` becomes a caller of the entrance.
- **Chat message and platform event, Kick.** `KickWebhookIngest.ResolveTenantIdAsync` and `ResolveTenantAsync` go. Both call the entrance. The rule "the bot left, so drop it, but keep the live state true" stays.
- **Chat message and platform event, YouTube.** The poll worker already starts from the streamer's connection. It keeps that channel id and adds platform youtube. The provision step becomes "attach the connection". The live chat id stays in `YouTubeLiveChatSessionRegistry`.
- **Dashboard request.** `TenantResolutionMiddleware` calls `FromChannelIdAsync` once for route, header and query. The right is checked on the streamer's channel. `ServedChannelAsync` and `[StreamerSettings]` go. The channel switcher lists streamers, one line each. A page about one chat (chat, bans, rewards, live tools) sends `platform` as a query value. Without it: all chats for reading, and a 400 `PLATFORM_REQUIRED` for an act that needs one chat. A request with an old linked id gets its platform from that id, so older dashboards keep working.
- **Overlay key.** `ResolveOverlayScopeAsync` gives the channel, no origin. The channel-wide key of a linked row keeps working through `FormerChannelId`.
- **OBS and VTube Studio bridge key.** The key row gives the channel, no origin.
- **Automation key.** The key row gives the channel. A key that was made on a linked channel keeps that platform as its origin, so its reach does not grow.
- **Scheduled work.** The saved row holds the channel and the origin it was planned from. A timer has no origin. `ChannelRegistry.GetAll` gives one item per streamer. A job that calls one platform walks the connections of that platform.
- **Sign-in session.** A session with an old linked id is translated on refresh. Nobody is logged out.

### 3.3 What travels along

- **Event:** `DomainEventBase` gets `OriginPlatform` (text, may be empty). Not `Provider`: that name already means Spotify or a voice service in some events. A platform event without it is refused by a test.
- **Pipeline run:** `PipelineExecutionContext` gets `OriginPlatform` beside `TriggeredByPlatform`. They differ: the first is the chat, the second is the person's account.
- **Chat line:** `ChatMessage.Provider` already tells the origin. Nothing changes.

### 3.4 How a reply finds its chat

1. `IChatProvider` and `IPlatformChannelApi` take a `ChannelOrigin` in place of a bare `Guid`. The compiler then shows every caller (47 send lines today).
2. `ChatPlatformRouter` picks the platform from the origin. It no longer reads `Channel.Provider`.
3. The platform class reads its connection for the external id. No connection gives "not sent", never another platform.
4. A send without origin goes through one block, `EveryChat`. It sends to each connection where the bot is in, each in its own try, and gives a result per chat.
5. A reply to a message always uses the origin of that message.

## 4. Every table

Clash words: **main wins** (the linked row is not used), **move** (the row gets the main id), **add up** (numbers are summed).
A linked row that loses stays under its old id until the last step (S13). A row that points to it is re-pointed to the main row in the same transaction.

### 4.1 Settings: one set (61)

Rule: main wins on the same name or the same single row. A row whose name is not on main moves. A key in an address moves too, so no OBS source, webhook or Stream Deck breaks.

- **One row per channel, main wins:** CurrencyConfig, EngagementConfig, MediaShareConfig, ModerationEscalationPolicy, SharedBanSettings, SpamDefensePolicy, ObsConnection, VtsConnection, ChannelAudioMix, AdSchedulePolicy, TrustPolicy, TtsConfig, ChannelFederationOptIn. For ObsConnection and VtsConnection: when main has none, the linked one moves. When both exist, the linked key stops working and the report names it.
- **Named or keyed, move or main wins:** ChannelAsset, AutomationApiToken, ChannelBuiltinCommand, ChatTrigger, Command, EventResponse, NamedCounter, Pipeline, Timer, VoiceTrigger, CodeScript, CustomDataSource, CatalogItem, EarningRule, GameConfig, ChannelActionOverride, InstalledBundle, ChatFilter, SharedBanTrustedChannel, BlockedTrack, PickList, ChannelFeature, FeatureFlagOverride, HttpEgressAllowlist, SoundClip, ShoutoutOverride, SupporterConnection, TtsLexiconEntry, InboundWebhookEndpoint, OutboundWebhookEndpoint, Widget.
- **Goes with its parent:** PipelineStep, PipelineStepCondition, PipelineTrigger, CodeScriptVersion, WidgetVersion.
- **Discord, moves with its server link, main wins for the same server:** DiscordGuildConnection, DiscordLiveRoleConfig, DiscordMemberOptIn, DiscordNotificationConfig, DiscordNotificationRole.
- **Plan and money, main wins:** Subscription, EntitlementGrant, TenantLimitOverride, FoundersBadge, ChannelSubscription. Move: Invoice, UsageRecord (add up in the same period).

ShoutoutOverride: a linked row is not moved. Its target can be a Kick number saved as a Twitch id (found in handoff-w8-235).
AutomationApiToken: on the same name the linked key gets " (Kick)" behind its name. It moves, and never dies.
EventResponse: the linked set is a seeded copy that nothing reads since the repairs. Main wins per event type, so no double answers appear.

### 4.2 Records that keep their origin (43)

Rule: move all, and stamp the platform of the linked channel. No clash is possible except where named.

- **Already tell the platform (14):** ChatMessage, ChatPollVote, GiveawayEntry, GiveawayWinner, MediaShareRequest, ModerationHistoryEntry (empty in old rows: fill), ModerationQueueItem, RaidWave, SpamDetection, TtsApprovalQueueEntry, TtsUsageRecord, Record, LockdownWindowRecord, AlertQueueEntry (its Provider is also used for tip services: keep it, add the origin beside it).
- **Get a new column `OriginPlatform` (17):** ChannelAnalyticsDaily, ChannelChatterDay, FollowBotBlock, RaidAssessment, SpamCampaignRecord, ViewerReport, CommandUsage, PipelineExecution, PipelineRunState, ScheduledPipelineTask, ChatPoll, SecurityNotice, RenderedAlertCapture, CatalogPurchase, GamePlay, GameSession, ActionRequiredDismissal.
- **Need no column (12):** WatchSession, VoiceTranscriptSegment and DiscordNotificationDispatch (the stream tells it), DiscordPresencePost, SupporterEvent (its source tells it), CommandCooldownState (short-lived, main wins), MusicHeldWrite (short-lived, linked rows go), OutboundWebhookDelivery, Giveaway, GiveawayCode, GiveawayCodePool (one for all chats), PermitGrant (section 5).

ChannelAnalyticsDaily and ChannelChatterDay: the unique key gets the platform added. A page sums the platforms. "Unique chatters" then counts a person once per platform, and the page says so.
LockdownWindowRecord: an open lockdown on a linked chat must end or move as open, because it holds the values to put back.

### 4.3 Platform things (9)

Rule: move, stamp the platform. They are never shared.

- Reward, Redemption (has Provider), RedemptionTimer, EventSubSubscription (has Provider), YouTubeLiveChatBan, UnbanAppeal, ChannelMissingScope, ChannelBotAuthorization, TwitchWebCapabilityState.
- New column `OriginPlatform` on Reward, RedemptionTimer, ChannelMissingScope and ChannelBotAuthorization, and in the unique keys of the last two. UnbanAppeal and TwitchWebCapabilityState are Twitch only; YouTubeLiveChatBan is YouTube only. No column there.
- YouTubeLiveChatBan.PrimaryBroadcasterId becomes the same as BroadcasterId. It is dropped at the end.

### 4.4 People (22)

- **Rights per platform:** ChannelMembership, ChannelModerator, ChannelCommunityStanding. New column `Provider`, also in the unique key. Move. No clash after the column.
- **A rule about one account:** ChannelModerationStanding, ChatterAssignedColor, UserTtsVoice (have Provider), ChannelLowTrustStatus (Twitch only). Move. On the same account main wins, but a blocked standing always beats a trusted one.
- **Counters about one person:** UserModerationHistory (add up), ModerationEscalationState (the higher step, the later date), UserTrustScore (the lower trust, the higher heat). Each gets the platform next to its account id. `KeptRulings` needs that: today it derives the platform from the channel.
- **One wallet per person:** CurrencyAccount, CurrencyLedgerEntry. See below.
- **Facts about one person:** ViewerProfile, ViewerEngagementState, ViewerDatum (same key: main wins; numbers are not added, as decided in w8-235), MessageActivityDaily and ViewerEngagementDaily (add up per day), LeaderboardOptOut and ViewerAgeConsent (keep the strictest answer).
- **WatchStreak:** has a bare UserId. Gets `Provider`. On the same person keep the longest streak.
- **Quote:** move. The number is unique per channel, so a linked quote gets the next free number, in order of date.
- **Permission** (old code, WP-COR-07): main wins.

Wallet rule: the main wallet gets one ledger entry with the linked balance, and the lifetime totals add up. The old linked ledger is not renumbered. A frozen wallet makes the joined one frozen. This replaces `LinkedChannelWalletCheckService`, which only warns.

### 4.5 Tables without the channel filter (32)

- **Move, stamp the platform:** Stream and ChannelEvent (new column), StreamRecap (the stream tells it), IdempotencyKey, SongRequestQueueItem (main queue already, id is text), MassBanBatch, Storage.
- **Move, main wins on the same key:** Configuration, Service, LeaderboardConfig, LeaderboardSnapshot, SavingsJar, SavingsJarMembership, JarContribution, NetworkNukeBatch.
- **Tokens:** IntegrationConnection and IntegrationToken. Move. For the same account, keep the row that is connected and newest. A grant that is needed is never dropped.
- **Event store:** EventJournal, EventSubjectKey, ProjectionCheckpoint, TenantSequence. See section 8.
- **Stay as they are, they are proof:** ComplianceAuditLog, ConsentRecord, CryptoKey, ErasureRequest, IamAuditLog, IamRoleAssignment, IntegrationTokenReadLog, KeyUsageBinding. IamRoleAssignment works again through `FormerChannelId`.
- **AuthSession:** re-point to main.
- **PlatformConnection and Channel:** the model itself.
- Tables that name a channel in another way (EventSubInboxMessages by Twitch id, RaidWaveMembers and the mass ban targets by parent, NetworkBlocks, ModeratorMassBanOptIns) are not in the 32. They follow their parent or stay.

The builder does not trust this list by eye. `ChannelPurgeTables` already has a test that fails for a table on no list. The join gets the same test: every table has a join rule.

### 4.6 Columns of Channel that move to PlatformConnection

Provider, ExternalChannelId, IsLive, Title, GameId, GameName, Language, StreamDelay, Tags, ContentLabels, IsBrandedContent, BotJoinedAt, BotIsModerator, BotModeratorStatusBotUserId, BotModeratorStatusChangedAt, BotModeratorRemovedAt, BotChoice, RewardsSyncedAt.

`TwitchChannelId` stays on Channel. 95 files read it, and it cannot be wrong for another platform. Only the connection writer sets it. This answers the open question in the spec: `Channel.Provider` goes.
`Name` stays as the name of the channel. Each connection has its own login and display name. `Enabled` stays: the bot is out of all platforms or none, as today.

## 5. What stays apart per platform

- **Rights and moderators.** The platform decides who is its moderator, VIP or subscriber. That holds only on that platform (`Provider` on the three tables). `RoleResolver` takes (channel, person, origin). A role the streamer gives by hand (`BotGrant`, `Owner`) has the value `all` and holds everywhere. A right on a shared setting needs a role that covers it: question 2.
- **PermitGrant** is given by the streamer. It holds everywhere, so it needs no column.
- **Live state.** The platform tells it; it stands on the connection. The channel is live when one connection is live. Ads, clips, title and rewards look at their own connection. Timers and `KeepActiveWhileOffline` look at the channel.
- **Start and end of a stream.** Each platform keeps its own Stream row and its own event. Work for the whole stream (recap, clearing the queue) waits for the last platform to stop.
- **Lockdown.** One window per platform exists already. A moderator locks the chats where they have the right. "All" is one request that opens a window on each of those chats. A refusal on one chat does not stop the others and is shown.
- **Bans.** A ban goes to the platform that the act names. The rule that the bot keeps (standing) is about the account. A person ban walks the linked accounts of that person.
- **Rate limits.** The send queue uses channel plus platform as its key. Twitch limits stay per token.
- **Tokens.** The vault stays the one store. The key is channel plus platform account.

## 6. Without Twitch, joining and unlinking

**First platform.** Any platform opens the channel (D2). `IsPrimary` marks the oldest connection. It gives the first name and picture, and nothing else. No right, setting or read depends on it.

**No Twitch.** `TwitchChannelId` is empty. A Twitch-only page says "connect Twitch". Two platforms without Twitch share one set from the first day.

**Later platform.** Connecting a platform adds a connection. The Twitch sign-in looks for the owner's channel first (AuthService, ChannelService), and only makes one when there is none.

**A channel opened by a moderator.** Such a Twitch row (not onboarded) can exist before the streamer comes. When they attach Twitch, it joins their channel. Their own channel wins.

**Joining two channels that both have data.** One service, `ChannelJoinService.JoinAsync(from, into)`, with the rules of section 4. The data move uses the same service, so it is tested once and used twice.
- The owner starts it. They prove both sign-ins, choose which channel stays, and see counts first.
- Refused when one is suspended, when both have a running paid plan, or while one is live.
- Two people never become one here. `IdentityJoinService` handles the person first.

**Unlinking.** `PlatformConnection` is soft deleted. Then:
- Gone: tokens (revoked), event subscriptions, the live session, roles that came from that platform, open lockdowns (put back first).
- Stays: settings, points, records with their origin, and the rules about accounts there. See question 3.
- The last connection cannot be unlinked: that is "delete my channel".
- When the primary goes, the oldest other becomes primary.
- Linking the same account again restores the row. Another streamer who proves the account takes the row over: `ChannelId` changes, `FormerChannelId` is emptied, no records go along.

## 7. An account as one type

`PlatformAccount` in `Domain/Identity/ValueObjects`: `readonly record struct PlatformAccount(string Platform, string Id)`.
- No conversion from text. The constructor refuses an empty id and an unknown platform.
- `ToString` gives `platform:id`, the form that `ModerationStandings` and `dashboard/src/lib/person.ts` already use.
- Each platform has its own small type: `TwitchUserId`, `KickUserId`, `YouTubeChannelId`. Only `PlatformAccount.TryAsTwitch(out TwitchUserId id)` and its two siblings make one.
- The API clients take only their own type. A Kick number then cannot compile into a Twitch call.
- The database keeps two columns (Provider and the id). JSON keeps its fields, so older clients work.
- `PersonAccount` (erasure) keeps its dates and holds a `PlatformAccount` inside.

Count: the 414 are about the plain names `userId` and `UserId` (404 by my grep). With names like `targetTwitchUserId` it is 1233 places in 542 files. Many of those are right: a Twitch client may hold a Twitch id. They change type, not logic.

Order, from the outside in, so that each run ends green:
1. The type, and the platform clients: Helix sub-clients, Kick, YouTube (about 98 in Application/Contracts, 152 in Infrastructure/Platform).
2. `IChatProvider`, `IPlatformChannelApi` and the three chat platforms (80 in Chat).
3. Moderation, two runs: 168 in Infrastructure, 91 in Application, 48 in Domain. The largest risk: a wrong id bans a stranger.
4. Stream, speech, music, analytics, rewards, community (about 160).
5. Controllers, hubs and the rest (about 170), then the guard.

## 8. The steps

Every step ends with a working bot. Both migration sets change together. A release never drops what the version before it reads.

**Way back.** Before release B: go back to the earlier version, because new columns may be empty and old code ignores them. After the data move: section 9.

### Release A: add, nothing moves

**S1. The connection is complete (WP-COR-42). 2 runs, migration.**
- Files: PlatformConnection, its configuration, ChannelOnboardingWriter, PlatformChannelProvisioner, ExpiredChannels, both sets.
- New columns: Login, State, FormerChannelId, ConnectedAt and the columns of 4.6. Every Channel gets a row. The row of a linked channel points to the main channel (`OwnedChannels.MainFirst`: Twitch, then the oldest). Unique (ChannelId, Provider) where not deleted.
- Channel and connection are written together by one writer.
- Old code that runs beside it finds the row by platform and id and leaves it alone (ChannelOnboardingWriter returns when it exists).
- Test: a store on the old schema with Twitch, linked Kick, Kick only, and YouTube plus Kick. After the migration each has the right row. Red without the copy.

**S2. The entrance block, and reads of the platform go through it (WP-COR-64). 3 runs.**
- Run 1: `ChannelOrigin`, `IChannelEntrance`, ChannelRegistry, the two routers. Run 2: Identity and Moderation. Run 3: the rest. 28 files read ExternalChannelId; about 227 lines read one of the two, some of them of another entity.
- Test: the guard that finds no read of `Channel.Provider` or `Channel.ExternalChannelId` outside the writer and ConfigOwner.

**S3. Origin on events and runs. 2 runs.**
- Files: DomainEventBase, the EventSub translators, KickWebhookIngest, YouTubeLiveChatPollWorker and its translator, EventResponseExecutor, PipelineExecutionContext, ScheduledPipelineTask.
- Test: one real payload per platform through the real entrance; the saved journal row and the started run carry the platform. A guard finds platform events without it.

**S4. Origin columns on the tables. 2 runs, migration.**
- The tables of 4.2, 4.3 and 4.5. The column may be empty. It is filled from the platform of the row's channel. New rows get it from the event.
- The unique keys of the two daily tables, ChannelMissingScope and ChannelBotAuthorization change here. A column in a key cannot be empty: it gets the database default `twitch`, so the older version can still insert. S9 stamps the platform of the linked channel anyway, so a wrong default there does no harm. The same holds for S5.
- Test: old rows are filled right; two platforms on one day make two rows.

**S5. Rights know their platform. 2 runs, migration.**
- Files: the three tables, RoleResolver, MembershipService, the two reconcile jobs, ChannelAccessService.
- Test: a Kick moderator can time out on Kick and gets a 403 for the Twitch chat. A Twitch moderator keeps every right of today. This is the security gate for S8: S8 does not start before it is green.

**S6. A send names its chat. 3 runs.**
- `IChatProvider` and `IPlatformChannelApi` take a `ChannelOrigin`; the block `EveryChat`; the send queue key.
- Test: a command from Kick answers only on Kick with the streamer's one channel; a timer reaches each chat once; one dead chat does not stop the rest.

**S7. Memory per platform. 2 runs.**
- ChannelContext gets one small part per platform: live, stream id, title, game, viewers, session chatters. Keys by person become account keys (cooldowns, shoutouts, first chat). Also the other in-memory maps with a user id as key.
- Test: Kick stops, Twitch is still live. The same number on two platforms has two cooldowns.

### Release B: one id from every entrance

**S8. The entrances give the streamer's channel. 3 runs.**
- Run 1 Kick, run 2 YouTube, run 3 dashboard, hubs and keys. In the run of a platform its worker stops making a second Channel and attaches a connection.
- The old lookups stay for now and do nothing: the main channel of the main channel is itself. So a half-done state is safe.
- Test: `LinkedChannelsDatabase`: a Kick message leaves its chat line, points, command answer and strike on the streamer's channel with platform kick. An old linked id in the address opens the same channel.
- S8 and S9 go live in the same release. S8 alone would hide the older Kick bans and history.

**S9. The join service and the data move. 3 runs.**
- Run 1: settings, records, the test "every table has a join rule". Run 2: rights, people, wallets, plans. Run 3: sealed values, the event store, the start-up job, the undo.
- It is a start-up job and no SQL migration, for one hard reason: sealed values are bound to the channel id. They must be opened and sealed again: tokens, OBS and VTube Studio secrets, webhook secrets, giveaway codes, custom data keys, tip service keys, the speech key, own app keys. The associated data in `CipherAad` holds the tenant.
- One transaction per linked channel, with a lock (`IRunOnceGuard`). It runs only on the active color (`IActiveInstanceGate`), so blue no longer writes. It runs again at each start until no linked row has data. Running twice changes nothing.
- It writes a journal of each change: table, key, action, old channel id. That is the undo.
- Event store: each journal row of the linked channel is opened, gets the main id outside and inside its content, is sealed again, and gets the next position of the main channel. The checkpoints of main go to the new end in the same transaction, because the filled tables are joined by rule and must not count twice.
- Not checked: whether each projection gives the same result when older events come later in the row. The test decides: rebuild after a join must equal the joined tables. If one does not, that projection sorts by the time of the event.
- Test: two channels with data in every table; after the join nothing points to the linked id except the kept lists; each sealed value opens; the wallet is the sum; undo gives the exact start back.

### Release C: the old form disappears

**S10. The lookups go away (WP-DOC-240). 4 runs server, 2 runs dashboard.**
- By folder: Commands, Platform and Tts; then Moderation, Music and Obs; then Stream, Discord, Chat and Widgets; then the rest and the 14 wrappers.
- Dashboard: the switcher shows one line per streamer; the chat, moderation and reward pages get a platform choice; the generated types are renewed. Load the `sleak` skill first.
- Test: grep finds none of the names in section 10; all linked-channel tests stay green.

**S11. Join by hand, unlink, any first platform, and the guards (WP-COR-46 comes along). 3 runs, contract.**
- Files: ArrivalChannelService, AuthService, ChannelService, IdentityJoinService, the connections page.
- Unique `OwnerUserId` where not deleted, in both sets.
- Test: Kick first, Twitch later gives one channel; unlink stops the chat and keeps the points; join of two full channels.

### Beside the others

**S12. Accounts as one type (WP-DOC-241). 6 runs.** Section 7. Can start after S2. The runs that touch chat and moderation wait for S6 to avoid double work. Way back: plain code, no data.

### Release D, at least one release after C

**S13. Drop (WP-COR-43). 2 runs, migration.**
- Purge the leftover linked rows with `ChannelPurgeTables`. Its purge record would block a reconnect (`WasPurgedAsync`), so this purge writes none.
- Drop the columns of 4.6 from Channel, and YouTubeLiveChatBan.PrimaryBroadcasterId. Make the origin columns required where a platform is always known. Remove the undo.
- Way back: only the backup. So release C must first have run well on the live bot.

**Total: about 39 runs.** A: 16. B: 6. C: 9. S12: 6. D: 2.

## 9. The move on the live bot

Known: 54 Twitch channels (11 onboarded), 1 Kick channel linked to a Twitch one. No YouTube or X.

**Count first, read only:**
1. Channels per platform; owners with more than one channel that is not deleted (expect 1).
2. Owners with two channels on the same platform (expect 0). If not 0, stop: S1's unique key fails there.
3. Rows per table under the linked Kick id, also deleted ones, for all tables of section 4.
4. Clashes per rule: same command name, same event type, same quote number, same person with two wallets.
5. Points: number of wallets and the sum, on both ids.
6. Journal rows on both ids, how many are sealed, and the last position.
7. Open lockdowns, unfinished redemptions, waiting scheduled runs on the linked id (best: 0).
8. Sealed values on the linked id, by table. Count them, never print them.
9. Is the streamer live now? Do it while they are offline.

**Before:** run the move once on a restored copy of the backup. Show Stoney the counts and the list of losing rows. Then take a fresh backup and check that it restores.

**After:**
- No row points to the linked id, except losing rows, the kept lists and `FormerChannelId`.
- Per table: main after = main before + moved. The points: the sum is the same as before.
- The 53 other channels: the same counts as before, except what live traffic added.
- The Kick token opens, the event subscription stands, one real Kick message arrives with platform kick.
- The dashboard shows one line for this streamer, and an old link with the Kick id opens it.

**Way back:** within release B and C: run the undo, then switch to the older color. The older version still finds the linked Channel row, because it is not removed before release D. New Kick rows from after the move are recognized by their platform and go back too. If the undo fails its own counts: restore the backup.
A plain switch back without the undo is not enough: the older version would not see the Kick rules about people.

## 10. What disappears, and the guards

**Gone by name:** ConfigOwner, ConfigBroadcasterId, PipelineConfigChannel, LinkedChannelRun, MainChannel, MainChannelLookup, MainChannelNames, MainChannelIdentity, MainChannelBlockedTrackService, MainChannelMusicConfigService, MainChannelMusicHistoryReader, MainChannelMusicService, MainChannelSongRequestIntakeService, MainChannelSongRequestQueueEditor, MainChannelObsTransport, MainChannelVtsTransport, MainChannelTtsConfigService, MainChannelTtsDispatchService, StreamerSettingsAttribute, StreamerDashboards, SelectedChannelEndpoints, LinkedChannelWalletCheckService, PlatformChannelProvisioner, OwnedChannels.MainFirst, OtherChannelsOfOwnerAsync, FollowOwnerAsync, `Channel.Provider`, `Channel.ExternalChannelId`.

**Guards:**
1. The database: unique OwnerUserId, unique (ChannelId, Provider), unique (Provider, ExternalChannelId). A test adds a second channel for one owner and expects a refusal.
2. A test that allows `Channels.Add` in one class only.
3. A test that refuses the names above, and any query on Channels by OwnerUserId outside Identity.
4. A test that each table with a channel has a join rule and an origin decision ("has", "needs none, because").
5. A test that a platform event has an origin.
6. The compiler for accounts, plus a test that refuses a new `string` user id parameter outside the allowed list. The list may only shrink.

## 11. The work of the last days

**Useful, keep:**
- `LinkedChannelsDatabase` and the 38 other test files that use it. They say what a Kick or YouTube chat must do. In S8 the helper changes once (one channel, two connections); the expectations stay the same. That is the best proof we have.
- `SelectedChannelEndpoints`: its reasons are the list of pages that need a platform choice. S10 uses it, then it goes.
- Fixes that were wrong for one platform too: the wallet, ban, lockdown and queue repairs.
- `AddPlatformToPersonRows`, `AddPlatformToHistoryAndScheduledRuns`, and `KeptRulings`.
- From w8-235: the shoutout id fault and its server guard, and "one vote per person" in polls.

**Thrown away in S10:** the 14 wrappers, the lookups in 149 files, `[StreamerSettings]` on 56 files, `StreamerViewerData`.

**Stop now:** the open rest of WP-DOC-235 (polls and song words over all linked rows). With one channel it needs no code of that kind. Keep from it only the name matches that must go by person.

## 12. What Stoney must decide

1. **May the one linked Kick channel move into its Twitch channel?** Its history and points come along, points add up, and on a clash the Twitch setting wins. *Advice: yes, after a trial on a copy and with a fresh backup.*
2. **What may a Kick or YouTube moderator do on the shared settings (commands, timers, music)?** *Advice: nothing until the streamer gives them a role in the dashboard. In their own chat they can moderate at once. Twitch moderators keep what they have today.* A wrong choice gives strangers from one platform power over all of them.
3. **What happens to the records when a streamer unlinks a platform?** *Advice: keep them, with a separate button "also delete the history of this platform".* Points always stay.

**Decided here, with the reason:**
- Origin is a platform name and no connection id: it survives an unlink, and 20 or so tables already have it.
- One connection per platform: the spec already allows one account per platform per person.
- The journal is moved and not left behind: else every reader needs two ids forever.
- `FormerChannelId` stays for good: one column is cheaper than broken links, keys and OBS sources.
- A line without origin goes to all chats: D1 says so.

## 13. The cheaper way, compared

**Cheaper:** keep the second Channel rows. Every entrance resolves the streamer's channel once, so no service sees a linked id.
- It needs S1 to S8: origin, rights, sends and memory are needed in both ways. That is 19 runs.
- It also needs the join of people and bans, or older Kick bans vanish from sight: about 2 runs. Together about 21.
- The lookups can stay, because they do nothing. But then nobody can see which of the 229 still matter.
- What stays wrong: a second row that jobs, admin pages, counts and plans can pick up again. No database guard is possible. Joining two real channels and unlinking stay unsolved, and D1 is still not true.

**Still cheaper:** go on page by page. No total can be named, because each new feature starts wrong again. Not advised.

**Full plan:** 33 runs without the account type, 39 with it. The account type has the same cost in both ways.

**Advice: the full plan.** The expensive part is the same. The extra 12 runs buy the guard, the join, the unlink and the removal of 14 wrappers. The data move is one Kick channel now, and it grows with every streamer who connects Kick.
Release B is also a safe place to pause: after it the bot behaves as one channel, with only old code left to clean.
