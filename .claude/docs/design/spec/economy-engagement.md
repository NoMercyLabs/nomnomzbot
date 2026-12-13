# Economy and engagement

Channel points economy, rewards, giveaways, engagement, games, quotes and pronouns.

## economy

Implementable spec for the **economy** subsystem: per-channel currency, viewer balances, append-only
ledger, earning rules, store/catalog redemptions, savings jars, mini-games/gambling, and economy
leaderboards. Code from this directly.

Source of truth: locked schema `2026-06-16-database-schema.md` Domain **K** (Economy), plus the K-owned
slices of Domain **L** (LeaderboardConfigs/OptOuts/Snapshots), Domain **O** (EventJournal, ConsentRecords),
and Domain **Q** (TenantSequences). Library choices: `2026-06-16-stack-and-dependencies.md`. This spec
conforms to the resolved cross-cutting decisions in `2026-06-16-decisions-resolved.md`.

### Binding conventions (every signature below obeys these)

- Namespace root `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait`).
- Fallible operations return `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`). Never null,
  never throw for expected failure. Error codes reuse `BaseController.ResultResponse`'s known set
  (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, `ALREADY_EXISTS`, `RATE_LIMITED`, `FEATURE_DISABLED`, …)
  plus the economy-specific codes named in §3.
- **Tenant key `BroadcasterId` is `Guid`** (locked schema §1.1 — `ITenantScoped.BroadcasterId` is widened
  `string`→`Guid` as part of this rebuild). All economy entities are `Guid`-tenanted. Subject/account/user
  ids are `Guid`. Amounts are `long` (schema `bigint`). Twitch ids are indexed `string` attribute columns,
  never keys.
- Surrogate PKs are `Guid` via `Guid.CreateVersion7()`; **append-only journals/logs use `long` identity**
  (`CurrencyLedgerEntries.Id`, `JarContributions.Id`, `GamePlays.Id`, `CatalogPurchases.Id`,
  `LeaderboardSnapshots.Id`).
- Repository + `IUnitOfWork`; no raw `DbContext` in controllers. Per-tenant monotonic positions
  (`CurrencyLedgerEntries.TenantPosition`) are app-assigned via `TenantSequences` (Q.3) under a per-tenant
  row lock **in the same transaction** as the ledger insert — never DB auto-increment.
- `[VC:JSON]` columns (`EarningRules.BonusConfigJson`, `GameConfigs.ConfigJson`, `GamePlays.ResultJson`)
  serialize with **Newtonsoft.Json** via an EF `ValueConverter`+`ValueComparer`. `[VC:enum]` columns store
  the short string token (e.g. `EntryType`), not the int.
- Responses are `StatusResponseDto<T>` (`NomNomzBot.Api.Models`) or `PaginatedResponse<T>`; list endpoints
  page via `PageRequestDto` → `PaginationParams` and return `PagedList<T>` from services.
- Controllers: `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/...")]`, `[Authorize]`, inherit
  `BaseController`, return through `ResultResponse` / `GetPaginatedResponse`.
- DI via typed interfaces (NO MediatR, no Roslyn). Soft-delete via `SoftDeletableEntity` + global filter;
  append-only entities carry `CreatedAt` only.

### 1. Entities

Defined and **owned** by this subsystem (locked schema — referenced, not redefined here). All implement
`ITenantScoped` (`BroadcasterId : Guid`) and the EF global tenant + soft-delete filters except where the
schema marks `[APPEND-ONLY]` (no `DeletedAt`/`UpdatedAt`) or `[CROSS-TENANT]` (membership-predicate RLS).

**Accounts are keyed per channel, one per human.** A channel is one tenant spanning every platform connection (PRODUCT-ALIGNMENT D1) and a viewer is one `User` across platforms, so `CurrencyAccount` is *intended* to be `Unique(BroadcasterId, ViewerUserId)` — **one balance per human per channel**, regardless of which platform they earned or spent on. The denormalized `ViewerExternalUserId` + `ViewerProvider` pair records the platform identity the row was last touched from (PII-hash, for erasure/audit), never a second account key.

> **As built (verified 2026-09-30) — two gaps against the paragraph above.**
>
> 1. **The uniqueness is not enforced by the database.** `CurrencyAccountConfiguration` declares `HasIndex(e => new { e.BroadcasterId, e.ViewerUserId })` — a plain **non-unique** index; its own comment says the rule is "enforced in `ICurrencyAccountService`'s lazy create". Two concurrent first-touches of the same viewer can therefore insert two wallets. Adding the unique index (with a duplicate-merge migration in **both** migration assemblies) is tracked as **S-WALLET-UNIQUE**.
> 2. **The platform-identity pair is not built.** The entity has a single `ViewerTwitchUserId:string(50)` column (on `CurrencyAccount` and on `CurrencyLedgerEntry`) and **no `ViewerProvider`**. The service creates accounts with `ViewerTwitchUserId = string.Empty` ("a non-load-bearing PII-display cache … enriched by the engagement callers"). Replacing it with `ViewerExternalUserId` + `ViewerProvider` is **pending S023-remaining**; every `ViewerExternalUserId` / `ViewerProvider` field in the table below is the target shape, not today's columns.
>
> Both `CurrencyAccount` and `CurrencyLedgerEntry` also differ from the table in that the enum-token columns (`EntryType`, `SourceType`) are CLR enums (`CurrencyEntryType`, `CurrencyLedgerSourceType`), and `CurrencyAccount` carries one extra column, `LastAppliedStreamPosition:long` (§3.2).

| Entity | Schema | Kind | Key fields (abridged — schema is authoritative) |
|---|---|---|---|
| `CurrencyConfig` | K.1 | soft-delete, `Unique(BroadcasterId)` | `Id:Guid`, `BroadcasterId:Guid`, `CurrencyName:string(50)`, `CurrencyNamePlural:string?`, `IconUrl:string?`, `IsEnabled:bool`, `StartingBalance:long`, `MaxBalance:long?`, `DecimalPlaces:int` |
| `EarningRule` | K.1a | soft-delete, `Unique(BroadcasterId,Source)` | `Id:Guid`, `BroadcasterId:Guid`, `Source:string(30)[VC:enum]`, `IsEnabled:bool`, `Rate:long`, `UnitWindowSeconds:int?`, `PerWindowCap:long?`, `PerStreamCap:long?`, `MinRoleLevel:int?`, `ConfigSchemaVersion:int`, `BonusConfigJson:string?[VC:JSON]` |
| `CurrencyAccount` | K.2 | soft-delete, `Unique(BroadcasterId,ViewerUserId)` | `Id:Guid`, `BroadcasterId:Guid`, `ViewerUserId:Guid`, `ViewerExternalUserId:string(50)[PII-hash]`, `ViewerProvider:string(20)[VC:enum]`, `Balance:long`, `LifetimeEarned:long`, `LifetimeSpent:long`, `IsFrozen:bool`, `LastActivityAt:DateTime?` |
| `CurrencyLedgerEntry` | K.3 | **APPEND-ONLY**, `Unique(BroadcasterId,TenantPosition)` | `Id:long`, `BroadcasterId:Guid`, `TenantPosition:long`, `AccountId:Guid`, `ViewerUserId:Guid`, `ViewerExternalUserId:string[PII-hash]`, `ViewerProvider:string(20)[VC:enum]`, `Amount:long` (signed), `BalanceAfter:long`, `EntryType:string(30)[VC:enum]`, `SourceType:string?[VC:enum]`, `SourceId:Guid?`, `RelatedEntryId:long?`, `EventId:Guid?`(FK→EventJournal.EventId), `Reason:string?[PII-scrub]`, `ActorUserId:Guid?` |
| `SavingsJar` | K.4 | soft-delete, **CROSS-TENANT** | `Id:Guid`, `OwnerBroadcasterId:Guid`, `Name:string(100)`, `Description:string?`, `GoalAmount:long?`, `Balance:long`, `IconUrl:string?`, `IsOpen:bool`, `MaxWithdrawalPerChannel:long?` |
| `SavingsJarMembership` | K.5 | soft-delete, `Unique(JarId,MemberBroadcasterId)` | `Id:Guid`, `JarId:Guid`, `MemberBroadcasterId:Guid`, `Role:string(20)[VC:enum]`(owner/partner/viewer), `Status:string(20)[VC:enum]`(pending/accepted/revoked), `ContributionCapPerStream:long?`, `WithdrawalCap:long?`, `InvitedByBroadcasterId:Guid?`, `AcceptedAt:DateTime?` |
| `JarContribution` | K.6 | **APPEND-ONLY** | `Id:long`, `JarId:Guid`, `SourceBroadcasterId:Guid`, `ContributorAccountId:Guid?`, `ContributorUserId:Guid?`, `Amount:long` (signed), `MovementType:string(20)[VC:enum]`(contribute/withdraw), `LedgerEntryId:long?`, `ActorUserId:Guid?` |
| `GameConfig` | K.7 | soft-delete, `Unique(BroadcasterId,GameType)` | `Id:Guid`, `BroadcasterId:Guid`, `GameType:string(30)`, `Category:string(20)`(minigame/gambling), `IsEnabled:bool`, `Requires18Plus:bool`, `MinBet:long?`, `MaxBet:long?`, `HouseEdgePercent:decimal(5,2)?`, `WinChancePercent:decimal(5,2)?`, `PayoutMultiplier:decimal(8,2)?`, `CooldownSeconds:int`, `MaxPlaysPerStream:int?`, `ConfigJson:string?[VC:JSON]`, `Permission:string(20)[VC:enum]` |
| `ViewerAgeConsent` | K.8 | soft-delete, `Unique(BroadcasterId,ViewerUserId)` | `Id:Guid`, `BroadcasterId:Guid`, `ViewerUserId:Guid`, `ViewerExternalUserId:string[PII-hash]`, `ViewerProvider:string(20)[VC:enum]`, `ConsentRecordId:Guid`(FK→ConsentRecords O.5), `Granted:bool`, `ConfirmedAt:DateTime`, `RevokedAt:DateTime?`, `ConfirmationMethod:string(30)` — thin 1:1 cache over `ConsentRecords` (`ConsentType=age_18_gambling`) |
| `GamePlay` | K.9 | **APPEND-ONLY** | `Id:long`, `BroadcasterId:Guid`, `GameConfigId:Guid`, `GameSessionId:Guid?` (null for instant plays; set by live-games session settlement), `PlayerAccountId:Guid`, `PlayerUserId:Guid`, `BetAmount:long`, `Outcome:string(20)[VC:enum]`(win/lose/push/jackpot), `PayoutAmount:long`, `NetResult:long`, `ResultJson:string?[VC:JSON]`, `BetLedgerEntryId:long?`, `PayoutLedgerEntryId:long?` |
| `CatalogItem` | K.10 | soft-delete, `Unique(BroadcasterId,NameNormalized)` | `Id:Guid`, `BroadcasterId:Guid`, `Name:string(100)`, `NameNormalized:string(100)`, `Description:string?`, `SinkType:string(30)`, `Cost:long`, `IconUrl:string?`, `IsEnabled:bool`, `Permission:string(20)[VC:enum]`, `PipelineId:Guid?`, `CooldownSeconds:int`, `CooldownPerUser:bool`, `StockLimit:int?`, `StockRemaining:int?`, `MaxPerViewerPerStream:int?`, `SortOrder:int` |
| `CatalogPurchase` | K.11 | **APPEND-ONLY** | `Id:long`, `BroadcasterId:Guid`, `CatalogItemId:Guid`, `BuyerAccountId:Guid`, `BuyerUserId:Guid`, `CostPaid:long`, `ItemNameSnapshot:string(100)`, `Status:string(20)[VC:enum]`(completed/pending/refunded/failed), `LedgerEntryId:long?`, `InputArgs:string?[PII-scrub]` |
| `LeaderboardConfig` | L.1 | soft-delete | `Id:Guid`, `BroadcasterId:Guid?`, `JarId:Guid?`, `Metric:string(30)`, `Scope:string(20)`(channel/jar), `Period:string(20)`, `IsPublic:bool`, `TopN:int` |
| `LeaderboardOptOut` | L.2 | `Unique(BroadcasterId,ViewerUserId)` | `Id:Guid`, `BroadcasterId:Guid`, `ViewerUserId:Guid`, `ViewerExternalUserId:string[PII-hash]`, `ViewerProvider:string(20)[VC:enum]`, `OptedOutAt:DateTime` |
| `LeaderboardSnapshot` | L.3 | **APPEND-ONLY** | `Id:long`, `LeaderboardConfigId:Guid`, `BroadcasterId:Guid?`, `PeriodKey:string(20)`, `Rank:int`, `SubjectAccountId:Guid?`, `SubjectUserId:Guid?`, `SubjectTwitchUserId:string[PII-hash]`, `DisplayNameSnapshot:string(255)[PII-scrub]`, `Value:long`, `CapturedAt:DateTime` |

Referenced (NOT owned — read/consumed by economy): `EventJournal` (O.1) is the ledger's `EventId` FK and the
projection source; `ConsentRecords` (O.5, owned by GDPR/compliance) is the authoritative store for the
optional 18+ self-confirmation that `ViewerAgeConsent` caches; `TenantSequences` (Q.3) supplies `currency_ledger_position`;
`ChannelCommunityStandings` (B.2) supplies the `LevelValue` for `MinRoleLevel`/`Permission` gates;
`ActionDefinitions` (B.3) supplies the economy `ActionKey` floors. Song-request paid priority is recorded
via `SongRequestItems.CatalogPurchaseId` (L.5, owned by the engagement/music subsystem — economy only
produces the `CatalogPurchase`).

### 2. Domain events

Every event is a **`sealed class` deriving `DomainEventBase`** (`NomNomzBot.Domain.Platform`), with the payload as
`required … { get; init; }` properties. The base supplies `Guid EventId` (UUIDv7), `DateTimeOffset OccurredAt` and
`Guid BroadcasterId` (`Guid.Empty` is the platform-level sentinel) — economy events never re-declare them. Published via
`IEventBus.PublishAsync` / `PublishFireAndForget`. The `EventType` column below is the schema's `economy.*` namespace
(also quoted in each class's XML doc); **the journaled `EventJournal.EventType` discriminator is the CLR class name**
(`typeof(TEvent).Name`, e.g. `CurrencyCreditedEvent` — see `DomainEventTypeRegistry`, and `CurrencyBalanceProjection`'s
`SubscribedEventTypes`). File: `NomNomzBot.Domain/Economy/Events/EconomyEvents.cs`; the live-games events
(`LiveGameStartedEvent`, `LiveGameResolvedEvent`, `LiveGameCancelledEvent`) sit beside it in `LiveGameEvents.cs`.

| Event class | EventType | Payload (in addition to base) | Emitted when |
|---|---|---|---|
| `CurrencyCreditedEvent` | `economy.balance.credited` | `Guid AccountId, Guid ViewerUserId, long Amount, long BalanceAfter, string EntryType, string? SourceType, Guid? SourceId, long LedgerEntryId` | A positive ledger entry is committed (earn/jar payout/admin credit) |
| `CurrencyDebitedEvent` | `economy.balance.debited` | `Guid AccountId, Guid ViewerUserId, long Amount, long BalanceAfter, string EntryType, string? SourceType, Guid? SourceId, long LedgerEntryId` | A negative ledger entry is committed (spend/jar contribute/admin debit) |
| `CurrencyEarnedEvent` | `economy.currency.earned` | `Guid AccountId, Guid ViewerUserId, string Source, long Amount, bool Capped` | An earning rule accrues currency; `Capped=true` if a window/stream cap clamped it |
| `LedgerEntryRecordedEvent` | `economy.ledger.recorded` | `long LedgerEntryId, long TenantPosition, Guid AccountId, long Amount, string EntryType` | Any ledger entry committed (audit/projection cursor) |
| `CatalogItemPurchasedEvent` | `economy.catalog.purchased` | `long PurchaseId, Guid CatalogItemId, Guid BuyerUserId, Guid BuyerAccountId, long CostPaid, string SinkType, Guid? PipelineId, string Status` | A catalog purchase completes (after debit) |
| `CatalogPurchaseRefundedEvent` | `economy.catalog.refunded` | `long PurchaseId, Guid CatalogItemId, Guid BuyerUserId, long AmountRefunded, long ReversalLedgerEntryId` | A purchase is refunded (reversing ledger entry) |
| `GamePlayedEvent` | `economy.game.played` | `long GamePlayId, Guid GameConfigId, string GameType, Guid PlayerUserId, long BetAmount, string Outcome, long PayoutAmount, long NetResult` | A mini-game/gamble resolves |
| `JarContributedEvent` | `economy.jar.contributed` | `Guid JarId, Guid SourceBroadcasterId, Guid? ContributorUserId, long Amount, long JarBalanceAfter, long ContributionId` | A jar contribution is committed |
| `JarWithdrawnEvent` | `economy.jar.withdrawn` | `Guid JarId, Guid SourceBroadcasterId, Guid ActorUserId, long Amount, long JarBalanceAfter, long ContributionId` | A jar withdrawal is committed |
| `JarGoalReachedEvent` | `economy.jar.goal_reached` | `Guid JarId, long GoalAmount, long Balance` | A contribution brings `Balance >= GoalAmount` (once per crossing) |
| `SavingsJarInviteSentEvent` | `economy.jar.invite_sent` | `Guid JarId, Guid OwnerBroadcasterId, Guid InvitedBroadcasterId, string Role` | A membership invite is created (status `pending`) |
| `SavingsJarMembershipChangedEvent` | `economy.jar.membership_changed` | `Guid JarId, Guid MemberBroadcasterId, string Status` | Membership accepted/revoked |
| `AgeConsentGrantedEvent` | `economy.consent.age18_granted` | `Guid ViewerUserId, Guid ConsentRecordId, string ConfirmationMethod` | A viewer passes the 18+ gambling gate |
| `AgeConsentRevokedEvent` | `economy.consent.age18_revoked` | `Guid ViewerUserId, Guid ConsentRecordId` | A viewer revokes 18+ consent |

The economy never invents the `EventJournal` row — it sets `CurrencyLedgerEntry.EventId`
to the triggering journal entry where one exists (EventSub-sourced earns), else null (admin/game/spend).

### 3. Service interfaces

Interfaces live under `NomNomzBot.Application/Economy/Services/`; implementations under
`NomNomzBot.Infrastructure/Economy/` (module-first layout — there is no `Services/Economy/` folder). Every method takes `Guid broadcasterId` and a trailing
`CancellationToken ct = default`. Behavior note = the state change + events + side effects.

Economy-specific error codes (added to the `ResultResponse` map): `INSUFFICIENT_FUNDS`, `ACCOUNT_FROZEN`,
`CURRENCY_DISABLED`, `MAX_BALANCE_EXCEEDED`, `OUT_OF_STOCK`, `ON_COOLDOWN`, `AGE_CONSENT_REQUIRED`,
`GAMBLING_DISABLED`, `BET_OUT_OF_RANGE`, `JAR_NOT_OPEN`, `JAR_CAP_EXCEEDED`, `JAR_MEMBERSHIP_REQUIRED`,
`LEADERBOARD_OPTED_OUT`.

#### 3.1 `ICurrencyConfigService` — currency definition + earning rules

Built: `ICurrencyConfigService` (get/upsert config, list/upsert/soft-delete earning rules; earning rules are opt-in, `IsEnabled` defaults false). The interface in `server/src` is the contract (`Infrastructure/Economy/CurrencyConfigService.cs`).

#### 3.2 `ICurrencyAccountService` — wallets, balance, and the ledger (the core mutation surface)

> **As built — who writes what on `CurrencyAccount` (the Balance / projection split).** Two writers share the wallet row, and each owns a disjoint set of columns:
>
> | Writer | Columns | How |
> |---|---|---|
> | `CurrencyAccountService.AppendAsync` (synchronous, inside the caller's `IUnitOfWork` transaction) | `Balance`, `LastActivityAt` | One atomic compare-and-set `ExecuteUpdateAsync` whose `WHERE` carries the guard (`Balance + amount >= 0` for a debit, `Balance + amount <= MaxBalance` for a credit) and whose `SET` is `Balance = Balance + amount`. Zero rows updated → the service re-reads and returns `INSUFFICIENT_FUNDS`, `MAX_BALANCE_EXCEEDED` or `CONCURRENCY_CONFLICT`. Then it allocates `TenantPosition` and appends the `CurrencyLedgerEntry`. |
> | `CurrencyBalanceProjection` (`IProjection`, name `currency-balance`, driven off the event journal) | `Balance`, `LifetimeEarned`, `LifetimeSpent`, `LastActivityAt`, `LastAppliedStreamPosition` | Folds `CurrencyCreditedEvent` / `CurrencyDebitedEvent`. `Balance` is set to the event's `BalanceAfter` (the projection trusts it, it does not sum deltas); the lifetime totals are per-event deltas added by `ExecuteUpdateAsync` column-plus-delta. |
>
> **`LifetimeEarned` / `LifetimeSpent` are owned by the projection alone** (S004j found `AppendAsync` also incrementing them, which double-counted every entry once the projection caught up). The one exception is the wallet's creation row, which is opened with `LifetimeEarned = StartingBalance`.
>
> **`LastAppliedStreamPosition:long` makes the fold idempotent.** It is the tenant-stream position of the last ledger event folded into this wallet. Every fold is gated on `LastAppliedStreamPosition < event.StreamPosition`: an event at or below the mark (an operator's windowed replay, a driver retry) matches no row and changes nothing, so a replay cannot count the same delta twice. `ResetAsync` zeroes `Balance`, both lifetime totals **and** the mark, so a rebuild folds the whole history.
>
> **`GetBalanceAsync` reads the `Balance` column only.** The "fold the ledger when the projection is stale" branch in the comment below is not built: because `AppendAsync` updates `Balance` synchronously, the column is never behind the ledger inside a committed transaction. It returns `0` when the viewer has no wallet (no lazy create). `PostLedgerEntryAsync` publishes the `Currency(Credited|Debited)Event` + `LedgerEntryRecordedEvent` (§2).

Built: `ICurrencyAccountService` (`CurrencyAccountService.cs`): get-or-create wallet (seed entry `admin_adjust`/`account_open`), balance, list, `PostLedgerEntryAsync` (the one atomic mutation primitive: frozen/disabled/MaxBalance/INSUFFICIENT_FUNDS guards, `TenantPosition` from `TenantSequences('currency_ledger_position')`, one ledger row, events), `TransferAsync` (linked debit+credit via `RelatedEntryId`), `AdminAdjustAsync`, `SetFrozenAsync`, `GetLedgerAsync`. The sign of `Amount` decides credit vs debit. Other specs add entry types on the same primitive: giveaways (`spend_giveaway`, `earn_giveaway`), media-share (`spend_media`, `refund_media`).

#### 3.3 `ICurrencyEarningService` — applies earning rules to engagement/Twitch events

Built: `ICurrencyEarningService` (`ApplyEarningAsync`, `ApplyWatchTimeBatchAsync`). Rule: amount = Rate * units, clamped by PerWindowCap and PerStreamCap, bonus multipliers from `BonusConfigJson`, idempotent per (source, EventId), posts `earn_<source>` ledger entries. 5 files in `server/src` reference it.

#### 3.4 `ICatalogService` — store catalog + redemptions (the spend surface)

Built: `ICatalogService` (`CatalogService.cs`): item CRUD (name normalized and unique per channel, soft delete keeps `ItemNameSnapshot` on past purchases), `PurchaseAsync`, `RefundPurchaseAsync`, `ListPurchasesAsync`. Purchase runs in one tx: permission floor, cooldown (per user when set), per-viewer-per-stream cap, stock, debit `spend_catalog`, `CatalogPurchase` row, optional fire-and-forget pipeline, idempotent per `IdempotencyKey`. Refund posts `refund_catalog` (`RelatedEntryId` = original), restores stock, and appends a new `refunded` purchase row (the original stays immutable).

#### 3.5 `IGameService` — mini-games + gambling (optional 18+ toggle)

> **The "gambling" here is FUN-MONEY only — it is NOT regulated gambling, and there is NO mandatory
> 18+ requirement.** The bet currency is per-channel loyalty/channel currency that **cannot be
> purchased** and **cannot be cashed out**; payouts are non-monetary in-stream "chaos perks" (more
> fun-money, a shoutout, a sound, a role-perk). No real money changes hands → it falls outside
> legally regulated gambling → no KYC, no compliance age-verification, no mandatory gate.
> The `Requires18Plus` flag is therefore an **OPTIONAL, off-by-default, per-game streamer toggle**,
> provided for streamers who *want* one (community vibe, advertiser-friendliness, or personal
> preference) — **not** a legal/compliance requirement. When a streamer leaves it off (the default),
> `PlayAsync` runs the game for anyone with **no** age check and **no** prompt. The 18+ inference +
> consent path (§3.6) engages **only** when a streamer flips `Requires18Plus=true` on that game.

Built: `IGameService` (`GameService.cs`). `PlayAsync` runs in one tx: config enabled (else `GAMBLING_DISABLED`), the 18+ gate only when `Requires18Plus=true` (via `IAgeConsentService.HasGrantedAsync`, else `AGE_CONSENT_REQUIRED`), bet range, cooldown, `MaxPlaysPerStream`, debit `spend_game`, CSPRNG roll (HouseEdge/WinChance/PayoutMultiplier), payout `earn_game`, a `GamePlay` row linking both ledger entries. Gambling games default `IsEnabled=false`. Live games use `StakeLiveGameEntryAsync` (debit `spend_game`, `SourceType=live_game`), `SettleLiveGameAsync` (atomic credits plus one `GamePlay` per line) and `RefundLiveGameAsync` (`refund_game`, idempotent per session); the contracts are in `Application/DTOs/Economy/LiveGameEconomyContracts.cs`.

#### 3.6 `IAgeConsentService` — lightweight 18+ toggle (auto-pass + one-tap self-confirm)

This is the **opt-in** path: it runs only when a streamer turned `Requires18Plus=true` on a game (off by
default — §3.5). It is a lightweight **"remember this viewer is 18+ in this channel"** mechanism — an
account-age auto-pass plus a one-tap self-confirm — **not** a GDPR special-category consent ritual.
Age / 18+ status is **regular personal data**, not Art. 9 special-category data (that heavyweight
treatment is reserved for pronouns, handled separately). The `LawfulBasis` / provenance snapshot columns
are kept because they stay useful and honest (they make each auto-pass auditable), but no
"special-category / extra-care / explicit-consent-gated" treatment applies to the age gate.

When the gate is on, it passes an adult through **without** any prompt when their adulthood is provable
from immutable Twitch facts, and keeps every inference visibly distinct from a self-confirmation in the
data model and audit trail (never forged into a `ConsentRecords(age_18_gambling, granted, consent)`
row). The three allowed methods, in precedence order:

```
allowed18Plus =
       HasActiveConsent(age_18_gambling)                       // affirmative consent (LawfulBasis=consent)
    OR account_age ≥ Age18AccountYears                         // inferred_account_age   (MONOTONIC, no TTL)
    OR twitch_type ∈ {staff, admin, global_mod}               // inferred_twitch_personnel (revocable, re-checked)
// else → AGE_CONSENT_REQUIRED (prompt for explicit consent)
```

- **Account-age inference (PRIMARY).** Twitch's ToS sets a hard minimum signup age of **13** (no
  exception), so an account `Age18AccountYears` ≥ the **5-year mathematical floor** (13 + 5) **provably**
  belongs to an adult. The threshold is the configurable constant **`Age18AccountYears`, default `7`** — a
  2-year hedge over the 5y floor against self-attested signup age. Basis: account creation date =
  Helix `Get Users` `created_at` → `Users.CreatedAt` (already surfaced as `{{user.accountage}}`). This
  inference is **MONOTONIC**: `created_at` is immutable, so once `account_age ≥ threshold` it is
  permanently satisfied — there is **no re-verification TTL** (unlike the revocable personnel method).
  Config home: code default `Age18AccountYears = 7`, overridable via `AppSetting` (P.11,
  `Category="economy"`, `Key="age18_account_years"`, `ValueType=int`) — global row (null `BroadcasterId`)
  with optional per-tenant override; never below the 5y floor.
- **Twitch personnel (SECONDARY).** `type ∈ {staff, admin, global_mod}` (Helix `Get Users` `type`) are
  provably 18+ but rare. Status is **revocable**, so unlike account-age it carries a `StatusVerifiedAt`
  re-check timestamp and the snapshotted `InferredFromStatus`; the gate re-reads live `type` and refreshes
  the snapshot rather than trusting a stale value.
- **Affiliate, Partner, and plain broadcaster are EXCLUDED** as adulthood signals — Twitch permits 13–17
  minors to hold and monetize those statuses (with guardian involvement), so none of them implies 18+.
  `Users.BroadcasterType` (`""`\|`affiliate`\|`partner`) is therefore never an inference basis.
- **Fail-closed.** Missing/unknown `created_at` or `type`, or any uncertainty, → no auto-pass; the gate
  returns "not granted" and the caller surfaces `AGE_CONSENT_REQUIRED` (prompt). An inference never
  manufactures certainty it does not have.
- **Lightweight, not KYC.** The 13-floor is itself self-attested at signup, and this gate guards
  fun-money (no purchase in, no cash-out) — so it is a deliberately *lightweight* check, never real-money
  KYC age verification. Inferences stay materialized in the **K.8 cache only** (`ConfirmationMethod` ∈
  {`inferred_account_age`, `inferred_twitch_personnel`}, `LawfulBasis=legitimate_interest`), never written
  to the `ConsentRecords` ledger — so the consent ledger keeps meaning strictly "the human affirmatively
  self-confirmed".

Built: `IAgeConsentService` (`AgeConsentService.cs`): `HasGrantedAsync` (the three methods above, read-only against `ConsentRecords`, idempotent K.8 inference row), `GrantAsync` (writes the authoritative `ConsentRecords` row, `ConsentType=age_18_gambling`, `LawfulBasis=consent`, plus the `ViewerAgeConsent` cache in one tx; publishes `AgeConsentGrantedEvent`) and `RevokeAsync` (status `withdrawn`, cache `RevokedAt`; publishes `AgeConsentRevokedEvent`).

#### 3.7 `ISavingsJarService` — pooled cross-channel accounts (federation-trust gated)

All jar mutations enforce the **membership predicate** (`JarId ∈ accepted SavingsJarMemberships for the
acting tenant`) — the cross-tenant RLS guard (schema §4) — before any balance change. A partner can never
withdraw beyond its `WithdrawalCap` / `MaxWithdrawalPerChannel`.

Built: `ISavingsJarService` (`SavingsJarService.cs`): create jar (plus owner membership), get/list, invite (pending) / accept / revoke membership (mutual-consent federation), `ContributeAsync` (membership, `IsOpen`, `ContributionCapPerStream`, debit `jar_contribute`, audited `JarContribution`, goal-reached event) and `WithdrawAsync` (caps, credit `jar_withdraw`), `GetJarHistoryAsync`.

#### 3.8 `IEconomyLeaderboardService` — rankings (channel + jar), opt-out respected

Built: `IEconomyLeaderboardService` (config list/upsert/delete, live ranking that skips `LeaderboardOptOut` viewers, period snapshot capture, opt-out and opt-in). The interface in `server/src` is the contract (7 files reference it).

### 4. DTOs / contracts

New file `NomNomzBot.Application/DTOs/Economy/EconomyDtos.cs` (responses) and
`NomNomzBot.Application/DTOs/Economy/EconomyRequests.cs` (requests). Records, `Nullable` enabled.

#### Responses

All response DTOs and request/command records are built as C# records in `server/src/NomNomzBot.Application/DTOs/Economy/` (`EconomyDtos.cs`, `EconomyRequests.cs`, `LiveGameEconomyContracts.cs`); those files are the contract. A ledger command's `Amount` sign decides credit vs debit, and `EntryType` must be a registered ledger token.

### 5. Controller endpoints

New controllers under `NomNomzBot.Api/Controllers/V1/`, all `[ApiVersion("1.0")]`, inherit `BaseController`,
`[Authorize]`, route through `ResultResponse`/`GetPaginatedResponse`. Tenant `{channelId}` is resolved to
`Guid broadcasterId` by tenant middleware + `IChannelAccessService` (caller must control the channel).

**Role gate** (schema B.3 `ActionDefinitions`: per-action `AuthPlane` ∈ {`Community`,`Management`} + seeded
`FloorLevel`). The keys below are seeded global `ActionDefinitions`; a broadcaster may raise a floor via
`ChannelActionOverride` but never below the seeded `FloorLevel`. The gate runs in two stages:
- **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's).
- **Gate-2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the
  per-route floor named in the Action-key column before the service call (403 FORBIDDEN when below). The
  effective caller level is `MAX(community standing, management role, active !permit grant)` over the unified
  ladder spanning the community and management planes.
- **Plane-C** (platform IAM, `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, ...)`, where
  the `[Authorize(Policy="<key>")]` policy name IS the permission key verbatim) governs cross-tenant/privileged
  platform ops — none in this subsystem.

The per-action `AuthPlane` tag records which plane the floor sits in: **management** = dashboard config writes
(currency config, earning rules, catalog CRUD, game config, jar admin, leaderboard config, admin adjust, freeze,
refund) floored on a canonical PascalCase `ManagementRole` (`Moderator` for read/mod-tier writes, `Broadcaster`
for owner-tier writes); **community** = viewer-initiated actions (purchase, play, jar contribute, balance read,
age consent) floored on the per-item/per-game `Permission` (`CatalogItem.Permission` / `GameConfig.Permission`)
resolved against `ChannelCommunityStandings.LevelValue`, default `Everyone`.

#### CurrencyController — `api/v{version}/channels/{channelId}/economy`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/config` | — | `StatusResponseDto<CurrencyConfigDto>` | management / Moderator · `economy:config:read` |
| PUT | `/config` | `UpsertCurrencyConfigRequest` | `StatusResponseDto<CurrencyConfigDto>` | management / Broadcaster · `economy:config:write` |
| GET | `/earning-rules` | — | `StatusResponseDto<IReadOnlyList<EarningRuleDto>>` | management / Moderator · `economy:earning-rules:read` |
| PUT | `/earning-rules` | `UpsertEarningRuleRequest` | `StatusResponseDto<EarningRuleDto>` | management / Broadcaster · `economy:earning-rules:write` |
| DELETE | `/earning-rules/{ruleId}` | — | `StatusResponseDto<object>` | management / Broadcaster · `economy:earning-rules:delete` |
| GET | `/accounts` | `PageRequestDto` | `PaginatedResponse<CurrencyAccountDto>` | management / Moderator · `economy:accounts:read` |
| GET | `/accounts/me` | — | `StatusResponseDto<CurrencyAccountDto>` | community / Everyone · **no `[RequireAction]`** — the *self* arm of `economy:account:read`: binds the subject to the authenticated caller, creates the wallet on first read, and can only ever return the caller's own account (`me` is a literal segment, so it never shadows the guid route) |
| GET | `/accounts/{viewerUserId}` | — | `StatusResponseDto<CurrencyAccountDto>` | community / Moderator · `economy:account:read` (the Gate-2 arm: reading *another* member's wallet) |
| GET | `/accounts/{viewerUserId}/ledger` | `PageRequestDto` | `PaginatedResponse<CurrencyLedgerEntryDto>` | community / Moderator · `economy:ledger:read` (self-or-Gate-2) |
| POST | `/accounts/{viewerUserId}/adjust` | `AdminAdjustCommand` | `StatusResponseDto<CurrencyLedgerEntryDto>` | management / Broadcaster · `economy:account:adjust` |
| POST | `/accounts/{viewerUserId}/freeze` | `{ bool frozen }` | `StatusResponseDto<CurrencyAccountDto>` | management / Moderator · `economy:account:freeze` |
| POST | `/transfer` | `TransferCommand` | `StatusResponseDto<TransferResultDto>` | community / Everyone · `economy:transfer:write` (sender = caller; naming another sender needs `economy:account:adjust`, self-or-Gate-2) |

#### CatalogController — `.../economy/catalog`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | `PageRequestDto` | `PaginatedResponse<CatalogItemDto>` | community / Everyone · `economy:catalog:read` |
| GET | `/{itemId}` | — | `StatusResponseDto<CatalogItemDto>` | community / Everyone · `economy:catalog:read` |
| POST | `/` | `CreateCatalogItemRequest` | `StatusResponseDto<CatalogItemDto>` (201) | management / Moderator · `economy:catalog:create` |
| PATCH | `/{itemId}` | `UpdateCatalogItemRequest` | `StatusResponseDto<CatalogItemDto>` | management / Moderator · `economy:catalog:update` |
| GET | `/{itemId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `economy:catalog:read` — real, counted dependents of deleting the item (S-CONSEQ); the dashboard renders it before the delete confirm |
| DELETE | `/{itemId}` | — | `StatusResponseDto<object>` | management / Moderator · `economy:catalog:delete` |
| POST | `/{itemId}/purchase` | `PurchaseRequest` | `StatusResponseDto<CatalogPurchaseDto>` | community / Everyone · `economy:catalog:purchase` (`CatalogItem.Permission` CommunityStanding, default Everyone) |
| GET | `/purchases` | `PurchaseFilter`+`PageRequestDto` | `PaginatedResponse<CatalogPurchaseDto>` | management / Moderator · `economy:catalog:purchases:read` |
| POST | `/purchases/{purchaseId}/refund` | `RefundRequest` | `StatusResponseDto<CatalogPurchaseDto>` | management / Broadcaster · `economy:catalog:refund` |

> **Music bump redeems** (see `music.md` §3.8) are ordinary `CatalogItem` rows — a `music_queue_jump` `SinkType` with a `PipelineId` that performs the bump. They are **opt-in, off by default**: the streamer creates them (e.g. a *"bump my song"* item). On purchase, the resulting `CatalogPurchase.Id` is what `music-sr` records as `SongRequestItem.CatalogPurchaseId` to place the request in the bump band. The song-request **raffle** (`music.md` §3.11, a *chance* at a bump) is a **separate** sink — the entry fee spends points and records its `CatalogPurchaseId` on the raffle entry, not on a song. No always-on paid lane exists.

#### GamesController — `.../economy/games`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<IReadOnlyList<GameConfigDto>>` | community / Everyone · `economy:games:read` |
| PUT | `/` | `UpsertGameConfigRequest` | `StatusResponseDto<GameConfigDto>` | management / Broadcaster · `economy:games:write` |
| POST | `/{gameType}/reset` | — | `StatusResponseDto<GameConfigDto>` | management / Broadcaster · `economy:games:write` — puts one built-in game's settings back on the platform defaults and keeps its on/off state; 404 when the channel has no such game or the game has no platform default |
| POST | `/{gameConfigId}/play` | `PlayGameRequest` | `StatusResponseDto<GamePlayResultDto>` | community / Everyone · `economy:games:play` (`GameConfig.Permission` CommunityStanding, default Everyone; +18 gate via IAgeConsentService if `Requires18Plus`) |
| GET | `/history` | `GameHistoryFilter`+`PageRequestDto` | `PaginatedResponse<GamePlayDto>` | community / Everyone · `economy:games:history:read` (self-or-Gate-2: own plays only unless the caller holds `economy:ledger:read`) |
| GET | `/consent/{viewerUserId}` | — | `StatusResponseDto<bool>` | community / Moderator · `economy:consent:read` (self-or-Gate-2) |
| POST | `/consent` | `GrantAgeConsentRequest` | `StatusResponseDto<AgeConsentDto>` | community / Everyone · `economy:consent:write` (self-or-Gate-2) |
| DELETE | `/consent/{viewerUserId}` | — | `StatusResponseDto<object>` | community / Moderator · `economy:consent:revoke` (self-or-Gate-2) |

#### SavingsJarsController — `.../economy/jars`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<IReadOnlyList<SavingsJarDto>>` | management / Moderator · `economy:jars:read` |
| POST | `/` | `CreateSavingsJarRequest` | `StatusResponseDto<SavingsJarDto>` (201) | management / Broadcaster · `economy:jars:create` |
| GET | `/{jarId}` | — | `StatusResponseDto<SavingsJarDto>` | management / Moderator · `economy:jars:read` (jar-membership scope check) |
| PATCH | `/{jarId}` | `UpdateSavingsJarRequest` | `StatusResponseDto<SavingsJarDto>` | management / Editor · `economy:jars:update` (owner-only, enforced by the service regardless of floor) |
| GET | `/{jarId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `economy:jars:read` — counted dependents of deleting the jar (S-CONSEQ) |
| DELETE | `/{jarId}` | — | `StatusResponseDto<object>` | management / Editor · `economy:jars:delete` (owner-only; the confirm step calls `blast-radius` first) |
| POST | `/{jarId}/invite` | `InviteChannelRequest` | `StatusResponseDto<SavingsJarMembershipDto>` | management / Broadcaster · `economy:jars:invite` (jar-owner scope check) |
| POST | `/memberships/{membershipId}/accept` | — | `StatusResponseDto<SavingsJarMembershipDto>` | management / Broadcaster · `economy:jars:membership:accept` (invited-channel scope check) |
| DELETE | `/memberships/{membershipId}` | — | `StatusResponseDto<object>` | management / Broadcaster · `economy:jars:membership:revoke` (jar-owner-or-self scope check) |
| POST | `/{jarId}/contribute` | `JarContributeRequest` | `StatusResponseDto<JarMovementDto>` | community / Everyone · `economy:jars:contribute` (member-channel scope check) |
| POST | `/{jarId}/withdraw` | `JarWithdrawRequest` | `StatusResponseDto<JarMovementDto>` | management / Broadcaster · `economy:jars:withdraw` (owner/partner-within-cap scope check) |
| GET | `/{jarId}/history` | `PageRequestDto` | `PaginatedResponse<JarMovementDto>` | management / Moderator · `economy:jars:history:read` (jar-membership scope check) |

#### EconomyLeaderboardsController — `.../economy/leaderboards`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/configs` | — | `StatusResponseDto<IReadOnlyList<LeaderboardConfigDto>>` | management / Moderator · `economy:leaderboards:config:read` |
| PUT | `/configs` | `UpsertLeaderboardConfigRequest` | `StatusResponseDto<LeaderboardConfigDto>` | management / Broadcaster · `economy:leaderboards:config:write` |
| GET | `/configs/{configId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `economy:leaderboards:read` — counted dependents of deleting the config (S-CONSEQ) |
| DELETE | `/configs/{configId}` | — | `StatusResponseDto<object>` | management / Broadcaster · `economy:leaderboards:config:delete` |
| GET | `/{configId}` | `?top=` | `StatusResponseDto<IReadOnlyList<LeaderboardEntryDto>>` | community / Everyone · `economy:leaderboards:read` (Everyone if `IsPublic`, else Moderator) |
| POST | `/opt-out/{viewerUserId}` | — | `StatusResponseDto<object>` | community / Everyone · `economy:leaderboards:opt-out` (self-or-Gate-2: another viewer needs `economy:leaderboards:config:write`) |
| POST | `/opt-in/{viewerUserId}` | — | `StatusResponseDto<object>` | community / Everyone · `economy:leaderboards:opt-in` (self-or-Gate-2: another viewer needs `economy:leaderboards:config:write`) |

> **As built — floors are the seeder's, not this table's.** `ActionDefinitionSeeder` (`Infrastructure/Content/Identity/`) is authoritative; the Plane / floor column above is the design and differs in these places (the ladder is Moderator 10, LeadModerator 20, Editor 30):
>
> - **Editor (30):** `economy:config:write`, `economy:earning-rules:write`, `economy:earning-rules:delete`, `economy:catalog:create`, `economy:catalog:update`, `economy:catalog:delete`, `economy:leaderboards:config:write`, `economy:leaderboards:config:delete`, `economy:jars:update`, `economy:jars:delete`.
> - **LeadModerator (20):** `economy:catalog:refund`.
> - **Moderator (10):** `economy:config:read`, `economy:earning-rules:read`, `economy:accounts:read`, `economy:account:read`, `economy:account:freeze`, **`economy:account:adjust`**, `economy:ledger:read`, `economy:catalog:purchases:read`, `economy:leaderboards:config:read`.
> - **Broadcaster:** `economy:games:write` only.
> - **Community plane, Everyone (0):** `economy:catalog:read`, `economy:catalog:purchase`, `economy:games:read`, `economy:games:play`, `economy:games:history:read`, every `economy:jars:*` except `update` / `delete` (**so `jars:read`, `jars:create`, `jars:invite`, `jars:withdraw` and `jars:history:read` seed at Everyone, not Moderator/Broadcaster** — the service's membership / owner / cap checks are the real gate), `economy:leaderboards:read` / `opt-in` / `opt-out`, `economy:transfer:write`, and **`economy:consent:read` / `write` / `revoke`** (the table's Moderator floor for `consent:read` and `consent:revoke` is not seeded; the self-or-Gate-2 rule lives in the controller).
>
> `economy:account:adjust` at Moderator (the table says Broadcaster) is an **owner question**: it lets a moderator mint or burn any viewer's currency. Refresh this table from the seeder when that is settled.

#### GameSessionsController — `api/v{version}/channels/{channelId}/games/sessions` (live games)

Not part of this subsystem's own controllers — the live-games overlay rounds (`economy-engagement.md`) ride the economy ledger through `IGameService.StakeLiveGameEntryAsync` / `SettleLiveGameAsync` / `RefundLiveGameAsync` (§3.5). Its five routes are listed here because they share the `Game*` entities: `GET /active`, `GET /` and `GET /catalog` (`games:session:read`, Moderator), `POST /` (`games:session:start`, Moderator) and `DELETE /{sessionId}` (`games:session:cancel`, Moderator). The per-game config (odds, bets, enable) stays the Broadcaster's `economy:games:write`.

### 6. Pipeline actions

One class per action, one file each, in `NomNomzBot.Infrastructure/Economy/PipelineActions/`, each implementing the
**live `ICommandAction`** (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`):

Economy uses the category key `pipeline.category.economy`. Params are read from the step's `ActionDefinition` with `action.GetInt("amount")` / `action.GetString("reason")` (already template-rendered). The tenant is `ctx.BroadcasterId` (a `Guid` — no parse), the viewer is `Guid.TryParse(ctx.TriggeredByUserId, …)` (a `string` on the context — fail closed when it is not a valid id), the token is `ctx.CancellationToken`, and outputs go into `ctx.Variables` (a `Dictionary<string,string>`, so values are `ToString()`ed). These let economy ride the existing command/event pipeline (e.g. `!balance`, reward-driven payouts).
| Action | `ActionType` | Config params | Behavior |
|---|---|---|---|
| `GrantCurrencyAction` | `grant_currency` | `amount:int` (or template), `reason:string?`, `source_type:string?` | Credits the triggering viewer via `ICurrencyAccountService.PostLedgerEntryAsync` (EntryType=earn_pipeline). Output = new balance. Fails closed if currency disabled. |
| `DeductCurrencyAction` | `deduct_currency` | `amount:int`, `reason:string?` | Debits the viewer; `ActionResult.Failure` (stops pipeline) on `INSUFFICIENT_FUNDS`. Output = new balance. |
| `CheckBalanceAction` | `check_balance` | `min:int?`, `set_var:string?` | Reads balance; writes it into `ctx.Variables[set_var ?? "balance"]`; `Failure` when `min` set and balance<min (gates downstream steps). |
| `PlayGameAction` | `play_game` | `game_type:string`, `bet:int` (or template) | Calls `IGameService.PlayAsync`; writes `outcome`/`payout`/`net` into `ctx.Variables`; applies the optional 18+ gate only when `Requires18Plus=true` + config. Fails closed if game disabled/unknown. |
| `JarContributeAction` | `jar_contribute` | `jar_id:string(encoded id — decoded with `OwnedIdCodec`, not `Guid.Parse`)`, `amount:int` | Contributes the viewer's currency to a jar via `ISavingsJarService.ContributeAsync` (membership + caps enforced). Output = jar balance after. |

There is **no manual registration**: `services.AddImplementationsOf<ICommandAction>(…)` in `DependencyInjection.cs` scans the assembly, so dropping the class into `Economy/PipelineActions/` makes it live at next boot. The action set is surfaced through the self-describing `GET pipelines/actions` catalogue (`Category`, `Description`, `Fields`), which the pipeline builder renders — a new action adds no frontend code.

### 7. DI registration

Nothing economy-specific is registered by hand except the sequence allocator. As built:

- **Services — by convention.** `ICurrencyConfigService`, `ICurrencyAccountService`, `ICurrencyEarningService`, `ICatalogService`, `IGameService`, `IAgeConsentService`, `ISavingsJarService` and `IEconomyLeaderboardService` (interfaces in `NomNomzBot.Application/Economy/Services/`) are bound to their implementations in `NomNomzBot.Infrastructure/Economy/` by `AddServicesByConvention` (the `I<X>Service` → `<X>Service` rule, scoped — they consume `IApplicationDbContext` and `IUnitOfWork`). `IGameRandomizer` → `CsprngGameRandomizer` is the one explicit economy line.
- **The allocator — one explicit registration, one class.** In the event-store block of `DependencyInjection.cs`:

```csharp
services.AddScoped<
    Application.Contracts.EventStore.ITenantSequenceAllocator,
    EventStore.TenantSequenceAllocator
>();
```

  `TenantSequenceAllocator` (`Infrastructure/EventStore/TenantSequenceAllocator.cs`) is shared with the event journal (which owns `event_stream_position`; the economy uses `currency_ledger_position` via `NextAsync(broadcasterId, sequenceName, ct)` / `NextBlockAsync`). It reads-and-increments the `TenantSequences` row in the caller's ambient transaction; on Npgsql it pins the row with `SELECT … FOR UPDATE`, on SQLite the write transaction already excludes concurrent writers. The unique `(BroadcasterId, SequenceName)` constraint serializes racing first-allocators. **There is no `PostgresTenantSequenceAllocator` / `SqliteTenantSequenceAllocator` pair and no DI switch** — the provider branch is inside the one class.
- **Repositories — none.** `CurrencyAccountRepository`, `CurrencyLedgerRepository`, `CatalogRepository` and `SavingsJarRepository` do not exist; the services query `IApplicationDbContext` directly and wrap multi-write operations in `IUnitOfWork`.
- **Pipeline actions — scanned** (§6): `AddImplementationsOf<ICommandAction>`. No `AddTransient<ICommandAction, …>` lines.
- **Projection and event handlers — scanned.** `CurrencyBalanceProjection` is an `IProjection` and `ChatEarningHandler`, `EngagementEarningHandler` and `EarningRuleSeedOnOnboardingHandler` (`Economy/EventHandlers/`) are `IEventHandler<>`s, all picked up by the assembly scans rather than named in DI.

**Deployment-profile adapters** (one boot-time `App__DeploymentMode` switch — schema §4, stack §1):
- `ITenantSequenceAllocator` — **one implementation, provider branch inside it** (see the DI list above): `TenantSequenceAllocator` pins the `TenantSequences` row with `SELECT … FOR UPDATE` on Npgsql and relies on SQLite's write-transaction exclusion (`BEGIN IMMEDIATE`) otherwise. It is the **only** economy code that is provider-specific; everything else is one EF model across both providers.- Cross-tenant `SavingsJar*` isolation: Postgres profile adds the membership-predicate RLS interceptor; lite
  (SQLite) relies on the EF membership-predicate query filter alone (same predicate code path,
  `RlsEnabled=false`). No separate economy impl — the persistence layer's profile adapter handles it.
- No economy service needs Redis/Wasmtime/Jint/KMS branches; it inherits `ICacheService` (HybridCache
  L1/L1+L2) and `IEventBus` (in-proc / Redis) transparently from the platform DI.

`[VC:JSON]`/`[VC:enum]` `ValueConverter`+`ValueComparer` registrations for `BonusConfigJson`, `ConfigJson`,
`ResultJson`, and every enum-token column go in the economy EF `IEntityTypeConfiguration<T>` classes under
`NomNomzBot.Infrastructure/Persistence/Configurations/` (one per entity), reusing the shared portable
Newtonsoft.Json converter convention (schema §1.4) — **not** `HasColumnType("jsonb")`.

### 8. Dependencies (from the stack doc)

Economy is **near-100% in-box / 2nd-party** — it earns no new third-party dependency.

| Need | Library (party) | Use |
|---|---|---|
| ORM, entities, two-provider model | `Microsoft.EntityFrameworkCore` 10.0.9 + named query filters (2nd) | All economy tables; soft-delete + tenant + membership-predicate filters |
| Postgres provider (SaaS) | `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.2 (3rd, accepted) | SaaS profile only; RLS on `SavingsJar*` |
| SQLite provider (lite) | `Microsoft.EntityFrameworkCore.Sqlite` 10.0.9 + `SQLitePCLRaw.bundle_e_sqlite3 ≥ 3.0.3` (2nd) | Self-host profile; `BEGIN IMMEDIATE` sequence lock |
| App JSON (`[VC:JSON]`) | **Newtonsoft.Json** (binding project rule for app JSON) | `BonusConfigJson`, `ConfigJson`, `ResultJson` converters |
| Caching (balance projection, cooldowns, per-stream caps) | `Microsoft.Extensions.Caching.Hybrid` 10.7.0 (2nd) via `ICacheService` | L1 (lite) / L1+Redis-L2 (SaaS); stampede-safe cap counters |
| Domain events | in-proc `IEventBus` (lite) / `RedisEventBus` (SaaS) — existing platform code (1st/2nd) | `economy.*` event publication |
| CSPRNG (game outcomes) | `System.Security.Cryptography.RandomNumberGenerator` (in-box, 1st) | Fair slot/duel/coinflip rolls — never `System.Random` for money |
| Validation | in-box `.NET 10 AddValidation()` source generator + service-layer `Result<T>` validators (2nd/1st) | Request DTO validation + async uniqueness/cap rules |
| Resilience | inherited; economy makes no outbound HTTP | — |
| Tests | `xunit.v3` 3.2.2 + `AwesomeAssertions` 9.4.0 + `NSubstitute` 5.3.0; Testcontainers Postgres for the RLS/jar-isolation + ledger-ordering subset (3rd, SaaS test subset) | Cross-tenant jar leak, ledger monotonicity/double-spend, AAD non-transplant, fail-closed gambling gate |

No MediatR, no Roslyn, no MassTransit, no Quartz/Hangfire (the period-close + watch-time accrual run on the
existing `BackgroundService` + `PeriodicTimer`, guarded by `IRunOnceGuard` on multi-instance SaaS).

### 9. Decisions (resolved)

Two cross-subsystem alignment decisions, both binding:

1. **`BroadcasterId` is `Guid` across the entire economy subsystem** (`ITenantScoped.cs:16`); never weaken it back to `string`.
2. **Economy ledger PII protection is row-level `[PII-hash]`/`[PII-scrub]`, not per-event crypto-shred.** No
   economy event is multi-subject (gift-sub/raid live in the engagement domain), so per-event crypto-shred
   does not apply here; ledger subject PII is protected as `[PII-hash]`/`[PII-scrub]` row data. Subject-level
   erasure of that data is delivered through the shared GDPR subsystem (decisions doc #10), which the economy
   ledger consumes rather than reimplements.
3. **A game's category never lifts its gambling cooldown floor** (Arc, 2026-10-19; built in `GameService.cs:83`). A gambling
   game always enforces at least the floor (5 minutes today), and changing the category does not remove it
   for a game the owner set up as gambling. `GameConfigDto.CooldownFloorSeconds` carries the floor, so the
   dashboard shows it from the API and never hard-codes it. Server refusal messages are English only; the
   dashboard shows a translated text keyed by `ErrorCode`.

## rewards

Implementable spec for the **rewards** subsystem: Twitch channel-point custom rewards (the local
source-of-truth `Rewards`), the redemption queue read model (`Redemptions`), the EventSub redemption →
pipeline trigger, and the **manageable vs read-only** lifecycle that decides whether the bot may create,
update, fulfill, or refund a reward on Twitch. This document describes the code **as built**; where the
original design differed, the built shape wins and is what is written here.

Source of truth: locked schema `2026-06-16-database-schema.md` Domain **F.5 Rewards** / **F.6
Redemptions**, plus Domain **O** (`EventJournal`) for the redemption fact stream and Domain **F.7
EventSubSubscriptions** (owned by `twitch-eventsub.md`). Library choices:
`2026-06-16-stack-and-dependencies.md`. This spec conforms to the resolved cross-cutting decisions in
`2026-06-16-decisions-resolved.md`. Closes gap **B7 / M1** (`_GAP-AUDIT.md`): F.5/F.6 and the
`channel.channel_points_custom_reward_redemption.add` handler now have an owner.

### Binding conventions (every signature below obeys these)

- Namespace root `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait`). Layout: entities `NomNomzBot.Domain/Rewards/Entities/`, events
  `NomNomzBot.Domain/Rewards/Events/`, contracts + DTOs `NomNomzBot.Application/Rewards/{Services,Dtos}/`,
  implementations, handlers, projections, actions and jobs `NomNomzBot.Infrastructure/Rewards/`.
- Fallible operations return `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`). Never null,
  never throw for expected failure. Error codes reuse `BaseController.ResultResponse`'s known set
  (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, `ALREADY_EXISTS`, …) plus the reward-specific codes
  `MIGRATION_PENDING_EXTERNAL_REMOVAL` and `REWARD_SYNC_CONFLICT`; a Helix refusal passes its own code through
  (`TWITCH_ERROR` when none). There is **no `UNMANAGED_REWARD` code** — a write to a read-only reward is
  `FORBIDDEN`.
- **Tenant key `BroadcasterId` is `Guid`** on every entity. The reward service methods take the channel as a
  `string` (the route value) and parse it to `Guid` at the top (`VALIDATION_FAILED` when malformed);
  `IRedemptionTimerService.StartAsync` takes a `Guid`. Twitch ids (`TwitchRewardId`, `RedemptionId`, user ids) are
  `string` attribute columns, never keys.
- Surrogate PKs are `Guid`; new entities use `Guid.CreateVersion7()` (some legacy `Guid.NewGuid()` calls remain);
  the `Redemptions` read model uses a `long` identity `Id`.
- Repository / `IApplicationDbContext`; no raw `DbContext` in controllers beyond the leaderboard read. A managed
  create/update mirrors to Twitch **first**, then persists the local row from what Helix confirmed (Twitch is the
  slow, authoritative leg; never persist a managed row whose Twitch create failed).
- `Redemption.Status` stores the short string token `unfulfilled|fulfilled|canceled`, not an int.
- Responses are `StatusResponseDto<T>` (`NomNomzBot.Api.Models`) or `PaginatedResponse<T>`; list endpoints
  page via `PageRequestDto` → `PaginationParams` and return `PagedList<T>` from services.
- Controllers: `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/...")]`, `[Authorize]`, inherit
  `BaseController`, return through `ResultResponse` / `GetPaginatedResponse`.
- DI via typed interfaces (NO MediatR, no Roslyn). Soft-delete via `SoftDeletableEntity` + global filter on
  `Rewards`. `Redemptions` is a **mutable read model** (a status change updates the row; a projection reset
  hard-clears the channel's rows and a replay re-folds them from the journal) — it is not append-only and not
  soft-deleted.
- The single injected clock is `TimeProvider` (`platform-conventions.md` §3.11); never `DateTimeOffset.UtcNow`.

### 1. Entities

This subsystem **owns** these tables and declares the reward domain events. It does not redefine tables owned
elsewhere.

- **F.5 `Rewards`** `[soft-delete]` — local source-of-truth for a channel-point reward, mirrored to/from
  Twitch. Notable columns: `Title`, `Cost?`, `Description?` (the viewer-facing **Prompt**), `Response?` (chat
  template announced on redemption), `IsEnabled`, `IsPaused`, `IsUserInputRequired`, `BackgroundColor?`,
  `MaxPerStream?`, `MaxPerUserPerStream?`, `GlobalCooldownSeconds?`, `TwitchRewardId?` (unique with
  `BroadcasterId`), `PipelineId?` (saved-pipeline binding), `PipelineJson?` (inline fallback),
  `TimerDurationSeconds?` (§10), `PendingMigrationRequestedAt?` (§1.1), and the platform-content provenance
  columns (`PlatformSourceDefinitionId`, `PlatformSourceVersion`, `PlatformSourceHash`, `PlatformSourceSyncedAt`).
  **The ownership flag is `IsManageable`** — `true` means *the bot's own `client_id` created this reward on
  Twitch and controls its lifecycle*; `false` means *the reward exists on Twitch but the bot only reacts to it*.
  `IsPlatform` is a **separate, unrelated** provenance boolean (bot-created vs external-app metadata); the two
  never merged and there is no `IsManaged` column anywhere. There is **no `ShouldSkipRequestQueue` column**.
- **F.6 `Redemptions`** — one row per channel-point redemption, the redemption queue read model. `long Id`,
  `BroadcasterId`, `RedemptionId` (the real Twitch redemption id; unique with `BroadcasterId`; the projection's
  upsert key), `RewardId` (Twitch's reward UUID as a string, **not** a FK to `Rewards`), `RewardTitle`, `UserId`,
  `UserDisplayName`, `Cost`, `UserInput?`, `Status`, `RedeemedAt`, `UpdatedAt`. Folded from journaled events by
  `RewardRedemptionProjection` (§3.4). Consumed by the Rewards page queue and the blast-radius count (§14).
- **`RedemptionTimers`** and **`WatchStreaks`** — see §10 and §11.
- `Channel.RewardsSyncedAt?` — throttle stamp for the background import (§1.2).

References (owned elsewhere, never mutated here): **F.7 `EventSubSubscriptions`** (`twitch-eventsub.md`),
**Pipelines/PipelineSteps** (`commands-pipelines.md`), **EventJournal** (`event-store.md`), **Channels/Users**
(`identity-auth.md`).

#### 1.1 Manageable vs read-only — the load-bearing distinction

A channel-point reward on Twitch can be updated, deleted, and have its redemptions marked
fulfilled/canceled **only by the application `client_id` that created it** (Twitch Helix rule:
`Update Custom Reward`, `Delete Custom Reward`, and `Update Redemption Status` reject a reward not created by the
calling client). This single platform constraint is why every reward carries `IsManageable`:

| | **Manageable** (`IsManageable = true`) | **Read-only** (`IsManageable = false`) |
|---|---|---|
| Origin | Bot created it via Helix `POST channel_points/custom_rewards` (or took control, below) | Streamer (or another app) created it on Twitch |
| `TwitchRewardId` | Always set (returned by the create call) | Set once imported / observed |
| Update / delete / pause on Twitch | Yes, via Helix | No — a Twitch-facing field patch returns `FORBIDDEN` ("created outside the bot and is read-only; convert it to bot-controlled first"); only bot-local bindings (`PipelineId`, `TimerDurationSeconds`, `Response`) change |
| Fulfill / refund a redemption | Yes, via Helix `Update Redemption Status` | Helix rejects it; the dashboard hides the buttons and the Helix refusal surfaces as the result |
| Redemption → pipeline trigger | Yes | Yes (reacting is always allowed — EventSub fires for every reward regardless of creator) |
| Required Twitch scope | `channel:manage:redemptions` (+ `channel:read:redemptions`) | `channel:read:redemptions` only |

Manageability is **not** a field on Twitch's reward payload. It is derived by set membership: Helix
`GET custom_rewards?only_manageable_rewards=true` returns exactly the rewards this client created, and a reward is
stored manageable iff its id is in that subset.

**Taking control — `IRewardService.RecreateUnderBotAsync`.** Twitch gives no way to transfer a reward to a
different `client_id`; the only way to make a read-only reward bot-manageable is to **recreate an equivalent
reward** under the bot's client (title / cost / prompt / enabled copied across) and **re-point the same local
row** at it (new `TwitchRewardId`, `IsManageable = true`, `IsPlatform = true`), so the pipeline, response, limits
and cooldowns configured on the row carry over. The original external reward and its redemption history stay on
Twitch untouched. Twitch requires every reward title to be unique among **all** of a broadcaster's rewards, and a
read-only reward cannot be renamed, disabled or deleted through the bot's client — so a straight recreate always
400s while the original holds the title. Rather than a dead end the method **parks** the request:
`Reward.PendingMigrationRequestedAt` is stamped, nothing is lost, and the result is
`MIGRATION_PENDING_EXTERNAL_REMOVAL` telling the operator to rename or delete the reward in the Twitch Creator
Dashboard. The dashboard swaps "Take control" for "Finalize migration" (`RewardDetail.IsMigrationPending`). The
title check re-reads Twitch's **live** list (never the local table), and a Twitch duplicate-title rejection on the
create call itself parks the same way. Retrying the same action completes the recreate once the title is free and
clears the marker; the next import (§1.2) also completes any parked take-over whose original was deleted or renamed
on Twitch, with no second click. `ALREADY_EXISTS` when the reward is already manageable.

**Auto-fulfill.** There is no bot-side auto-fulfill setting. A redemption's queue behavior is whatever the reward is
configured to do on Twitch. A queued redemption stays `unfulfilled` until a pipeline step, the dashboard, a
redemption timer (§10), or the streamer in Twitch's own queue resolves it — the bot never silently fulfills.

#### 1.2 Discovery — how a reward gets a local row

There is **no redemption-time auto-stub**. A redemption whose reward has no local row still journals and folds into
`Redemptions`, and the generic event response runs (§3.3), but no `Rewards` row is created by the redemption. A
reward gets its local row through exactly three paths:

1. **Bulk import — `IRewardService.ImportFromTwitchAsync`.** Reads Helix `custom_rewards?only_manageable_rewards=false`
   for the **full** set, then a second `=true` read for the manageable subset, and upserts by `TwitchRewardId`,
   then by `Title` (so a reward already recreated under the bot reconciles onto its own row instead of a second one
   sharing its predecessor's title). Idempotent; a failed Helix read surfaces its real error rather than persisting
   "everything unmanaged". Triggered by `POST /rewards/import`, **and** automatically: `IRewardService.ListAsync`
   runs it in the background of a list call, throttled by `Channel.RewardsSyncedAt` (null or older than 6 hours →
   import, best-effort — a failure is logged at debug and never fails the list — then stamp `RewardsSyncedAt`
   regardless of outcome so a dead connection is not retried on every page load). A streamer's first visit to
   Rewards therefore surfaces their pre-existing rewards as read-only ("Take control") rows, and a reward created
   or removed on Twitch's own dashboard later reflects here within the throttle window.
2. **Onboarding seed — `RewardSeedOnOnboardingHandler`** (`IEventHandler<ChannelOnboardedEvent>`). Runs
   `SyncWithTwitchAsync` once when a channel finishes onboarding. `SyncWithTwitchAsync` reconciles the **manageable**
   subset only (`only_manageable_rewards=true`) and also **pushes** any local manageable reward that Twitch has
   never seen (no `TwitchRewardId`, e.g. from a bundle import created with `pushToTwitch: false`) to Helix,
   best-effort. Independently resilient: a failure is caught and logged, never propagated.
3. **EventSub lifecycle — `RewardLifecycleHandler`.** `channel.channel_points_custom_reward.add/update/remove`
   become `RewardCreatedEvent` / `RewardUpdatedEvent` / `RewardRemovedEvent`. `RewardCreatedEvent` inserts a row if
   the `TwitchRewardId` is unknown (`IsManageable` left `false` until the next import/sync classifies it);
   `RewardUpdatedEvent` syncs title / cost / enabled / paused onto the row and derives the pause/enable
   transitions (§12); `RewardRemovedEvent` **keeps the row** (its config survives for re-creation) but sets
   `IsEnabled = false` and clears `TwitchRewardId`.

**The dashboard's action-required inbox** (`IActionRequiredInboxService`,
`NomNomzBot.Application/Notifications/Services/`) has an `unmanaged_rewards` category
(`UnmanagedRewardSource`): one grouped item per channel (not one per reward) whenever `IsManageable = false` rows
with a `TwitchRewardId` exist, severity `info`, deep-linking to `/rewards`. Its stable dismiss key hashes the
**set** of read-only reward ids, so dismissing today's set does not hide a **different** reward that becomes
read-only later.

### 2. Domain events

Events live in `NomNomzBot.Domain/Rewards/Events/`, are `sealed class … : DomainEventBase` with `required`
init-only properties (the canonical base carries `EventId`, `BroadcasterId` and `OccurredAt` — never redeclared
here), and are the **bus** contract that `event-store.md` journals. The Twitch ids on them are plain `string`s.

```csharp
namespace NomNomzBot.Domain.Rewards.Events;

// The per-topic event the EventSub translator maps
// `channel.channel_points_custom_reward_redemption.add` to. RewardId is Twitch's reward UUID.
public sealed class RewardRedeemedEvent : DomainEventBase
{
    public required string RewardId { get; init; }
    public required string RewardTitle { get; init; }
    public required string RedemptionId { get; init; }
    public required string UserId { get; init; }
    public required string UserDisplayName { get; init; }
    public required int Cost { get; init; }
    public string? UserInput { get; init; }
}

// `channel.channel_points_custom_reward_redemption.update` — a queued redemption moved to fulfilled/canceled
// (by anyone: the dashboard, a pipeline step, the streamer in Twitch's own queue). Implements IProviderScopedEvent.
public sealed class RewardRedemptionUpdatedEvent : DomainEventBase, IProviderScopedEvent
{
    public string Provider { get; init; }                       // defaults to Twitch
    public required string RedemptionId { get; init; }
    public required string RewardId { get; init; }
    public required string RewardTitle { get; init; }
    public required string UserId { get; init; }
    public required string UserDisplayName { get; init; }
    public required string Status { get; init; }                // "fulfilled" | "canceled"
}
```

Reward CRUD mirrored from Twitch's own feed (§1.2 path 3), each `sealed class … : DomainEventBase`:
`RewardCreatedEvent` and `RewardUpdatedEvent` (`TwitchRewardId, Title, Cost, IsEnabled, IsPaused`) and
`RewardRemovedEvent` (`TwitchRewardId, Title`). Also on the bus: `AfterRewardProcessedEvent`
(`RewardId, RedemptionId, Succeeded, Duration`), raised by `RewardRedeemedHandler` after a redemption's pipeline ran. A refund is `RewardRedemptionUpdatedEvent` with status `canceled`. The extra Twitch events are in §12.

There is **no** `RewardRedemptionFulfilledEvent`, `RewardRedemptionRefundedEvent` or
`RewardConfigurationChangedEvent`. A fulfil/refund made through the bot is observed through Twitch's own
`.update` echo (§3.4), not a bot-emitted outcome event.

### 3. Service interfaces

Contracts in `NomNomzBot.Application/Rewards/Services/`; implementations in `NomNomzBot.Infrastructure/Rewards/`,
registered by the `I<X>Service` convention (`AddServicesByConvention`). Every fallible op returns
`Result`/`Result<T>`. Helix calls go through `ITwitchChannelPointsApi` (`twitch-helix.md`:
`Create/Update/Delete CustomRewardAsync`, `GetCustomRewardsAsync`, `GetCustomRewardRedemptionsAsync`,
`UpdateRedemptionStatusAsync`) — this subsystem never builds raw Helix requests.

#### 3.1 `IRewardService` — reward lifecycle, redemption queue, local metadata

One service owns both the reward lifecycle and the queue actions (there is no separate redemption service).

```csharp
public interface IRewardService
{
    // Create. Checks the LIVE Twitch list for a same-titled reward first (ALREADY_EXISTS, fails closed when it
    // cannot verify), then Helix-first: POST custom_rewards, persist the row from what Helix CONFIRMED
    // (IsManageable = true). pushToTwitch:false is only for a bulk/offline path (bundle import) that gets the
    // reward onto Twitch later via SyncWithTwitchAsync.
    Task<Result<RewardDetail>> CreateAsync(string broadcasterId, CreateRewardRequest request,
        bool pushToTwitch = true, CancellationToken ct = default);

    // Update (PATCH and PUT both land here). Twitch-facing fields on a manageable reward -> Helix PATCH first,
    // then the local row; on a read-only reward those fields return FORBIDDEN. Bot-local bindings
    // (Response, PipelineId, TimerDurationSeconds) are always writable. IsPaused syncs locally too.
    Task<Result<RewardDetail>> UpdateAsync(string broadcasterId, string rewardId,
        UpdateRewardRequest request, CancellationToken ct = default);

    // Delete. Manageable -> Helix DELETE first ("already gone on Twitch" is the wanted outcome, not a failure),
    // then soft-delete the row. Read-only -> soft-delete the local row only.
    Task<Result> DeleteAsync(string broadcasterId, string rewardId, CancellationToken ct = default);

    // Counted blast radius of the delete (§14).
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(string broadcasterId, string rewardId,
        CancellationToken ct = default);

    Task<Result<PagedList<RewardDetail>>> ListAsync(string broadcasterId, PaginationParams pagination,
        CancellationToken ct = default);          // also runs the throttled background import (§1.2)
    Task<Result<RewardDetail>> GetAsync(string broadcasterId, string rewardId, CancellationToken ct = default);

    // The redemption queue read model, newest first, optionally filtered to one status.
    Task<Result<PagedList<RedemptionListItem>>> ListRedemptionsAsync(string broadcasterId, string? status,
        PaginationParams pagination, CancellationToken ct = default);

    // Fulfil/refund a queued redemption: twitchStatus = "FULFILLED" | "CANCELED". Resolves the reward id from the
    // Redemptions row, calls Helix Update Redemption Status, then updates the local row optimistically so the
    // pending lane drops it at once (the .update echo folds the same status idempotently). NOT_FOUND when the
    // redemption row is unknown; a Helix refusal (e.g. a read-only reward) returns its own code.
    Task<Result> SetRedemptionStatusAsync(string broadcasterId, string redemptionId, string twitchStatus,
        CancellationToken ct = default);

    Task<Result> SyncWithTwitchAsync(string broadcasterId, CancellationToken ct = default);      // §1.2 path 2
    Task<Result> ImportFromTwitchAsync(string broadcasterId, CancellationToken ct = default);    // §1.2 path 1
    Task<Result<RewardDetail>> RecreateUnderBotAsync(string broadcasterId, string rewardId,
        CancellationToken ct = default);                                                          // §1.1
}
```

There is no `AttachPipelineAsync`: a pipeline is bound through `PipelineId` on create/update (`Guid.Empty` on update
clears it; the id is validated to belong to the channel).

#### 3.2 `IRedemptionTimerService` — countdowns

See §10.

#### 3.3 `RewardRedeemedHandler` — redemption → behavior (the B7 trigger)

`IEventHandler<RewardRedeemedEvent>` (`NomNomzBot.Infrastructure/Rewards/EventHandlers/`), auto-discovered by the
handler scan — there is no `IRewardRedeemedPipelineTrigger` interface. It looks the reward up by
`(BroadcasterId, TwitchRewardId)` and seeds the variables `user`, `user.id`, `reward`, `reward.id`, `redemption.id`,
`cost`, `input`. Then, in order:

1. **Local kill switch** (§15): `Reward.IsEnabled = false` → return; nothing below runs.
2. **Timer** (§10): `TimerDurationSeconds > 0` → start a countdown (idempotent per redemption). Orthogonal to 3.
3. **What runs**, first that applies wins: (a) the **bound saved pipeline** (`PipelineId` → that pipeline's compiled
   `GraphJsonCache`, run with its `PipelineId` so block-kind steps use the tree walker; a missing/deleted graph logs a
   warning and degrades to b/c); (b) the inline `PipelineJson`; (c) `Response` text wrapped as a one-step
   `send_message` pipeline; (d) none of those → the generic event response
   `channel.channel_points_custom_reward_redemption.add` through `IEventResponseExecutor` (also the path for a
   redemption with no local reward row).
4. A pipeline run goes through `IPipelineEngine.ExecuteAsync` with `RedemptionId`, `RewardId`, `ChannelEventId`
   (the redemption's activity-feed row id, for replay correlation) and the seeded variables. An exception is caught
   and logged; it never propagates.

#### 3.4 `RewardRedemptionProjection : IProjection` — the F.6 queue

Implements the `event-store.md` §3.3 `IProjection` contract; `Name = "reward-redemption"`, `IsGlobal = false`.
`SubscribedEventTypes` = `{ RewardRedeemedEvent, RewardRedemptionUpdatedEvent }`. `ApplyAsync` upserts by
`(BroadcasterId, RedemptionId)` — idempotent for replay — and creates the row on either event if it is missing (a
status update can arrive before its add was journaled):
- `RewardRedeemedEvent` → `Status = unfulfilled`, `Cost`, `UserInput`, `RedeemedAt` (authoritative here).
- `RewardRedemptionUpdatedEvent` → `Status` from the event (`fulfilled` / `canceled`).

`ResetAsync` hard-clears the scope's rows before a rebuild. The queue is a derived read model — rebuilt from
`EventJournal` only, never the authoritative store of the points math (that is Twitch's).

The `.update` topic is **not dropped**: `channel.channel_points_custom_reward_redemption.update` is translated to
`RewardRedemptionUpdatedEvent`, folded here, and broadcast to open dashboard sessions by
`RedemptionStatusBroadcastHandler` so the pending queue drops the row on **every** session, whoever made the Helix
call (including the dashboard's own `SetRedemptionStatusAsync`, whose optimistic write this echo confirms).

### 4. DTOs / contracts

`NomNomzBot.Application/Rewards/Dtos/RewardDtos.cs`, serialized **Newtonsoft.Json**.

#### Responses

- `RewardDetail` — `Id, Title, Prompt?, Response?, Cost, IsEnabled, IsManageable, IsUserInputRequired, IsPaused,
  IsMigrationPending, BackgroundColor?, ImageUrl?, MaxPerStream?, MaxPerUserPerStream?, GlobalCooldownSeconds?,
  TimerDurationSeconds?, PipelineId?, CreatedAt, UpdatedAt`. A list row carries this **same** shape as get/create.
- `RedemptionListItem` — `RedemptionId, RewardId, RewardTitle, UserId, UserDisplayName, UserAvatarUrl?, Cost,
  UserInput?, Status, RedeemedAt`.
- `RedemptionTimerDto` — see §10.

#### Requests

- `CreateRewardRequest` — `Title` (required), `Cost` (required), `Prompt?`, `Response?`, `IsUserInputRequired`,
  `BackgroundColor?`, `MaxPerStream?`, `MaxPerUserPerStream?`, `GlobalCooldownSeconds?`, `TimerDurationSeconds?`,
  `PipelineId?`.
- `UpdateRewardRequest` — every field optional (PATCH semantics): the create fields plus `IsEnabled?`, `IsPaused?`.
  `Response`: `null` leaves unchanged, `""` clears. `TimerDurationSeconds`: `0` clears. `PipelineId`: `Guid.Empty`
  clears. There is no `IsManaged`/`IsManageable` on either request — a reward cannot change creator except through
  `RecreateUnderBotAsync`.
- Fulfil / refund carry no body: the acting user comes from the JWT and the status is the route.

### 5. Controller endpoints

`RewardsController` under `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, `[Authorize]`,
`[Tags("Rewards")]`, inherits `BaseController`, routes through `ResultResponse`/`GetPaginatedResponse`. The tenant
`{channelId}` is a route segment on the built route.

**Role gate.** Every action carries `[RequireAction("<key>")]` (Gate-2, resolved by the seeded
`ActionDefinitions`, `roles-permissions.md`): `reward:read` (default Moderator, floor Vip),
`reward:manage` (Editor), `reward:sync` (Broadcaster), `reward:redemption:fulfill` and `reward:redemption:refund` (Moderator,
for the two queue decisions). Timers are gated by `reward:manage`. `reward:redemption:read` is seeded but unused. Gate-1
is `[Authorize]` + tenant resolution.

#### RewardsController — `api/v{version}/channels/{channelId}/rewards`

| Verb | Route | Request | Response | Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | `PageRequestDto` (query) | `PaginatedResponse<RewardDetail>` | `reward:read` |
| GET | `/{rewardId}` | — | `StatusResponseDto<RewardDetail>` | `reward:read` |
| POST | `/` | `CreateRewardRequest` | `StatusResponseDto<RewardDetail>` (201) | `reward:manage` |
| PATCH | `/{rewardId}` | `UpdateRewardRequest` | `StatusResponseDto<RewardDetail>` | `reward:manage` |
| PUT | `/{rewardId}` | `UpdateRewardRequest` | `StatusResponseDto<RewardDetail>` | `reward:manage` |
| GET | `/{rewardId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | `reward:manage` |
| DELETE | `/{rewardId}` | — | 204 | `reward:manage` |
| POST | `/sync` | — | `StatusResponseDto<object>` | `reward:sync` |
| POST | `/import` | — | `StatusResponseDto<object>` | `reward:sync` |
| POST | `/{rewardId}/recreate` | — | `StatusResponseDto<RewardDetail>` | `reward:sync` |
| GET | `/redemptions` | `?status=` + `PageRequestDto` | `PaginatedResponse<RedemptionListItem>` | `reward:read` |
| POST | `/redemptions/{redemptionId}/fulfill` | — | `StatusResponseDto<object>` | `reward:redemption:fulfill` |
| POST | `/redemptions/{redemptionId}/refund` | — | `StatusResponseDto<object>` | `reward:redemption:refund` |
| GET | `/redemption-timers` | — | `StatusResponseDto<IReadOnlyList<RedemptionTimerDto>>` | `reward:read` |
| POST | `/redemption-timers/{timerId:guid}/pause` | — | `StatusResponseDto<RedemptionTimerDto>` | `reward:manage` |
| POST | `/redemption-timers/{timerId:guid}/resume` | — | `StatusResponseDto<RedemptionTimerDto>` | `reward:manage` |
| POST | `/redemption-timers/{timerId:guid}/complete` | — | `StatusResponseDto<RedemptionTimerDto>` | `reward:manage` |
| POST | `/redemption-timers/{timerId:guid}/cancel` | — | `StatusResponseDto<RedemptionTimerDto>` | `reward:manage` |
| GET | `/leaderboard` | — | `StatusResponseDto<List<LeaderboardEntryDto>>` | `reward:read` |

There are **no** `/{rewardId}/pause` or `/{rewardId}/pipeline` routes: pause/resume is `IsPaused` on the PATCH/PUT
body, and a pipeline binding is `PipelineId` on create/PATCH/PUT. `sync` and `import` carry the `WriteExpensive`
rate-limit policy. `GetRewardDeleteBlastRadius` and `DeleteReward` are
`[DestructiveAction(HasCountedBlastRadius = true)]` (§14).

### 6. Pipeline actions

`NomNomzBot.Infrastructure/Rewards/PipelineActions/`, each implementing the **single canonical `ICommandAction`**
(`commands-pipelines.md` §3.13). They let a reward's own pipeline decide the redemption outcome.

| Class | `ActionType` | Config params | Behavior |
|---|---|---|---|
| `RedemptionFulfillAction` | `redemption_fulfill` | — | Marks the **triggering** redemption FULFILLED through `IRewardService.SetRedemptionStatusAsync` — the same path the dashboard's fulfil button uses, so Helix and the local queue stay in lockstep. |
| `RedemptionRefundAction` | `redemption_refund` | — | Marks it CANCELED (the viewer's points come back), same path. The legacy-parity failure closer (a song reward whose track failed to queue, a TTS reward with empty input). |

Neither takes parameters: the redemption id is read from `PipelineExecutionContext.RedemptionId` first, then the
`{redemption.id}` variable (`RedemptionContext.ResolveRedemptionId`) — `RewardRedeemedHandler` seeds both, and the
variable also survives the generic event-response path. **Typed failures, not no-ops:** the pipeline was not
triggered by a redemption, or the redemption is no longer pending (already fulfilled/canceled — the service
refuses), or Helix refuses (a read-only reward). A pipeline that wants to survive that wraps the step in
`continue_on_error` or a `try` block. Surfaced in the pipeline-builder catalogue under the
`pipeline.category.rewards` category; the `reward` resource-picker kind is fed by `RewardOptionProvider` (reward cost
and paused/active state as secondary text).

### 7. DI registration

Nothing here is registered by hand in `NomNomzBot.Infrastructure/DependencyInjection.cs`:

- `IRewardService` / `IRedemptionTimerService` bind by the `I<X>Service` convention (`AddServicesByConvention`).
- `RewardRedeemedHandler`, `RewardLifecycleHandler`, `RewardSeedOnOnboardingHandler`, `WatchStreakHandler` and the
  other `IEventHandler<T>` classes are picked up by the handler scan (scoped).
- `RewardRedemptionProjection` and `WatchStreakProjection` are multi-registered `IProjection`s found by the scan.
- `RedemptionFulfillAction` / `RedemptionRefundAction` are found by the transient `ICommandAction` scan.
- `RedemptionTimerExpiryService` (a `BackgroundService`) is found by the hosted-worker scan.

### 8. Dependencies (from the stack doc)

- **`ITwitchChannelPointsApi`** (`twitch-helix.md`) — Helix `Create/Update/Delete Custom Reward`, `Get Custom
  Rewards` (with `only_manageable_rewards`), `Get Custom Reward Redemption`, `Update Redemption Status`. The reward
  subsystem never calls Helix directly.
- **EventSub translators** (`twitch-eventsub.md`; `ChannelPointsTranslators`, `AdBreakBitsUserTranslators`,
  `ChatTranslators`) — map `channel.channel_points_custom_reward_redemption.add` to `RewardRedeemedEvent`, `.update`
  to `RewardRedemptionUpdatedEvent` (folded and broadcast, §3.4 — **not** dropped), the reward CRUD topics to
  `RewardCreated/Updated/Removed`, plus the extra topics of §12. `BotLifecycleService` subscribes to them.
- **`IPipelineEngine`** (`commands-pipelines.md`) — runs the bound pipeline; `PipelineRequest` carries
  `RewardId`/`RedemptionId`/`ChannelEventId`.
- **`IEventResponseExecutor`** — the generic redemption response and the `reward.*` lifecycle responses.
- **`IEventJournal` / `IEventBus`** (`event-store.md`) — journaling + projection rebuild.
- **`TimeProvider`** — the clock (the timer maths and the 6-hour import throttle).
- **Progressive scopes** (`identity-auth.md` `IScopeGrantService`): reacting to redemptions needs
  `channel:read:redemptions` (also required by the EventSub subscription); creating/updating/deleting manageable
  rewards and fulfilling/refunding needs `channel:manage:redemptions`, requested **progressively** — not at login.
  Read-only reacting keeps working without it.

### 9. Decisions (resolved)

1. **`IsManageable` is a new boolean beside the unchanged `IsPlatform`** (migration `AddRewardIsManageable`,
   2026-07-06) — not a rename or inversion of `IsPlatform`. `IsManageable` carries the whole manageable/read-only
   distinction; `IsPlatform` stays an unrelated provenance flag.
2. **Update / delete / fulfil / refund are manageable-only**, because Twitch forbids a non-creator client from
   touching the reward or its redemptions. A Twitch-facing write to a read-only reward is `FORBIDDEN`; a queue action
   on one surfaces Helix's refusal. This is a platform rule, not a policy choice.
3. **F.6 `Redemptions` is a journal-folded read model** owned here, keyed `(BroadcasterId, RedemptionId)`, mutable,
   rebuilt by replay. It is **not** an authoritative points store (Twitch owns the points).
4. **No auto-fulfill setting.** Queue behavior is what Twitch is configured to do; resolution is a pipeline step,
   the dashboard, a redemption timer, or Twitch's own queue — never a silent bot fulfil.
5. **Discovery is three explicit paths** (§1.2 — bulk import incl. the throttled background one, the onboarding
   seed, the EventSub lifecycle feed). There is no redemption-time auto-stub.
6. **Take control re-points the same row** at a recreated bot-owned reward and parks on a title conflict
   (`MIGRATION_PENDING_EXTERNAL_REMOVAL`) instead of failing; the next import finishes it.
7. **One service, one controller.** Reward lifecycle and the redemption queue both live in `IRewardService`; fulfil
   and refund are `reward:redemption:fulfill` and `reward:redemption:refund`, so a moderator can work the queue.

### 10. Redemption timers ("streamer does X for Y")

A reward with `TimerDurationSeconds` set is a **time-limited reward**: every redemption starts a `RedemptionTimer`
for that many seconds (clamped to a 24 h ceiling; `0` clears it). When the countdown completes the redemption is
marked FULFILLED on Twitch. That fulfil is **best-effort**: a read-only reward or a dead token logs a warning with the
Helix code and never undoes the completed timer.

**`RedemptionTimer`** (`RedemptionTimers`, tenant-scoped): `Id`, `BroadcasterId`, `RedemptionId` (unique with
`BroadcasterId`), `RewardId`, `RewardTitle`, `RedeemedByDisplayName`, `DurationSeconds`, `RemainingSeconds`,
`RunningSince?`, `Status` (`running | paused | completed | canceled` — `RedemptionTimerStatus`), `StartedAt`,
`UpdatedAt`. Remaining time is **clock-derived, never tick-decremented**: while running it is `RemainingSeconds`
minus the time since `RunningSince`; a pause folds the elapsed time into `RemainingSeconds` and clears
`RunningSince`. The row is therefore written only on state changes and a restart never loses a countdown. Terminal
rows stay as the channel's timer history.

**`IRedemptionTimerService`:** `StartAsync` (idempotent per redemption — an EventSub redelivery returns the existing
timer), `ListAsync` (active first, then recent terminal; `RemainingSeconds` is the live value at response time),
`PauseAsync`, `ResumeAsync`, `CompleteAsync` (marks it completed **and** fulfils the redemption), `CancelAsync`
(abandons without fulfilling — refunding stays the operator's separate call), `CompleteDueAsync` (the ticker's pass).
`RedemptionTimerDto` = `Id, RedemptionId, RewardId, RewardTitle, RedeemedBy, DurationSeconds, RemainingSeconds, Status,
StartedAt`. **`RedemptionTimerExpiryService`** ticks every 2 s and calls `CompleteDueAsync` so completion side effects
fire close to the moment they are due. Routes are in §5.

### 11. Watch streaks

Twitch's native watch-streak milestone arrives as EventSub `channel.chat.notification` with
`notice_type = watch_streak` and is translated by `ChatTranslators` into `WatchStreakReceivedEvent`
(`UserId, UserLogin, UserDisplayName, StreakMonths, ChannelPointsEarned, CustomMessage?`).

- **`WatchStreak`** (`WatchStreaks`, tenant-scoped, one row per `(BroadcasterId, UserId)`): `CurrentStreak`,
  `MaxStreak` (high-water mark), `LastSeenDate`, `UserDisplayName?`.
- **`WatchStreakProjection`** (`Name = "watch-streak"`) folds the event into the row (upsert, advance
  `CurrentStreak`, keep `MaxStreak` at the max); a reset clears the scope and a replay rebuilds it.
- **`WatchStreakHandler`** upserts the row live **and** runs the `engagement.watch_streak` event response — the same
  key the preset catalogue and dashboard expose, so a streamer's configured response reaches this real Twitch event.
  Variables: `user.id`, `user.login`, `user.name`, `streak.months`, `streak.points`, `streak.message`.
- Watch streaks are counted in the channel-viewer blast radius and the per-user data paths.

### 12. Extra events

Beyond the custom-reward topics, these Twitch topics are subscribed (`BotLifecycleService`), translated, and
published as bus events (so they are journaled and available to outbound webhooks and event responses):

- **`AutomaticRewardRedeemedEvent`** — `channel.channel_points_automatic_reward_redemption.add` (v2): Twitch's
  built-in rewards (`send_highlighted_message`, `random_sub_emote_unlock`, `celebration`, …). Carries
  `RedemptionId, UserId, UserLogin, UserDisplayName, RewardType, Cost, UnlockedEmoteId?, Message?`.
- **`CustomPowerUpRedeemedEvent`** — `channel.custom_power_up_redemption.add`: a streamer-defined Bits Power-up.
  Carries `RedemptionId, UserId, UserLogin, UserDisplayName, PowerUpId, PowerUpTitle, Bits, Status, UserInput?`.
- **`BitsUsedEvent`** — `channel.bits.use`: the unified Bits event covering cheers and Power-up redemptions
  (`Type` = `cheer` | `power_up`, `Bits`, `MessageText?`).
- **`RewardRedemptionUpdatedEvent`** — the `.update` topic (§3.4).
- **Reward state responses.** `RewardLifecycleHandler` compares the last-known local state with the incoming Twitch
  state and, on an actual flip only, dispatches the opt-in event responses `reward.paused`, `reward.resumed`,
  `reward.enabled`, `reward.disabled` (variables `reward`, `reward.id`, `cost`) through `IEventResponseExecutor`
  **after** persisting the sync — no handler-ordering race. A title- or cost-only update dispatches nothing.

### 13. Leaderboard

`GET /rewards/leaderboard` (`reward:read`) returns the **top 50 chatters ranked by message count** as
`LeaderboardEntryDto(Rank, UserId, InternalUserId?, DisplayName, Points)` — `Points` is the chat message count, not
channel points. It groups `ChatMessages` by user, sorts in memory (the SQLite EF provider cannot translate
`GroupBy` + ordered projection), and resolves display names and the internal `User.Id` (the key the analytics viewer
endpoint uses, so a leaderboard row can open that viewer's detail) by joining on `User.TwitchUserId`. It reads from
the controller's `IApplicationDbContext`, not a service.

### 14. Blast radius (delete)

Deleting a reward is `[DestructiveAction(HasCountedBlastRadius = true)]` (S-CONSEQ). The dashboard **must** call
`GET /rewards/{rewardId}/blast-radius` and render the result before the delete confirm can proceed.
`IRewardService.GetDeleteBlastRadiusAsync` returns a `BlastRadiusDto` of **real, counted** dependents:
`Redemptions` (with a sample of redeemer names) and `RedemptionTimers`, both keyed on `Reward.TwitchRewardId`
because they carry Twitch's reward UUID, not our row id. A reward never synced to Twitch has no `TwitchRewardId`, so
nothing can reference it — a verified zero, not a skipped check. `IsMinimum` is `false` (the total is exhaustive).
`NOT_FOUND` when the reward is not in this tenant. `DeleteAsync` itself deletes a manageable reward on Twitch first
and clears `TwitchRewardId` before the soft-delete, so the next sync cannot trip the
`(BroadcasterId, TwitchRewardId)` unique index.

### 15. Local kill switch

`Reward.IsEnabled = false` is the **bot-side kill switch** for a reward: `RewardRedeemedHandler` returns before any
bot behavior — no redemption timer, no bound pipeline, no `Response` text, no generic event response — even though
Twitch itself already granted the redemption (logged at debug). It is separate from Twitch's own pause state
(`IsPaused`, synced from the update feed, which makes Twitch stop accepting redemptions). For a manageable reward
`IsEnabled` is also a Twitch-facing field and is pushed to Helix on update; for a read-only reward it cannot be
changed through the bot (`FORBIDDEN`). A reward with **no** local row is unaffected — it falls through to the generic
event response.

## giveaways

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content; `Quotes` G.5, `NamedCounters` G.4); economy `economy-engagement.md` (`ICurrencyAccountService.PostLedgerEntryAsync`); pipeline `commands-pipelines.md` (`ICommandAction`/`ActionContext` §3.13, trigger kinds §4.1, `IPipelineExecutor`); chat `ChatController`; whisper send `ITwitchWhispersApi.SendWhisperAsync` (twitch-helix.md §3.2); crypto `gdpr-crypto.md` (`IFieldCipher` AEAD); community `community-dashboard.md` (active-viewer resolution); widgets `widgets-chat.md` (`IWidgetNotifier`); roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`/`PaginatedResponse<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **As-built (2026-09-30):** the entry, draw, redraw, claim-window, code-pool and fulfillment paths are built. **Not built — S065-remaining:** (1) the announce-mode chat line (a winner announcement in chat when a giveaway is drawn — `GiveawayDrawnEvent` is published, but nothing in chat says who won) and (2) the first-party `giveaway` overlay widget (§6). Each unbuilt part is marked where it appears and stays as the target design.

> **Why.** A purpose-built giveaway tool — keyword/active-viewer entry, eligibility filters, sub-luck weighting, multi-winner weighted draw, re-roll, winner history, and four prize-fulfillment modes (announce / currency / pipeline / **code-key pool**) — is a baseline on StreamElements/Streamlabs and was a corpus gap. Distinct from the economy's instant games and the live-games engine: this is a *campaign* (open → collect entries → draw winners → fulfill), not a per-play game.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Two entry modes** (`EntryMode`): **`keyword`** — viewers type the giveaway's keyword while it's open (one `GiveawayEntry` each); **`active_viewers`** — no entry needed, the draw pulls from recently-active chatters (resolved via `community-dashboard.md`). |
| D2 | **One active (`open`/`closed`-not-yet-drawn) giveaway per channel** — clear keyword, no contention. `OpenAsync` fails `GIVEAWAY_ALREADY_ACTIVE` otherwise. |
| D3 | **Eligibility is opt-in / default-everyone** (`EligibilityJson`): require-follower, require-sub, min-watch-minutes, min-account-age-days, min community standing. Empty = everyone (per the opt-in/default-deny rule). |
| D4 | **Weighting (sub-luck) default OFF** (`WeightingJson` null = 1 ticket each). When set, tickets scale by sub tier / role (e.g. `{sub_t1:2, sub_t3:4, vip:2}`). The broadcaster is **always** excluded from winning; mods excluded iff `ExcludeModerators`. |
| D5 | **Four prize modes** (`PrizeMode`, owner-selected all four): **`announce`** (draw + name only; the in-chat winner line is **not built — S065-remaining**); **`currency`** (fixed `PrizeCurrencyAmount` or `PrizeFromPot` = the summed entry costs, credited via economy); **`pipeline`** (run `PrizePipelineId` once per winner — grant/whisper/TTS/webhook, anything the engine does); **`code_pool`** (each winner gets a unique unused code from a `GiveawayCodePool`, delivered by **direct message** on the winner's platform). **Value-out gate (same rule as `economy-engagement.md` §3.5 / `economy-engagement.md` D8):** a `code_pool` prize has real-world value, so a `code_pool` giveaway with `EntryCost > 0` (points buy a chance at value-out = gambling) is refused at create/update (`VALUE_OUT_PAID_ENTRY`) unless the broadcaster explicitly sets **`Requires18Plus = true`** on that giveaway. With `Requires18Plus` on, `EnterAsync` requires the entrant to have granted age consent through `IAgeConsentService.HasGrantedAsync` (`AGE_CONSENT_REQUIRED` when not). The gate is a per-giveaway flag, not a channel-level toggle; free-entry `code_pool` giveaways carry no gate and ignore the flag. `currency`/`announce`/`pipeline` prizes stay fun-money (zero value-out) and are ungated. |
| D6 | **Codes are secrets.** `GiveawayCode.CodeCipher` is **AEAD-encrypted via `IFieldCipher`** ([PII-shred]); the plaintext is **never** returned by a list/read API (masked), only delivered to the winner by direct message through `IPlatformDirectMessageSender` (platform-generic; Twitch = Helix whispers, Kick/YouTube/X = their DM surface where it exists). Where the winner's platform has no DM capability (`CAPABILITY_UNSUPPORTED`) or the send fails (platform restriction), the code stays assigned and **is revealed to the broadcaster in winner history** for manual relay — never lost, never leaked to others. |
| D7 | **Optional claim window** (`ClaimWindowMinutes`, null = none): a drawn winner must respond within the window or auto-`forfeited` → re-roll. |
| D8 | **Pipeline + redemption driven.** `open_giveaway` / `draw_giveaway` / `enter_giveaway` actions let a command, timer, or channel-point redemption open a giveaway or enter the triggering viewer. `GiveawayDrawnEvent` fires per draw. |
| D9 | **Schema additions (Domain G):** **G.6 `Giveaway`**, **G.7 `GiveawayEntry`**, **G.8 `GiveawayWinner`**, **G.9 `GiveawayCodePool`**, **G.10 `GiveawayCode`**. Economy delta: `EntryType` enum gains `spend_giveaway` / `earn_giveaway`. |

### 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter (except append-only winners), `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`Giveaway`** | **G.6 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Title string(140)`; `EntryMode string(20)` **[VC:enum]** (`keyword`\|`active_viewers`); `Keyword string(50)?`; `EntryCost long?` (loyalty points; null/0 = free); `MaxEntriesPerUser int` (default 1); `EligibilityJson text?` **[VC:JSON]**; `WeightingJson text?` **[VC:JSON]**; `WinnerCount int` (default 1); `ExcludeModerators bool`; `ClaimWindowMinutes int?`; `PrizeMode string(20)` **[VC:enum]** (`announce`\|`currency`\|`pipeline`\|`code_pool`); `PrizeCurrencyAmount long?`; `PrizeFromPot bool`; `PrizePipelineId Guid?` FK→`Pipelines.Id`; `PrizeCodePoolId Guid?` FK→`GiveawayCodePool.Id`; `Requires18Plus bool` (default false — the value-out gate, D5); `Status string(20)` **[VC:enum]** (`draft`\|`open`\|`closed`\|`drawn`\|`archived`); `OpenedAt/ClosesAt/DrawnAt DateTime?` (`ClosesAt` = when the giveaway actually closed — stamped by a manual `CloseAsync` or the auto-close sweep — a lifecycle record, not a target); `ScheduledCloseAt DateTime?` (optional auto-close target set at create/update, must be strictly in the future; `GiveawayAutoCloseWorker` closes any `open` giveaway once it passes, exactly like a manual close; null = manual close only); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(BroadcasterId, Status)`. |
| **`GiveawayEntry`** | **G.7 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `GiveawayId Guid` FK→`Giveaway.Id` Index; `ViewerUserId Guid` FK→`Users.Id`; `Provider string(20)` **[VC:enum `Platform`]** + `ProviderUserId string(100)` **[PII-hash]** (platform connection the entry arrived on); `ViewerTwitchUserId string(50)?` **[PII-hash]** (nullable Twitch projection); `TicketCount int` (weighted, D4); `EntryCostLedgerEntryId long?` (if paid); `EnteredAt DateTime`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(GiveawayId, ViewerUserId)`. |
| **`GiveawayWinner`** | **G.8 (NEW)** `[APPEND-ONLY]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `GiveawayId Guid` FK Index; `ViewerUserId Guid` FK→`Users.Id`; `Provider string(20)` **[VC:enum `Platform`]** + `ProviderUserId string(100)` **[PII-hash]** (the platform the winner is messaged on); `ViewerTwitchUserId string(50)?` **[PII-hash]** (nullable Twitch projection); `DrawnAt DateTime`; `Status string(20)` **[VC:enum]** (`drawn`\|`claimed`\|`forfeited`\|`redrawn`); `IsRedraw bool`; `AssignedCodeId Guid?` FK→`GiveawayCode.Id`; `FulfillmentLedgerEntryId long?` (currency payout); `WhisperDelivered bool?` (code mode). **Index** `(GiveawayId)`, `(BroadcasterId, DrawnAt)`. |
| **`GiveawayCodePool`** | **G.9 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `Name string(100)`; `Description string(300)?`; `CreatedAt/UpdatedAt/DeletedAt`. |
| **`GiveawayCode`** | **G.10 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `CodePoolId Guid` FK→`GiveawayCodePool.Id` Index; `CodeCipher text` **[PII-shred]** (AEAD via `IFieldCipher`, D6 — never plaintext at rest or in reads); `Label string(100)?`; `Status string(20)` **[VC:enum]** (`available`\|`assigned`\|`delivered`\|`revoked`); `AssignedWinnerId Guid?` FK→`GiveawayWinner.Id`; `AssignedAt DateTime?`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(CodePoolId, Status)`. |

**Adjacent (used, owned elsewhere):** `CurrencyAccount`/`CurrencyLedgerEntry` (economy — entry-cost debit `spend_giveaway`, currency-prize credit `earn_giveaway`); `Pipelines` (pipeline prize); `Users` (every entrant is a get-or-create User — no fabricated entries).

### 2. Domain events

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record GiveawayOpenedEvent : DomainEventBase
{
    public required Guid GiveawayId { get; init; }
    public required string EntryMode { get; init; }
    public string? Keyword { get; init; }
}

public sealed record GiveawayDrawnEvent : DomainEventBase
{
    public required Guid GiveawayId { get; init; }
    public required IReadOnlyList<Guid> WinnerUserIds { get; init; }
    public required int EntryCount { get; init; }
    public required string PrizeMode { get; init; }
}
```

### 3. Service interfaces

Namespace `NomNomzBot.Application.Giveaways`. All returns `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Giveaways/`.

#### 3.1 `IGiveawayService`

```csharp
public interface IGiveawayService
{
    Task<Result<GiveawayDto>> CreateAsync(Guid broadcasterId, UpsertGiveawayRequest request, CancellationToken ct = default);
    Task<Result<GiveawayDto>> UpdateAsync(Guid broadcasterId, Guid giveawayId, UpsertGiveawayRequest request, CancellationToken ct = default);  // draft/closed only
    Task<Result> DeleteAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);
    Task<Result<PagedList<GiveawayDto>>> ListAsync(Guid broadcasterId, GiveawayFilter filter, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<GiveawayDto>> GetAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);

    // Opens for entries (D2 single-active guard); publishes GiveawayOpenedEvent; starts keyword matching (keyword mode).
    Task<Result<GiveawayDto>> OpenAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);
    Task<Result<GiveawayDto>> CloseAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);   // stop accepting entries

    // A viewer joins (keyword listener or enter_giveaway action): eligibility (D3) + dedup (Unique) + MaxEntriesPerUser;
    // debits EntryCost via PostLedgerEntryAsync (spend_giveaway) when set → INSUFFICIENT_FUNDS; computes TicketCount (D4).
    Task<Result<GiveawayEntryDto>> EnterAsync(Guid broadcasterId, Guid giveawayId, Guid viewerUserId, CancellationToken ct = default);

    // Entries so far, newest first, paginated — lets the broadcaster inspect who has entered before drawing.
    Task<Result<PagedList<GiveawayEntryDto>>> GetEntriesAsync(Guid broadcasterId, Guid giveawayId, PaginationParams pagination, CancellationToken ct = default);

    // Draws WinnerCount distinct winners with a CSPRNG weighted by TicketCount, from GiveawayEntries (keyword) or the
    // eligible active-viewer set (active_viewers); excludes broadcaster (+ mods if set). Fulfills per PrizeMode (§4),
    // appends GiveawayWinner rows, publishes GiveawayDrawnEvent, sets Status=drawn. One IUnitOfWork tx.
    Task<Result<IReadOnlyList<GiveawayWinnerDto>>> DrawAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);

    // Replaces one winner (forfeit/absent): marks it redrawn, draws a replacement excluding all prior winners,
    // re-runs fulfillment for the replacement (reassign code / re-credit / re-run pipeline).
    Task<Result<GiveawayWinnerDto>> RedrawAsync(Guid broadcasterId, Guid giveawayId, Guid winnerId, CancellationToken ct = default);

    Task<Result<PagedList<GiveawayWinnerDto>>> GetWinnersAsync(Guid broadcasterId, Guid giveawayId, PaginationParams pagination, CancellationToken ct = default);

    // Real, counted blast radius of deleting the giveaway (S-CONSEQ); the dashboard renders it before the delete confirm.
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(Guid broadcasterId, Guid giveawayId, CancellationToken ct = default);
}
```

#### 3.2 `IGiveawayCodePoolService` (secret-safe code pools — D6)

```csharp
public interface IGiveawayCodePoolService
{
    Task<Result<CodePoolDto>> CreatePoolAsync(Guid broadcasterId, CreateCodePoolRequest request, CancellationToken ct = default);
    Task<Result<CodePoolDto>> AddCodesAsync(Guid broadcasterId, Guid poolId, AddCodesRequest request, CancellationToken ct = default);  // bulk; AEAD-encrypts each (D6)
    Task<Result<PagedList<CodePoolDto>>> ListPoolsAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<CodePoolDetailDto>> GetPoolAsync(Guid broadcasterId, Guid poolId, CancellationToken ct = default);   // codes MASKED (label + last4 + status), never plaintext
    Task<Result> DeletePoolAsync(Guid broadcasterId, Guid poolId, CancellationToken ct = default);
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(Guid broadcasterId, Guid poolId, CancellationToken ct = default);  // counted dependents shown before DeletePoolAsync (S-CONSEQ)
    Task<Result<string>> RevealAssignedCodeAsync(Guid broadcasterId, Guid winnerId, CancellationToken ct = default); // broadcaster-only fallback when whisper failed (D6); decrypts for manual relay
}
```

`GiveawayDto` carries `Requires18Plus` and `ScheduledCloseAt` beside the config fields, and `UpsertGiveawayRequest` accepts both (defaults `false` / `null`). `GiveawayEntryDto(Id, GiveawayId, ViewerUserId, ViewerDisplayName, TicketCount, EnteredAt)`. `CodePoolDto(Id, Name, Description, Total, Available, Assigned)`; `AddCodesRequest(IReadOnlyList<CodeInput> Codes)` where `CodeInput(string Code, string? Label)`; reads never echo `Code`.

### 4. Draw & fulfillment flow

`DrawAsync` (one `IUnitOfWork` tx):
1. Build the candidate set — `keyword`: the giveaway's `GiveawayEntry` rows; `active_viewers`: the eligible recently-active chatters (community service). Re-apply eligibility; expand by `TicketCount` into a weighted pool; remove the broadcaster (+ mods if `ExcludeModerators`) and any already-drawn winner.
2. Pick `WinnerCount` distinct winners with a CSPRNG over the weighted pool.
3. **Fulfill per `PrizeMode`:**
   - `announce` — record only; the winner name surfaces via `GiveawayDrawnEvent` (a pipeline/built-in announces it). **The built-in chat announcement line is not built — S065-remaining.**
   - `currency` — credit each winner `PrizeCurrencyAmount`, or (if `PrizeFromPot`) the summed `EntryCost` pot split per the rules, via `PostLedgerEntryAsync` (`earn_giveaway`); store `FulfillmentLedgerEntryId`.
   - `pipeline` — enqueue `PrizePipelineId` once per winner (`IPipelineExecutor`, fire-and-forget, winner bound as the triggering user).
   - `code_pool` — atomically claim one `available` code from `PrizeCodePoolId` per winner (`→ assigned`, `AssignedWinnerId` set), **direct-message** the decrypted code to the winner via `IPlatformDirectMessageSender.SendAsync(broadcasterId, providerUserId, message, ct)` — the sender is picked by the winner's `Provider` from the multi-bound set (each sender declares `string Provider { get; }`; there is no router service). Only the Twitch impl exists today (`TwitchWhisperDirectMessageSender` → `ITwitchWhispersApi.SendWhisperAsync`); on success `→ delivered`, `WhisperDelivered=true`; on failure or `CAPABILITY_UNSUPPORTED` (platform has no DM) leave `assigned`, `WhisperDelivered=false` (broadcaster reveals it via §3.2, D6). Fails `CODE_POOL_EXHAUSTED` if fewer codes than winners (drawn winners without a code are flagged, not silently dropped).
4. Append `GiveawayWinner` rows, `Status=drawn` (or `claimed` if no claim window), publish `GiveawayDrawnEvent`, set the giveaway `Status=drawn`.

A `ClaimWindowMinutes` giveaway arms a per-winner timer (`IRunOnceGuard`-guarded sweep); unclaimed → `forfeited`, eligible for `RedrawAsync`.

**Economy delta (owner `economy-engagement.md`):** `EntryType` enum gains `spend_giveaway` (entry cost) and `earn_giveaway` (currency prize / pot payout) — the ledger primitive is unchanged.

### 5. Pipeline actions

`ICommandAction` (canonical contract). Registered `Transient`. Floors per §6.

| Type | Config | Behavior |
|---|---|---|
| `open_giveaway` | `giveaway_id` | `OpenAsync`. Lets a command/timer open a prepared giveaway. Fails closed if one is already active (D2). |
| `draw_giveaway` | `giveaway_id?` (null = the active one) | `DrawAsync`. |
| `enter_giveaway` | `giveaway_id?` (null = active) | `EnterAsync` for the triggering viewer — so a channel-point redemption can be "redeem to enter." Fails closed if no active giveaway / ineligible. |

In-chat keyword entry (the common path) is matched by the engine's keyword listener while a `keyword`-mode giveaway is `open` — not a per-giveaway command.

### 6. REST surface

Controllers `GiveawaysController` `[Route("api/v{version:apiVersion}/giveaways")]` and `GiveawayCodePoolsController` `[Route("api/v{version:apiVersion}/giveaways/code-pools")]`. `[Authorize]`; Gate-2 keys. Cells `<plane> / <Role> · action:key`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/` | `GiveawayFilter`+`PageRequestDto` | `PaginatedResponse<GiveawayDto>` | management / Moderator · `giveaways:read` |
| POST | `/` | `UpsertGiveawayRequest` | `StatusResponseDto<GiveawayDto>` | management / Moderator · `giveaways:write` |
| GET | `/{id}` | — | `StatusResponseDto<GiveawayDto>` | management / Moderator · `giveaways:read` |
| PUT | `/{id}` | `UpsertGiveawayRequest` | `StatusResponseDto<GiveawayDto>` | management / Moderator · `giveaways:write` |
| DELETE | `/{id}` | — | `StatusResponseDto` | management / Moderator · `giveaways:write` |
| POST | `/{id}/open` | — | `StatusResponseDto<GiveawayDto>` | management / Moderator · `giveaways:write` |
| POST | `/{id}/close` | — | `StatusResponseDto<GiveawayDto>` | management / Moderator · `giveaways:write` |
| POST | `/{id}/draw` | — | `StatusResponseDto<IReadOnlyList<GiveawayWinnerDto>>` | management / Moderator · `giveaways:write` |
| POST | `/{id}/winners/{winnerId}/redraw` | — | `StatusResponseDto<GiveawayWinnerDto>` | management / Moderator · `giveaways:write` |
| GET | `/{id}/entries` | `PageRequestDto` | `PaginatedResponse<GiveawayEntryDto>` | management / Moderator · `giveaways:read` |
| GET | `/{id}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `giveaways:read` |
| GET | `/{id}/winners` | `PageRequestDto` | `PaginatedResponse<GiveawayWinnerDto>` | management / Moderator · `giveaways:read` |
| GET | `/{id}/winners/{winnerId}/code` | — | `StatusResponseDto<string>` | management / Broadcaster · `giveaways:codes:write` |
| GET | `/code-pools` | `PageRequestDto` | `PaginatedResponse<CodePoolDto>` | management / Broadcaster · `giveaways:codes:write` |
| POST | `/code-pools` | `CreateCodePoolRequest` | `StatusResponseDto<CodePoolDto>` | management / Broadcaster · `giveaways:codes:write` |
| GET | `/code-pools/{poolId}` | — | `StatusResponseDto<CodePoolDetailDto>` (masked) | management / Broadcaster · `giveaways:codes:write` |
| GET | `/code-pools/{poolId}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Broadcaster · `giveaways:codes:write` |
| POST | `/code-pools/{poolId}/codes` | `AddCodesRequest` | `StatusResponseDto<CodePoolDto>` | management / Broadcaster · `giveaways:codes:write` |
| DELETE | `/code-pools/{poolId}` | — | `StatusResponseDto` | management / Broadcaster · `giveaways:codes:write` |

Seed `giveaways:read` (Moderator), `giveaways:write` (Moderator), `giveaways:codes:write` (Broadcaster — code pools hold valuable secrets) in `roles-permissions.md`.

The `/{id}/winners/{winnerId}/code` route is served by `GiveawayCodePoolsController` under an absolute `/giveaways/...` path. Both `/blast-radius` routes and both `DELETE` routes are `[DestructiveAction(HasCountedBlastRadius = true)]`.

**Overlay — not built (S065-remaining):** a first-party **`giveaway`** widget (entrant count, draw spin, winner reveal) is the target design for the widgets OOTB catalogue, driven by `IWidgetNotifier.SendWidgetEventAsync` (`EventType="giveaway.opened|entered|drawn"`). No such widget or `giveaway.*` widget event exists yet.

### 7. DI registration

There is no `AddGiveaways()` extension. Registration lives in the shared Infrastructure `DependencyInjection.cs` and its assembly scans: `IGiveawayService` → `GiveawayService` and `IGiveawayCodePoolService` → `GiveawayCodePoolService` bind by the `I<X>Service` convention (Scoped; the pool service depends on the token protector for AEAD); `IGiveawayFulfillment` → `GiveawayFulfillment` is registered explicitly (Scoped — DbContext + ledger + pipeline engine + DM senders + protector; the engine is resolved lazily to avoid a DI cycle); `GiveawayKeywordListener` is an auto-discovered `IEventHandler<>` over the canonical chat fact (one generic listener, cross-platform; it also marks a drawn winner `claimed` when they speak inside the claim window); `GiveawayAutoCloseWorker` (closes giveaways past `ScheduledCloseAt`) and `GiveawayClaimSweepWorker` (forfeits unclaimed winners) ride the `AddHostedWorkers` assembly scan; the three pipeline actions are auto-discovered `ICommandAction`s; `IPlatformDirectMessageSender` is multi-bound per platform (Twitch only today). Code whisper via the existing `ITwitchWhispersApi.SendWhisperAsync(Guid fromUserId, string toTwitchUserId, string message)` (Helix Send Whisper — the sender is the tenant identity passed as `fromUserId`, resolved internally to `from_user_id` and sent on that identity's own user token with `user:manage:whispers` pre-checked; rate-limited — failures fall back to broadcaster reveal, D6).

### 8. Testing — prove behavior

- **Entry** — `EnterAsync` enforces eligibility (an ineligible viewer is rejected with the reason), dedups via the unique key, caps at `MaxEntriesPerUser`, debits `EntryCost` (`spend_giveaway`, `INSUFFICIENT_FUNDS` when broke), and assigns the weighted `TicketCount` from `WeightingJson` (a T3 sub gets the configured multiple; unweighted = 1).
- **Draw** — picks exactly `WinnerCount` **distinct** winners, never the broadcaster, weighted by tickets (statistical over many runs), and writes one `GiveawayWinner` per winner; `GiveawayDrawnEvent` carries the right ids + count.
- **Code pool** — each winner gets a **unique, previously-`available`** code (`→ delivered` on whisper success, `assigned`+`WhisperDelivered=false` on failure); a code is **never** reused across winners/giveaways; `GetPoolAsync` returns codes **masked** (assert no plaintext); a pool with fewer codes than winners returns `CODE_POOL_EXHAUSTED` and flags the un-coded winners (not silent).
- **Currency pot** — `PrizeFromPot` credits the winner the **summed** entry costs (assert the ledger entry amount = Σ `EntryCost`).
- **Re-roll** — `RedrawAsync` forfeits the target, draws a replacement excluding **all** prior winners, and re-fulfills (new code assigned / new credit / pipeline re-run).
- **Claim window** — an unclaimed winner past `ClaimWindowMinutes` is `forfeited` and re-drawable; the sweep is idempotent under `IRunOnceGuard`.
- **Secret custody** — `CodeCipher` is AEAD ciphertext at rest; no API path returns plaintext except the broadcaster-gated `RevealAssignedCodeAsync` / `/code` endpoint.

### 9. Decisions (resolved)

Two entry modes — keyword + active-viewers (D1); one active giveaway per channel (D2); opt-in eligibility (D3); default-off sub-luck weighting, broadcaster always excluded (D4); four prize modes incl. secret-safe code pools (D5/D6); optional claim window (D7); pipeline/redemption driven via three actions (D8); schema deltas G.6–G.10 + economy `EntryType` `spend_giveaway`/`earn_giveaway` (D9). Codes AEAD-encrypted, whisper-delivered, broadcaster-reveal fallback; winner history append-only.

## engagement

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content); pipeline `commands-pipelines.md` (trigger kinds §4.1, `ITemplateEngine`); chat (the decorated `channel.chat.message` stream — `widgets-chat.md`); streams `stream-admin.md` (current live session); platform `platform-conventions.md` (`IEventBus`); roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **Why.** "Welcome a first-time chatter", "shout out a returning regular", "reward a 50-stream watch streak" is the auto-greeting/loyalty-recognition layer every serious bot ships (StreamElements, Wizebot, Mix It Up) and the corpus had no *detect → act* layer over viewer activity. This subsystem detects three engagement moments from the chat stream (plus relays a fourth, Twitch's own modiversary notice) and fires them as **pipeline triggers**, so the streamer attaches whatever response they want (a message, bonus points, a TTS welcome). It owns the small per-viewer state needed to detect them; it adds no greeting *policy* — the pipeline decides. Fits the project's "personality is a core value" line.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Four trigger moments**, each a pipeline trigger kind. Three are **bot-detected from chat**: **`engagement.first_time_chatter`** (a viewer's first-ever message in this channel), **`engagement.returning_chatter`** (their first message *this stream*, having chatted before), **`engagement.watch_streak`** (they hit a configured consecutive-stream milestone). The fourth is **relayed from Twitch, not computed**: **`engagement.modiversary`** (a moderator's anniversary of moderating this channel — EventSub `channel.chat.notification`, `notice_type=modiversary`, translated by `ChannelChatNotificationTranslator` into `ModiversaryReachedEvent`; `Months` comes from Twitch's typed `modiversary.months`). The broadcaster's own notice and `shared_chat_modiversary` (another channel's mod) are ignored. Modiversary has no `EngagementConfig` toggle and no state row — it fires whenever a bound response exists. |
| D2 | **No greeting policy here — pure triggers.** The subsystem fires the event; the bound pipeline does the greeting/reward. Event fields surface as `{{engagement.*}}` / `{{viewer.*}}` vars. |
| D3 | **Self-contained streak counter.** Engagement owns `ViewerEngagementState.ConsecutiveStreams` — incremented when a viewer is first seen in a *new* stream after being seen in the *previous* one, reset when they miss a stream. It does not depend on analytics (avoids a cross-spec read on the chat hot path). |
| D4 | **Dedup + opt-in.** Each chat-detected moment fires **once per viewer per stream** (greet-dedup via `LastGreetedStreamSessionId`); a per-channel `GreetCooldownSeconds` rate-limits bursts. Every trigger is **off by default** (`EngagementConfig`) — opt-in per the default-deny rule. |
| D5 | **Schema additions (Domain G):** **G.11 `EngagementConfig`** (per channel), **G.12 `ViewerEngagementState`** (per channel+viewer). |

### 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`EngagementConfig`** | **G.11 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` **Unique** (one per channel); `FirstTimeChatterEnabled bool` (default false); `ReturningChatterEnabled bool` (default false); `WatchStreakEnabled bool` (default false); `StreakMilestonesJson text?` **[VC:JSON]** (`int[]`, e.g. `[5,10,25,50,100]`, or empty = every stream); `GreetCooldownSeconds int` (default 5); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. |
| **`ViewerEngagementState`** | **G.12 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `ViewerUserId Guid` FK→`Users.Id`; `ViewerTwitchUserId string(50)` **[PII-hash]**; `FirstChatAt DateTime`; `LastChatAt DateTime`; `LastSeenStreamSessionId Guid?` (the stream they last chatted in); `LastGreetedStreamSessionId Guid?` (dedup, D4); `ConsecutiveStreams int` (D3); `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, ViewerUserId)`. |

A "stream session" id is the current live `Stream` row (`stream-admin.md`), resolved by `ILiveWindowResolver`; there is none when offline.

**Live-only rule.** The three chat-detected moments fire **only while live**: `EngagementChatActivityHandler` returns without touching state when no stream covers the message's timestamp. **Muted/shadowbanned skip:** a chatter with a bot-side moderation standing (J.12, `ModerationStandingFor`) triggers no engagement moment and no state update. Both checks run before the viewer lookup; a channel with no trigger enabled exits after one config read. Neither rule applies to `engagement.modiversary` (it is not chat-detected).

### 2. Domain events (→ pipeline triggers)

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`; consumed by the trigger sources (§4).

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record FirstTimeChatterDetectedEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
}

public sealed record ReturningChatterDetectedEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required int DaysSinceLastSeen { get; init; }
}

public sealed record WatchStreakMilestoneEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required int StreakCount { get; init; }
}

// Relayed from Twitch (not bot-computed): no internal user Guid, the mod may have no Users row yet.
public sealed class ModiversaryReachedEvent : DomainEventBase
{
    public required string ViewerExternalUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required string ViewerLogin { get; init; }
    public required int Months { get; init; }
}
```

### 3. Service interface

Namespace `NomNomzBot.Application.Engagement`. Returns `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Engagement/`.

```csharp
public interface IEngagementService
{
    // The chat hot-path hook (called once per inbound decorated chat message, while live). Upserts
    // ViewerEngagementState in one tx and fires at most one engagement event per the rules (D1/D3/D4):
    //  • no prior row              → FirstTimeChatterDetectedEvent
    //  • prior row, new stream      → ReturningChatterDetectedEvent (+ streak update; milestone → WatchStreakMilestoneEvent)
    //  • same stream / on cooldown  → state update only, no event
    // No-op (fast return) when the matching trigger is disabled in EngagementConfig.
    Task<Result> OnChatActivityAsync(Guid broadcasterId, EngagementSignal signal, CancellationToken ct = default);

    Task<Result<EngagementConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<EngagementConfigDto>> UpdateConfigAsync(Guid broadcasterId, UpdateEngagementConfigRequest request, CancellationToken ct = default);
}

public sealed record EngagementSignal(Guid ViewerUserId, string ViewerTwitchUserId, string DisplayName, Guid? CurrentStreamSessionId, DateTime At);
public sealed record EngagementConfigDto(bool FirstTimeChatterEnabled, bool ReturningChatterEnabled, bool WatchStreakEnabled, IReadOnlyList<int> StreakMilestones, int GreetCooldownSeconds);
public sealed record UpdateEngagementConfigRequest(bool FirstTimeChatterEnabled, bool ReturningChatterEnabled, bool WatchStreakEnabled, IReadOnlyList<int>? StreakMilestones, int GreetCooldownSeconds);
```

**Streak logic (D3):** on the first activity of a *new* `CurrentStreamSessionId`: if `LastSeenStreamSessionId` was the immediately-previous live session → `ConsecutiveStreams += 1`, else reset to `1`; if `ConsecutiveStreams` ∈ `StreakMilestones` (or milestones empty) → fire `WatchStreakMilestoneEvent`. "Immediately-previous" is resolved against the channel's stream-session order (`stream-admin.md`).

### 4. Pipeline triggers

Four `TriggerKind`s registered with the pipeline trigger registry (commands-pipelines §4.1): `engagement.first_time_chatter`, `engagement.returning_chatter`, `engagement.watch_streak`, `engagement.modiversary`. Each engagement domain event (§2) is matched to bound pipelines/event-responses by its own **trigger-source class** — `FirstTimeChatterTriggerSource`, `ReturningChatterTriggerSource`, `WatchStreakTriggerSource`, `ModiversaryTriggerSource` (`Infrastructure/Engagement/EventHandlers/EngagementTriggerSources.cs`). Each derives from `TwitchAlertHandlerBase<TEvent>`, so it logs to `ChannelEvents` and runs the configured `EventResponse` through `IEventResponseExecutor` (the one path every trigger source shares; dashboard replay re-runs the same vars). There is no single `EngagementTriggerSource`. Template vars: every source exposes `{{user}}`, `{{user.id}}`, `{{viewer.name}}`; plus `{{engagement.streak}}` (watch_streak), `{{engagement.daysSinceLastSeen}}` (returning_chatter), `{{engagement.months}}` and `{{engagement.years}}` (modiversary; whole years, or one decimal such as `7.5` — the template language has no arithmetic). No new pipeline *actions* — the greeting/reward is whatever actions the streamer wires (send_message, grant_currency, play_tts, …).

### 5. REST surface

Controller `EngagementController`, `[Route("api/v{version:apiVersion}/engagement")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/config` | — | `StatusResponseDto<EngagementConfigDto>` | management / Moderator · `engagement:read` |
| PUT | `/config` | `UpdateEngagementConfigRequest` | `StatusResponseDto<EngagementConfigDto>` | management / Moderator · `engagement:write` |

Seed `engagement:read` (Moderator), `engagement:write` (Moderator; default = floor, so it cannot be lowered) in `roles-permissions.md`. The trigger *bindings* themselves are ordinary pipeline/event-response config (gated by the pipeline editor's `pipelines:write`).

### 6. DI & testing

`NomNomzBot.Infrastructure/Engagement/DependencyInjection.cs` (`AddEngagement()`): `IEngagementService` → `EngagementService` (Scoped); `EngagementConfigRepository` + `ViewerEngagementStateRepository` (Scoped); the four trigger-source classes (§4, consume the §2 events). `OnChatActivityAsync` is invoked from the chat-message processing path (after decoration, `widgets-chat.md`) — a single call per message, guarded by the enabled-flags fast-path so a fully-disabled channel adds ~one cache read.

**Tests (prove behavior):** a viewer's **first-ever** message fires `FirstTimeChatterDetectedEvent` exactly once and creates the state row (a second message fires nothing); a first message in a **new** stream after a prior stream fires `ReturningChatterDetectedEvent` with the right `DaysSinceLastSeen` and increments `ConsecutiveStreams`; **consecutive** streams raise the streak and a configured milestone fires `WatchStreakMilestoneEvent`, while a **missed** stream resets it to 1; greet-dedup (`LastGreetedStreamSessionId`) and `GreetCooldownSeconds` suppress repeats within a stream; a disabled trigger fires **nothing** (state still updates).

### 7. Decisions (resolved)

Three engagement trigger moments (D1); pure triggers, no greeting policy (D2); self-owned streak counter, no analytics dependency (D3); once-per-viewer-per-stream dedup + cooldown, off by default (D4); schema deltas G.11 `EngagementConfig` + G.12 `ViewerEngagementState` (D5).

## drop-game

**Status:** decided 2026-10-08. Builds on `economy-engagement.md` (engine, `ILiveGame`, `GameSession`) and `widgets-chat.md` (row 12, `drop_game`). Replaces plan item S082. Benchmark: `benchmarks/drop-game.md` (every slice below comes from a row there).
**Owner words (2026-10-07):** "i like the drop game to be interchangable with other assets or versions, so make the logic generic and configurable and make the assets responsive and dynamically changable. for example i like a birds nest with an eagle that drops 'meat' (the user) to the nest... this is not now but needs to be prepared for" / "give the lucky feather holder more drop luck" / "look at PixelPush for their config options to see what we can onboard" / "do we calculate the random path with a seed or something? how do you intend to do this server side and how much would this cost saas?"

**Owner words (2026-11-27), verbatim:** "i told you to look at the source from godinggarden, and it does not work. the game needs to have a continuous cycle, the game is active for 90 (configurable) seconds and everyone can drop if they want, the game automatically closes after the 90 seconds after the first !drop command and then waits for the first new !drop command  (with a configurable rate limit before it can start again). the scores need to be counted across all streams to get a publicly accessible scoreboard per streamer and globally. everyone on twitch is familiar with https://www.pixelplush.dev/ so take what they do and apply our seeded luck option and make sure all their configuration options are there. as it stands using !drop does nothing in my overlay"

Items marked "default, owner may change" are open in `questions.md`; the default ships until the owner answers.

### 1. Split: game logic, theme pack, overlay

| Part | Owns | Never owns |
| --- | --- | --- |
| `DropGame` (`ILiveGame`, server) | spawn, seed, landing, score, luck, modes, payout | any pixel, image name, sound or colour |
| Theme pack (data) | art, sounds, anchors, motion style, labels | any rule, odds or payout |
| Overlay widget `drop_game` | animate a path from a seed, draw the pack, scale to the stage | deciding where a drop lands |

The logic reads only a `DropRules` record from `GameConfig.ConfigJson`; the pack is chosen by id and never read by the server except for its manifest `kind` and `stage` size. A new pack therefore needs no server edit and no new `ILiveGame`.

### 2. Server-seeded landing (answers: seed? server side? cost?)

Decision: yes, a seed. The server decides the result. The client only animates.

Per drop, in `DropGame.OnInputAsync`:

1. Draw a 64-bit `seed` from the CSPRNG (`IGameRandomizer`, new member `NextUInt64`). Production stays CSPRNG; tests use a fixed fake, so the same input gives the same seed.
2. Run a seeded generator (splitmix64 to seed xoshiro256**, integer math only) over the seed to get: spawn x, sway phases, wind gusts, and the landing offset `u` in [-1, 1].
3. Apply luck (section 6) to `u`, then `landingX = reflect(target + u * spread)`: a landing past 0 or 100 is folded back off the edge, never clamped (clamping piled landings on the edge). A `spread` setting below 10 is raised to 10. Score = `100 * (1 - |landingX - target| / halfWidth)` clamped to 0..100 (S-DROP-SCORING). The spawn is kept at least 20 track units sideways from the landing (section 11).
4. Send one frame `{kind:"drop", dropId, seed, spawnX, landingX, score, hit, startedAt, flightMs, user, image, boosted}` to the overlay.

The client builds its path from `seed` (cosmetic sway and wind only) and is forced through `spawnX` at t=0 and `landingX` at t=flightMs: path(t) = lerp(spawnX, landingX, ease(t)) + sway(seed, t) * envelope(t), with envelope(0) = envelope(1) = 0. A float difference between C# and TypeScript can only change the sway, never the landing. The client never reports a result back. Chat and payout use the server number.

Replay: the persisted row holds `seed`, config snapshot id and `landingX`. A test re-runs the generator from the seed and must get the same `landingX` (this is the audit and bug-report tool).

Measured per drop (2026-11-26, `DropCostTests`, 100,000 drops, release-agnostic debug test run): seeded flight 0.21 us CPU, frame JSON write 10.0 us CPU, wire frame 157 bytes. The table below is the older design estimate; the CPU and bytes rows are replaced by this line (both come in under the estimate).

Cost per drop (design estimate):

| Item | Value | How derived |
| --- | --- | --- |
| In-flight state in memory | about 200 bytes | seed 8 B, user id 16 B, name about 16 B, image ref about 40 B, times 16 B, landing 4 B, plus object overhead |
| Wire frame | about 250 bytes JSON | one frame per drop, one per round result |
| CPU on the server | about 20 microseconds | one PRNG init and about 8 draws (under 2 us), JSON write about 5 us, hub send about 10 us |
| Persisted row (`GamePlay`) | about 150 bytes | seed, landing, score, stake, payout |
| Server physics loop | none | the server does not simulate frames |

At 100 channels x 50 drops per hour = 5,000 drops/hour = 1.4 drops/second:
- CPU: 1.4 x 20 us = about 28 us per second, which is 0.003% of one core.
- Memory: a flight lasts about 8 s, so about 11 drops in flight = about 2 KB for all channels.
- Egress: 5,000 x 250 B = 1.25 MB/hour = 30 MB/day = about 0.9 GB/month.
- Storage: 5,000 x 150 B = 750 KB/hour = 18 MB/day = 6.6 GB/year; keep detail rows 90 days (about 1.6 GB), then keep only a per-player best score.
- Money: the increment is below the noise of the base host. The drop game needs no extra server, no tick loop and no extra service. The cost grows in a straight line with drops; 10x the drops is 10x of the numbers above, still not a sizing factor.
- Rejected: simulating physics on the server at 60 Hz. It costs a tick loop per channel and gives no fairness gain, because the outcome is already server-decided.

SaaS note: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. The numbers above apply equally to a self-hosted box.

### 3. Game rules (all configurable, `DropRules`)

Stored in `GameConfig.ConfigJson` (`drop_game` row, `GameService.cs:59`). All keys have in-code defaults and are validated on save; none is baked into the pack.

| Key | Meaning | Default | In PixelPlush |
| --- | --- | --- | --- |
| `mode` | single, group, queue, raid | single | yes (see section 5) |
| `spread` | half width of the landing range, in stage units | 960 | no |
| `target_x` | fixed target position, or `random` | random | yes |
| `win_radius` | stage units counted as a hit | 10 percent of spread | no (score only) |
| `flight_ms` | drop time from spawn to land | 8000 | no |
| `payout_multiplier` | existing column | 2 | no |
| `luck` | section 6 | see there | no |
| `physics` | wind amount, sway amount, collisions on/off | wind 0.4, sway 0.5, collisions off | partly (PenguinDrop windyFloat) |

### 4. Theme packs

A pack is a folder (or gallery bundle) with `pack.json` plus assets. It is a widget-gallery item of kind `drop-pack` (first-party packs ship in the repo; community packs go through gallery review like any widget).

`pack.json`:
- `id`, `name`, `version`, `kind: "drop"`, `author`, `license`, `credits[]`.
- `stage`: reference stage `{w:1920, h:1080}`. All coordinates are in stage units.
- `motion`: `carrier` = `attached` (parachute on the item), `flyover` (a carrier crosses and releases), or `none` (item falls bare); `releaseAt` for flyover; `sway`, `windSensitivity`.
- `slots` (each: `src` svg or png @2x, `anchor`, `size`, optional `z`):
  - `background`, `foreground` (optional layers; PixelPlush BACKGROUND and CLOUDS map here)
  - `carrier` (parachute, eagle)
  - `payload` (frame the viewer image sits in: a plain circle, a piece of meat)
  - `target` (grass target, nest) with `hitbox` = the scoring band
  - `landed` (what remains: seedling that grows with score, a catch in the nest) with `growWithScore`
  - `effects[]` (splash, feathers) and `sounds{ spawn, land, hit, miss }`
- `labels`: name tag style, font, colour tokens.

Shipped packs:
1. `parachute` (default): carrier `attached` parachute, payload = viewer image, target = grass band, landed = seedling that grows with score. This is the SeedlingDrop and PixelPlush Parachute shape.
2. `eagle-nest` (prepared by S-DROP-PACK-EAGLE): carrier `flyover` = an eagle that enters from the side, flies to the server's `spawnX` and releases; payload = meat shape holding the viewer image; target = nest at `target_x`; landed = meat in the nest, a miss = meat falls past with a small splash or thud. Same rules, same frames, different `pack.json` and art. No server code differs.

Swap: the channel setting `pack_id` changes in the dashboard. The server pushes `pack.changed {packId, manifestUrl}` over the existing widget event channel. The overlay preloads the new manifest and assets in the background and swaps at the next idle moment (no drop in flight); no reload and no new browser-source URL. A pack that fails to load keeps the old one and reports the error to the dashboard inbox. Pack assets are served through the widget asset route; an uninstalled pack falls back to `parachute`.

### 5. Responsive assets and play modes

Responsive: the overlay draws into the stage (1920x1080 units) and scales by `min(width/1920, height/1080)` (fit) or `max(...)` (fill, a pack setting). A `ResizeObserver` rescales live; there is no pixel constant in the widget code. Text uses stage units. SVG is preferred; PNG must be @2x. Check: a 1280x720 and a 3840x2160 browser source show the same layout.

Round cycle (owner decision 2026-11-27, replaces the old `single` and `group` modes):
- No round runs. The first chat `!drop` opens a round by itself and that drop flies at once. No mod starts it.
- The round stays open `round_s` seconds (default 90). Every viewer may drop once in it. Each drop flies at once. A drop is free.
- The round closes by itself `round_s` after the first drop and the results frame is sent.
- After it closes, a `!drop` opens nothing until `restart_cooldown_s` (default 30) has passed. The next `!drop` after that opens the next round.
- A round opens only when the channel has an overlay that shows the `drop_game` widget, and the `drop_game` game is on. Placing the widget is the opt-in: the `drop_game` row is seeded on, and a channel seeded before the game existed gets the row on first use.
- The self-started round posts no "is open" and no summary line in chat. Scores in chat come from `announce_enabled` and the score commands (section 10).
- Engine: `LiveGameManifest.AutoStartOnInput`, `LiveGameTiming` (`round_s`, `restart_cooldown_s`), `LiveGameEngine.TryAutoStartAsync` under a per-channel start gate.

Other modes (`mode`):
- `queue`: mods use `!queuedrop` to collect and `!startdrop` to release (PixelPlush parity); `!resetdrop` cancels and refunds.
- `raid`: a raid starts a group round for `raid_window_s` (default 30).
- Triggers: chat command (`command`, default `!drop`), channel-point redemption (`redeem_cost`, group variant `redeem_group_cost`), bit cheer (`cheer_min_bits`). Drop arguments: emoji, `me` (avatar), channel emote. The server builds the image URL itself from fixed patterns only: the viewer's Twitch profile image, the Twitch emote CDN for an emote fragment of the message, and twemoji for an emoji. A viewer can never supply a URL, so there is no fetch proxy and no SSRF surface. (Decision 2026-11-27, replaces "the server fetches and caches the image": the overlay runs in the streamer's OBS, never in a viewer's browser, so a cache protected no viewer, and the chat and feather overlays already load the same CDN images.) The frame carries `image: { src, round }`; null means the pack's own payload art.

### 6. Luck boost (any stored value, Lucky Feather is one example)

Stoney, 2026-11-25, verbatim: "And the lucky feather is specific for my channel. So there needs to be a universal way to assign a certain stored value to increase the seed's chance of landing. Whatever, figure it out."

The boost is channel data, never a number or a key in code. No channel gets a luck source by default.

- Setting `luck.sources[]`, empty by default. Each entry is `{ label, kind, key, path, boost, badge }`:
  - `kind: "storage"`: a channel storage key (the store scripts and bundles write, `IScriptStorage`), and `path` is the JSON path in that value to a viewer id or a list of viewer ids. Example: the Lucky Feather bundle stores `feather.holder`, path `$.userId`.
  - `kind: "record"`: the viewer has a `Record` row of type `key` (optional `path` and expected value in its `Data`).
  - `kind: "role"`: the viewer has a platform role (`vip`, `subscriber`, `moderator`) or sub tier `key`.
  - `boost` 0 to 1. `badge` is an optional image ref drawn on the payload.
- A bundle that owns a stored value adds its own source on install and removes it on uninstall. Installing the Lucky Feather bundle adds `{label:"Lucky Feather", kind:"storage", key:"feather.holder", path:"$.userId", boost:0.25, badge:feather}`. That is how Stoney's channel gets it, and any channel that installs the bundle gets the same. Any streamer can add or edit an entry by hand in the drop settings form.
- Rule: at drop time the engine checks every source for the dropping viewer, adds the matching boosts, and caps the sum at `luck.max_boost` (default 0.6). The seeded offset is pulled toward the target: `u' = u * (1 - boost)`. The seed and RNG stream are unchanged, so replay stays exact (the persisted row holds `boostApplied` and the matched source labels).
- The frame carries `boosted:true` and the matched badges; the overlay draws them on the payload so the effect is visible to everyone (rule: consequences are visible).

### 7. State after an overlay reload (seed provider)

The overlay keeps no authority. On connect (and on every reconnect) it calls hub method `GetDropState`. The server answers from the live session snapshot (`GameSession.StateJson`, `economy-engagement.md` D9):
`{serverNow, packId, target, rules, flying:[{dropId, seed, spawnX, landingX, startedAt, flightMs, user, image, boosted}], landed:[{dropId, user, image, landingX, score}]}`. There is no on-stream leaderboard (section 11); scores live in section 10.
The client sets its clock offset from `serverNow`, recomputes each flying path from its `seed` at `t = serverNow - startedAt` (so the animation resumes mid-air at the right place), and redraws `landed`. Landed items persist for `landed_ttl_s` (default 90, PixelPlush refresh timer) or until `!cleardrop`. The seed is the state: nothing else has to be stored in the browser.

### 8. Settings mapped from PixelPlush

Source: Parachute Drop setup form, https://www.pixelplush.dev/twitch.html?type=parachute (read 2026-10-08).

| PixelPlush name | Meaning | PixelPlush default | Ours (key) |
| --- | --- | --- | --- |
| Twitch channel name | which channel the overlay serves | empty | yes (implicit: the widget is per channel) |
| Choose game | which game | Parachute Drop | yes (`drop_game` is one game; others are other `ILiveGame`s) |
| Choose theme | visual set | first in list | yes (`pack_id`) |
| Background | draw the backdrop | on | yes (pack slot `background`, `show_background`) |
| Clouds | draw the clouds | on | yes (pack slot `foreground`, `show_foreground`) |
| Hide until drop | overlay invisible when idle | off | yes (`hide_until_drop`, default on, matches drop_game.vue) |
| Score in chat | post the score to chat | off | yes (`announce_enabled`) |
| Chat announcement message format | text with USERNAME and POINTS | "USERNAME landed for POINTS!" | yes (`announce_template`, ours uses template variables, never a bare token) |
| Bit cheers | bit cheer starts a drop | off | yes (`cheer_min_bits`) |
| Enable drop via chat | allow the chat command | on | yes (`chat_enabled`) |
| Chat command | the command word | !drop | yes (`command`) |
| Sound volume | effects volume 0-100 | 25 | yes (`sound_volume`) |
| Notification volume | alert volume 0-100 | 25 | yes (`notification_volume`) |
| Channel point cost | redemption price | 0 (off) | yes (`redeem_cost`) |
| Channel point cheers | redemption cost, cheer variant | 0 | yes (`redeem_cheer_cost`) |
| Channel point group drop | redemption cost, group | 0 | yes (`redeem_group_cost`) |
| Refresh timer (secs) | landed items stay this long | 90 | yes (`landed_ttl_s`) |
| Time til ready (secs) | wait before the next round can open | 0 | yes (`restart_cooldown_s`, default 30) |
| (round length) | how long a round stays open | n/a | yes (`round_s`, default 90) |
| Raid drop timer (secs) | raid starts a drop | 0 (off) | yes (`raid_window_s`) |
| Group drop only | no single drops | off | yes (`mode = group`) |
| Set target pos (screen %) | fixed target position | empty (random) | yes (`target_x`) |
| Character picker (cake icons) | choose the dropped item | first | partly (`default_image`; per drop the viewer picks with arguments) |
| Premium add-on and bundle price | paid themes | n/a | no (paid theme market is not-doing, benchmark row) |

All of these live in one dashboard settings form built from the generic settings schema (`WidgetSettingsSchemaProvider`), saved to the `drop_game` `GameConfig`. Wording of labels comes from locale keys, not from code.

### 10. Scores across streams and public scoreboards (S-DROP-SCORES, S-DROP-BOARD)

- Every landed drop is stored with its score (2 decimals, PixelPlush shape), the viewer, the channel and the time. It is kept across streams. Both migration sets get the change.
- Public scoreboard per streamer and one global board, readable without sign-in. Periods: Recent 12 h, Recent 24 h, Weekly, Monthly, All time.
- Chat score commands: `!droptop`, `!drophigh` / `!dropbest`, `!droplow` / `!dropworst`, `!droprecent` (24 h). Cooldown 2 s.
- Mod commands from PixelPlush (`!queuedrop`, `!startdrop`, `!resetdrop`, `!cleardrop`) and every PixelPlush setting in section 8 land in S-DROP-CONFIG.

### 11. Game types, no on-stream board, spread of the drops (Step 2 of the overlay fix, 2026-11-27)

**Owner words (Stoney):** "the landing does not feel random, they all seem to land straight down"; remove the on-stream Drop leaderboard; one Drop Game widget with two types, Coding Garden and PixelPlush.

**Leaderboard removed.** The overlay draws no board, no board title ("Nailed it.", "Nobody hit it.", "Called off.") and no `boardAnchor`. A saved `boardAnchor` value is never read; it stays in the stored settings and does nothing. Kept: permanent scores (section 10), the public scoreboard page and API, the score chat commands, `announce_enabled`.

**Game type.** The widget setting `gameType` is `seedlingdrop` (Coding Garden) or `parachute` (PixelPlush). A missing value means `parachute`: the widget that exists today is PixelPlush. Widget ids do not change. The server logic, the frames and the scoring are the same for both types; only the overlay drawing and the type settings differ.

| Key | Shown for | Meaning | Default |
| --- | --- | --- | --- |
| `gameType` | both | the type picker | `parachute` |
| `hideAfterMs` | both | how long the finished round stays on screen | 12000 |
| `accentColor` | both | accent colour | channel colour |
| `pack_id` | PixelPlush | the PixelPlush theme pack. Legacy unprefixed key, kept so saved settings keep working | `parachute` |
| `seedlingdrop_pack_id` | Coding Garden | the Coding Garden theme pack | `seedlingdrop` (a Coding Garden round never loads a parachute pack) |

Rules: one settings dictionary. Shared keys plus type-prefixed keys (new per-type keys are named `<gameType>_<name>`). The form shows the shared keys and the chosen type's keys (`showWhenKey` / `showWhenValue` on a schema field). A field that is hidden keeps its saved value, so a switch to the other type and back loses nothing. The overlay pins the type when a round opens; a switch made during a round applies when that round has ended. Each type has its own theme (the `data-game-type` attribute on the widget root selects it). Open item: the server does not read widget settings, so the pin lives in the overlay for now; a server-side pin needs the type in the `round_open` frame (follow-up with Step 4).

**Why drops looked straight down (found with tests).** Frames reach the overlay intact: `LiveGameSeedProvider` replays the stored `round_open` and newest drop payloads unchanged (a reloaded page only gets those two frames, so it shows only the newest drop). The causes were in the numbers: spawn and landing were independent, so many drops travelled under 20 track units sideways (a slant that reads as vertical over a long fall); a landing past an edge was clamped, so with a target near an edge a large share of landings sat exactly on 0 or 100; a saved `spread` of 1 puts every landing on the target. Fix in `DropFlight.Compute` and `DropGame.Spread`: when the spawn is closer than `MinTravel` (20) to the landing, draw 3 of the seeded stream redraws it uniformly from `[0, landing - 20]` and `[landing + 20, 100]` (no spike of drops at exactly the minimum travel); the overlay falls back to a fixed 25 unit offset if a frame has no usable `spawnX`; landings reflect off the edges; `spread` has a floor of 10. Same seed still gives the same path. Both game types share the rule.

**Server-side bump simulation (built in Step 4a, 2026-11-28).** `DropBumpSimulation` (`Infrastructure/Games/Catalog/`) is a pure function. The network read of github.com/CodingGarden/SeedlingDrop was not part of this pass; the rules are the ones in this section, kept in named constants, and any rule read later from the original only changes the constants or one branch.
- Contract (no TypeScript port is built: the server frame carries the resolved result, so the overlay never re-simulates; the contract binds the C# only): integer maths only. Positions are tenths of a track unit (0..1000). Time is 60 Hz ticks: a drop falls `FallTicks` = 180 (3000 ms), a bumped drop reaches its seeded landing at `BumpTick` = 135 (2250 ms). Milliseconds are `ticks * 1000 / 60`, truncated. `SizeTenths` = 60 (6 units), `MaxBumps` = 8.
- Input: the round's drops in arrival order (`seed`, `spawn`, seeded `landing` from `DropFlight`, luck boost already applied). The game has no clock, so the arrival order is the arrival (one drop per `ArrivalGapTicks` = 60); no time-based collision exists.
- Rule: a drop landing within `SizeTenths` of a drop that already rests is pushed to `rest +- SizeTenths`, away from it (an exact tie goes right when bit 0 of `seed XOR roundSeed` is 1, else left), reflected off the edges (period 2000, integer), and checked again, at most `MaxBumps` times. If it still overlaps, it rests at the free spot nearest its seeded landing (scan outward in steps of one tenth, the lower x first at each distance; free = at least `SizeTenths` from every resting drop). The first drop is never moved. The same drops in another order can rest elsewhere.
- Round seed: the session id as 32 hex digits (no dashes), first 16 and last 16 as two 64-bit big-endian numbers, XOR-ed (`DropBumpSimulation.RoundSeed`).
- Score: `DropGame` runs the simulation over all drops of the round on each drop and takes the LAST result. The FINAL position is `landingX`, `landed`, the stored `drop:<user>` value, the distance and the score. This replaces the old statement that the bump never changes `landingX`. The seeded landing stays in the frame as `rawLandingX`. The round's inputs are kept in the state bag key `dropInputs` (`seed,spawn,landing;...` in tenths).
- Frame fields (all additive, the old overlay ignores them): `rawLandingX`, `bumped`, `flightMs` (3000), `path` = `[{t, x}]` (2 waypoints, 3 when bumped: spawn at t 0, seeded landing at 2250, final at 3000; x in track units).
- Tests: `DropBumpSimulationTests` pins hand-worked vectors (round seed 0, landings 500/500/530 give 500/440/560; tie direction; edge reflection 20/20 gives 20/80; path waypoints; round seed hashing) plus property tests (inside 0..1000, deterministic, order dependence, no overlap with room to spare). `DropGameTests` covers the bumped frame and the score from the final position.

**Coding Garden renderer (built in Step 4b, 2026-11-28).** The original `client/app.js` (CodingGarden/SeedlingDrop, branch `master`) was read. The overlay does NOT re-simulate bumps: the server frame carries the resolved `path`, so the TypeScript port of `DropBumpSimulation` and its golden file are dropped from the plan (nothing in the page needs them). The `seedlingdrop` type is the same `drop_game.vue` with its own pack (`DropPacks/seedlingdrop/`, default of `seedlingdrop_pack_id`; no carrier, no sway) and follows `path` at a steady fall (`flightMs`).

| Original rule | Where |
|---|---|
| Drop = seed image, or emoji / `me` avatar / emote picture (via image proxy) | per-drop frame `image`; seed art otherwise |
| Random x spawn, y -200, velocity y 2..7, x +-10, no gravity | server `spawnX` + `path`; steady linear fall over `flightMs` |
| Side-edge bounce (velocity.x flips) | server `DropBumpSimulation` edge reflection, in `landingX`/`path` |
| Drop-vs-drop AABB bump (swap x velocity) | server bump (rest +- 6 units); shown by the waypoint at 2250 ms |
| Landing on the page bottom; target is the page middle, score by distance, 0 outside | server score from the final `landingX`; target marker (grass) at `target` |
| Seedling grows after landing, height score x 1.5 px, name font score/100 x 2.5 rem | pack `growWithScore`, `growMs` 1500; name `max(24, score x 0.4)` px |
| Names outlined | pack label tag `outline` |
| Leader board, high-score server, per-user lock, 90 s removal | skipped: board is removed by decision; scores/locks are server-side; `hideAfterMs` hides the round |

Six rules: names are at least 24 px, no text under 18 px, outline contrast >= 4.5:1 and no board DOM are asserted by `dashboard/scripts/drop-render-check.mjs` (4 themes, plus the PixelPlush type and a mid-round switch).

**Server-side game type pin (built in Step 4a).** `LiveGameEngine.StartAsync` reads the drop widget's `gameType` setting once, through `ILiveGameOverlayResolver.ReadSettingAsync`, into the round state bag (`gameType`) before the game opens. `DropGame` puts it in the `round_open` frame (`gameType`; `parachute` when missing or not one of `parachute` / `seedlingdrop`). A settings change during the round does not touch the bag, so the round, the late-page replay in `LiveGameSeedProvider` (it replays the stored open frame) and every drop keep the type; the next round reads the setting again. `drop_game.vue` prefers the frame's `gameType` over its local pin. Renderers for both types are Step 4b/4c.
**PixelPlush settings from minified code.** The PixelPlush rules were read from minified code. A rule or setting that cannot be read with confidence is skipped, with the reason recorded next to it in the slice that skips it; nothing is guessed.

### 9. Testing rules for the slices

- Seed: same seed and rules give the same `landingX` in C# (unit). No TypeScript port exists (the frame carries the resolved `landingX` and `path`); the render check asserts the drawn path ends at `landingX`.
- Luck: with boost 0.25, over 10,000 seeded drops the mean distance of a holder is lower than a non-holder by the expected factor; boost 0 gives identical results to no holder.
- Pack swap: an E2E swaps `parachute` to `eagle-nest` with a drop in flight; the flight completes in the old pack, the next drop uses the new one, no reload happens.
- Reload: an E2E reloads the overlay mid-flight and the drop resumes at the computed position.

## live-games

**Status:** Engine built. Games built: **Drop** (`drop_game`), **Raffle** (`raffle`) — each with its first-party overlay widget and default `GameConfig`. **Heist and Crash were removed on 2026-11-26.** Stoney, verbatim: "So the way I see it is that Heist is completely useless. It is not a proper Twitch game. And Crash is also pretty useless. Like, I don't know, these are not fun games to me. You may as well just remove them from the system." A new game must give the player a real choice during the round, not only a stake and a dice roll. Remaining: **Battle Royale, Trivia, Bingo** (tier 1) and **Marble Race, Plinko, Wheel, Horse Race** (tier 2, art-gated) — see §4.2. Each is one new `ILiveGame` class; no engine edit.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain K — `GameConfig` K.7, `GamePlay` K.9, the currency ledger K.2/K.3); economy `economy-engagement.md` (`ICurrencyAccountService`, `IGameService`); widgets `widgets-chat.md` (`IWidgetEventNotifier`, `widget_event`); pipeline `commands-pipelines.md` (`ICommandAction`/`ActionContext` §3.13); platform `platform-conventions.md` (`IRunOnceGuard`, `IEventBus`, auto-discovery); roles `roles-permissions.md` (Gate-2 keys, planes).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; PolyForm Noncommercial header on every source file.

> **Why this subsystem exists.** `economy-engagement.md` `IGameService.PlayAsync` covers **instant-resolve** chat games
> (slots / coinflip — one message, atomic bet→roll→payout). It does **not** cover **stateful, multi-participant,
> live-on-the-overlay** games — the "dropgame" class where a host opens a round, many viewers join over a join
> window via chat, the overlay animates live, and the round resolves into multiple winners. Live Games is that
> session layer. **The hard requirement (owner): adding a new game must be a drop-in — a new class plus its
> overlay widget plus a default config, with zero edits to the engine or any core code.** This spec delivers
> exactly that by composing primitives the platform already standardized on; it invents one contract
> (`ILiveGame`) and one mutable entity (`GameSession`).

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **A game is a drop-in `ILiveGame` class** (§4), discovered by assembly scan (auto-discovery, like `IBuiltinCommandCatalog` / `ICommandAction`). The engine never names a concrete game; adding one touches no engine code. |
| D2 | **One generic engine** (`ILiveGameEngine` + the `LiveGameRunner` hosted service) runs every game — lobby window, ticks, resolution, crash-recovery. |
| D3 | **Config reuses `GameConfig` (K.7)**, keyed by `GameType == ILiveGame.GameKey`. A `GameConfig` whose `GameType` matches a discovered `ILiveGame` is a *live* game; one that does not is an *instant* economy game. No new config table. Config CRUD stays economy's (`IGameService.UpsertGameAsync`, key `economy:games:write`). |
| D4 | **Currency stays economy's.** Live Games never posts a ledger entry directly; it calls three new `IGameService` methods (§3.3, an economy delta) that wrap debits/credits + `GamePlay` appends in one `IUnitOfWork` tx. Entry-fee debits and payout credits are tagged `SourceType=live_game`, `SourceId=sessionId` on `CurrencyLedgerEntry` — the durable link used for crash-refunds. |
| D5 | **Overlay output reuses the existing push.** The engine sends frames via the real notifier `IWidgetEventNotifier.SendWidgetEventAsync(broadcasterId, widgetId, "game.<phase>", data)` (AS-BUILT — the spec's earlier `IWidgetNotifier`/`WidgetEventDto` names never existed) — **no new hub, no per-game socket**. `OverlayWidgetKey` resolves through the `ILiveGameOverlayResolver` seam: gallery `NaturalKey` → the channel's installed, enabled `Widget`; an uninstalled widget skips the push (the round still runs, the overlay stays dark). |
| D6 | **Start via the action seam; input via one generic subscription.** A round is **started** by the `start_live_game` `ICommandAction` (so a `!dropgame` command, a redemption, or a timer can launch it) or the dashboard. In-session **input** (`!drop`, a number, …) is routed by the engine's **single** chat-event subscription matching the active session's manifest keyword(s) — *one* dispatcher, never a listener per game. (Refines the earlier "input via a pipeline action" sketch: starting uses the action seam; high-frequency in-round input uses the engine's generic subscription — both keep games drop-in.) |
| D7 | **At most one non-terminal session per channel.** The overlay shows one game at a time; `StartAsync` fails `SESSION_ALREADY_ACTIVE` if a `lobby`/`running`/`resolving` session exists for the channel. |
| D8 | **Fun-money only.** Stakes/payouts are channel currency; the zero-value-out and optional-18+ rules of `economy-engagement.md` §3.5 apply unchanged (a live game with `Category=gambling` inherits the same `IAgeConsentService` gate). |
| D9 | **Crash-safe.** Engine session state is held in memory and snapshotted to `GameSession.StateJson` on each transition; on startup an `IRunOnceGuard`-guarded sweep cancels non-terminal sessions and **refunds** their entry-fee debits (reversing ledger entries matched by `SourceType=live_game`+`SourceId`). |
| D10 | **Schema additions (Domain K):** **K.9a `GameSession`** (new, soft-delete) and **`GamePlay` (K.9) += `GameSessionId Guid?`** (nullable — instant plays leave it null). No other schema change. |

### 1. Entities

Domain K. PK `Guid`/UUIDv7, `BaseEntity` timestamps, soft-delete filter, `[VC:JSON]`/`[VC:enum]` converters (Newtonsoft), `BroadcasterId Guid` tenant scope — per schema §1.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`GameSession`** | **K.9a (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `GameConfigId Guid` FK→`GameConfig.Id` Index; `GameType string(30)` Index; `Status string(20)` **[VC:enum]** (`lobby`\|`running`\|`resolving`\|`settled`\|`cancelled`); `StartedByUserId Guid?`; `StartedAt timestamp`; `JoinClosesAt timestamp?`; `ResolvedAt timestamp?`; `ParticipantCount int`; `StateJson text?` **[VC:JSON]** (engine/game state snapshot — overlay frame + recovery); `OutcomeJson text?` **[VC:JSON]** (resolved summary); `CancelReason string(60)?`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(BroadcasterId, Status, CreatedAt)`. At most one row per `BroadcasterId` with non-terminal `Status` (service-enforced, D7 — not a DB unique since terminal rows accumulate). |
| **`GamePlay`** | **K.9 (DELTA)** `[APPEND-ONLY]` | tenant | EXISTING fields (`economy-engagement.md` §1) **+ `GameSessionId Guid?`** FK→`GameSession.Id` Index — null for instant `PlayAsync` games; set for every live-game award row. |

**Adjacent (read/used, owned elsewhere):** `GameConfig` K.7 (economy — the per-game config, keyed by `GameType`); `CurrencyAccount` K.2 + `CurrencyLedgerEntry` K.3 (economy — the wallet + ledger; live-game debits/credits carry `SourceType=live_game`, `SourceId=sessionId`); `Widget` P.6 (widgets — the overlay widget resolved from `ILiveGame.Manifest.OverlayWidgetKey`).

**EF mapping notes:** `GameSession` carries the soft-delete global filter; `StateJson`/`OutcomeJson` use the hand-rolled `JsonValueConverter<T>`+`JsonValueComparer<T>` (never `HasColumnType("jsonb")`). `GamePlay` stays append-only (no `UpdatedAt`/`DeletedAt`, no filter); the new FK is indexed for session-history reads.

### 2. Domain events

All inherit `DomainEventBase` (platform-conventions §2.0 — `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`; do not redeclare). Published via `IEventBus`. Per-participant currency outcomes are **already** covered by economy's `GamePlayedEvent` (one per appended `GamePlay` row) — not re-emitted here.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record LiveGameStartedEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string GameType { get; init; }
    public Guid? StartedByUserId { get; init; }
}

public sealed record LiveGameResolvedEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string GameType { get; init; }
    public required int ParticipantCount { get; init; }
    public required int WinnerCount { get; init; }
    public required long TotalPaidOut { get; init; }
}

public sealed record LiveGameCancelledEvent : DomainEventBase
{
    public required Guid SessionId { get; init; }
    public required string Reason { get; init; }     // host_cancel | startup_sweep | min_players_unmet | timeout
}
```

### 3. Service & runtime contracts

Namespace `NomNomzBot.Application.Games`. All ids `Guid`. Fallible methods return `Task<Result<T>>` / `Task<Result>`. Implementations in `NomNomzBot.Infrastructure/Games/`.

#### 3.1 `ILiveGameEngine` (NEW — the generic orchestrator)

```csharp
public interface ILiveGameEngine
{
    // Opens a session for GameType (must map to a discovered ILiveGame with an enabled GameConfig).
    // D7 guard (SESSION_ALREADY_ACTIVE); persists GameSession(Status=lobby); invokes ILiveGame.OnStartAsync;
    // publishes LiveGameStartedEvent; pushes the first overlay frame. Returns the session.
    Task<Result<GameSessionDto>> StartAsync(Guid broadcasterId, StartLiveGameCommand command, CancellationToken ct = default);

    // Host/operator cancels a non-terminal session: refunds entry-fee debits via IGameService.RefundLiveGameAsync,
    // sets Status=cancelled, publishes LiveGameCancelledEvent(host_cancel), pushes a final overlay frame.
    Task<Result> CancelAsync(Guid broadcasterId, Guid sessionId, CancellationToken ct = default);

    // The current non-terminal session for the channel (404-style Result if none).
    Task<Result<GameSessionDto>> GetActiveAsync(Guid broadcasterId, CancellationToken ct = default);

    // Session history (settled/cancelled), tenant-filtered, paged.
    Task<Result<PagedList<GameSessionDto>>> ListAsync(Guid broadcasterId, GameSessionFilter filter, PaginationParams pagination, CancellationToken ct = default);
}
```

`LiveGameRunner` (internal `IHostedService`, singleton) owns the wall-clock: it ticks active sessions at each game's `Manifest.TickInterval`, closes the lobby at `JoinClosesAt`, drives `OnResolveAsync`, and holds the **single** chat-event subscription (D6) that feeds `OnInputAsync`. Multi-instance safety: a session's tick/resolve loop is held under `IRunOnceGuard` keyed by `sessionId`, so on SaaS only one node advances a given session.

#### 3.2 `ILiveGameCatalog` (NEW — the discovered registry)

```csharp
// NomNomzBot.Application.Games.Services (AS-BUILT)
public interface ILiveGameCatalog
{
    IReadOnlyDictionary<string, LiveGameManifest> All { get; }               // GameKey -> manifest (case-insensitive key)
    bool TryGet(string gameKey, [NotNullWhen(true)] out ILiveGame? game);    // resolve a game by key
}
```

Populated by auto-discovery (§7) — `LiveGameCatalog` (Singleton) takes `IEnumerable<ILiveGame>`. Startup validation: a duplicate `GameKey` throws `InvalidOperationException` (fail fast). `OverlayWidgetKey` is **not** validated at startup: it resolves per push through `ILiveGameOverlayResolver` (D5), and an uninstalled widget leaves the overlay dark while the round still runs.

#### 3.3 Economy delta — `IGameService` gains three methods (owned by `economy-engagement.md`)

Live Games does no currency I/O itself; these wrap it atomically (economy owns the ledger + `GamePlay`). Listed here as the binding contract Live Games consumes; `economy-engagement.md` §3.5 absorbs them.

```csharp
// On join with an entry fee: debits the stake (PostLedgerEntryAsync EntryType=spend_game,
// SourceType=live_game, SourceId=sessionId), applying the 18+ gate when the config demands it.
// Guards INSUFFICIENT_FUNDS / frozen account. Returns the account + the bet ledger-entry id AND
// tenant position (stashed in session state for settlement/refund linking).
Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(Guid broadcasterId, LiveGameStakeCommand command, CancellationToken ct = default);

// On resolve: for each award credits Payout (>0) (EntryType=earn_game, SourceType=live_game,
// SourceId=sessionId, RelatedEntryId=the bet's tenant position) and appends a GamePlay
// (GameSessionId set, BetAmount=Stake, Outcome, PayoutAmount, NetResult, Bet/PayoutLedgerEntryId
// linked); publishes GamePlayedEvent per row. IDEMPOTENT PER PARTICIPANT — an award whose user
// already has a GamePlay row for the session is skipped, so a crashed settlement re-runs
// exactly-once per award. (AS-BUILT: each ledger post is atomic on its own — the economy core's
// documented per-post pattern, same as PlayAsync — rather than one wrapping IUnitOfWork tx;
// idempotence, not a transaction, is the crash guarantee. Awards are typed GameOutcome.)
Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(Guid broadcasterId, LiveGameSettlement settlement, CancellationToken ct = default);

// On cancel/startup-sweep: posts reversing credits (EntryType=refund_game, RelatedEntryId=the
// original debit's tenant position) for every spend_game/SourceId=sessionId debit not already
// refunded and whose user has no GamePlay row for the session (settled participants are never
// refunded). Idempotent per session.
Task<Result> RefundLiveGameAsync(Guid broadcasterId, Guid sessionId, CancellationToken ct = default);
```

### 4. The game contract — `ILiveGame` (the drop-in seam)

Namespace `NomNomzBot.Application.Games`. A game is **pure logic**: it reads the engine-supplied `LiveGameState`, mutates its own state bag, and returns a transition. It never touches the DB, currency, chat, tokens, or SignalR — the engine brokers all of that.

```csharp
public interface ILiveGame
{
    string GameKey { get; }                 // "drop_game" — unique; equals the GameConfig.GameType
    LiveGameManifest Manifest { get; }

    Task<LiveGameTransition> OnStartAsync(LiveGameState state, CancellationToken ct);
    Task<LiveGameTransition> OnInputAsync(LiveGameState state, LiveGameInput input, CancellationToken ct);
    Task<LiveGameTransition> OnTickAsync(LiveGameState state, CancellationToken ct);    // no-op allowed for non-timed games
    Task<LiveGameResolution> OnResolveAsync(LiveGameState state, CancellationToken ct);
}

public sealed record LiveGameManifest(
    string DisplayName,
    IReadOnlyList<string> InputKeywords,    // matched (case-insensitive) against the first chat token while active
    string OverlayWidgetKey,                // first-party widget that renders this game (D5)
    int MinPlayers,
    int MaxPlayers,                         // 0 = unbounded
    TimeSpan LobbyWindow,                   // join window before auto-resolve
    TimeSpan? TickInterval,                 // null = no ticks (event-driven only)
    bool RequiresEntryFee);                 // true → engine stakes each joiner via StakeLiveGameEntryAsync

// Engine-owned, passed in; the game reads it and mutates only Data.
public sealed class LiveGameState
{
    public required Guid SessionId { get; init; }
    public required Guid BroadcasterId { get; init; }
    public required GameConfigView Config { get; init; }            // bet/odds/ConfigJson view of GameConfig
    public required IReadOnlyList<LiveGameParticipant> Participants { get; init; }
    public required LiveGamePhase Phase { get; init; }              // Lobby | Running | Resolving
    public required IDictionary<string, object?> Data { get; init; } // the game's own state bag → StateJson
    public required IGameRandom Random { get; init; }                // engine CSPRNG — fair odds, seedable in tests
}

public interface IGameRandom { int Next(int maxExclusive); double NextDouble(); bool Roll(double percent); }  // engine-provided; CSPRNG in prod, seeded fake in tests

public sealed record LiveGameParticipant(Guid UserId, Guid AccountId, string DisplayName, long Stake);
public sealed record LiveGameInput(LiveGameParticipant Player, string Keyword, IReadOnlyList<string> Args, string RawMessage);

// A hook's outcome: optionally push an overlay frame, optionally trigger resolution.
public sealed record LiveGameTransition(bool PushOverlay, object? OverlayPayload = null, bool Resolve = false)
{
    public static LiveGameTransition Continue() => new(false);
    public static LiveGameTransition Push(object payload) => new(true, payload);
    public static LiveGameTransition GoResolve(object? payload = null) => new(payload is not null, payload, true);
    public static LiveGameTransition Ignore() => new(false);        // input rejected (not a valid play)
}

// Resolution: who won what. Engine credits Payout, appends GamePlay rows, pushes the final frame.
public sealed record LiveGameResolution(IReadOnlyList<LiveGameAward> Awards, object? FinalOverlayPayload);
public sealed record LiveGameAward(Guid UserId, Guid AccountId, long Stake, string Outcome, long Payout);
//   Outcome ∈ win | lose | push | jackpot  (matches GamePlay.Outcome [VC:enum])
```

**Engine ↔ game loop (what the engine does, so the game stays pure):**
1. `StartAsync` → persist `GameSession(lobby)`, call `OnStartAsync`, snapshot `Data`→`StateJson`, push the frame.
2. A chat input matching `Manifest.InputKeywords` while `lobby`/`running` → if `RequiresEntryFee`, stake the **first numeric arg clamped to `GameConfig`'s `[MinBet, MaxBet]`** (absent → `MinBet`) via `StakeLiveGameEntryAsync` first (skip the player on `INSUFFICIENT_FUNDS`); add the participant, call `OnInputAsync`, apply the transition (snapshot + optional push), resolve early if it returned `Resolve`.
3. Each `TickInterval` → `OnTickAsync` → apply transition.
4. Lobby/`MaxPlayers`/explicit-resolve reached → set `resolving`, call `OnResolveAsync`; if `Participants.Count < MinPlayers`, **cancel + refund** (`LiveGameCancelledEvent(min_players_unmet)`) instead; else `SettleLiveGameAsync(awards)`, set `settled`, write `OutcomeJson`, publish `LiveGameResolvedEvent`, push the final frame.

#### 4.1 Adding a game = three artifacts, zero core edits (the reference: DropGame)

To ship dropgame (and every future game), drop in:
1. **`DropGame : ILiveGame`** in `Infrastructure/Games/Catalog/` — `GameKey="drop_game"`; on `!drop` it records a randomized landing position in `Data`; `OnResolveAsync` scores proximity to the target and awards the closest players a `PayoutMultiplier × Stake`. Pure logic.
2. **A `drop_game` first-party overlay widget** (widgets-overlays catalogue) keyed `OverlayWidgetKey="drop_game"` — renders the `game.<phase>` frames (parachutes, target, scoreboard).
3. **A default `GameConfig` seed** (`GameType="drop_game"`, `Category=minigame`, bet/cooldown/`MaxPlaysPerStream`, `ConfigJson` target/precision).

Auto-discovery registers (1); the engine, REST, the `start_live_game` action, the dashboard Games page, ledger, and overlay push all work **unchanged**. Plinko and battle-royale follow the identical three-artifact shape.

#### 4.2 Overlay delivery tiers (the art problem — decided)

The `ILiveGame` class needs no art; only its `OverlayWidgetKey` does. Games therefore split by how much their overlay demands, and **that split is the build order**:

- **Tier 1 — data overlays (ship first, no illustration).** The overlay is styled data + motion the design system already provides: a name list, a climbing counter, a countdown, a struck-through roster, a card grid. **Raffle (shipped); Battle Royale, Trivia, Bingo (remaining).** Authored first-party from `frontend-design-system` primitives — no designer dependency.
- **Tier 2 — art/physics overlays (engine-ready, art-gated).** The overlay needs illustration or physics: parachutes, marbles, a Plinko board, a prize wheel. **Drop (shipped); Marble Race, Plinko, Wheel, Horse Race (remaining).** The engine runs them today; each ships when its overlay widget exists — authored by the designer or arriving via the verified-community gallery + clone-to-edit (`widgets-chat.md`). **No engine change when the art lands** — the game class and config are already valid; only the `OverlayWidgetKey` target appears.

### 5. REST surface

Controller `GameSessionsController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/games/sessions")]`
(AS-BUILT: channel-routed like every management controller — the explicit-target tenant convention).
`[Authorize]`; Gate-2 keys via the roles middleware. Cells: `<plane> / <Role> · action:key` (per
`roles-permissions.md`). The catalog route returns `LiveGameCatalogEntryDto` rows (the manifest with
wire-friendly `LobbyWindowSeconds`/`TickIntervalSeconds`) rather than raw `LiveGameManifest` (TimeSpan
does not serialize cleanly).

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/active` | — | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:read` |
| GET | `/` | `GameSessionFilter`+`PageRequestDto` | `PaginatedResponse<GameSessionDto>` | management / Moderator · `games:session:read` |
| POST | `/` | `StartLiveGameRequest(GameType)` | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:start` |
| DELETE | `/{sessionId}` | — | `StatusResponseDto<GameSessionDto>` | management / Moderator · `games:session:cancel` |
| GET | `/catalog` | — | `StatusResponseDto<IReadOnlyList<LiveGameCatalogEntryDto>>` | management / Moderator · `games:session:read` |

DTOs: `GameSessionDto(Guid Id, string GameType, string Status, int ParticipantCount, DateTime StartedAt, DateTime? JoinClosesAt, DateTime? ResolvedAt, IReadOnlyDictionary<string,object?>? State, IReadOnlyDictionary<string,object?>? Outcome)`; `GameSessionFilter(string? GameType, string? Status)`. Per-game **config** CRUD is **not** here — it is economy's `GET/PUT /economy/games` (`economy:games:read`/`write`); the dashboard Games page composes both surfaces.

Seed `games:session:read/start/cancel` permission rows (Gate-2) in `roles-permissions.md`'s seed at the `management` plane, `Moderator` floor.

### 6. Pipeline actions

`ICommandAction` (AS-BUILT contract: `string ActionType` + `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`; params via `action.GetString/GetInt`, tenant `ctx.BroadcasterId`, outputs into `ctx.Variables`). Registered `Transient` by the `ICommandAction` assembly scan — zero DI edits.

| Type | Config | Behavior |
|---|---|---|
| `start_live_game` | `game_type:string` | Calls `ILiveGameEngine.StartAsync`. Writes `session_id`/`status` into `ctx.Variables`. Fails closed (`ActionResult.Fail`) if the game is unknown/disabled or a session is already active (D7). Lets `!dropgame`, a redemption, or a timer launch a round. |
| `cancel_live_game` | — | Calls `ILiveGameEngine.CancelAsync` for the channel's active session (refund + cancel). No-op success if none active. |

In-round joins (`!drop`, etc.) are **not** pipeline actions — they are routed by the engine's single chat subscription (D6).

### 7. DI & auto-discovery

AS-BUILT: there is no `Games/DependencyInjection.cs` and no `AddLiveGames()`. The registrations are inline in the root `NomNomzBot.Infrastructure/DependencyInjection.cs` (the "Live games" block); the scanned parts ride the shared assembly scans.

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `ILiveGameEngine` | `LiveGameEngine` | Scoped (the concrete `LiveGameEngine` is registered too; the interface resolves to it) | orchestration; depends on `IApplicationDbContext`, `IGameService` (economy), `IChatProvider`, `IWidgetEventNotifier` (widgets), `ILiveGameCatalog`, `ILiveGameOverlayResolver`, `LiveGameSessionRegistry`, `IGameRandomizer`, `IEventBus` |
| `ILiveGameCatalog` | `LiveGameCatalog` | Singleton | built from all discovered `ILiveGame` |
| `ILiveGame` (each game) | `DropGame`, `RaffleGame` | Singleton | **auto-discovered** by `services.AddImplementationsOf<ILiveGame>(infrastructure, ServiceLifetime.Singleton)` — adding a game class is the only edit. Pure/stateless ⇒ singleton-safe. |
| `ILiveGameOverlayResolver` | `LiveGameOverlayResolver` | Scoped | gallery `NaturalKey` → the channel's installed, enabled widget (D5) |
| `LiveGameSessionRegistry` | `LiveGameSessionRegistry` | Singleton | live per-channel round state shared by the engine, the chat listener and the runner |
| `LiveGameRunner` | `LiveGameRunner` | `BackgroundService` (hosted-worker scan) | 1-second wall-clock sweep; startup crash sweep under `IRunOnceGuard` |
| `IEventHandler<ChatMessageReceivedEvent>` | `LiveGameInputListener` | `IEventHandler` scan | the single chat-input subscription (D6) |
| `ICommandAction` (`start_live_game`, `cancel_live_game`) | `StartLiveGameAction`, `CancelLiveGameAction` | Transient | `ICommandAction` scan |

There is no `GameSessionRepository`: the engine reads and writes `GameSession` through `IApplicationDbContext`.

**Auto-discovery (the no-hack guarantee):** the `ILiveGame` scan registers every implementor — adding a game class is the *only* edit. The `ILiveGameCatalog` build fails fast on a duplicate `GameKey` (§3.2). **Crash-recovery sweep:** on startup, under `IRunOnceGuard`, non-terminal `GameSession` rows are cancelled and refunded (D9).

### 8. Testing — prove behavior

Per the project standard: assert state changes, emitted events, and ledger side-effects — never "didn't throw".

- **Engine lifecycle** — drive a fake `ILiveGame` through start→join×N→resolve and assert: `GameSession.Status` transitions `lobby→running→resolving→settled`; `ParticipantCount`; one `GamePlay` row **per awarded participant** with `GameSessionId` set and `Outcome`/`PayoutAmount`/`NetResult` matching the resolution; `LiveGameStartedEvent` + `LiveGameResolvedEvent` (with the right `WinnerCount`/`TotalPaidOut`) on the bus.
- **Entry-fee + settlement idempotence** — with `RequiresEntryFee`, assert each joiner's wallet is debited `spend_game`/`SourceType=live_game`/`SourceId=sessionId` on join and credited `earn_game` on win; re-running the same settlement settles **nothing** twice (no second payout, no duplicate `GamePlay` rows), and a participant left un-settled by a mid-settlement fault stays refundable.
- **Min-players + crash refund** — a session that resolves under `MinPlayers` cancels and **fully refunds** every stake (reversing entries); a non-terminal session present at startup is swept, cancelled, and refunded exactly once (idempotent under `IRunOnceGuard`).
- **D7 single-session** — `StartAsync` while a non-terminal session exists fails `SESSION_ALREADY_ACTIVE`.
- **Drop-in proof** — a second fake `ILiveGame` with a distinct `GameKey` is discovered and runnable **without** any engine/registration edit; a duplicate `GameKey` fails the catalog build at startup.
- **Overlay push** — assert the engine emits `IWidgetEventNotifier.SendWidgetEventAsync` frames with `EventType="game.lobby"/"game.running"/"game.resolved"` and the game's payload on each transition.

### 9. Decisions (resolved)

All settled and binding: `ILiveGame` drop-in + one generic engine (D1–D2); config on `GameConfig` keyed by `GameType` (D3); currency via the three economy methods, tagged `live_game`/`sessionId` (D4); overlay via the existing `widget_event` push (D5); start via action, input via one engine subscription (D6); one non-terminal session per channel (D7); fun-money + inherited 18+ gate (D8); crash-safe refunds (D9); schema delta K.9a `GameSession` + `GamePlay.GameSessionId` (D10). Adding a game is three artifacts, zero core edits (§4.1).

## shared-game-platform

Date: 2026-11-05. Captured by Claude from a live discovery chat with Stoney. **Status: exploratory —
nothing here is locked.** The chat was cut short by context size, not by a decision to stop; resume it
before treating anything below as final. Do not build from this without Stoney confirming the open
questions in §6 first.

### 1. Origin

Stoney, opening request (translated): "I'd like to facilitate collaboration with other bots — a shared
game state, the way we already do it internally, but where other bots can query our data and subscribe
to our EventSub, without having to fully onboard. I don't know where to start, how to approach this, or
exactly what I want. I'd like you to interview me about it."

This grew, over the conversation, from "let another bot read our data" into a much larger idea: a
general-purpose, persistent game/app platform inside NomNomzBot. The notes below are in the order the
shape actually emerged, because the order matters for why each piece is there.

### 2. What already exists (checked against code, not assumed)

- **Federation subsystem** (`FederationPeers` / `ChannelFederationOptIns`, `.claude/docs/design/spec/federation-oidc.md`):
  built for **other NomNomzBot instances** specifically. Signed envelopes (`rsa-sha256`), manual
  peer-trust promotion (pending → trusted), narrow fixed scope
  (`shared_chat_bans` | `shared_ban_list` | `shared_trust_list` | `shared_savings`). Still real
  onboarding (peer registration + an explicit trust step), just not per-channel Twitch OAuth. Does not
  cover third-party (non-NomNomzBot) bots, and has no concept of mutable shared game state.
- **Outbound webhooks** (`.claude/docs/design/spec/webhooks.md`, shipped): a channel owner registers an
  external URL and picks event types; NomNomzBot pushes signed events to it. Already lets any bot
  receive our events without touching our auth. No pull/read side, no write side.
- **Twitch OAuth scopes are already feature-gated, not "everything on."** Verified in
  `server/src/NomNomzBot.Infrastructure/Identity/TwitchLoginScopes.cs`: a broadcaster login requests
  only 3 scopes up front (read chat, send chat, "channels you moderate"). Every other scope
  (subscriptions, raids, polls, moderation, VIPs, …) is requested **only when that feature is turned
  on**, one delta at a time, per `FeatureScopeMap.cs`. The comment on `TwitchScopeRegistry.FullCatalogue`
  confirms this was deliberate: requesting the full scope catalogue up front made Twitch's own
  authorize endpoint 502 (request too large). So Stoney's starting worry ("I think everything is on by
  default regardless of whether it's needed") does not hold for Twitch scopes specifically — this part
  is already solved and can be reused as the pattern for the new system, not rebuilt.

### 3. The core insight that reframed everything

Stoney gave two illustrative (his words: "dumb") examples:

- **Feather-steal**: he shares a game with aaoa and kitte. A third streamer, kani_dev, joins with their
  own bot/overlay system. Worry: if kani's bot can write the shared state directly, kani could just set
  "user X now holds the feather on kani's stream" without ever legitimately taking it — i.e. cheat via
  the API instead of playing the game.
- **Hot potato**: a potato thrown into kani's stream; someone must throw it on to another person or
  another channel. Same hole: whoever can write "it's now in channel Y" can just teleport it there.

The resolution (confirmed by Stoney as correct, see §4): **no participant ever writes state directly.**
A participant submits an **action request** ("I want to grab the feather", "I'm throwing it to channel
Y"). Only the game's **current authority** (the channel that currently owns/hosts that piece of state)
validates the request against the game's actual rules and applies it. This is the same shape the rest
of the codebase already uses for federation (§2): a federated message is a *claim*, never a *verdict* —
local logic always decides.

### 4. The unifying shape (confirmed by Stoney)

Asked directly whether Hot Potato / Feather-steal / an avatar-with-presence idea were three different
systems or one, Stoney confirmed: **one system.** A single primitive —

> a **portable, owned entity**: has exactly one current host channel at any moment, carries its own
> state blob, and can only be mutated by whichever channel currently hosts it. Moving it to another
> channel is a handoff request the *receiving* channel's authority accepts or rejects.

— with different games/uses riding on top as different state shapes + rule sets:

- Hot Potato / Feather-steal: the entity is an object; the rule set is "who may grab/throw it, and when."
- Avatar + cross-channel presence (TBD's idea, via Stoney): the entity is a viewer's avatar. When
  tbdgamer lurks on Stoney's stream then appears on kani's, the avatar's host channel changes, and the
  old host may require an "unlurk" before the new host accepts it. A channel-points-bought cosmetic item
  rides inside the avatar's state blob, so it travels for free once the avatar does — no separate
  cross-channel inventory system needed, it's just a field.

### 5. The nine (now corrected) layers of the full picture

Written out with Stoney so narrowing scope later doesn't silently reshape the whole thing. Confirmed
mostly right; one correction below (§5, point 6/8).

1. **A "game" becomes a first-class thing** — same tier as Commands, Pipelines, Overlays today. Each
   game instance has its own state.
2. **State always exists.** It does not reset when the streamer goes offline. It sleeps (no timers/
   activity) and resumes when the streamer goes live again.
3. **Something validates every action; nothing writes raw state.** The referee model from §3.
4. **Game logic likely lives in Scripts/Pipelines** — Stoney's own instinct, with an open question
   attached (§6): how far the existing Scripts/pipeline system can really go for someone to build a full
   game in it. Not yet answered.
5. **A game can render as an overlay** — reuse the existing overlay/widget system (the one fixed earlier
   today, same session).
6. **A game is not locked to our overlay, for people who already onboarded.** Full external access: a
   real API, webhook push, a typed SDK. **Correction (Stoney, verbatim-ish): outsiders cannot CREATE
   games.** To create/host a game, an operator must go through real onboarding — full bot onboarding, or
   possibly a lighter "game-creator only" onboarding tier (open question, §6). Outsiders CAN be let in to
   **join** an existing game, with a much lighter credential than full onboarding.
7. **A game's state (or part of it) can move between channels** — the portable-entity handoff from §4.
8. **Access is granted per game, not globally.** A joining bot gets a credential scoped to exactly one
   game, naming exactly which actions it may request — different permissions for Hot Potato than for
   Feather-steal, chosen by that game's owner.
9. **The SDK needs to be genuinely good**, not a nice-to-have, since outside operators will build real
   things against it. Directly relevant side-finding, logged here so it isn't lost: **the SDK has no
   autocomplete for string-based lookups** (pipeline names, reward names, and other loose string-keyed
   values) — a standalone usability gap, worth its own fix regardless of this feature.

### 6. Open questions — NOT decided yet

These block writing an implementable spec. Listed so the next session picks the conversation back up
here instead of re-deriving it.

- **Blast-radius containment is non-negotiable, but the mechanism isn't designed yet.** Stoney's real
  worry (translated): "we hold real authority for a lot of different users' accounts; if there's a leak
  or a security bug, someone could do all kinds of damage across every onboarded account." This is a
  real, pre-existing systemic risk (separate from Twitch scopes, which are fine — §2), and letting
  external bots join games is a brand-new door into the same house. The per-game scoped credential
  (§5.8) is the proposed containment, but it must be a hard wall (a leaked game credential can reach
  *only* that one game, nothing else) — the actual enforcement mechanism (how the credential is scoped,
  checked, and isolated at the data layer) is not designed.
- **How far can Scripts/Pipelines really go** for a streamer to author a full game's rules? Needs an
  honest answer before committing to "game logic lives there" (§5.4).
- **Exact shape of the "game-creator only" lighter onboarding tier** (§5.6) — does it exist as a real
  partial-onboarding path, or is it full-onboarding-or-nothing after all?
- **Credential scope: per participating channel, or per individual viewer across channels?** Raised and
  left open — the avatar/presence idea (§4) implies a viewer has one identity that can appear in
  multiple channels, which is a cross-channel identity/user-mapping problem bigger than "one credential
  per joined bot."
- **No MVP has been chosen.** Stoney wants the full picture settled first specifically so a later MVP
  doesn't force a reshape. A first concrete slice (earlier suggestion: Hot Potato between Stoney, aaoa,
  kitte only, no open ecosystem) was proposed but not confirmed as the actual starting point.

### 8. Round 2, same day — Claude's gaps + Stoney's answers

Asked "what would you add?" Claude flagged six gaps; Stoney answered all of them, plus added a scope
decision that reframes §6's first open question.

- **Cross-deployment / open ecosystem — decided.** Stoney, verbatim-ish: "I don't want to limit myself
  to just the 6 [channels] or other NomNomzBot instances. I want an open system anyone can join, hooking
  up their own systems — we become a game provider others can build on." This resolves §6's first open
  question: **yes, cross-deployment, open to anyone, not just other NomNomzBot instances.** This makes
  the Federation-style signed cross-instance trust pattern (§2) the right starting reference, though
  likely needs to be lighter/more self-service than federation's manual peer-trust ceremony, since
  "anyone can join" implies low-friction registration, not a hand-approved peer list. Exact trust
  ceremony for an open, self-service, cross-deployment join is now the new open question (§10).
- **Offline-channel behavior is game logic, not platform logic — decided.** What happens when the
  channel currently holding an entity goes offline is for **that game's own rules to decide**, not a
  platform-wide fixed rule (e.g. not a hardcoded "auto-return after N minutes"). The platform's job is to
  give the game's logic a hook/event to react to ("host went offline") and let the game decide. This
  raises the bar on §5.4 (game logic in Scripts/Pipelines): it must be able to express lifecycle rules
  like this, not just validate individual actions.
- **Simultaneous conflicting actions — decided.** First-come-first-serve.
- **Revocation mid-game — decided, same pattern as offline-handling.** When a joined participant
  ("client") is kicked, the platform reclaims the entity it was holding. What happens to it next — hand
  it to another live channel, or return it to the game's owner — **is the game maker's choice, not a
  fixed platform rule.** Same shape as the offline-channel answer: platform provides the reclaim
  mechanism, game logic decides the policy.
- **Audit trail — decided, and wants it richer than a log.** Not just "who did what, when." Stoney wants
  real analytics for the game owner: who participates, how often each action happens, full insight into
  "what your viewers are up to in your game" — explicitly compared to Twitch analytics (which he
  separately thinks need expanding too, noted but out of scope here). So: the `EventJournal` + new
  `Source` value from §5 point 5 is the raw feed: build a participation/frequency analytics layer on top
  of it for the game owner, not just a raw audit log viewer.
- **Read-only tier — Stoney asked Claude for the concrete shape; Claude's answer, not yet confirmed by
  Stoney:** reuse the pattern the overlay system already has twice, instead of inventing a new one.
  - *Public/link-based read* (no Twitch sign-in): current-state snapshot only, same trust level as an
    overlay URL — unauthenticated but secret, revocable by the game owner. Good enough for a public
    leaderboard embed or companion site.
  - *Signed-in read* (Twitch OAuth, no write scope): same data, but the game can answer "for you
    specifically" — your own cooldown, your own inventory, whether you personally can act right now —
    without needing write access.
  - *Credentialed write* (the join-flow, §5.8): can actually propose actions.

  This needs Stoney's confirmation, not just Claude's proposal — flagged in §10.

### 9. Design philosophy (pin this — it decides every future scope question)

Stoney, 2026-11-05, in his own words (translated, kept close to verbatim because the tone is load-bearing):
"This is a pretty big scope, and thinking this far ahead already makes me a little crazy. But that's just
what I do. Everything I do is NoMercy. Fuck it, we just do it. If it doesn't go the way it should, it has
to go the way it goes. I'm not sane, but I love it. I love my bot, I love streaming. The fair-queue music
system is genuinely amazing — it has the highest interaction of my whole stream, just because people get
to put their own music taste into it, and that keeps them coming back. Hugging, spanking, all those silly
things — people love it and I love it too. So I want more shenanigans. I want to go deep, I don't want to
take the easy shortcut every other company takes because it doesn't pay off enough ROI. That's not how I
see this. I want to think further than others, just because I enjoy it."

**What this means for every open question below and every future one:** when a choice is between the
safe/minimal version and the ambitious/generous version, and there's no hard technical or security reason
to pick the safe one, **default to the ambitious one.** The fair-queue system and the shenanigans commands
are cited as proof this isn't naive — depth and generosity already measurably drive this product's best
engagement. The one hard constraint that does NOT bend for this philosophy is §6's blast-radius
containment requirement (a leaked/malicious credential must stay contained to one game) — ambition on
scope, not on the security wall.

### 10. Updated open questions (supersedes the resolved parts of §6)

Still open, now sharper:

- **Exact trust/registration ceremony for an open, self-service, cross-deployment join.** "Anyone can
  join" (§8) plus "blast radius must stay contained" (§6/§9) together mean: low-friction registration
  (not a manually-approved peer list like Federation today) but still hard per-game scope containment.
  What does signing up as a "game provider" participant actually look like end to end?
  - Stoney, 2026-11-05 (new, answers part of this): "I was thinking of a client-credentials flow where
    any Twitch streamer can register as a developer and get the user's permission for what they're
    allowed to do" — but he flagged his own doubt via the feather/hot-potato cheat scenarios (§3), which
    is what produced the referee model. So: client-credentials-style registration for the *developer*,
    but the resulting token can still only ever *propose* actions, never write state directly — the
    registration flow and the referee model are not in tension, they answer different questions (who can
    ask to participate vs. what they're allowed to do once in).
- **How far Scripts/Pipelines can really go** for a streamer to author full game rules, including the
  lifecycle hooks now required by §8 (host-offline, participant-revoked) — unanswered.
- **The "game-creator only" lighter onboarding tier** (§5.6) — still unconfirmed as a real thing or not.
- **Credential scope: per participating channel, or per individual viewer across channels** (§6) — still
  open; the avatar/presence idea needs this answered.
- **Confirm or correct Claude's three-tier read model** (§8) before it's treated as decided.
- **Still no MVP chosen** — if anything, less likely to be "Hot Potato between 3 channels only" now that
  open-ecosystem is the explicit target from day one; the first slice should probably still be small, but
  needs re-proposing against the now-wider confirmed shape.

### 12. Round 3, same day — provider vs. participant, and the toolkit-not-opinion rule

Stoney, asked to walk through becoming a "game provider" as if he were a streamer friend: **"game
provider" and "participant" are two different roles, not one.**

- **Provider** = creates/owns a game. Must already be a known NomNomzBot entity — self-hosted or SaaS,
  doesn't matter which, that distinction shouldn't matter to this system.
- **Participant** = joins a game someone else created. Can be **anyone, running anything** — no
  NomNomzBot relationship required at all.

This is not a reversal of §8's "open ecosystem" decision, it's the precise shape of it: only onboarded
providers host games; literally anyone can join one.

**The grounding example is real, not hypothetical.** Kani runs a Godot game engine as his entire stream
environment — his code editor is composited into a live 3D scene, his avatar does things, and there's a
running bit where Kani jokes about having "stolen" a lucky feather from Stoney, hanging on his character's
belt, origin unknown (in-joke). **This is where the feather example throughout this document actually
comes from.** Separately, Kani and another streamer already do a manual, bespoke version of cross-stream
presence: when they're talking together, each one's character appears live in the other's stream, audio
routes between them, and a shoutout on one side automatically triggers the same shoutout on the other
side. Stoney wants to build the generic, reusable version of this category of interaction — not just
formalize the feather bit, but make "two streamers' systems play off each other live" a thing any
provider/participant pair can build, without either needing the other's bot.

**Why this matters, in Stoney's words (translated):** "I want to create the freedom to do fun things with
other channels that have their own bot" — explicitly for community/social reasons: the software &
game-dev streaming category is unusually open and social, everyone nerds out together, and he wants
NomNomzBot to be part of enabling more of that, not just a game-state sync mechanism in the abstract.

**Resolved: presence/shoutout-echo is NOT a separate system from the portable-entity game idea.** Asked
directly, Stoney said he isn't sure he wants automatic "echo everything" behavior between linked channels
— but he does want the *freedom* to build things like it. Conclusion: **the platform never hardcodes
cross-channel behavior.** "When X happens on channel A, mirror it on channel B" is itself just a
provider-authored rule-set built on the same core primitive (entity + action-request + subscription), not
a platform feature everyone gets by default.

**This is now a repeating, explicit design rule, confirmed across three separate answers** (offline-
channel handling, §8; revocation handling, §8; echo/presence, this section): **the platform stays a
toolkit. It provides mechanics and hooks. It never bakes in an opinion about what should happen.** Every
future design question should be checked against this rule before being treated as a platform-level
decision.

**Open legal question, flagged honestly, not resolved by Claude:** Stoney wants to prevent third parties
profiting from this without NoMercy Labs also benefiting, "that's part of why we have the license"
(PolyForm Noncommercial). The license clearly covers shipping/redistributing NomNomzBot or code built from
it. Whether it also covers a fully separate product that merely *calls* this API is a greyer case —
API-consumption terms are not automatically the same thing as a code license. This needs real legal
consideration before the open-ecosystem participant flow ships, not an assumption that the existing
license already handles it.

### 13. How this conversation is being run (operational note, not design content)

Stoney, 2026-11-05: write discoveries to this file proactively, without asking permission first, whenever
something important lands — don't wait to be told. Also: for this interview specifically, use plain single
questions in normal text, **not** the structured multi-choice question tool — he's answering by voice
(TTS read-aloud, speech-to-text reply), and a multi-part structured question doesn't work well read aloud.
One clear question at a time.

### 14. Round 4, same day — the holder can be a person, not just a channel

Asked directly, using the feather example: when Kani "has" the feather, is the holder Kani's channel, or a
specific viewer who happens to be on Kani's channel? Stoney: **this is itself a game-logic answer, and for
the feather specifically, the holder is the viewer on Kani's channel, not the channel itself.**

Confirms and sharpens §10/§6's open "credential scope: per channel or per viewer" question, in line with
the toolkit-not-opinion rule (§12): **the platform's "current holder" concept must support either a
channel or a (person, channel) pair, chosen per game — not one fixed shape.** This is not a new identity
primitive to build: a `User` is already a platform-wide identity distinct from a `Channel` (confirmed
earlier the same day investigating the admin console), so "this is the same person across channels" is
already solvable with what exists; the new part is letting a game's state reference a person as the
holder, not just a channel.

### 15. Round 5, same day — the existing Live Games engine, checked, not guessed at

Stoney pushed back on being asked another game-logic question and asked Claude to actually investigate
whether the "million dollar question" (reuse the existing engine, or build new?) has a real answer.
Claude read the engine contract and the full spec it's built from
(`.claude/docs/design/spec/live-games.md`) before answering.

**What already exists:** `ILiveGame` (pure-logic drop-in class: `OnStartAsync`/`OnInputAsync`/
`OnTickAsync`/`OnResolveAsync`), one generic `ILiveGameEngine` + `LiveGameRunner` that runs every game, a
`GameSession` entity, crash-safe JSON state snapshotting, auto-discovery (a new game is one class + one
widget, zero engine edits). Drop Game, Raffle, Heist, Crash are built on it today.

**Why it cannot just be extended — two decisions in the spec are hard, deliberate walls, not gaps:**

- **D7: "At most one non-terminal session per channel."** A session belongs to exactly one channel. No
  concept of a session spanning channels exists.
- **Every session is built to end.** Lifecycle is `lobby → running → resolving → settled/cancelled` —
  resolve-and-finish, not exist-indefinitely-and-sleep.

Also: input is routed from exactly one source, the session's own channel's chat (one keyword match), and
payouts are wired directly into the currency ledger (`SourceType=live_game`). None of this is a small
patch — single-channel scope and a terminal lifecycle are foundational to the schema (`GameSession` has a
single tenant `BroadcasterId` FK) and the runner's model, not an oversight.

**What IS worth reusing — the pattern, not the engine:** pure-logic drop-in class, the engine (not the
game) owns every side effect, auto-discovery so adding a game is zero engine edits, crash-safe JSON state
snapshots. These are good ideas independent of the single-channel/terminal-session assumptions.

**Claude's recommendation:** build a **second, new kind of game next to this one, not inside it.** Same
spirit (pure logic, engine does the plumbing, drop-in, zero engine edits to add one) but its own entity
that is not locked to one channel, does not have to end, and accepts input from outside the channel's own
chat — not a workaround bolted onto `GameSession`'s rules, which were written specifically to rule this
out. Not yet confirmed by Stoney as the final answer — proposed, pending his read.

Stoney confirmed the §15 proposal ("sounds great") and asked: how far can we let someone build a
complicated game in JavaScript, thinking of real web-based JS games and game platforms that exist today?

### 16. Round 6, same day — JavaScript game logic: two different questions, checked against the real sandbox spec

Read `.claude/docs/design/spec/custom-code.md` in full before answering. Splits into two separable
questions with very different ceilings:

- **The visual/client side has no real ceiling.** A game's overlay is already just a browser page — same
  as every overlay today. A provider can build a genuinely rich game there with any web game tech
  (Canvas, WebGL, Phaser, …), same as any real standalone web game. Nothing in this system limits that.
- **The server-side rule logic (the referee, §3) already has a real foundation.** Custom scripts today are
  authored as TypeScript, compiled to JS, and run in a sandbox that is deny-by-default: a script only ever
  gets specific granted capabilities, never a raw credential, URL, or another tenant's data, and every run
  is resource-budgeted (wall-clock time, memory, host-call count, output size). That shape is exactly what
  a game's action-validation logic needs.

**The one real gap, found in the spec, not guessed at:** the sandbox actually running today everywhere
(`JintScriptExecutor`, Jint) is explicitly documented in its own spec as **"NOT a security boundary —
single-operator threat model only."** It protects a channel owner from their own mistake, not from a
hostile third party's code. A real isolation sandbox (`WasmtimeScriptExecutor` — fuel/memory/time limits,
a genuine boundary) **already exists as a built, tested class but is not registered/wired up anywhere.**
For an open ecosystem where many unrelated providers each author game logic that runs on our server, that
is precisely the untrusted-multi-tenant case Wasmtime was built for and Jint explicitly was not.
**Conclusion: turning on the existing Wasmtime path is a prerequisite for letting providers author real
server-side game logic broadly — not a new invention, a known, already-half-finished piece of work that
needs finishing before this ships.**

### 17. Round 7, same day — Stoney agrees turning on Wasmtime is a good idea, asked how it actually works

Stoney: turning it on quickly sounds like a good idea, but wants to understand, in plain terms, how it
actually works and how it concretely stops someone doing something nasty on his system. Answered in
plain voice-friendly language (no AskUserQuestion, per §13), grounded in `WasmtimeScriptExecutor.cs` and
`custom-code.md`, not generic sandboxing claims:

- **Jint today is not a wall.** It runs in the same memory space as the rest of the bot. It protects a
  channel owner from their own mistake, not from hostile code. We only ever use it for scripts we or a
  trusted owner wrote.
- **WASM (Wasmtime) is an actual isolation boundary, not a setting.** The code runs in its own memory
  block, enforced by the processor itself. That code physically cannot reach the bot's memory, the
  filesystem, the network, or another tenant's data — not because a check denies it, but because there
  is no path there to deny.
- **Three resource limits on top of the memory wall:** a fuel budget (every step the script takes costs
  fuel; out of fuel, it stops — no infinite loop can hang the bot), an independent wall-clock watchdog
  (cuts the script off on time even if fuel accounting itself were broken), and a hard memory cap (the
  script's memory block cannot grow past it).
- **The only way out is a narrow, capability-gated bridge.** The script can't act directly — it can only
  call specific host functions we expose ("what's player X's score"), each checked against a
  per-execution allow-list (deny-by-default). Never a raw credential, URL, or another tenant's data —
  only plain values in, plain values out.
- **One deliberate constraint to keep intact:** Wasmtime only runs through Cranelift on x86_64. Winch and
  aarch64-Cranelift stay disabled — a known, unpatched escape risk — so this is one proven path, not
  several, and that must not change casually later.

In one line: Jint is a lock on a door inside the house; Wasmtime is a separate sealed room with no door
to the rest of the house at all.

### 18. Round 8, same day — resuming the interview from §10, game logic shape

Asked: should a provider's game rules live as one script per action type, or one script that owns the
whole game? Stoney: **one entry point where everything is defined** — a single module/script is the
right shape, not one script per action. He does not yet have an opinion on what that entry point's
internal shape (named exports per event vs. one dispatch function, etc.) should look like — flagged as
still open, not avoided.

### 19. Round 9, same day — lifecycle hooks confirmed

Asked: should "host went offline" and "participant was revoked" be separate named moments the entry
point can react to, on top of "an action was requested" — or keep it simpler for now even if those two
cases go unhandled? Stoney: **yes, worth having as separate named hooks.** So the entry point's shape
needs at least: an action-request handler, a host-offline hook, and a participant-revoked hook — three
distinct moments, not one generic callback.

### 20. Round 10, same day — credential scope: per client, Keycloak-shaped

Asked: should the credential represent the connecting bot itself, or an individual viewer? Stoney:
**per-viewer credentials aren't workable at scale — it has to be a client.** His own comparison: like
Keycloak, a registered **client** connects to the bot and is granted its own access, with our system's
permission. This resolves §10's "per channel or per viewer" open question: **the credential boundary is
the client (the connecting bot/system), not the individual viewer.**

This sharpens, but doesn't resolve, §14's finding (the feather's holder is a specific person on Kani's
channel, not Kani's channel itself): a client authenticates once, but then **asserts** which person an
action is for ("this request is from viewer X on my platform") on a per-request basis — the client-level
credential and the per-action person reference are two different layers. Not yet asked: how much the
platform should trust that per-person assertion at face value versus require some proof — flagged for
the next round.

### 21. Round 11, same day — per-viewer identity assertion: trust, scoped by blast radius

Asked whether a client's claim about which viewer an action is for needs proof, or can be trusted as-is.
Stoney: in principle yes, a client could lie, but **how much harm that can actually do depends on what
that specific game can do and who's allowed to join it** — and that's exactly what the per-game
permission system (§6/§9's blast-radius containment, §5.8's per-game scoped credential) is for.
**Decided: trust the client's per-viewer claim at face value; rely on the permission/scope system to
bound the damage, not on verifying each identity claim.** Consistent with the existing rule that ambition
is fine everywhere except the blast-radius wall (§9) — this isn't a new exception, it's that wall doing
its job: a lying client is contained to the one game its credential can touch, same as a malicious one.

### 22. Round 12, same day — no lighter onboarding tier; hosting is a broadcaster feature

Asked whether becoming a provider needs the full existing onboarding or a lighter "just host a game"
signup. Stoney: **this should just be a feature of being a NomNomzBot broadcaster** — no separate
lighter tier. This resolves §10's "game-creator only lighter tier" open question: **it does not exist**;
hosting a game requires the same full onboarding as everything else NomNomzBot already does, same
footing as Commands, Pipelines, Overlays (§5.1).

### 23. Round 13, same day — three-tier read model confirmed

Asked whether the public/signed-in/credentialed-write split still holds. Stoney: **yes, confirmed** —
and the signed-in tier needs no new mechanism, it just rides the existing viewer/user login a normal
viewer already has, giving them their own personal view into the game (their own cooldown, their own
state) for free. This resolves §10's "confirm or correct Claude's three-tier read model" open question:
**confirmed as proposed**, public link / signed-in-via-existing-login / credentialed-write.

### 24. Round 14, same day — MVP: internal first, kittE's hairball-hot-potato idea

Stoney: check what kittE is already doing — she had the idea of a cat-hairball as the "hot potato" item,
not sure if she's already built anything. Proposed shape: **start internal-only** (Stoney + kittE,
own system, no external clients), prove the entity/referee/hook mechanics end to end with her hairball
idea, **then extend outward** to let an external participant (the kani example, §12) join. This confirms
§6/§10's "no MVP chosen" question: **internal-first with kittE's hairball Hot Potato, open-ecosystem
join added as the next step after that, not day one.** Not yet checked: whether kittE has already built
something for this — Claude cannot see kittE's own systems, so this needs Stoney (or kittE directly) to
say what exists, if anything, before scoping the first slice further.

### 25. Round 15, same day — kittE's game, checked directly against the dev database, not guessed at

Stoney: check the real database instead of asking kittE first. Done — read `qtkitte`'s channel
(`Id 019f292e-7327-741f-85e1-44ff086a42e8`) on the dev Postgres box via the custom-code tables.

**She has already built it, and it is live today, single-channel.** Two active `CodeScript`s, both
iterated heavily (29 and 6 versions, last edited 2026-10-26):

- **"Ball Lifecycle"** — fires on Twitch channel-point reward pause/resume/enable/disable. Explicitly
  commented as a port of the **legacy `LuckyFeatherChange.cs`** system. Two items share the same
  lifecycle: "Throw the hairball" (bad item) and "Steal the ball of yarn" (good item). Announces in
  chat + TTS, rewrites the reward's prompt to name the current holder, and emits to a "Kitty Alert"
  overlay widget.
- **"Steal ball of yarn"** — fires on the steal redemption. Reads the current holder from script storage
  (`nnz.api.storage.get('yarn:holder')`, defaulting to the channel itself), blocks stealing from
  yourself (with a 25-line joke pool for trying), otherwise moves it to the thief, bumps the reward's
  cost by 1 per steal (an escalating price — a real anti-runaway-loop mechanic already in production,
  independently of anything in §9's discussion), updates a per-user leaderboard counter, resolves real
  Twitch profile pictures for the overlay, and emits `kitty.steal` to the same widget.

**What this concretely tells us about the MVP (§24):** this is not a blank slate to design from — it is
the actual game this whole conversation has been using as its running example, already live, already
proven out with viewers today. It runs entirely on the *existing* custom-code + Twitch-reward +
script-storage stack (the Jint-based system from §16) and is **single-channel only today**: "holder" is
a plain string in that script's own key-value storage, defaulting to her own channel — it has no concept
of a cross-channel entity yet, because the platform doesn't have one yet.

**This sharpens the MVP to something concrete, not abstract:** the first slice isn't "build Hot Potato
from zero" — it's "take kittE's already-working hairball/yarn item and give its holder a real portable-
entity identity (§4) that can move to Stoney's channel and back," reusing her existing reward/widget/
chat-announcement wiring rather than replacing it. The entry point (§18), the two lifecycle hooks (§19:
host-offline isn't exercised by this single-channel version yet, but revoke/steal already is), and the
referee model (§3) all have a real, running example to be checked against instead of a hypothetical one.

### 26. Round 16, same day — Stoney corrects the framing: a real scaffolded runtime, specced for WASM, not a hand-migration

Stoney: not interested in hand-migrating kittE's scripts case by case. He wants to **define the runtime
itself** — create-a-game gives a scaffolded starting point with entry/exit points, config options, and a
lifecycle system built in, and that runtime contract needs to be fully spec'd so it can run inside WASM
(tying back to §16/§17's Wasmtime finding). This is the TBD idea referenced earlier (§4).

**Checked `dev-platform.md` before answering — found the project already has a real answer to half of
this, but for a different, narrower thing than what this conversation has been designing.**
`dev-platform.md` §6/§9 already specs a **"Scripted games"** phase (phase 5, status **Open**, not yet
built): `nnz.manifest.json` already supports `kind: widget|game|script` today, a project is already a
file-set + manifest + multi-file build (esbuild, typed editor, forkable-from-gallery — all **already
built** for scripts and widgets), and the **planned** `kind: game` shape is `ILiveGame` gaining a
`ScriptedGame` implementation that delegates `onJoin/onTick/onResolve` to a sandboxed script. That is
real, designed, scaffolding-ready infrastructure — but it is explicitly built **on top of the existing
single-channel `GameSession`/`LiveGameRunner`** (round 15's D7 wall), with the existing 3-phase hook
set (`onJoin/onTick/onResolve`), not the cross-channel portable-entity system this conversation has been
designing (whose hooks are `onAction`/`onHostOffline`/`onParticipantRevoked`, round 18/19).

**So there are now two "scripted game" ideas on the table, not one, and they need to be reconciled, not
silently merged:**

1. **dev-platform.md's existing plan** — scripted single-channel games (Drop Game-style), forkable from
   a first-party gallery, scaffolded via the existing manifest/project/build pipeline. Already designed.
2. **This conversation's cross-channel portable-entity games** (kittE's hairball/yarn, Hot Potato) — a
   new sibling engine (round 15), new hook set, new credential/trust model (rounds 20-22) layered on top.

**The right move, not yet confirmed by Stoney:** reuse the *scaffolding machinery* from (1) — the
manifest shape, multi-file project model, typed SDK, build pipeline, forkable gallery — for (2) as well,
rather than building a second, separate scaffolding system. Concretely: a new manifest `kind` (e.g.
`kind: shared-game`, name TBD) alongside the existing `widget|game|script`, whose "entry point" contract
is the three hooks from round 18/19 instead of `onJoin/onTick/onResolve`. Same create-a-game scaffold
experience Stoney is asking for, same WASM-hosted execution path (round 16/17's Wasmtime prerequisite
applies identically to both), different hook contract because the underlying session model is genuinely
different (round 15).

### 27. Next step

Resume the interview from §10 and the proposal in §15. Do not start implementation, a spec in
`.claude/docs/design/spec/`, or any schema/entity work from this document — it is discovery notes, not a
locked design.

## quotes

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content; `Commands` G.2, `NamedCounters` G.4); commands `commands-pipelines.md` (`IBuiltinCommand`/`IBuiltinCommandCatalog` §3.10, `ICommandAction` §3.13, `ITemplateResolver`); platform `platform-conventions.md` (`ITenantSequenceAllocator`, `IEventBus`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; PolyForm Noncommercial header on every source file.

> **Why.** `!quote` is a baseline engagement feature on every major bot (StreamElements, Nightbot, Fossabot) and the corpus had none. Quotes are channel content (Domain G) — a numbered, searchable library of memorable lines, addable from chat by mods and surfaced via a built-in command, a pipeline action (quote-of-the-day on a timer), and the dashboard.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Quotes are per-channel numbered** (`#1, #2, …`). The number is **monotonic and stable** — allocated via `ITenantSequenceAllocator` (gap-free per channel), and a deleted quote's number is **never reused** (the soft-deleted row keeps it). |
| D2 | **`!quote` is a built-in command** (`IBuiltinCommand`, toggleable per channel like every built-in): no arg → random; `<n>` → that quote; `add <text>` / `edit <n> <text>` / `del <n>` → mod-gated mutations. |
| D3 | **Quote-of-the-day rides a pipeline action** (`post_quote`), so a timer or command can post a random/specific quote — no dedicated scheduler. |
| D4 | **Schema addition:** **G.5 `Quote`** (soft-delete). No other schema change. |

### 1. Entities

Domain G. PK `Guid`/UUIDv7, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`Quote`** | **G.5 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Number int` (per-channel monotonic, D1); `Text string(500)`; `QuotedDisplayName string(100)?` (who said it); `ContextGame string(100)?` (game/category at the time); `QuotedAt DateTime?` (when said — defaults to creation); `UserId Guid?` FK→`Users.Id` (the resolved local user the quote is attributed to; null when `QuotedDisplayName` never resolved to a known chatter, including every quote that predates the column); `CreatedByUserId Guid?` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Number)`. **Index** `(BroadcasterId, Number)`. |

A free-text search over `Text`/`QuotedDisplayName` uses a `(BroadcasterId)` filtered `ILIKE`/`to_tsvector` read (provider-appropriate; no new column).

### 2. Domain events

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record QuoteAddedEvent : DomainEventBase
{
    public required Guid QuoteId { get; init; }
    public required int Number { get; init; }
    public Guid? CreatedByUserId { get; init; }
}
```

### 3. Service interface

Namespace `NomNomzBot.Application.Quotes`. All returns `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Quotes/`.

```csharp
public interface IQuoteService
{
    // Allocates the next per-channel Number via ITenantSequenceAllocator under a tx, inserts the Quote,
    // publishes QuoteAddedEvent. Returns the created quote (with its assigned Number).
    Task<Result<QuoteDto>> AddAsync(Guid broadcasterId, AddQuoteRequest request, CancellationToken ct = default);

    Task<Result<QuoteDto>> GetAsync(Guid broadcasterId, int number, CancellationToken ct = default);          // 404-style Result if missing
    Task<Result<QuoteDto>> GetRandomAsync(Guid broadcasterId, CancellationToken ct = default);                // uniform over non-deleted; Result failure (QUOTES_EMPTY) if none
    Task<Result<PagedList<QuoteDto>>> ListAsync(Guid broadcasterId, QuoteSearch search, PaginationParams pagination, CancellationToken ct = default);
    // Quotes resolved-attributed to one person (Quote.UserId), newest first — the Community Profile page's "quotes by this person".
    // A quote whose QuotedDisplayName never resolved to this user never appears, even if the display name matches.
    Task<Result<PagedList<QuoteDto>>> ListByUserAsync(Guid broadcasterId, Guid userId, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<QuoteDto>> EditAsync(Guid broadcasterId, int number, EditQuoteRequest request, CancellationToken ct = default);  // Number is immutable
    Task<Result> DeleteAsync(Guid broadcasterId, int number, CancellationToken ct = default);                 // soft-delete; Number not reused (D1)
}

public sealed record AddQuoteRequest(string Text, string? QuotedDisplayName, string? ContextGame, DateTime? QuotedAt, Guid? CreatedByUserId);
public sealed record EditQuoteRequest(string Text, string? QuotedDisplayName, string? ContextGame);
public sealed record QuoteSearch(string? Term);
public sealed record QuoteDto(Guid Id, int Number, string Text, string? QuotedDisplayName, string? ContextGame, DateTime? QuotedAt, DateTime CreatedAt, Guid? UserId = null);
```

### 4. Built-in command + pipeline action

**Built-in `!quote`** (`IBuiltinCommand`, `BuiltinKey="quote"`, toggle row `ChannelBuiltinCommands` G.2a):
- `!quote` → `GetRandomAsync`, renders `#{number}: "{text}" — {quotedDisplayName} ({contextGame})`.
- `!quote <n>` → `GetAsync(n)`.
- `!quote add <text>` → `AddAsync` (`quotes:write`, **Vip**); replies with the new `#number`. Sent as a reply with no text, it stores the replied-to line credited to its author.
- `!quote edit <n> <text>` → `EditAsync` (`quotes:write`, **Vip**); `!quote del <n>` → `DeleteAsync` (`quotes:delete`, **Moderator**).
- Default min-permission: read sub-commands `Everyone`; the mutating sub-commands self-gate on `quotes:write` / `quotes:delete`.

**Pipeline action `post_quote`** (`ICommandAction`, canonical contract): config `{ number:int? }` — null → random, else that quote; writes the rendered line to `ctx.Variables["quote"]` and (when used as a message step) posts it. Lets a timer run quote-of-the-day. Fails closed (`ActionResult.Fail`) if the channel has no quotes.

### 5. REST surface

Controller `QuotesController`, `[Route("api/v{version:apiVersion}/quotes")]`. `[Authorize]`; Gate-2 keys. Cells `<plane> / <Role> · action:key`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/` | `QuoteSearch`+`PageRequestDto` | `PaginatedResponse<QuoteDto>` | management / Vip · `quotes:read` |
| GET | `/random` | — | `StatusResponseDto<QuoteDto>` | management / Vip · `quotes:read` |
| GET | `/{number}` | — | `StatusResponseDto<QuoteDto>` | management / Vip · `quotes:read` |
| POST | `/` | `AddQuoteRequest` | `StatusResponseDto<QuoteDto>` | management / Vip · `quotes:write` |
| PUT | `/{number}` | `EditQuoteRequest` | `StatusResponseDto<QuoteDto>` | management / Vip · `quotes:write` |
| DELETE | `/{number}` | — | `StatusResponseDto<QuoteDto>` | management / Moderator · `quotes:delete` |

Seed in `roles-permissions.md` (management): **`quotes:read`** and **`quotes:write`** are **Vip** (default and floor): a VIP and up reads and curates — add/edit, including `!quote` sent as a reply — out of the box (owner, 2026-10-11: "this is vip and up"); **`quotes:delete`** is Moderator with a **Moderator floor** (deleting is data loss, so it can never be lowered to VIP). The DELETE route carries `quotes:delete`; POST/PUT carry `quotes:write`.

### 6. DI & testing

`NomNomzBot.Infrastructure/Quotes/DependencyInjection.cs` (`AddQuotes()`): `IQuoteService` → `QuoteService` (Scoped); `QuoteRepository` (Scoped); the `!quote` `IBuiltinCommand` and the `post_quote` `ICommandAction` registered with their catalogs (auto-discovery / transient per the commands-pipelines convention).

**Tests (prove behavior):** `AddAsync` assigns `Number = previousMax + 1` and persists the full shape (Text/QuotedDisplayName/ContextGame), publishing `QuoteAddedEvent`; deleting `#2` then adding a new quote yields `#(max+1)`, **never** reusing `2`; `GetRandomAsync` returns only non-deleted quotes and fails `QUOTES_EMPTY` on an empty channel; the `!quote add` built-in is **Moderator-gated** (a viewer is rejected) while `!quote`/`!quote <n>` are open; `post_quote` renders and posts a quote and fails closed when none exist.

### 7. Decisions (resolved)

Per-channel monotonic numbering via `ITenantSequenceAllocator`, numbers never reused (D1); `!quote` is a toggleable built-in with mod-gated mutations (D2); quote-of-the-day via the `post_quote` action on a timer (D3); schema delta G.5 `Quote` (D4).

## pronouns

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth (verified live 2026-06-23):** alejo.io Twitch pronouns **v1 API** — base `https://api.pronouns.alejo.io/v1`, open/no-auth, CORS `*`; catalog `GET /pronouns` → object keyed by id, each `{ name, subject, object, singular }` (13 ids: `hehim`, `sheher`, `theythem`, `any`, `other`, …); per-user `GET /v1/users/{login}` → `{ channel_id, channel_login, pronoun_id, alt_pronoun_id|null }`, **`404 not_found`** when unset/unknown; `Cache-Control: max-age=3600` (per-user cache ~1h, catalog near-static). Display combine: `alt=null` → (`singular`? `subject` : `subject/object`); `alt` set → `subject(primary)/subject(alt)` (e.g. `sheher`+`theythem` → "She/They"). Corpus: locked schema R.1 `Pronouns` (curated grammar lookup) + `Users.PronounId`/`PronounManualOverride` (A.1); `commands-pipelines.md` (§6.3.1 pronoun-helper grammar engine — ported from the legacy bot's `TemplateHelper`); `gdpr-crypto.md` (special-category consent `pronoun_special_category`, erasure null-out); `platform-conventions.md` (`ICacheService`, `IRunOnceGuard`, `IDeploymentProfileService`); `scaling-qos.md` (`IRateLimiter`, `HttpEgressAllowlist`). Legacy parity: `C:\Projects\StoneyEagle\nomercy-bot` `PronounService` (`LoadPronouns` + `GetUserPronoun`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; secrets/PII per `gdpr-crypto.md`.

> **Why.** Pronouns are already first-party where it's hard: the `Pronouns` lookup (R.1, richer grammar than any provider — possessive determiner/pronoun, gendered-term, smart-alternation), `Users.PronounId`, and the grammar `TemplateHelper` (`{{user.subject}}`, `{{user.possessive}}`, …) are all specced. The **only** missing piece is the thin provider that **auto-populates** a viewer's `PronounId` from alejo.io (the legacy `PronounService`). This spec adds that — as a pluggable `IPronounProvider` (alejo shipped; another provider is a new impl bound at the DI registration), with v1's primary+alt support and a `{{user.pronouns}}` display badge. R.1 stays the curated source of grammar; the provider only fills in *which* pronoun each viewer chose.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Pluggable `IPronounProvider`; ship `AlejoPronounProvider`.** alejo.io v1, open/no-auth, called through the named `AlejoHttpClient` (Polly resilience handler: 10 s per-attempt timeout + retries). One provider is bound (`IPronounResolutionService` takes a single `IPronounProvider`); a second provider is a new impl swapped in at its DI registration, no engine edit. |
| D2 | **R.1 stays the source of grammar; `PronounSeeder` keeps it current.** At boot (`ISeeder`, Order 10) `PronounSeeder` fetches the alejo catalog through `IAlejoPronounClient.FetchAsync` and upserts R.1 by natural key `Name` (the slash form, e.g. `they/them`) — a re-run updates changed rows and adds new ones, never duplicates, never deletes. A failed or empty fetch upserts a bundled fallback so the table is never empty; the combination pronouns (`he/they`, `she/they`, `he/she`) always come from the bundle because alejo does not list them (their `Key` is null). The alejo id (`sheher`, `theythem`, …) **is** the R.1 `Key`. |
| D3 | **Per-viewer resolve is lazy, cached, and respects manual override.** On a viewer's chat activity (the existing chat path, debounced), if there's no fresh cached pronoun **and** `Users.PronounManualOverride = false`, the provider resolves `GET /users/{login}` → maps `pronoun_id`→`Users.PronounId`, `alt_pronoun_id`→`Users.AltPronounId`. Cooldown-gated per viewer through `IMemoryCache` (`pronoun:resolve:{userId}`, **24 h**): the key is set *before* the lookup, so a concurrent chat burst races into one call and a 404/failed lookup is cooldown-cached exactly like a hit (unset chatters are not re-queried for 24 h). 404 ⇒ pronoun stays null ⇒ the neutral they/them grammar fallback (see §4) — no behavior change. A provider key with no R.1 row is logged at debug and skipped. There is no per-channel rate limiter; the cooldown is the throttle. |
| D4 | **Primary drives grammar; primary+alt drive the display badge.** Sentence rendering (`{{user.subject}}` etc.) uses the **primary** `PronounId` exactly as today (you cannot grammatically alternate two pronoun sets mid-sentence — the legacy bot stored one, this preserves that). The helper **`{{user.pronouns}}`** renders the badge through `UserPronounDisplay.Format(primary, alt)`: `subject(primary)/subject(alt)` when alt is set, else the primary pronoun's own `Name`; see §4. |
| D5 | **Self-service + special-category.** A user may set their own pronoun in our dashboard (sets `PronounId`/`AltPronounId`; `ManualOverride=true` suppresses provider overwrite). `PronounId` **and** `AltPronounId` are `[PII-S9]` (GDPR Art. 9) — both are nulled on erasure (`ErasureService`). `ConsentService` carries the `pronoun_special_category` purpose, but `PronounSelfService` and `PronounResolutionService` do not consult it: a self-service write is the user's own explicit act, and this spec changes no consent model. |
| D6 | **Schema delta: `Users.AltPronounId` (A.1) only** — `int?` FK→`Pronouns.Id` (`Pronouns.Id` is `int`, as is `Users.PronounId`), nullable, `[PII-S9]`. No new table (per-viewer value lives on `Users`; the resolve cooldown lives in `IMemoryCache`). One new template helper in `commands-pipelines.md`. |

### 1. Entities

No new table. One column added to **`Users` (A.1)**:

| Table | Schema ref | Change | Field (type) |
|---|---|---|---|
| **`Users`** | **A.1 (column add)** | add | `AltPronounId int?` — FK→`Pronouns.Id` (`int`), Null, Index. **[PII-S9]** secondary pronoun (alejo `alt_pronoun_id`); drives the display badge's second half only. Nulled on erasure (with `PronounId`). |

`Pronouns` (R.1) and `Users.PronounId`/`PronounManualOverride` are **referenced, not owned** here (existing). The per-viewer resolve cooldown is an `IMemoryCache` entry `pronoun:resolve:{userId}` (24 h); no DB timestamp.

### 2. Domain events

None. Pronoun resolution mutates `Users` in place (idempotent, cache-gated); it is not an activity worth an event. Self-service edits are ordinary CRUD.

### 3. Service interfaces

Namespace `NomNomzBot.Application.Identity.Services` (interfaces, plus the `PronounCatalogEntry` / `ResolvedPronounRef` records); DTOs `UserPronounDto` / `SetPronounRequest` in `NomNomzBot.Application.Identity.Dtos` (`UserDtos.cs`). Impls: `AlejoPronounProvider` + `AlejoPronounClient` in `NomNomzBot.Infrastructure/Identity/Providers/`, `PronounResolutionService` + `PronounSelfService` in `NomNomzBot.Infrastructure/Identity/Services/`. The service methods return plain values / nullable DTOs, not `Result<T>`.

```csharp
// Thin alejo v1 HTTP client (best-effort: never throws, null on any transport/status/parse failure).
public interface IAlejoPronounClient
{
    Task<IReadOnlyList<PronounRecord>?> FetchAsync(CancellationToken ct = default);                 // GET /v1/pronouns -> id-keyed catalog
    Task<AlejoUserPronoun?> LookupUserAsync(string twitchLogin, CancellationToken ct = default);   // GET /v1/users/{login}; null on 404/failure
}

// Pluggable provider over the client (alejo shipped).
public interface IPronounProvider
{
    string Name { get; }   // "alejo"
    Task<IReadOnlyDictionary<string, PronounCatalogEntry>?> GetCatalogAsync(CancellationToken ct = default);  // null = provider unreachable
    Task<ResolvedPronounRef?> LookupAsync(string twitchLogin, CancellationToken ct = default);                 // null = 404 / unset / failure
}

// Resolve (cooldown-gated) and persist Users.PronounId/AltPronounId for a viewer; idempotent; skips manual-override.
public interface IPronounResolutionService
{
    Task ResolveAndApplyAsync(Guid userId, string twitchLogin, CancellationToken ct = default);
}

// Self-service over the caller's own User identity (global, not tenant-scoped). null = no such user.
public interface IPronounSelfService
{
    Task<UserPronounDto?> GetAsync(Guid userId, CancellationToken ct = default);
    Task<UserPronounDto?> SetAsync(Guid userId, SetPronounRequest request, CancellationToken ct = default);
}

public sealed record PronounRecord(string Subject, string Object, bool Singular, string Key);
public sealed record AlejoUserPronoun(string PronounId, string? AltPronounId);
public sealed record PronounCatalogEntry(string Key, string Subject, string Object, bool Singular, string Name);
public sealed record ResolvedPronounRef(string PronounKey, string? AltPronounKey);
public sealed record UserPronounDto(int? PronounId, string? PronounName, string? PronounBadge, int? AltPronounId, string? AltPronounName, bool ManualOverride);
public sealed record SetPronounRequest   // init-only properties
{
    public int? PronounId { get; init; }       // null = leave unchanged, 0 = clear
    public int? AltPronounId { get; init; }    // null = leave unchanged, 0 = clear
    public bool? ManualOverride { get; init; } // true pins the choice against provider overwrite
}
```

`AlejoPronounProvider` derives each catalog entry's `Name` from the alejo `subject`/`object` (`subject` alone when they match, else `subject/object`); the resolved `pronoun_id`/`alt_pronoun_id` map to R.1 `Key`s inside `PronounResolutionService`. `SetAsync` clears back to provider-managed by sending `0` ids with `ManualOverride=false`.

**Chat path — `PronounHydrationHandler`** (`NomNomzBot.Infrastructure/Chat/EventHandlers/`, `IEventHandler<ChatMessageReceivedEvent>`). On each chat message it returns early for an empty broadcaster/user id and for **any non-Twitch provider** (alejo is keyed by Twitch logins; other platforms have no pronoun source). Otherwise it `GetOrCreateAsync`s the chatter's `User` row, then calls `ResolveAndApplyAsync(viewerUserId, login)`. Failures are logged at debug and never break chat ingest.

**Profile backfill — `UserProfileHydrationService`** (`NomNomzBot.Infrastructure/Identity/Jobs/`, a `BackgroundService`). The bare `User` row a chatter gets on first message carries only id/login/display name; this worker (every 2 min, gated on `IPlatformBotReadinessGate`) re-reads never-hydrated or 12 h-stale profiles from Helix Get Users (100 ids per call, at most 300 users per tick) and writes avatar, rename, broadcaster type, description and account age. It does not touch pronouns; it fills the `User` rows the pronoun path creates so chat and the community page render real avatars.

**Pipeline action — `set_pronoun`** (`SetPronounAction`, `ICommandAction`, `NomNomzBot.Infrastructure/Identity/PipelineActions/`; category `pipeline.category.identity`): fields `username` (Twitch user; `@mention` accepted) and `pronoun` (an R.1 `Name` such as `they/them`, case-insensitive, or `clear`/`reset`). It resolves the target through Helix + `IUserService.GetOrCreateAsync`, then `IPronounSelfService.SetAsync` with `ManualOverride=true` (or a `0`/`0`/`false` clear). An unknown pronoun fails with the list of available names, an unknown user fails with a not-found message. Its usage string is `!setpronoun <username> <pronoun|clear>`.

### 4. Template helper

Registered in `TemplateHelperRegistry`, resolved by `TemplateResolver`, in the `commands-pipelines.md` §6.3.1 pronoun-helper block:

- **`{{user.pronouns}}`** → the display badge from `UserPronounDisplay.Format(user.Pronoun, user.AltPronoun)` (one function shared with the dashboard hub enrichment, so both surfaces render identically): with an alt set, `subject(primary)/subject(alt)` in lowercase (`she/they` for `sheher` + `theythem`); with no alt, the primary pronoun's own `Name` (`he/him`, `they/them`); when the viewer has **no** primary pronoun, the variable is left **unset** (no neutral badge is invented). There is no `{{target.pronouns}}` helper.
- **Grammar helpers** — `{{subject}}`, `{{object}}`, `{{possessive}}`, `{{presentTense}}`, `{{pastTense}}`, `{{genderedTerm}}` (bare: mirror the `@mention` target when one is present, else the triggering user), plus explicit `{{user.*}}` and `{{target.*}}` forms — key off the **primary** `PronounId` only (D4). A missing user/target or a viewer with no pronoun gets the universal fallback `they` / `them` / `their` / `are` / `were` / `person`, so a placeholder never renders raw. A viewer whose primary pronoun is an open choice (`any/all`, `other/ask`) gets the **name** where a pronoun would go (`{{subject}}`/`{{object}}` = name, `{{possessive}}` = `name's`, verbs singular, `person`), never a guessed `they`; the name keeps its own capitals even in `{{Subject}}` (Stoney, 2026-10-29).

### 5. REST surface

Controller `PronounsController`, `[Route("api/v{version:apiVersion}/pronouns")]`. The self-service endpoints act on the **caller's own global `Users` row** (not tenant-scoped). `GET /system/pronouns` (`SystemController`, anonymous) returns the same catalogue as `{Id, Name, Subject, Object}`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/catalog` | — | `StatusResponseDto<IEnumerable<PronounCatalogDto>>` (`Id`, `Name`, `Subject`, `Object`, `Key`), ordered by `Name` | `[AllowAnonymous]` (the participant Me screen shows pronouns before login) |
| GET | `/me` | — | `StatusResponseDto<UserPronounDto>`; `404` when the user row is missing | `[Authorize]` (any signed-in user) |
| PUT | `/me` | `SetPronounRequest` (`PronounId?`, `AltPronounId?`, `ManualOverride?`) | `StatusResponseDto<UserPronounDto>`; `404` when the user row is missing | community / Everyone · `pronouns:self:write` |

Seeded in `ActionDefinitionSeeder`: **`pronouns:self:write`** (community plane, Everyone, `Low` — a user editing their own pronoun/override). It is the only pronoun action key; the catalog and `GET /me` need no key.

### 6. DI & testing

Registered inline in `NomNomzBot.Infrastructure/DependencyInjection.cs` (there is no `Pronouns/DependencyInjection.cs` and no `AddPronouns()`): `IAlejoPronounClient`→`AlejoPronounClient` (Singleton) with the named `AlejoHttpClient` (30 s ceiling + `AddAlejoResilienceHandler()`); `IPronounProvider`→`AlejoPronounProvider` (Singleton); `IPronounResolutionService`→`PronounResolutionService` (Scoped); `IPronounSelfService`→`PronounSelfService` (Scoped). `PronounSeeder` is an `ISeeder`; `PronounHydrationHandler` (`IEventHandler<ChatMessageReceivedEvent>`), `UserProfileHydrationService` (hosted worker) and `SetPronounAction` (`ICommandAction`) are auto-discovered by their registries. The chat path invokes `ResolveAndApplyAsync` (cooldown-gated).

**Tests (prove behavior):** a `200` lookup for a viewer maps `pronoun_id`/`alt_pronoun_id` to the right R.1 `Key`s and persists `Users.PronounId`/`AltPronounId`, and a second chat within the 24 h cooldown performs **no** HTTP call; a `404` leaves both null and the resolver still consumed the cooldown, so the grammar helpers render the they/them fallback; a viewer with `PronounManualOverride=true` is **never** overwritten by the provider; a provider key with no R.1 row is skipped with no write; `{{user.pronouns}}` renders `she/they` for `sheher`+`theythem`, `he/him` for `hehim` alone, and stays unset when no primary pronoun exists, while `{{user.subject}}` still resolves from the **primary** only; `PronounSeeder` upserts by `Name` without duplicating or deleting and falls back to the bundle when the fetch fails; `SetAsync` sets the pronoun and clears back to provider-managed on `0`/`0`/`false`; `PronounHydrationHandler` does nothing for a non-Twitch message; `set_pronoun` writes the target's pronoun with `ManualOverride=true` and rejects an unknown pronoun name.

### 7. Decisions (resolved)

Pluggable `IPronounProvider`, alejo v1 shipped (D1); R.1 seeded and kept current from the alejo catalog by `PronounSeeder` (D2); lazy per-viewer resolve with a 24 h `IMemoryCache` cooldown + manual override + 404-as-unset, Twitch chat only (D3); primary drives grammar, primary+alt drive the `{{user.pronouns}}` badge (D4); self-service set, both pronoun columns nulled on erasure (D5); schema delta `Users.AltPronounId` (`int?`) only + one template helper, no new table (D6); `set_pronoun` action for moderator-set pronouns.
