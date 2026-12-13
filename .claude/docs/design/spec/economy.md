# Spec: economy, rewards, giveaways and billing

> Merged on 2026-12-13 from 8 files. Economy, rewards, giveaways, supporter events, billing and quotes specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/economy.md` (2026-10-19)
- `design/spec/rewards.md` (2026-11-13)
- `design/spec/giveaways.md` (2026-10-28)
- `design/spec/supporter-events.md` (2026-09-30)
- `design/spec/monetization-billing.md` (2026-09-30)
- `design/spec/quotes.md` (2026-10-28)
- `design/2026-06-16-economy.md` (2026-09-30)
- `design/2026-06-16-monetization.md` (2026-10-28)

<!-- merged-from: design/spec/economy.md | last change 2026-10-19 -->

# Economy — Interface Specification

Implementable spec for the **economy** subsystem: per-channel currency, viewer balances, append-only
ledger, earning rules, store/catalog redemptions, savings jars, mini-games/gambling, and economy
leaderboards. Code from this directly.

Source of truth: locked schema `2026-06-16-database-schema.md` Domain **K** (Economy), plus the K-owned
slices of Domain **L** (LeaderboardConfigs/OptOuts/Snapshots), Domain **O** (EventJournal, ConsentRecords),
and Domain **Q** (TenantSequences). Library choices: `2026-06-16-stack-and-dependencies.md`. This spec
conforms to the resolved cross-cutting decisions in `2026-06-16-decisions-resolved.md`.

## Binding conventions (every signature below obeys these)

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

---

## 1. Entities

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

---

## 2. Domain events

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

---

## 3. Service interfaces

Interfaces live under `NomNomzBot.Application/Economy/Services/`; implementations under
`NomNomzBot.Infrastructure/Economy/` (module-first layout — there is no `Services/Economy/` folder). Every method takes `Guid broadcasterId` and a trailing
`CancellationToken ct = default`. Behavior note = the state change + events + side effects.

Economy-specific error codes (added to the `ResultResponse` map): `INSUFFICIENT_FUNDS`, `ACCOUNT_FROZEN`,
`CURRENCY_DISABLED`, `MAX_BALANCE_EXCEEDED`, `OUT_OF_STOCK`, `ON_COOLDOWN`, `AGE_CONSENT_REQUIRED`,
`GAMBLING_DISABLED`, `BET_OUT_OF_RANGE`, `JAR_NOT_OPEN`, `JAR_CAP_EXCEEDED`, `JAR_MEMBERSHIP_REQUIRED`,
`LEADERBOARD_OPTED_OUT`.

### 3.1 `ICurrencyConfigService` — currency definition + earning rules

```csharp
public interface ICurrencyConfigService
{
    // Returns the channel's currency definition (null-data Result if not yet configured → caller seeds defaults).
    Task<Result<CurrencyConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken ct = default);

    // Upserts CurrencyConfig (Unique(BroadcasterId)); validates name non-empty, StartingBalance>=0,
    // MaxBalance>=StartingBalance when set. Persists; no ledger effect. Returns the saved config.
    Task<Result<CurrencyConfigDto>> UpsertConfigAsync(Guid broadcasterId, UpsertCurrencyConfigRequest request, CancellationToken ct = default);

    // Lists all EarningRules for the channel (one per Source). Read-only.
    Task<Result<IReadOnlyList<EarningRuleDto>>> ListEarningRulesAsync(Guid broadcasterId, CancellationToken ct = default);

    // Upserts one EarningRule by (BroadcasterId, Source); validates Source ∈ allowed set, Rate>=0, caps>=0.
    // Persists the rule (opt-in: IsEnabled defaults false). No ledger effect. Returns saved rule.
    Task<Result<EarningRuleDto>> UpsertEarningRuleAsync(Guid broadcasterId, UpsertEarningRuleRequest request, CancellationToken ct = default);

    // Soft-deletes an EarningRule by id (sets DeletedAt). Idempotent; NOT_FOUND if absent.
    Task<Result> DeleteEarningRuleAsync(Guid broadcasterId, Guid ruleId, CancellationToken ct = default);
}
```

### 3.2 `ICurrencyAccountService` — wallets, balance, and the ledger (the core mutation surface)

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

```csharp
public interface ICurrencyAccountService
{
    // Gets the viewer's wallet for this channel, creating it lazily (Balance=StartingBalance, one seed
    // ledger entry EntryType=admin_adjust SourceType=account_open) under a tx if absent. Returns the account.
    Task<Result<CurrencyAccountDto>> GetOrCreateAccountAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Reads CurrencyAccounts.Balance (no ledger fold — see the as-built note above); 0 when no wallet. Read-only.
    Task<Result<long>> GetBalanceAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Paginated wallet list for the channel (dashboard "balances" table), ordered by Balance desc by default.
    Task<Result<PagedList<CurrencyAccountDto>>> ListAccountsAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // THE atomic mutation primitive. Within one tx: locks the account; rejects if IsFrozen
    // (ACCOUNT_FROZEN) or currency disabled (CURRENCY_DISABLED); for credits enforces MaxBalance
    // (MAX_BALANCE_EXCEEDED), for debits enforces Balance+Amount>=0 (INSUFFICIENT_FUNDS); assigns
    // TenantPosition from TenantSequences('currency_ledger_position') under the per-tenant lock; appends
    // ONE CurrencyLedgerEntry with BalanceAfter; updates Balance + LastActivityAt via the atomic CAS (the
    // Lifetime* totals are folded by CurrencyBalanceProjection, not here); commits; publishes
    // Currency(Credited|Debited)Event + LedgerEntryRecordedEvent.
    // Amount sign in the command decides credit vs debit. Returns the committed entry.
    // EntryType extension: giveaways.md contributes spend_giveaway (entry-cost debit) and
    // earn_giveaway (currency/pot prize credit) — same ledger primitive, no new behavior.
    // EntryType extension: media-share.md contributes spend_media (clip-submission entry cost) and
    // refund_media (rejected/skipped refund) — same ledger primitive, no new behavior.
    Task<Result<CurrencyLedgerEntryDto>> PostLedgerEntryAsync(Guid broadcasterId, PostLedgerEntryCommand command, CancellationToken ct = default);

    // Moves Amount (>0) between two accounts in the same channel as a linked debit+credit pair
    // (EntryType=transfer, each row's RelatedEntryId pointing at the other) inside one tx. Same guards as
    // PostLedgerEntry on both sides. Returns both entries.
    Task<Result<TransferResultDto>> TransferAsync(Guid broadcasterId, TransferCommand command, CancellationToken ct = default);

    // Broadcaster/admin manual credit or debit (EntryType=admin_adjust). Records ActorUserId + Reason.
    // Same guards. Returns the entry.
    Task<Result<CurrencyLedgerEntryDto>> AdminAdjustAsync(Guid broadcasterId, AdminAdjustCommand command, CancellationToken ct = default);

    // Freezes/unfreezes an account (anti-abuse). Sets IsFrozen; no ledger effect. Returns the account.
    Task<Result<CurrencyAccountDto>> SetFrozenAsync(Guid broadcasterId, Guid viewerUserId, bool frozen, CancellationToken ct = default);

    // Paginated ledger history for one viewer, newest first (TenantPosition desc). Read-only audit view.
    Task<Result<PagedList<CurrencyLedgerEntryDto>>> GetLedgerAsync(Guid broadcasterId, Guid viewerUserId, PaginationParams pagination, CancellationToken ct = default);
}
```

### 3.3 `ICurrencyEarningService` — applies earning rules to engagement/Twitch events

```csharp
public interface ICurrencyEarningService
{
    // Resolves the EarningRule for `source`; no-op success if rule missing/disabled or feature gated off.
    // Computes amount = Rate * units, clamps against PerWindowCap (per UnitWindowSeconds window) and
    // PerStreamCap (cached per stream), applies BonusConfigJson multipliers (sub tier / raid size), enforces
    // MinRoleLevel via ChannelCommunityStandings, runs anti-AFK/anti-bot presence checks for watch_time.
    // On a positive net, calls PostLedgerEntryAsync (EntryType=earn_<source>) and publishes CurrencyEarnedEvent.
    // Returns the amount actually credited (0 when capped/gated). Idempotent per (source, EventId).
    Task<Result<long>> ApplyEarningAsync(Guid broadcasterId, EarnRequest request, CancellationToken ct = default);

    // Batch variant for the watch-time tick (presence sweep): one PostLedgerEntry per eligible viewer in a
    // single tx-batched pass; returns per-viewer credited amounts. Caps applied per viewer.
    Task<Result<IReadOnlyList<EarnResultDto>>> ApplyWatchTimeBatchAsync(Guid broadcasterId, WatchTimeBatchRequest request, CancellationToken ct = default);
}
```

### 3.4 `ICatalogService` — store catalog + redemptions (the spend surface)

```csharp
public interface ICatalogService
{
    Task<Result<PagedList<CatalogItemDto>>> ListItemsAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);
    Task<Result<CatalogItemDto>> GetItemAsync(Guid broadcasterId, Guid itemId, CancellationToken ct = default);

    // Creates a catalog item; sets NameNormalized (lowercased), rejects duplicate name (ALREADY_EXISTS via
    // Unique(BroadcasterId,NameNormalized)); validates Cost>=0, SinkType ∈ allowed set, PipelineId exists when set.
    Task<Result<CatalogItemDto>> CreateItemAsync(Guid broadcasterId, CreateCatalogItemRequest request, CancellationToken ct = default);

    // Partial update (PATCH semantics); re-normalizes name on change; same validation. Returns saved item.
    Task<Result<CatalogItemDto>> UpdateItemAsync(Guid broadcasterId, Guid itemId, UpdateCatalogItemRequest request, CancellationToken ct = default);

    // Soft-deletes a catalog item (DeletedAt). Existing purchases retain their ItemNameSnapshot.
    Task<Result> DeleteItemAsync(Guid broadcasterId, Guid itemId, CancellationToken ct = default);

    // THE redemption flow. In one tx: loads item (must IsEnabled, currency enabled); checks the action's
    // role/permission floor (Permission) via the access service (FORBIDDEN); enforces cooldown
    // (ON_COOLDOWN, per-user when CooldownPerUser), per-viewer-per-stream cap, and stock
    // (OUT_OF_STOCK → decrements StockRemaining); debits Cost via PostLedgerEntryAsync
    // (EntryType=spend_catalog, SourceType=catalog_item, SourceId=itemId) → INSUFFICIENT_FUNDS bubbles up;
    // writes a CatalogPurchase (status=completed, LedgerEntryId set, ItemNameSnapshot, InputArgs);
    // if PipelineId set, enqueues that pipeline for execution (fire-and-forget, not awaited);
    // publishes CatalogItemPurchasedEvent. Returns the purchase. Idempotent per IdempotencyKey when supplied.
    Task<Result<CatalogPurchaseDto>> PurchaseAsync(Guid broadcasterId, PurchaseRequest request, CancellationToken ct = default);

    // Reverses a completed purchase: posts a reversing credit (EntryType=refund_catalog,
    // RelatedEntryId=original), restores stock, sets CatalogPurchase row's Status via a NEW append-only
    // purchase row (status=refunded) — original row stays immutable; publishes CatalogPurchaseRefundedEvent.
    Task<Result<CatalogPurchaseDto>> RefundPurchaseAsync(Guid broadcasterId, long purchaseId, RefundRequest request, CancellationToken ct = default);

    Task<Result<PagedList<CatalogPurchaseDto>>> ListPurchasesAsync(Guid broadcasterId, PurchaseFilter filter, PaginationParams pagination, CancellationToken ct = default);
}
```

### 3.5 `IGameService` — mini-games + gambling (optional 18+ toggle)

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

```csharp
public interface IGameService
{
    Task<Result<IReadOnlyList<GameConfigDto>>> ListGamesAsync(Guid broadcasterId, CancellationToken ct = default);

    // Upserts a GameConfig by (BroadcasterId, GameType); validates odds ranges, MinBet<=MaxBet,
    // Category ∈ {minigame,gambling}; gambling games default IsEnabled=false (TOS-sensitive, opt-in).
    // Requires18Plus defaults false (optional streamer toggle — not a compliance requirement).
    Task<Result<GameConfigDto>> UpsertGameAsync(Guid broadcasterId, UpsertGameConfigRequest request, CancellationToken ct = default);

    // Resolves and settles one play in a single tx: loads config (IsEnabled else GAMBLING_DISABLED/
    // FEATURE_DISABLED). The 18+ gate is OFF by default (Requires18Plus=false): when off, NO age check
    // and NO prompt — the game runs for anyone. ONLY if the streamer set Requires18Plus=true does it
    // verify the gate via IAgeConsentService.HasGrantedAsync — passes on affirmative confirmation OR an
    // account-age/Twitch-personnel inference (§3.6); else AGE_CONSENT_REQUIRED (prompt for self-confirm).
    // Then validates bet ∈ [MinBet,MaxBet] (BET_OUT_OF_RANGE); enforces cooldown
    // (ON_COOLDOWN) and MaxPlaysPerStream; debits the bet (EntryType=spend_game) → INSUFFICIENT_FUNDS;
    // rolls the outcome using HouseEdge/WinChance/PayoutMultiplier with a CSPRNG; credits any payout
    // (EntryType=earn_game) in the same tx; appends a GamePlay row linking BetLedgerEntryId/
    // PayoutLedgerEntryId; publishes GamePlayedEvent. Returns the play outcome.
    Task<Result<GamePlayResultDto>> PlayAsync(Guid broadcasterId, PlayGameRequest request, CancellationToken ct = default);

    Task<Result<PagedList<GamePlayDto>>> GetGameHistoryAsync(Guid broadcasterId, GameHistoryFilter filter, PaginationParams pagination, CancellationToken ct = default);

    // Live-games entry stake: debits the entry fee for one joiner via PostLedgerEntryAsync
    // (EntryType=spend_game, SourceType=live_game, SourceId=sessionId). Guards INSUFFICIENT_FUNDS /
    // frozen account. Returns the account + the bet ledger-entry id (the engine stashes it for
    // settlement/refund). Consumed by live-games.md (ILiveGameEngine).
    Task<Result<LiveGameStakeResult>> StakeLiveGameEntryAsync(Guid broadcasterId, LiveGameStakeCommand command, CancellationToken ct = default);

    // Live-games settlement: in ONE IUnitOfWork tx, for each line credits Payout (>0) via
    // PostLedgerEntryAsync (EntryType=earn_game, SourceType=live_game, SourceId=sessionId) and appends a
    // GamePlay (GameSessionId set, BetAmount=Stake, Outcome, PayoutAmount, NetResult,
    // BetLedgerEntryId/PayoutLedgerEntryId linked); publishes GamePlayedEvent per row. Atomic.
    Task<Result<LiveGameSettlementResult>> SettleLiveGameAsync(Guid broadcasterId, LiveGameSettlement settlement, CancellationToken ct = default);

    // Live-games refund (cancel / startup sweep): posts reversing credits (EntryType=refund_game,
    // RelatedEntryId=original) for every spend_game entry with SourceType=live_game + SourceId=sessionId
    // not already settled. Idempotent per session.
    Task<Result> RefundLiveGameAsync(Guid broadcasterId, Guid sessionId, CancellationToken ct = default);
}
```

### 3.6 `IAgeConsentService` — lightweight 18+ toggle (auto-pass + one-tap self-confirm)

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

```csharp
public interface IAgeConsentService
{
    // True iff the viewer is allowed through the 18+ gate by ANY of three methods (precedence order):
    //   (1) HasActiveConsent(age_18_gambling) — a granted, non-revoked ViewerAgeConsent whose linked
    //       ConsentRecords row is Status=granted (reads K.8 cache first, falls back to ConsentRecords);
    //   (2) inferred_account_age — Users.CreatedAt age ≥ Age18AccountYears (default 7y; ≥5y is the proven
    //       floor since Twitch min signup age is 13). MONOTONIC, no re-verification;
    //   (3) inferred_twitch_personnel — live Helix `type` ∈ {staff,admin,global_mod}.
    // Affiliate/Partner/broadcaster are NOT adulthood signals (Twitch allows 13-17 minors). FAIL-CLOSED:
    // unknown/missing CreatedAt or type, or any uncertainty → returns false (caller prompts). When (2)/(3)
    // first hold, materializes a distinct K.8 inference row (ConfirmationMethod=inferred_*,
    // LawfulBasis=legitimate_interest, snapshot basis: InferredAccountCreatedAt / InferredFromStatus +
    // StatusVerifiedAt) — NEVER a ConsentRecords(age_18_gambling,granted,consent) row. Read-only w.r.t.
    // ConsentRecords. Idempotent on the K.8 inference row.
    Task<Result<bool>> HasGrantedAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Records consent: creates/updates the authoritative ConsentRecords row (ConsentType=age_18_gambling,
    // LawfulBasis=consent, IP cipher proof) AND the ViewerAgeConsent cache in one tx; publishes
    // AgeConsentGrantedEvent. Idempotent per (BroadcasterId,ViewerUserId). Returns the consent view.
    Task<Result<AgeConsentDto>> GrantAsync(Guid broadcasterId, GrantAgeConsentRequest request, CancellationToken ct = default);

    // Withdraws consent: sets ConsentRecords.Status=withdrawn + cache RevokedAt; publishes
    // AgeConsentRevokedEvent. Idempotent. Returns the consent view.
    Task<Result<AgeConsentDto>> RevokeAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);
}
```

### 3.7 `ISavingsJarService` — pooled cross-channel accounts (federation-trust gated)

All jar mutations enforce the **membership predicate** (`JarId ∈ accepted SavingsJarMemberships for the
acting tenant`) — the cross-tenant RLS guard (schema §4) — before any balance change. A partner can never
withdraw beyond its `WithdrawalCap` / `MaxWithdrawalPerChannel`.

```csharp
public interface ISavingsJarService
{
    // Creates a jar owned by broadcasterId + the owner SavingsJarMembership (Role=owner, Status=accepted)
    // in one tx. Returns the jar.
    Task<Result<SavingsJarDto>> CreateJarAsync(Guid broadcasterId, CreateSavingsJarRequest request, CancellationToken ct = default);

    Task<Result<SavingsJarDto>> GetJarAsync(Guid broadcasterId, Guid jarId, CancellationToken ct = default);

    // Jars this tenant owns or has an accepted membership in. Read-only.
    Task<Result<IReadOnlyList<SavingsJarDto>>> ListJarsForChannelAsync(Guid broadcasterId, CancellationToken ct = default);

    // Owner invites a partner channel: creates a SavingsJarMembership (Status=pending) with caps;
    // publishes SavingsJarInviteSentEvent. JAR_MEMBERSHIP_REQUIRED if caller isn't owner. Returns membership.
    Task<Result<SavingsJarMembershipDto>> InviteChannelAsync(Guid broadcasterId, InviteChannelRequest request, CancellationToken ct = default);

    // Invited channel accepts its own pending membership (mutual-consent federation): Status=accepted,
    // AcceptedAt set; publishes SavingsJarMembershipChangedEvent. Returns membership.
    Task<Result<SavingsJarMembershipDto>> AcceptMembershipAsync(Guid broadcasterId, Guid membershipId, CancellationToken ct = default);

    // Owner or self revokes a membership: Status=revoked; publishes SavingsJarMembershipChangedEvent.
    Task<Result> RevokeMembershipAsync(Guid broadcasterId, Guid membershipId, CancellationToken ct = default);

    // Contributes Amount(>0) from a viewer's channel account into the jar in one tx: verifies membership +
    // jar IsOpen (JAR_NOT_OPEN) + ContributionCapPerStream (JAR_CAP_EXCEEDED); debits the viewer account
    // (EntryType=jar_contribute) → INSUFFICIENT_FUNDS; increments SavingsJar.Balance; appends an audited
    // JarContribution (MovementType=contribute, LedgerEntryId set); publishes JarContributedEvent and
    // JarGoalReachedEvent when GoalAmount is crossed. Returns the movement.
    Task<Result<JarMovementDto>> ContributeAsync(Guid broadcasterId, JarContributeRequest request, CancellationToken ct = default);

    // Withdraws Amount(>0) from the jar back to a channel account in one tx: verifies membership +
    // WithdrawalCap + MaxWithdrawalPerChannel (JAR_CAP_EXCEEDED) + jar Balance>=Amount; decrements
    // SavingsJar.Balance; credits the target account (EntryType=jar_withdraw); appends an audited
    // JarContribution (MovementType=withdraw, ActorUserId set); publishes JarWithdrawnEvent. Returns the movement.
    Task<Result<JarMovementDto>> WithdrawAsync(Guid broadcasterId, JarWithdrawRequest request, CancellationToken ct = default);

    // Paginated audited movement log for a jar (federation audit view). Read-only.
    Task<Result<PagedList<JarMovementDto>>> GetJarHistoryAsync(Guid broadcasterId, Guid jarId, PaginationParams pagination, CancellationToken ct = default);
}
```

### 3.8 `IEconomyLeaderboardService` — rankings (channel + jar), opt-out respected

```csharp
public interface IEconomyLeaderboardService
{
    Task<Result<IReadOnlyList<LeaderboardConfigDto>>> ListConfigsAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<LeaderboardConfigDto>> UpsertConfigAsync(Guid broadcasterId, UpsertLeaderboardConfigRequest request, CancellationToken ct = default);
    Task<Result> DeleteConfigAsync(Guid broadcasterId, Guid configId, CancellationToken ct = default);

    // Computes a live ranking for the config's Metric/Period/Scope, EXCLUDING viewers with a
    // LeaderboardOptOut row; returns the top TopN (or `top` override) entries. Read-only.
    Task<Result<IReadOnlyList<LeaderboardEntryDto>>> GetRankingAsync(Guid broadcasterId, Guid configId, int? top, CancellationToken ct = default);

    // Freezes the current standings for a closed period into append-only LeaderboardSnapshots (one row per
    // rank). Returns the captured rows. Called by the period-close background job.
    Task<Result<IReadOnlyList<LeaderboardEntryDto>>> CaptureSnapshotAsync(Guid broadcasterId, Guid configId, string periodKey, CancellationToken ct = default);

    // GDPR opt-out: upserts a LeaderboardOptOut for the viewer (excluded from all live rankings going
    // forward). Idempotent. Also writes the ConsentRecords leaderboard_opt_in=withdrawn marker via GDPR svc.
    Task<Result> OptOutAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);

    // Removes the opt-out (re-includes the viewer). Idempotent.
    Task<Result> OptInAsync(Guid broadcasterId, Guid viewerUserId, CancellationToken ct = default);
}
```

---

## 4. DTOs / contracts

New file `NomNomzBot.Application/DTOs/Economy/EconomyDtos.cs` (responses) and
`NomNomzBot.Application/DTOs/Economy/EconomyRequests.cs` (requests). Records, `Nullable` enabled.

### Responses

```csharp
public sealed record CurrencyConfigDto(Guid Id, Guid BroadcasterId, string CurrencyName, string? CurrencyNamePlural, string? IconUrl, bool IsEnabled, long StartingBalance, long? MaxBalance, int DecimalPlaces, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record EarningRuleDto(Guid Id, string Source, bool IsEnabled, long Rate, int? UnitWindowSeconds, long? PerWindowCap, long? PerStreamCap, int? MinRoleLevel, int ConfigSchemaVersion, IReadOnlyDictionary<string, object?>? BonusConfig);

public sealed record CurrencyAccountDto(Guid Id, Guid ViewerUserId, string ViewerExternalUserId, string ViewerProvider, long Balance, long LifetimeEarned, long LifetimeSpent, bool IsFrozen, DateTime? LastActivityAt);

public sealed record CurrencyLedgerEntryDto(long Id, long TenantPosition, Guid AccountId, Guid ViewerUserId, long Amount, long BalanceAfter, string EntryType, string? SourceType, Guid? SourceId, long? RelatedEntryId, Guid? EventId, string? Reason, Guid? ActorUserId, DateTime CreatedAt);

public sealed record TransferResultDto(CurrencyLedgerEntryDto Debit, CurrencyLedgerEntryDto Credit);

public sealed record CatalogItemDto(Guid Id, string Name, string? Description, string SinkType, long Cost, string? IconUrl, bool IsEnabled, string Permission, Guid? PipelineId, int CooldownSeconds, bool CooldownPerUser, int? StockLimit, int? StockRemaining, int? MaxPerViewerPerStream, int SortOrder, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CatalogPurchaseDto(long Id, Guid CatalogItemId, Guid BuyerUserId, Guid BuyerAccountId, long CostPaid, string ItemNameSnapshot, string Status, long? LedgerEntryId, string? InputArgs, DateTime CreatedAt);

public sealed record GameConfigDto(Guid Id, string GameType, string Category, bool IsEnabled, bool Requires18Plus, long? MinBet, long? MaxBet, decimal? HouseEdgePercent, decimal? WinChancePercent, decimal? PayoutMultiplier, int CooldownSeconds, int CooldownFloorSeconds, int? MaxPlaysPerStream, string Permission, IReadOnlyDictionary<string, object?>? Config);

public sealed record GamePlayDto(long Id, Guid GameConfigId, Guid PlayerUserId, long BetAmount, string Outcome, long PayoutAmount, long NetResult, DateTime CreatedAt);

public sealed record GamePlayResultDto(long Id, string GameType, string Outcome, long BetAmount, long PayoutAmount, long NetResult, long BalanceAfter, IReadOnlyDictionary<string, object?>? Result);

// Live-games ↔ economy currency-domain contracts (consumed by live-games.md §3.3).
public sealed record LiveGameStakeCommand(Guid SessionId, Guid ViewerUserId, long Amount);
public sealed record LiveGameStakeResult(CurrencyAccountDto Account, long BetLedgerEntryId);
public sealed record LiveGameSettlement(Guid SessionId, IReadOnlyList<LiveGameSettlementLine> Lines);
public sealed record LiveGameSettlementLine(Guid UserId, Guid AccountId, long Stake, long BetLedgerEntryId, string Outcome, long Payout);  // Outcome ∈ win|lose|push|jackpot
public sealed record LiveGameSettlementResult(int WinnerCount, long TotalPaidOut, IReadOnlyList<long> GamePlayIds);

public sealed record AgeConsentDto(Guid ViewerUserId, Guid ConsentRecordId, bool Granted, DateTime ConfirmedAt, DateTime? RevokedAt, string ConfirmationMethod);

public sealed record SavingsJarDto(Guid Id, Guid OwnerBroadcasterId, string Name, string? Description, long? GoalAmount, long Balance, string? IconUrl, bool IsOpen, long? MaxWithdrawalPerChannel, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record SavingsJarMembershipDto(Guid Id, Guid JarId, Guid MemberBroadcasterId, string Role, string Status, long? ContributionCapPerStream, long? WithdrawalCap, Guid? InvitedByBroadcasterId, DateTime? AcceptedAt);

public sealed record JarMovementDto(long Id, Guid JarId, Guid SourceBroadcasterId, Guid? ContributorUserId, long Amount, string MovementType, long JarBalanceAfter, long? LedgerEntryId, Guid? ActorUserId, DateTime CreatedAt);

public sealed record EarnResultDto(Guid ViewerUserId, long AmountCredited, bool Capped);

public sealed record LeaderboardConfigDto(Guid Id, Guid? BroadcasterId, Guid? JarId, string Metric, string Scope, string Period, bool IsPublic, int TopN, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record LeaderboardEntryDto(int Rank, Guid? SubjectUserId, Guid? SubjectAccountId, string DisplayName, long Value);
```

### Requests / commands

```csharp
public sealed record UpsertCurrencyConfigRequest(string CurrencyName, string? CurrencyNamePlural, string? IconUrl, bool IsEnabled, long StartingBalance, long? MaxBalance, int DecimalPlaces);

public sealed record UpsertEarningRuleRequest(string Source, bool IsEnabled, long Rate, int? UnitWindowSeconds, long? PerWindowCap, long? PerStreamCap, int? MinRoleLevel, IReadOnlyDictionary<string, object?>? BonusConfig);

// Sign of Amount decides credit (+) vs debit (-). EntryType MUST be one of the [VC:enum] tokens.
public sealed record PostLedgerEntryCommand(Guid ViewerUserId, long Amount, string EntryType, string? SourceType, Guid? SourceId, Guid? EventId, string? Reason, Guid? ActorUserId, string? IdempotencyKey);

public sealed record TransferCommand(Guid FromViewerUserId, Guid ToViewerUserId, long Amount, string? Reason, Guid? ActorUserId);

public sealed record AdminAdjustCommand(Guid ViewerUserId, long Amount, string Reason, Guid ActorUserId);

public sealed record EarnRequest(Guid ViewerUserId, string Source, long Units, Guid? EventId, int? ViewerRoleLevel, IReadOnlyDictionary<string, object?>? Context);

public sealed record WatchTimeBatchRequest(IReadOnlyList<WatchTimeViewer> Viewers, int WindowSeconds, Guid? StreamId);
public sealed record WatchTimeViewer(Guid ViewerUserId, int PresentSeconds, bool PresenceVerified, int RoleLevel);

public sealed record CreateCatalogItemRequest(string Name, string? Description, string SinkType, long Cost, string? IconUrl, bool IsEnabled, string Permission, Guid? PipelineId, int CooldownSeconds, bool CooldownPerUser, int? StockLimit, int? MaxPerViewerPerStream, int SortOrder);
public sealed record UpdateCatalogItemRequest(string? Name, string? Description, long? Cost, string? IconUrl, bool? IsEnabled, string? Permission, Guid? PipelineId, int? CooldownSeconds, bool? CooldownPerUser, int? StockLimit, int? MaxPerViewerPerStream, int? SortOrder);

public sealed record PurchaseRequest(Guid ItemId, Guid BuyerUserId, string? InputArgs, int RoleLevel, string? IdempotencyKey);
public sealed record RefundRequest(string Reason, Guid ActorUserId);
public sealed record PurchaseFilter(Guid? CatalogItemId, Guid? BuyerUserId, string? Status);

public sealed record UpsertGameConfigRequest(string GameType, string Category, bool IsEnabled, bool Requires18Plus, long? MinBet, long? MaxBet, decimal? HouseEdgePercent, decimal? WinChancePercent, decimal? PayoutMultiplier, int CooldownSeconds, int? MaxPlaysPerStream, string Permission, IReadOnlyDictionary<string, object?>? Config);
public sealed record PlayGameRequest(Guid GameConfigId, Guid PlayerUserId, long BetAmount, int RoleLevel);
public sealed record GameHistoryFilter(Guid? GameConfigId, Guid? PlayerUserId, string? Outcome);

public sealed record GrantAgeConsentRequest(Guid ViewerUserId, string ConfirmationMethod, string? IpAddress, string? ConsentVersion);

public sealed record CreateSavingsJarRequest(string Name, string? Description, long? GoalAmount, string? IconUrl, bool IsOpen, long? MaxWithdrawalPerChannel);
public sealed record InviteChannelRequest(Guid JarId, Guid InvitedBroadcasterId, string Role, long? ContributionCapPerStream, long? WithdrawalCap);
public sealed record JarContributeRequest(Guid JarId, Guid ContributorUserId, long Amount);
public sealed record JarWithdrawRequest(Guid JarId, Guid TargetViewerUserId, long Amount, Guid ActorUserId);

public sealed record UpsertLeaderboardConfigRequest(Guid? Id, string Metric, string Scope, string Period, bool IsPublic, int TopN, Guid? JarId);
```

---

## 5. Controller endpoints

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

### CurrencyController — `api/v{version}/channels/{channelId}/economy`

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

### CatalogController — `.../economy/catalog`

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

> **Music bump redeems** (see `music-sr.md` §3.8) are ordinary `CatalogItem` rows — a `music_queue_jump` `SinkType` with a `PipelineId` that performs the bump. They are **opt-in, off by default**: the streamer creates them (e.g. a *"bump my song"* item). On purchase, the resulting `CatalogPurchase.Id` is what `music-sr` records as `SongRequestItem.CatalogPurchaseId` to place the request in the bump band. The song-request **raffle** (`music-sr.md` §3.11, a *chance* at a bump) is a **separate** sink — the entry fee spends points and records its `CatalogPurchaseId` on the raffle entry, not on a song. No always-on paid lane exists.

### GamesController — `.../economy/games`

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

### SavingsJarsController — `.../economy/jars`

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

### EconomyLeaderboardsController — `.../economy/leaderboards`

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

### GameSessionsController — `api/v{version}/channels/{channelId}/games/sessions` (live games)

Not part of this subsystem's own controllers — the live-games overlay rounds (`live-games.md`) ride the economy ledger through `IGameService.StakeLiveGameEntryAsync` / `SettleLiveGameAsync` / `RefundLiveGameAsync` (§3.5). Its five routes are listed here because they share the `Game*` entities: `GET /active`, `GET /` and `GET /catalog` (`games:session:read`, Moderator), `POST /` (`games:session:start`, Moderator) and `DELETE /{sessionId}` (`games:session:cancel`, Moderator). The per-game config (odds, bets, enable) stays the Broadcaster's `economy:games:write`.

---

## 6. Pipeline actions

One class per action, one file each, in `NomNomzBot.Infrastructure/Economy/PipelineActions/`, each implementing the
**live `ICommandAction`** (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`):

```csharp
public interface ICommandAction
{
    string ActionType { get; }
    LocalizedText Category { get; }     // a resource KEY, one per domain folder — economy uses "pipeline.category.economy"
    LocalizedText Description { get; }  // a resource KEY, unique per action, e.g. "pipeline.grant_currency.description"
    IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];   // typed step-form schema (number / text / …), Description = help KEY
    bool ResolvesOwnTemplates => false;                          // false: the engine's central pass renders templated fields
    Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action);
}
```

Params are read from the step's `ActionDefinition` with `action.GetInt("amount")` / `action.GetString("reason")` (already template-rendered). The tenant is `ctx.BroadcasterId` (a `Guid` — no parse), the viewer is `Guid.TryParse(ctx.TriggeredByUserId, …)` (a `string` on the context — fail closed when it is not a valid id), the token is `ctx.CancellationToken`, and outputs go into `ctx.Variables` (a `Dictionary<string,string>`, so values are `ToString()`ed). These let economy ride the existing command/event pipeline (e.g. `!balance`, reward-driven payouts). The consolidated `ActionContext` / `Type` shape this section used to target does not exist — `ICommandAction` above is the only contract.

| Action | `ActionType` | Config params | Behavior |
|---|---|---|---|
| `GrantCurrencyAction` | `grant_currency` | `amount:int` (or template), `reason:string?`, `source_type:string?` | Credits the triggering viewer via `ICurrencyAccountService.PostLedgerEntryAsync` (EntryType=earn_pipeline). Output = new balance. Fails closed if currency disabled. |
| `DeductCurrencyAction` | `deduct_currency` | `amount:int`, `reason:string?` | Debits the viewer; `ActionResult.Failure` (stops pipeline) on `INSUFFICIENT_FUNDS`. Output = new balance. |
| `CheckBalanceAction` | `check_balance` | `min:int?`, `set_var:string?` | Reads balance; writes it into `ctx.Variables[set_var ?? "balance"]`; `Failure` when `min` set and balance<min (gates downstream steps). |
| `PlayGameAction` | `play_game` | `game_type:string`, `bet:int` (or template) | Calls `IGameService.PlayAsync`; writes `outcome`/`payout`/`net` into `ctx.Variables`; applies the optional 18+ gate only when `Requires18Plus=true` + config. Fails closed if game disabled/unknown. |
| `JarContributeAction` | `jar_contribute` | `jar_id:string(encoded id — decoded with `OwnedIdCodec`, not `Guid.Parse`)`, `amount:int` | Contributes the viewer's currency to a jar via `ISavingsJarService.ContributeAsync` (membership + caps enforced). Output = jar balance after. |

There is **no manual registration**: `services.AddImplementationsOf<ICommandAction>(…)` in `DependencyInjection.cs` scans the assembly, so dropping the class into `Economy/PipelineActions/` makes it live at next boot. The action set is surfaced through the self-describing `GET pipelines/actions` catalogue (`Category`, `Description`, `Fields`), which the pipeline builder renders — a new action adds no frontend code.

---

## 7. DI registration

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
- `ITenantSequenceAllocator` — **one implementation, provider branch inside it** (see the DI list above): `TenantSequenceAllocator` pins the `TenantSequences` row with `SELECT … FOR UPDATE` on Npgsql and relies on SQLite's write-transaction exclusion (`BEGIN IMMEDIATE`) otherwise. It is the **only** economy code that is provider-specific; everything else is one EF model across both providers. The earlier design of two impls (`PostgresTenantSequenceAllocator` / `SqliteTenantSequenceAllocator`) selected by `DeploymentProfile.DbProvider` was not built.
- Cross-tenant `SavingsJar*` isolation: Postgres profile adds the membership-predicate RLS interceptor; lite
  (SQLite) relies on the EF membership-predicate query filter alone (same predicate code path,
  `RlsEnabled=false`). No separate economy impl — the persistence layer's profile adapter handles it.
- No economy service needs Redis/Wasmtime/Jint/KMS branches; it inherits `ICacheService` (HybridCache
  L1/L1+L2) and `IEventBus` (in-proc / Redis) transparently from the platform DI.

`[VC:JSON]`/`[VC:enum]` `ValueConverter`+`ValueComparer` registrations for `BonusConfigJson`, `ConfigJson`,
`ResultJson`, and every enum-token column go in the economy EF `IEntityTypeConfiguration<T>` classes under
`NomNomzBot.Infrastructure/Persistence/Configurations/` (one per entity), reusing the shared portable
Newtonsoft.Json converter convention (schema §1.4) — **not** `HasColumnType("jsonb")`.

---

## 8. Dependencies (from the stack doc)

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

---

## 9. Decisions (resolved)

Two cross-subsystem alignment decisions, both binding:

1. **`BroadcasterId` is `Guid` across the entire economy subsystem.** The locked schema (§1.1) mandates the
   `string`→`Guid` widening of `ITenantScoped.BroadcasterId` as part of this rebuild, so the economy
   interfaces are coded to the `Guid` target and stay that way. This depends on the tenant-key widening:
   while live `ITenantScoped.BroadcasterId` is still `string` and existing services (e.g. `IRewardService`)
   take `string broadcasterId`, a thin `Guid.Parse` adapter at the controller boundary bridges the gap. The
   economy interfaces are never weakened back to `string`.
2. **Economy ledger PII protection is row-level `[PII-hash]`/`[PII-scrub]`, not per-event crypto-shred.** No
   economy event is multi-subject (gift-sub/raid live in the engagement domain), so per-event crypto-shred
   does not apply here; ledger subject PII is protected as `[PII-hash]`/`[PII-scrub]` row data. Subject-level
   erasure of that data is delivered through the shared GDPR subsystem (decisions doc #10), which the economy
   ledger consumes rather than reimplements.
3. **A game's category never lifts its gambling cooldown floor** (Arc, 2026-10-19, pending Stoney). A gambling
   game always enforces at least the floor (5 minutes today), and changing the category does not remove it
   for a game the owner set up as gambling. `GameConfigDto.CooldownFloorSeconds` carries the floor, so the
   dashboard shows it from the API and never hard-codes it. Server refusal messages are English only; the
   dashboard shows a translated text keyed by `ErrorCode`.

---

<!-- merged-from: design/spec/rewards.md | last change 2026-11-13 -->

# Rewards — Interface Specification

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

## Binding conventions (every signature below obeys these)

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

---

## 1. Entities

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

### 1.1 Manageable vs read-only — the load-bearing distinction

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

### 1.2 Discovery — how a reward gets a local row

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

---

## 2. Domain events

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

---

## 3. Service interfaces

Contracts in `NomNomzBot.Application/Rewards/Services/`; implementations in `NomNomzBot.Infrastructure/Rewards/`,
registered by the `I<X>Service` convention (`AddServicesByConvention`). Every fallible op returns
`Result`/`Result<T>`. Helix calls go through `ITwitchChannelPointsApi` (`twitch-helix.md`:
`Create/Update/Delete CustomRewardAsync`, `GetCustomRewardsAsync`, `GetCustomRewardRedemptionsAsync`,
`UpdateRedemptionStatusAsync`) — this subsystem never builds raw Helix requests.

### 3.1 `IRewardService` — reward lifecycle, redemption queue, local metadata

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

### 3.2 `IRedemptionTimerService` — countdowns

See §10.

### 3.3 `RewardRedeemedHandler` — redemption → behavior (the B7 trigger)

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

### 3.4 `RewardRedemptionProjection : IProjection` — the F.6 queue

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

---

## 4. DTOs / contracts

`NomNomzBot.Application/Rewards/Dtos/RewardDtos.cs`, serialized **Newtonsoft.Json**.

### Responses

- `RewardDetail` — `Id, Title, Prompt?, Response?, Cost, IsEnabled, IsManageable, IsUserInputRequired, IsPaused,
  IsMigrationPending, BackgroundColor?, ImageUrl?, MaxPerStream?, MaxPerUserPerStream?, GlobalCooldownSeconds?,
  TimerDurationSeconds?, PipelineId?, CreatedAt, UpdatedAt`. A list row carries this **same** shape as get/create.
- `RedemptionListItem` — `RedemptionId, RewardId, RewardTitle, UserId, UserDisplayName, UserAvatarUrl?, Cost,
  UserInput?, Status, RedeemedAt`.
- `RedemptionTimerDto` — see §10.

### Requests

- `CreateRewardRequest` — `Title` (required), `Cost` (required), `Prompt?`, `Response?`, `IsUserInputRequired`,
  `BackgroundColor?`, `MaxPerStream?`, `MaxPerUserPerStream?`, `GlobalCooldownSeconds?`, `TimerDurationSeconds?`,
  `PipelineId?`.
- `UpdateRewardRequest` — every field optional (PATCH semantics): the create fields plus `IsEnabled?`, `IsPaused?`.
  `Response`: `null` leaves unchanged, `""` clears. `TimerDurationSeconds`: `0` clears. `PipelineId`: `Guid.Empty`
  clears. There is no `IsManaged`/`IsManageable` on either request — a reward cannot change creator except through
  `RecreateUnderBotAsync`.
- Fulfil / refund carry no body: the acting user comes from the JWT and the status is the route.

---

## 5. Controller endpoints

`RewardsController` under `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, `[Authorize]`,
`[Tags("Rewards")]`, inherits `BaseController`, routes through `ResultResponse`/`GetPaginatedResponse`. The tenant
`{channelId}` is a route segment on the built route.

**Role gate.** Every action carries `[RequireAction("<key>")]` (Gate-2, resolved by the seeded
`ActionDefinitions`, `roles-permissions.md`): `reward:read` (default Moderator, floor Vip),
`reward:manage` (Editor), `reward:sync` (Broadcaster), `reward:redemption:fulfill` and `reward:redemption:refund` (Moderator,
for the two queue decisions). Timers are gated by `reward:manage`. `reward:redemption:read` is seeded but unused. Gate-1
is `[Authorize]` + tenant resolution.

### RewardsController — `api/v{version}/channels/{channelId}/rewards`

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

---

## 6. Pipeline actions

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

---

## 7. DI registration

Nothing here is registered by hand in `NomNomzBot.Infrastructure/DependencyInjection.cs`:

- `IRewardService` / `IRedemptionTimerService` bind by the `I<X>Service` convention (`AddServicesByConvention`).
- `RewardRedeemedHandler`, `RewardLifecycleHandler`, `RewardSeedOnOnboardingHandler`, `WatchStreakHandler` and the
  other `IEventHandler<T>` classes are picked up by the handler scan (scoped).
- `RewardRedemptionProjection` and `WatchStreakProjection` are multi-registered `IProjection`s found by the scan.
- `RedemptionFulfillAction` / `RedemptionRefundAction` are found by the transient `ICommandAction` scan.
- `RedemptionTimerExpiryService` (a `BackgroundService`) is found by the hosted-worker scan.

---

## 8. Dependencies (from the stack doc)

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

---

## 9. Decisions (resolved)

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

---

## 10. Redemption timers ("streamer does X for Y")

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

## 11. Watch streaks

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

## 12. Extra events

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

## 13. Leaderboard

`GET /rewards/leaderboard` (`reward:read`) returns the **top 50 chatters ranked by message count** as
`LeaderboardEntryDto(Rank, UserId, InternalUserId?, DisplayName, Points)` — `Points` is the chat message count, not
channel points. It groups `ChatMessages` by user, sorts in memory (the SQLite EF provider cannot translate
`GroupBy` + ordered projection), and resolves display names and the internal `User.Id` (the key the analytics viewer
endpoint uses, so a leaderboard row can open that viewer's detail) by joining on `User.TwitchUserId`. It reads from
the controller's `IApplicationDbContext`, not a service.

## 14. Blast radius (delete)

Deleting a reward is `[DestructiveAction(HasCountedBlastRadius = true)]` (S-CONSEQ). The dashboard **must** call
`GET /rewards/{rewardId}/blast-radius` and render the result before the delete confirm can proceed.
`IRewardService.GetDeleteBlastRadiusAsync` returns a `BlastRadiusDto` of **real, counted** dependents:
`Redemptions` (with a sample of redeemer names) and `RedemptionTimers`, both keyed on `Reward.TwitchRewardId`
because they carry Twitch's reward UUID, not our row id. A reward never synced to Twitch has no `TwitchRewardId`, so
nothing can reference it — a verified zero, not a skipped check. `IsMinimum` is `false` (the total is exhaustive).
`NOT_FOUND` when the reward is not in this tenant. `DeleteAsync` itself deletes a manageable reward on Twitch first
and clears `TwitchRewardId` before the soft-delete, so the next sync cannot trip the
`(BroadcasterId, TwitchRewardId)` unique index.

## 15. Local kill switch

`Reward.IsEnabled = false` is the **bot-side kill switch** for a reward: `RewardRedeemedHandler` returns before any
bot behavior — no redemption timer, no bound pipeline, no `Response` text, no generic event response — even though
Twitch itself already granted the redemption (logged at debug). It is separate from Twitch's own pause state
(`IsPaused`, synced from the update feed, which makes Twitch stop accepting redemptions). For a manageable reward
`IsEnabled` is also a Twitch-facing field and is pushed to Helix on update; for a read-only reward it cannot be
changed through the bot (`FORBIDDEN`). A reward with **no** local row is unaffected — it falls through to the generic
event response.

---

<!-- merged-from: design/spec/giveaways.md | last change 2026-10-28 -->

# Interface Specification — Giveaways Subsystem

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content; `Quotes` G.5, `NamedCounters` G.4); economy `economy.md` (`ICurrencyAccountService.PostLedgerEntryAsync`); pipeline `commands-pipelines.md` (`ICommandAction`/`ActionContext` §3.13, trigger kinds §4.1, `IPipelineExecutor`); chat `ChatController`; whisper send `ITwitchWhispersApi.SendWhisperAsync` (twitch-helix.md §3.2); crypto `gdpr-crypto.md` (`IFieldCipher` AEAD); community `community-dashboard.md` (active-viewer resolution); widgets `widgets-overlays.md` (`IWidgetNotifier`); roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`/`PaginatedResponse<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **As-built (2026-09-30):** the entry, draw, redraw, claim-window, code-pool and fulfillment paths are built. **Not built — S065-remaining:** (1) the announce-mode chat line (a winner announcement in chat when a giveaway is drawn — `GiveawayDrawnEvent` is published, but nothing in chat says who won) and (2) the first-party `giveaway` overlay widget (§6). Each unbuilt part is marked where it appears and stays as the target design.

> **Why.** A purpose-built giveaway tool — keyword/active-viewer entry, eligibility filters, sub-luck weighting, multi-winner weighted draw, re-roll, winner history, and four prize-fulfillment modes (announce / currency / pipeline / **code-key pool**) — is a baseline on StreamElements/Streamlabs and was a corpus gap. Distinct from the economy's instant games and the live-games engine: this is a *campaign* (open → collect entries → draw winners → fulfill), not a per-play game.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Two entry modes** (`EntryMode`): **`keyword`** — viewers type the giveaway's keyword while it's open (one `GiveawayEntry` each); **`active_viewers`** — no entry needed, the draw pulls from recently-active chatters (resolved via `community-dashboard.md`). |
| D2 | **One active (`open`/`closed`-not-yet-drawn) giveaway per channel** — clear keyword, no contention. `OpenAsync` fails `GIVEAWAY_ALREADY_ACTIVE` otherwise. |
| D3 | **Eligibility is opt-in / default-everyone** (`EligibilityJson`): require-follower, require-sub, min-watch-minutes, min-account-age-days, min community standing. Empty = everyone (per the opt-in/default-deny rule). |
| D4 | **Weighting (sub-luck) default OFF** (`WeightingJson` null = 1 ticket each). When set, tickets scale by sub tier / role (e.g. `{sub_t1:2, sub_t3:4, vip:2}`). The broadcaster is **always** excluded from winning; mods excluded iff `ExcludeModerators`. |
| D5 | **Four prize modes** (`PrizeMode`, owner-selected all four): **`announce`** (draw + name only; the in-chat winner line is **not built — S065-remaining**); **`currency`** (fixed `PrizeCurrencyAmount` or `PrizeFromPot` = the summed entry costs, credited via economy); **`pipeline`** (run `PrizePipelineId` once per winner — grant/whisper/TTS/webhook, anything the engine does); **`code_pool`** (each winner gets a unique unused code from a `GiveawayCodePool`, delivered by **direct message** on the winner's platform). **Value-out gate (same rule as `economy.md` §3.5 / `live-games.md` D8):** a `code_pool` prize has real-world value, so a `code_pool` giveaway with `EntryCost > 0` (points buy a chance at value-out = gambling) is refused at create/update (`VALUE_OUT_PAID_ENTRY`) unless the broadcaster explicitly sets **`Requires18Plus = true`** on that giveaway. With `Requires18Plus` on, `EnterAsync` requires the entrant to have granted age consent through `IAgeConsentService.HasGrantedAsync` (`AGE_CONSENT_REQUIRED` when not). The gate is a per-giveaway flag, not a channel-level toggle; free-entry `code_pool` giveaways carry no gate and ignore the flag. `currency`/`announce`/`pipeline` prizes stay fun-money (zero value-out) and are ungated. |
| D6 | **Codes are secrets.** `GiveawayCode.CodeCipher` is **AEAD-encrypted via `IFieldCipher`** ([PII-shred]); the plaintext is **never** returned by a list/read API (masked), only delivered to the winner by direct message through `IPlatformDirectMessageSender` (platform-generic; Twitch = Helix whispers, Kick/YouTube/X = their DM surface where it exists). Where the winner's platform has no DM capability (`CAPABILITY_UNSUPPORTED`) or the send fails (platform restriction), the code stays assigned and **is revealed to the broadcaster in winner history** for manual relay — never lost, never leaked to others. |
| D7 | **Optional claim window** (`ClaimWindowMinutes`, null = none): a drawn winner must respond within the window or auto-`forfeited` → re-roll. |
| D8 | **Pipeline + redemption driven.** `open_giveaway` / `draw_giveaway` / `enter_giveaway` actions let a command, timer, or channel-point redemption open a giveaway or enter the triggering viewer. `GiveawayDrawnEvent` fires per draw. |
| D9 | **Schema additions (Domain G):** **G.6 `Giveaway`**, **G.7 `GiveawayEntry`**, **G.8 `GiveawayWinner`**, **G.9 `GiveawayCodePool`**, **G.10 `GiveawayCode`**. Economy delta: `EntryType` enum gains `spend_giveaway` / `earn_giveaway`. |

---

## 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter (except append-only winners), `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`Giveaway`** | **G.6 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Title string(140)`; `EntryMode string(20)` **[VC:enum]** (`keyword`\|`active_viewers`); `Keyword string(50)?`; `EntryCost long?` (loyalty points; null/0 = free); `MaxEntriesPerUser int` (default 1); `EligibilityJson text?` **[VC:JSON]**; `WeightingJson text?` **[VC:JSON]**; `WinnerCount int` (default 1); `ExcludeModerators bool`; `ClaimWindowMinutes int?`; `PrizeMode string(20)` **[VC:enum]** (`announce`\|`currency`\|`pipeline`\|`code_pool`); `PrizeCurrencyAmount long?`; `PrizeFromPot bool`; `PrizePipelineId Guid?` FK→`Pipelines.Id`; `PrizeCodePoolId Guid?` FK→`GiveawayCodePool.Id`; `Requires18Plus bool` (default false — the value-out gate, D5); `Status string(20)` **[VC:enum]** (`draft`\|`open`\|`closed`\|`drawn`\|`archived`); `OpenedAt/ClosesAt/DrawnAt DateTime?` (`ClosesAt` = when the giveaway actually closed — stamped by a manual `CloseAsync` or the auto-close sweep — a lifecycle record, not a target); `ScheduledCloseAt DateTime?` (optional auto-close target set at create/update, must be strictly in the future; `GiveawayAutoCloseWorker` closes any `open` giveaway once it passes, exactly like a manual close; null = manual close only); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(BroadcasterId, Status)`. |
| **`GiveawayEntry`** | **G.7 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `GiveawayId Guid` FK→`Giveaway.Id` Index; `ViewerUserId Guid` FK→`Users.Id`; `Provider string(20)` **[VC:enum `Platform`]** + `ProviderUserId string(100)` **[PII-hash]** (platform connection the entry arrived on); `ViewerTwitchUserId string(50)?` **[PII-hash]** (nullable Twitch projection); `TicketCount int` (weighted, D4); `EntryCostLedgerEntryId long?` (if paid); `EnteredAt DateTime`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(GiveawayId, ViewerUserId)`. |
| **`GiveawayWinner`** | **G.8 (NEW)** `[APPEND-ONLY]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `GiveawayId Guid` FK Index; `ViewerUserId Guid` FK→`Users.Id`; `Provider string(20)` **[VC:enum `Platform`]** + `ProviderUserId string(100)` **[PII-hash]** (the platform the winner is messaged on); `ViewerTwitchUserId string(50)?` **[PII-hash]** (nullable Twitch projection); `DrawnAt DateTime`; `Status string(20)` **[VC:enum]** (`drawn`\|`claimed`\|`forfeited`\|`redrawn`); `IsRedraw bool`; `AssignedCodeId Guid?` FK→`GiveawayCode.Id`; `FulfillmentLedgerEntryId long?` (currency payout); `WhisperDelivered bool?` (code mode). **Index** `(GiveawayId)`, `(BroadcasterId, DrawnAt)`. |
| **`GiveawayCodePool`** | **G.9 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `Name string(100)`; `Description string(300)?`; `CreatedAt/UpdatedAt/DeletedAt`. |
| **`GiveawayCode`** | **G.10 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `CodePoolId Guid` FK→`GiveawayCodePool.Id` Index; `CodeCipher text` **[PII-shred]** (AEAD via `IFieldCipher`, D6 — never plaintext at rest or in reads); `Label string(100)?`; `Status string(20)` **[VC:enum]** (`available`\|`assigned`\|`delivered`\|`revoked`); `AssignedWinnerId Guid?` FK→`GiveawayWinner.Id`; `AssignedAt DateTime?`; `CreatedAt/UpdatedAt/DeletedAt`. **Index** `(CodePoolId, Status)`. |

**Adjacent (used, owned elsewhere):** `CurrencyAccount`/`CurrencyLedgerEntry` (economy — entry-cost debit `spend_giveaway`, currency-prize credit `earn_giveaway`); `Pipelines` (pipeline prize); `Users` (every entrant is a get-or-create User — no fabricated entries).

---

## 2. Domain events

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

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.Giveaways`. All returns `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Giveaways/`.

### 3.1 `IGiveawayService`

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

### 3.2 `IGiveawayCodePoolService` (secret-safe code pools — D6)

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

---

## 4. Draw & fulfillment flow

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

**Economy delta (owner `economy.md`):** `EntryType` enum gains `spend_giveaway` (entry cost) and `earn_giveaway` (currency prize / pot payout) — the ledger primitive is unchanged.

---

## 5. Pipeline actions

`ICommandAction` (canonical contract). Registered `Transient`. Floors per §6.

| Type | Config | Behavior |
|---|---|---|
| `open_giveaway` | `giveaway_id` | `OpenAsync`. Lets a command/timer open a prepared giveaway. Fails closed if one is already active (D2). |
| `draw_giveaway` | `giveaway_id?` (null = the active one) | `DrawAsync`. |
| `enter_giveaway` | `giveaway_id?` (null = active) | `EnterAsync` for the triggering viewer — so a channel-point redemption can be "redeem to enter." Fails closed if no active giveaway / ineligible. |

In-chat keyword entry (the common path) is matched by the engine's keyword listener while a `keyword`-mode giveaway is `open` — not a per-giveaway command.

---

## 6. REST surface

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

---

## 7. DI registration

There is no `AddGiveaways()` extension. Registration lives in the shared Infrastructure `DependencyInjection.cs` and its assembly scans: `IGiveawayService` → `GiveawayService` and `IGiveawayCodePoolService` → `GiveawayCodePoolService` bind by the `I<X>Service` convention (Scoped; the pool service depends on the token protector for AEAD); `IGiveawayFulfillment` → `GiveawayFulfillment` is registered explicitly (Scoped — DbContext + ledger + pipeline engine + DM senders + protector; the engine is resolved lazily to avoid a DI cycle); `GiveawayKeywordListener` is an auto-discovered `IEventHandler<>` over the canonical chat fact (one generic listener, cross-platform; it also marks a drawn winner `claimed` when they speak inside the claim window); `GiveawayAutoCloseWorker` (closes giveaways past `ScheduledCloseAt`) and `GiveawayClaimSweepWorker` (forfeits unclaimed winners) ride the `AddHostedWorkers` assembly scan; the three pipeline actions are auto-discovered `ICommandAction`s; `IPlatformDirectMessageSender` is multi-bound per platform (Twitch only today). Code whisper via the existing `ITwitchWhispersApi.SendWhisperAsync(Guid fromUserId, string toTwitchUserId, string message)` (Helix Send Whisper — the sender is the tenant identity passed as `fromUserId`, resolved internally to `from_user_id` and sent on that identity's own user token with `user:manage:whispers` pre-checked; rate-limited — failures fall back to broadcaster reveal, D6).

---

## 8. Testing — prove behavior

- **Entry** — `EnterAsync` enforces eligibility (an ineligible viewer is rejected with the reason), dedups via the unique key, caps at `MaxEntriesPerUser`, debits `EntryCost` (`spend_giveaway`, `INSUFFICIENT_FUNDS` when broke), and assigns the weighted `TicketCount` from `WeightingJson` (a T3 sub gets the configured multiple; unweighted = 1).
- **Draw** — picks exactly `WinnerCount` **distinct** winners, never the broadcaster, weighted by tickets (statistical over many runs), and writes one `GiveawayWinner` per winner; `GiveawayDrawnEvent` carries the right ids + count.
- **Code pool** — each winner gets a **unique, previously-`available`** code (`→ delivered` on whisper success, `assigned`+`WhisperDelivered=false` on failure); a code is **never** reused across winners/giveaways; `GetPoolAsync` returns codes **masked** (assert no plaintext); a pool with fewer codes than winners returns `CODE_POOL_EXHAUSTED` and flags the un-coded winners (not silent).
- **Currency pot** — `PrizeFromPot` credits the winner the **summed** entry costs (assert the ledger entry amount = Σ `EntryCost`).
- **Re-roll** — `RedrawAsync` forfeits the target, draws a replacement excluding **all** prior winners, and re-fulfills (new code assigned / new credit / pipeline re-run).
- **Claim window** — an unclaimed winner past `ClaimWindowMinutes` is `forfeited` and re-drawable; the sweep is idempotent under `IRunOnceGuard`.
- **Secret custody** — `CodeCipher` is AEAD ciphertext at rest; no API path returns plaintext except the broadcaster-gated `RevealAssignedCodeAsync` / `/code` endpoint.

---

## 9. Decisions (resolved)

Two entry modes — keyword + active-viewers (D1); one active giveaway per channel (D2); opt-in eligibility (D3); default-off sub-luck weighting, broadcaster always excluded (D4); four prize modes incl. secret-safe code pools (D5/D6); optional claim window (D7); pipeline/redemption driven via three actions (D8); schema deltas G.6–G.10 + economy `EntryType` `spend_giveaway`/`earn_giveaway` (D9). Codes AEAD-encrypted, whisper-delivered, broadcaster-reveal fallback; winner history append-only.

---

<!-- merged-from: design/spec/supporter-events.md | last change 2026-09-30 -->

# Interface Specification — Supporter Events (monetization ingest)

**Status:** Implementable. Code the owner writes from this should compile first-try. Generalizes the earlier tips-only donation subsystem into one adapter-based monetization model (tips + memberships + merch + charity). The StreamElements/Streamlabs/Ko-fi work is preserved as `tip`-kind adapters.
**Sources of truth (provider ingress verified live 2026-06-23):** **webhook+HMAC** — Patreon (OAuth2 + `members`/`members:pledge` webhooks, sig `X-Patreon-Signature` HMAC-**MD5**), Fourthwall (Basic-auth mgmt + `order_placed`/`donation`/`subscription_*` webhooks, `X-Fourthwall-Hmac-SHA256`), Shopify (OAuth2 app + `orders/*` webhooks, `X-Shopify-Hmac-SHA256`, dedup `X-Shopify-Webhook-Id`, 5 s ack); **Socket.IO** — TipeeeStream (API key as `access_token`, socket host from `GET /v2.0/site/socket`, `donation`/`subscription`), TreatStream (OAuth2 socket token, `realTimeTreat`, **no payload id → composite dedup**); **raw WS** — Pally.gg (`wss://events.pally.gg?auth=KEY`, `campaigntip.notify`, 60 s keepalive, beta); **polling** — DonorDrive/Extra-Life (public `/donations` API, ETag, ~15 s). **StreamLoots excluded** — no public API/webhooks (scrape-only), not productionizable. Corpus: `webhooks.md` (inbound webhook adapter + HMAC verify + dedup); `integrations-oauth.md` (the vaulted OAuth connect for Patreon/Shopify/TreatStream); `economy.md` (optional reward-on-supporter-event); `widgets-overlays.md` (system Alert surface); `platform-conventions.md` (`IEventBus`, `IFieldCipher`, `IRunOnceGuard`, `IDeploymentProfileService`); `scaling-qos.md` (`IRateLimiter`); locked schema `2026-06-16-database-schema.md` (Domain P).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>` / `PaginatedResponse<T>`; `[ApiVersion("1.0")]`; UUIDv7 `Guid` PKs; `BroadcasterId Guid` tenant scope; soft-delete filter; Newtonsoft.Json; secrets AEAD via `IFieldCipher`.

> **Why.** "More donation and commerce options" spans three different shapes — one-time **tips**, recurring **memberships**, and product **merch orders** — plus **charity**. Rather than three subsystems, this is one **generic adapter system**: every provider is an `ISupporterSource` that normalizes its payload into a single `SupporterEvent` carrying a `Kind`; one normalized domain event fires `supporter.<kind>` pipeline triggers and the system Alert surface, and optionally rewards the supporter through the economy. Adding a provider = drop an adapter (and, for webhook providers, a verifier) — no engine change. This **replaces** the earlier tips-only donation subsystem.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **One model, one event, `Kind`-typed.** `SupporterEvent` carries `Kind ∈ {tip, membership, merch, charity}` + kind-relevant fields (amount/currency, tier, quantity/months, merch line-items, message, `IsRecurring`). One `SupporterEventReceived` domain event → `supporter.tip` / `supporter.membership` / `supporter.merch` / `supporter.charity` triggers, plus a catch-all `supporter.any`. The old `donation` trigger becomes `supporter.tip`. |
| D2 | **Generic adapter: `ISupporterSource`.** Each provider declares a `SourceKey` + `Capabilities` (which kinds it emits, its `ConnectionMode`) and **normalizes** its raw payload → `SupporterEvent`. Shipped adapters (11): `streamelements`, `streamlabs`, `kofi` (`tip`); `buymeacoffee` (tip+membership); `patreon` (membership), `fourthwall` (tip+membership+merch), `tipeee` (tip), `treatstream` (tip), `donordrive` (charity), `pally` (tip), `shopify` (merch). Adapters are **auto-discovered**. |
| D3 | **Four ingress modes, reusing existing primitives** (`ConnectionMode`): **`webhook`** — Ko-fi, Buy Me a Coffee, Patreon, Fourthwall, Shopify ingest through `webhooks.md`'s inbound endpoint. There is no single `Supporter` adapter kind: each provider has its own inbound-webhook adapter (`WebhookAdapterKind` `Kofi`, `Buymeacoffee`, `Patreon`, `Fourthwall`, `Shopify`) that owns its verification — Ko-fi = constant-time `verification_token` compare (no HMAC), Buy Me a Coffee = hex HMAC-SHA256 in `X-Signature-Sha256`, Patreon = hex HMAC-MD5 in `X-Patreon-Signature`, Fourthwall/Shopify = base64 HMAC-SHA256 (`X-Fourthwall-Hmac-SHA256` / `X-Shopify-Hmac-SHA256`); Shopify dedup via `X-Shopify-Webhook-Id`. A verified delivery is journaled and raises `InboundWebhookReceivedEvent`; `SupporterWebhookBridge` hands the journaled payload to `ISupporterIngestService`. `SupporterWebhookAdapters` is the one table pairing each webhook-mode source with its adapter kind (both directions); **`socket`** — StreamElements, Streamlabs, TipeeeStream, TreatStream via the generalized `SupporterSocketHostedService` (Socket.IO / raw WS, one connection per source, `IRunOnceGuard`); **`ws`** — Pally.gg raw WebSocket (same hosted service); **`poll`** — DonorDrive via `SupporterPollHostedService` (ETag, ~15 s, `IRunOnceGuard`). OAuth providers (Patreon, Shopify, TreatStream) connect through the vaulted `integrations-oauth.md` flow. **Provider-side provisioning:** where the provider's API can register the webhook itself, an auto-discovered `ISupporterProviderProvisioner` makes connect one-step — `PatreonWebhookProvisioner` (scope `w:campaigns.webhook`; registers the three `members:pledge:*` triggers on the creator's campaign and seals the secret Patreon mints onto the inbound endpoint) and `ShopifyWebhookProvisioner` (finds-or-creates the `orders/create` subscription on the connected shop and seals the app client secret onto the endpoint — Shopify has no per-webhook secret). Both are idempotent. |
| D4 | **Idempotent ingest.** Each event dedups on `(BroadcasterId, SourceKey, ProviderTransactionId)`; the adapter computes `ProviderTransactionId` from the provider's id (Shopify `X-Shopify-Webhook-Id`, others' payload id) or a **composite hash** where none exists (TreatStream = `sender+receiver+createdAt+message`). |
| D5 | **Optional economy reward.** A per-(source,kind) config can grant currency on a supporter event (reuses `economy.md`); off by default. Alerts ride the system Alert surface (`widgets-overlays.md` §1.2), branching on `Kind`. |
| D6 | **Secrets AEAD, rate-limited, opt-in.** Provider API keys / webhook secrets / OAuth tokens are AEAD (`IFieldCipher` or the vault); ingest passes `IRateLimiter` (per-source inbound bucket); sources disabled until configured (default-deny). |
| D7 | **Schema:** rename **P.15 `DonationConnection`→`SupporterConnection`**, **P.16 `DonationRecord`→`SupporterEvent`** (+ `Kind` and the kind-fields). The earlier donations subsystem is folded here. **StreamLoots is not modeled** (no sanctioned API); `loot` is not a `Kind` until a provider exists. |

---

## 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`SupporterConnection`** | **P.15 (RENAME of `DonationConnection`)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `SourceKey string(30)` **[VC:enum]** (`streamelements`\|`streamlabs`\|`kofi`\|`buymeacoffee`\|`patreon`\|`fourthwall`\|`tipeee`\|`treatstream`\|`donordrive`\|`pally`\|`shopify`); `ConnectionMode string(20)` **[VC:enum]** (`webhook`\|`socket`\|`ws`\|`poll`); `AuthSecretCipher text?` **[PII]** (AEAD — API key / webhook secret; null when OAuth-vaulted); `IntegrationConnectionId Guid?` FK→`IntegrationConnection.Id` (OAuth providers — Patreon/Shopify/TreatStream); `InboundWebhookEndpointId Guid?` FK→`InboundWebhookEndpoint.Id` (webhook providers); `IsEnabled bool` (default false); `Status string(20)`; `LastEventAt DateTime?`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, SourceKey)`. |
| **`SupporterEvent`** | **P.16 (RENAME of `DonationRecord`)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `SourceKey string(30)`; `Kind string(20)` **[VC:enum]** (`tip`\|`membership`\|`merch`\|`charity`); `SupporterDisplayName string(100)`; `SupporterUserId Guid?` FK→`Users.Id` (resolved viewer when matchable); `AmountMinor long?` (minor units); `Currency string(3)?`; `Tier string(50)?` (membership tier); `Quantity int?` (months / item count); `ItemsJson text?` **[VC:JSON]** (merch line-items); `MessageText text?`; `IsRecurring bool`; `ProviderTransactionId string(120)` (dedup key, §0 D4); `PayloadJson text` **[VC:JSON]** (normalized raw); `ReceivedAt DateTime`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, SourceKey, ProviderTransactionId)`; **Index** `(BroadcasterId, ReceivedAt)`, `(BroadcasterId, Kind)`. |

---

## 2. Domain event (→ pipeline trigger)

Inherit `DomainEventBase`. Published via `IEventBus`; consumed by the trigger source, the system Alert surface, and (opt-in) economy reward.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record SupporterEventReceived : DomainEventBase
{
    public required string SourceKey { get; init; }
    public required string Kind { get; init; }                 // tip | membership | merch | charity
    public required string SupporterDisplayName { get; init; }
    public Guid? SupporterUserId { get; init; }
    public long? AmountMinor { get; init; }
    public string? Currency { get; init; }
    public string? Tier { get; init; }
    public int? Quantity { get; init; }
    public string? MessageText { get; init; }
    public bool IsRecurring { get; init; }
    public required Guid SupporterEventId { get; init; }        // FK→SupporterEvent (full row for the merch line-items etc.)
}
```

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.Supporters`. `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Supporters/`.

```csharp
// Generic provider adapter — auto-discovered; one per provider.
public interface ISupporterSource
{
    string SourceKey { get; }                       // "patreon", "fourthwall", …
    SupporterSourceCapabilities Capabilities { get; } // emitted kinds + ConnectionMode
    // Normalizes a raw provider payload into a SupporterEvent draft (no persistence). Computes ProviderTransactionId.
    Task<Result<SupporterEventDraft>> NormalizeAsync(string rawPayload, CancellationToken ct = default);
}

// Single ingest path — dedup, persist, publish. Called by SupporterWebhookBridge (webhook providers) and the socket / poll services.
public interface ISupporterIngestService
{
    Task<Result> IngestAsync(Guid broadcasterId, string sourceKey, string rawPayload, CancellationToken ct = default);
}

public interface ISupporterConnectionService
{
    Task<Result<IReadOnlyList<SupporterConnectionDto>>> ListAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<SupporterConnectionDto>> UpsertAsync(Guid broadcasterId, Guid actorUserId, UpsertSupporterConnectionRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid broadcasterId, Guid actorUserId, string sourceKey, CancellationToken ct = default);
    Task<Result<PagedList<SupporterEventDto>>> ListEventsAsync(Guid broadcasterId, SupporterEventQuery query, CancellationToken ct = default);
}

public sealed record SupporterSourceCapabilities(IReadOnlyList<string> Kinds, string ConnectionMode, bool RequiresOAuth);
public sealed record SupporterEventDraft(string Kind, string SupporterDisplayName, long? AmountMinor, string? Currency, string? Tier, int? Quantity, string? ItemsJson, string? MessageText, bool IsRecurring, string ProviderTransactionId, string PayloadJson);
public sealed record UpsertSupporterConnectionRequest(string SourceKey, string ConnectionMode, string? AuthSecret, Guid? IntegrationConnectionId, bool IsEnabled);
public sealed record SupporterConnectionDto(string SourceKey, string ConnectionMode, bool HasSecret, bool IsEnabled, string Status, DateTime? LastEventAt);
```

`SupporterSocketHostedService` / `SupporterPollHostedService` (`IHostedService`, `IRunOnceGuard`) own socket/ws/poll ingress; the per-provider inbound-webhook adapters (`webhooks.md`) verify webhook providers, then `SupporterWebhookBridge` calls `IngestAsync`. `ISupporterProviderProvisioner` (`string SourceKey`; `ProvisionAsync(broadcasterId, integrationConnectionId, endpointId, ingestUrl, ct)`) registers the provider-side webhook for OAuth-connected sources (Patreon, Shopify). `SupporterTriggerSource` (consumes `SupporterEventReceived`) matches `supporter.<kind>`/`supporter.any` bound pipelines.

---

## 4. Pipeline triggers, alerts, economy

- **Triggers:** `supporter.tip`, `supporter.membership`, `supporter.merch`, `supporter.charity`, `supporter.any` (registered `event` kinds). Vars: `{{supporter.name}}`, `{{supporter.kind}}`, `{{supporter.amount}}`, `{{supporter.currency}}`, `{{supporter.tier}}`, `{{supporter.quantity}}`, `{{supporter.message}}`.
- **Alerts:** the **system Alert surface** (`widgets-overlays.md` §1.2 — the one alert queue across every platform connection) renders supporter events, branching on `Kind`; the event response for `supporter.<kind>` produces the alert like any other event response.
- **Economy (opt-in):** a per-(source,kind) reward config grants currency via `economy.md`; off by default.

No new pipeline **actions** — responses use existing actions.

### 4.1 Platform-native support events map to the same domain events

Kick subscriptions / gifted subs / Kicks and YouTube memberships / Super Chats are **not** supporter sources (they are platform connections, `twitch-eventsub.md` §3.1 `IEventSource`), and they do **not** get their own triggers: each platform's raw event is translated into the **same `channel.subscribe`-class domain event** Twitch produces, carrying a `Provider` discriminator (`twitch`\|`kick`\|`youtube`). One event response config and the one Alert surface therefore cover every platform; `{{event.provider}}` is available to a response that wants to branch.

| Platform raw event | Domain event (`Provider` set) | In-house name (`widget-sdk.md` §2.1) |
|---|---|---|
| Kick `channel.subscription.new` / `channel.subscription.renewal` | `NewSubscriptionEvent` / `ResubscriptionEvent` (`channel.subscribe`-class) | `viewer.subscribed` |
| Kick `channel.subscription.gifts` | `GiftSubscriptionEvent` | `viewer.gifted` |
| Kick `kicks.gifted` | `CheerEvent` (`Bits` = Kicks) | `bits.cheered` |
| YouTube `newSponsorEvent` / `memberMilestoneChatEvent` | `NewSubscriptionEvent` / `ResubscriptionEvent` (`Tier` = membership level) | `viewer.subscribed` |
| YouTube `membershipGiftingEvent` | `GiftSubscriptionEvent` | `viewer.gifted` |
| YouTube `superChatEvent` / `superStickerEvent` | `CheerEvent` (`Bits` = Super Chat amount in minor units, `Currency` set) | `bits.cheered` |

Third-party money (Ko-fi, Patreon, …) stays `supporter.*` (D1); platform-native money is the platform event. The two never overlap.

---

## 5. REST surface

Controller `SupportersController`, `[Route("api/v{version:apiVersion}/supporters")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/connections` | — | `StatusResponseDto<IReadOnlyList<SupporterConnectionDto>>` | management / Moderator · `supporters:read` |
| PUT | `/connections` | `UpsertSupporterConnectionRequest` | `StatusResponseDto<SupporterConnectionDto>` | management / Broadcaster · `supporters:config:write` |
| DELETE | `/connections/{sourceKey}` | — | `StatusResponseDto<bool>` | management / Broadcaster · `supporters:config:write` |
| GET | `/events` | query | `PaginatedResponse<SupporterEventDto>` | management / Moderator · `supporters:read` |

Seed in `roles-permissions.md`: **`supporters:read`** (`management`, floor Moderator, `Low`), **`supporters:config:write`** (`management`, floor Broadcaster, **`Critical`** — connecting a payout/identity-bearing money source; not permit-grantable). Replaces the old `donations:read`/`donations:config:write`.

---

## 6. DI & testing

There is no `AddSupporters()` extension; registration lives in the shared Infrastructure `DependencyInjection.cs` and its assembly scans. `ISupporterIngestService`→`SupporterIngestService` and `ISupporterConnectionService`→`SupporterConnectionService` bind by the `I<X>Service` convention (Scoped); all `ISupporterSource` adapters and all `ISupporterProviderProvisioner`s are auto-discovered; `SupporterSocketHostedService` (with one `ISupporterSocketProfile` per socket/ws provider: StreamElements, Streamlabs, TipeeeStream, TreatStream, Pally) + `SupporterPollHostedService` (`IHostedService`, `IRunOnceGuard`); the five per-provider inbound-webhook adapters register with `webhooks.md`'s adapter registry and `SupporterWebhookBridge` is an auto-discovered `IEventHandler<InboundWebhookReceivedEvent>`; `SupporterTriggerSource` (Singleton). OAuth providers resolve tokens from the `integrations-oauth.md` vault.

**Tests (prove behavior):** each adapter `NormalizeAsync` maps a real provider sample to the right `Kind` + fields (Patreon→`membership` with `Tier`/`IsRecurring`; Fourthwall order→`merch` with `ItemsJson`; Tipeee→`tip` with amount/currency; DonorDrive→`charity`); ingest **dedups** on `(BroadcasterId, SourceKey, ProviderTransactionId)` (a redelivered Shopify webhook with the same `X-Shopify-Webhook-Id`, or a recomputed TreatStream composite, inserts **once**); webhook verification rejects a bad signature (Patreon MD5, Buy Me a Coffee/Shopify/Fourthwall SHA256, a wrong Ko-fi token) with no persistence; a verified event publishes exactly one `SupporterEventReceived` with the right `Kind`, firing `supporter.<kind>` + `supporter.any`; the opt-in economy reward grants the configured currency only when enabled; a disabled connection ingests nothing and starts no socket/poll runner; rate-limit denial drops the event without persisting; the SE/Streamlabs/Ko-fi adapters produce `tip` events; Buy Me a Coffee maps `donation.created`→`tip` and `membership.started`/`recurring_donation.started`→`membership`.

---

## 7. Decisions (resolved)

One `Kind`-typed `SupporterEvent` model + `supporter.<kind>` triggers (D1); generic auto-discovered `ISupporterSource` adapters, 11 shipped (D2); four ingress modes reusing webhook/socket/ws/poll primitives + OAuth vault, per-provider webhook adapters + provider-side provisioners (D3); idempotent dedup incl. composite where no id exists (D4); opt-in economy reward + Alert-surface branching on kind (D5); AEAD secrets, rate-limited, opt-in (D6); schema rename P.15→`SupporterConnection`, P.16→`SupporterEvent`, the donations subsystem folded, StreamLoots/`loot` excluded pending a real API (D7).

---

<!-- merged-from: design/spec/monetization-billing.md | last change 2026-09-30 -->

# Interface Specification — Monetization & Billing

**Subsystem:** SaaS subscriptions, tiers + `TierLimit` quotas, usage counters tied to cost drivers, invite codes, founders badge. **The hosted/SaaS service is paid-only — there is no free hosted tier; the only free path is self-host (unlimited).**
**Status:** Directly-implementable. Code from this first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` Domain N (N.1–N.7) + globals `P.12 DeploymentProfile` / `P.13 FeatureFlag`; design `2026-06-16-monetization.md`; stack `2026-06-16-stack-and-dependencies.md`; defaults `2026-06-16-decisions-resolved.md`.

## Conventions binding on this subsystem

- Namespace `NomNomzBot.*`. .NET 10 / C# 14 / EF Core 10. File-scoped namespaces, `Nullable` enabled, async all the way (never `.Result`/`.Wait`), `Result<T>` over exceptions/null.
- Surrogate PKs are `guid` via `Guid.CreateVersion7()` (UUIDv7); append-only/high-volume rows (`UsageRecord`) use `bigint` identity. Twitch/Stripe ids are indexed attribute columns. Tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`).
- Tenant-owned entities implement `ITenantScoped` (EF global filter + Postgres RLS). Soft-delete = `IsDeleted`+`DeletedAt` global filter.
- `BillingTier`, `TierLimit`, `InviteCode`, `PricedUnit` are **GLOBAL** (no `BroadcasterId`, no RLS). `Subscription`, `Invoice`, `EntitlementGrant` and `TenantLimitOverride` are tenant-owned and soft-deletable. `FoundersBadge` is tenant-scoped but NOT soft-deletable (perk persists). `UsageRecord` is append-only.
- App JSON = **Newtonsoft.Json** (project rule). Money is integer cents (`int`/`long`), never `decimal` floats. Enum-ish string columns persist as text via `[VC:enum]` converters.
- Repository + `IUnitOfWork`; controllers never touch `DbContext` raw — they call typed service interfaces. No MediatR, no Roslyn.
- Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`.
- **Existing surface to EXTEND, not duplicate:**
  - `IFeatureGateService` (`NomNomzBot.Domain.Interfaces`) — already gates per-channel features. This subsystem adds the **tier/quota** check that feature-gating consults; do not fork it. `IBillingTierService.GetEntitlementAsync` is the tier-aware source `FeatureGateService` will call for `MinTierId` flags.
  - `Result.ErrorCode` strings already mapped in `BaseController.ResultResponse`: **`BILLING_LIMIT`** and **`FEATURE_DISABLED`** → HTTP 403; `NOT_FOUND`, `VALIDATION_FAILED`, `ALREADY_EXISTS`, `RATE_LIMITED`. Reuse these exact codes. **`QUOTA_EXCEEDED`** (already in the 403 arm) is what a limit hit returns (`Errors.QuotaExceeded`); see §8.
  - Legacy `ChannelSubscription` (int PK, `string` `BroadcasterId`) is **superseded** by `Subscription` (N.3). Do not extend the old entity; it is retired by S-RETIRE-LEGACY (until then it still exists, unused by billing).
  - Legacy `SubscriptionTier` enum (`Free/Starter/Pro/Platform`) is **viewer-Twitch-sub flavored and unrelated** — do NOT reuse for billing tiers. Billing tier keys are `free|base|pro|premium` (string, from `BillingTier.Key`). The hosted cloud plans are **`base` ($3.99), `pro` ($7.99), `premium` ($14.99)** — `base` is the hosted entry tier. The `free` key is retained **only** as the internal marker for self-host / unbilled installs; it is **never** a public cloud plan (`IsPublic=false`), is never offered at SaaS signup, and a SaaS signup can never land on it. Self-host is the only free path: every `TierLimit` resolves to `-1` (unlimited) and the founders badge is available.

---

## 1. Entities (locked schema — owned by this subsystem)

Defined authoritatively in `2026-06-16-database-schema.md` Domain N. Listed here with key fields only; the schema is the contract.

| Entity | Schema | Kind | Key fields |
|---|---|---|---|
| `BillingTier` | N.1 | GLOBAL | `Id guid PK`; `Key string(20) Unique` (`free\|base\|pro\|premium`); `DisplayName string(50)`; `PriceCents int`; `Currency string(3)`; `StripePriceId string(255)?`; `StripeProductId string(255)?`; `AllowsCustomBotName bool`; `PrioritySupport bool`; `IsPublic bool`; `SortOrder int`. |
| `TierLimit` | N.2 | GLOBAL | `Id guid PK`; `TierId guid FK→BillingTier`; `LimitKey string(50)` (a `LimitedResourceRegistry` key: `custom_commands\|timers\|response_variations_per_trigger\|tts_max_characters\|sandbox_exec_ms\|sound_clip_storage_bytes\|channel_asset_storage_bytes`; rows are seeded only for the four COST_DRIVING keys, see §8); `LimitValue bigint` (`-1`=unlimited). **Unique** `(TierId, LimitKey)`. |
| `Subscription` | N.3 | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels Unique`; `TierId guid FK→BillingTier`; `Status string(20)` (`active\|trialing\|past_due\|canceled\|incomplete`); `StripeCustomerIdCipher string(512)?` **[PII-shred]**; `StripeSubscriptionId string(255)? Index`; `BillingEmailCipher string(512)?` **[PII-shred]**; `SubjectKeyId guid?`; `CurrentPeriodStart/End timestamp?`; `TrialEndsAt timestamp?`; `GracePeriodEndsAt timestamp?`; `CancelAtPeriodEnd bool`; `CanceledAt timestamp?`; `IsInviteOnlyGrant bool`. **Unique** `(BroadcasterId)`. |
| `Invoice` | N.4 | tenant | `Id guid PK`; `BroadcasterId guid FK→Channels`; `SubscriptionId guid FK→Subscriptions`; `StripeInvoiceId string(255)? Unique`; `Number string(50)?`; `Status string(20)` (`draft\|open\|paid\|void\|uncollectible\|refunded`); `AmountDueCents int`; `AmountPaidCents int`; `AmountRefundedCents int`; `RefundedAt timestamp?`; `DueAt timestamp?` (drives the dunning state); `Currency string(3)`; `PeriodStart/End timestamp?`; `HostedInvoiceUrl string(2048)?`; `IssuedAt timestamp Index`; `PaidAt timestamp?`. **Unique** `StripeInvoiceId`. |
| `UsageRecord` | N.5 | tenant, APPEND-ONLY | `Id bigint PK`; `BroadcasterId guid FK→Channels`; `MetricKey string(50)` (matches `TierLimit.LimitKey`; covers `sandbox_exec_ms`); `Quantity bigint`; `PeriodStart timestamp Index`; `PeriodEnd timestamp`; `ReportedToStripe bool`; `CreatedAt`. **Unique** `(BroadcasterId, MetricKey, PeriodStart)`. |
| `FoundersBadge` | N.6 | tenant, NOT soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels Unique`; `GrantedAt timestamp`; `InviteCode string(50)? Index`; `IsActive bool`. **Unique** `(BroadcasterId)`. |
| `InviteCode` | N.7 | GLOBAL | `Id guid PK`; `Code string(50) Unique`; `MaxRedemptions int`; `RedemptionCount int`; `GrantsFoundersBadge bool`; `GrantsTierId guid? FK→BillingTier`; `ExpiresAt timestamp?`. **Unique** `Code`. |
| `EntitlementGrant` | S-ADMIN-4b | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels`; `GrantedTierId guid FK→BillingTier`; `Reason string`; `IssuedAt timestamp`; `ExpiresAt timestamp` (a comp is always time-boxed); `IssuedByAdminId guid?`. Read by tier resolution, so a live grant raises the tenant's effective tier. |
| `TenantLimitOverride` | S-ADMIN-3 | tenant, soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels`; `LimitKey string` (a `LimitedResourceRegistry` key); `LimitValue bigint`; `Reason string`; `GrantedByPrincipalId guid`; `ExpiresAt timestamp?`. One live override per `(BroadcasterId, LimitKey)`; it wins over the safety baseline and the tier limit (§8.3). |
| `PricedUnit` | S-ADMIN-4d | GLOBAL, soft-delete | `Id guid PK`; `UnitKey string` (e.g. `tts_characters`); `Currency string(3)`; `PriceMinorUnitsPerBatch long`; `BatchSize long`. Ships empty: a unit with no row is unpriced, never reported at a fabricated zero cost. |

Reads-only from other subsystems (NOT owned here): `Channels.BillingTierKey` (denormalized tier copy — this subsystem **writes** it on tier change; there is no `Channels.IsFounder` column — the `FoundersBadge` row is the only source of the badge), `FeatureFlag.MinTierId`/`MinTierKey` (consumed for tier-gated flags). `DeploymentProfile.Mode` distinguishes `saas` vs `self_host_*` (self-host = unbilled and unlimited; no hosted free tier exists). `BillingTier.AllowsCustomBotName` is **true for `pro`+ only** — a custom per-channel bot identity is a Pro/Premium hosted feature; `base` uses the shared platform bot, and self-host always allows a custom bot identity.

`DbSet` additions to `IApplicationDbContext` (and `AppDbContext`): `BillingTiers`, `TierLimits`, `PricedUnits`, `TenantLimitOverrides`, `EntitlementGrants`, `Subscriptions`, `Invoices`, `UsageRecords`, `FoundersBadges`, `InviteCodes`. (The legacy `ChannelSubscriptions` set is removed when `ChannelSubscription` is retired by S-RETIRE-LEGACY.)

---

## 2. Domain events

All inherit the canonical `DomainEventBase` (`NomNomzBot.Domain.Platform`; supplies `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt` — authoritative definition in `platform-conventions.md` §2.0). Events **do not redeclare** the inherited members (`EventId` / `BroadcasterId` / `OccurredAt`) — each event below adds only its own payload fields. Published via `IEventBus.PublishAsync`. Each is a `sealed class` with `required` init properties (the shipped style) (the moderation.md §2 events are the reference pattern). They live in `NomNomzBot.Domain/Billing/Events/BillingEvents.cs`.

Every event in this subsystem is tenant-scoped, so its publisher sets the inherited `Guid BroadcasterId` to the owning channel — none of these is platform-level and none is left `Guid.Empty`. In particular `UsageQuotaExceededEvent` and `SubscriptionTierChangedEvent` carry no broadcaster field of their own: the broadcaster identity rides entirely on the inherited `BroadcasterId`, which the publisher always populates.

```csharp
namespace NomNomzBot.Domain.Billing.Events;

// Tier changed (upgrade, downgrade, or invite/admin grant). Drives Channels.BillingTierKey sync,
// feature re-gate, quota-window reset evaluation, dashboard refresh.
public sealed class SubscriptionTierChangedEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required string FromTierKey { get; init; }   // "" when newly created
    public required string ToTierKey { get; init; }
    public required string Status { get; init; }        // active|trialing|past_due|canceled|incomplete
    public required bool IsInviteOnlyGrant { get; init; }
}

// Subscription Status transition (Stripe webhook or grace/trial timer). Carries old→new status.
public sealed class SubscriptionStatusChangedEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required string FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public DateTimeOffset? GracePeriodEndsAt { get; init; }
    public DateTimeOffset? TrialEndsAt { get; init; }
}

// Subscription canceled (immediate or at-period-end). Distinct from status change for billing analytics/dunning.
public sealed class SubscriptionCanceledEvent : DomainEventBase
{
    public required Guid SubscriptionId { get; init; }
    public required bool AtPeriodEnd { get; init; }
    public DateTimeOffset? EffectiveAt { get; init; }   // CurrentPeriodEnd when AtPeriodEnd, else now
}

// A metered usage counter crossed its tier limit for the current period.
// Listeners surface a soft-warning (approaching) or enforce (exceeded).
public sealed class UsageQuotaExceededEvent : DomainEventBase
{
    public required string MetricKey { get; init; }     // matches TierLimit.LimitKey
    public required long Used { get; init; }
    public required long Limit { get; init; }
    public required DateTimeOffset PeriodStart { get; init; }
    public required DateTimeOffset PeriodEnd { get; init; }
}

// Invoice synced from Stripe and persisted/updated (paid/failed history for the billing page).
public sealed class InvoicePaymentRecordedEvent : DomainEventBase
{
    public required Guid InvoiceId { get; init; }
    public required string Status { get; init; }        // draft|open|paid|void|uncollectible
    public required int AmountPaidCents { get; init; }
    public required string Currency { get; init; }
}

// Invoice refunded in full by a platform admin (billing:refund). Amount is what Stripe actually refunded.
public sealed class InvoiceRefundedEvent : DomainEventBase
{
    public required Guid InvoiceId { get; init; }
    public required int AmountRefundedCents { get; init; }
    public required string Currency { get; init; }
}

// Invite code redeemed (badge and/or tier granted). BroadcasterId = redeemer's channel.
public sealed class InviteCodeRedeemedEvent : DomainEventBase
{
    public required Guid InviteCodeId { get; init; }
    public required string Code { get; init; }
    public required bool GrantedFoundersBadge { get; init; }
    public Guid? GrantedTierId { get; init; }
}

// Founders badge granted (invite redemption or admin grant). Drives the cosmetic badge display.
public sealed class FoundersBadgeGrantedEvent : DomainEventBase
{
    public required Guid FoundersBadgeId { get; init; }
    public string? InviteCode { get; init; }
}
```

---

## 3. Service interfaces

Interfaces are single-responsibility, all in `NomNomzBot.Application.Contracts.Billing`. Implementations are in `NomNomzBot.Infrastructure.Billing` (scoped). Every method async, returns `Result`/`Result<T>`. `broadcasterId` is `Guid` per the locked tenant-key widening.

### 3.1 `ISubscriptionService` — subscription lifecycle (tenant)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface ISubscriptionService
{
    // Reads the tenant's single Subscription (or a synthesized free-tier view when none exists / self-host).
    // No mutation. NOT_FOUND only if the channel itself is missing.
    Task<Result<SubscriptionDto>> GetSubscriptionAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Paginated paid/failed invoice history for the tenant (Invoice rows, IssuedAt-descending) — drives the
    // billing page invoice list. No mutation. Self-host returns an empty page.
    Task<Result<PagedList<InvoiceDto>>> ListInvoicesAsync(
        Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // Begins a checkout for a target tier. SaaS only. Creates/links a Stripe Customer, returns a hosted
    // Checkout Session URL; does NOT activate the tier (webhook does). VALIDATION_FAILED on unknown/free target.
    Task<Result<CheckoutSessionDto>> StartCheckoutAsync(
        Guid broadcasterId, StartCheckoutRequest request, CancellationToken ct = default);

    // Switches tier immediately (proration via Stripe) or schedules at period end. Persists Subscription,
    // updates Channels.BillingTierKey, publishes SubscriptionTierChangedEvent. SaaS only.
    Task<Result<SubscriptionDto>> ChangeTierAsync(
        Guid broadcasterId, ChangeTierRequest request, CancellationToken ct = default);

    // Cancels (immediate or at-period-end). Sets CancelAtPeriodEnd/CanceledAt, publishes SubscriptionCanceledEvent.
    Task<Result<SubscriptionDto>> CancelAsync(
        Guid broadcasterId, CancelSubscriptionRequest request, CancellationToken ct = default);

    // Reverses a pending at-period-end cancellation. ALREADY_EXISTS-style no-op safe; VALIDATION_FAILED if not pending-cancel.
    Task<Result<SubscriptionDto>> ResumeAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Returns a short-lived Stripe Billing Portal URL for self-serve payment-method/invoice management. SaaS only.
    Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Applies an inbound, signature-verified Stripe event (subscription.updated/deleted, customer.subscription.*).
    // Upserts Subscription state, drives trial/grace transitions, publishes SubscriptionStatus/TierChanged/Canceled.
    // Idempotent by Stripe event id. Called by the webhook controller, never by UI.
    Task<Result> ApplyStripeSubscriptionEventAsync(
        StripeSubscriptionEventDto stripeEvent, CancellationToken ct = default);

    // Applies an inbound, signature-verified Stripe invoice event (invoice.paid/invoice.payment_failed/invoice.*).
    // Upserts the Invoice row (matched by StripeInvoiceId, resolved to the tenant via StripeSubscriptionId/StripeCustomerId),
    // publishes InvoicePaymentRecordedEvent. Idempotent by Stripe event id. Called by the webhook controller, never by UI.
    Task<Result> ApplyStripeInvoiceEventAsync(
        StripeInvoiceEventDto stripeEvent, CancellationToken ct = default);

    // Admin/invite grant path: assigns a tier WITHOUT Stripe (IsInviteOnlyGrant=true). Used by invite redemption
    // and platform admins. Publishes SubscriptionTierChangedEvent.
    Task<Result<SubscriptionDto>> GrantTierAsync(
        Guid broadcasterId, Guid tierId, bool isInviteOnlyGrant, CancellationToken ct = default);

    // ── Platform-admin (Plane-C) ──
    // Every invoice for one tenant, platform-wide, newest first (billing:read). NOT_FOUND on an unknown channel.
    Task<Result<IReadOnlyList<InvoiceDto>>> ListInvoicesForAdminAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Refunds a paid invoice in full via Stripe, flips it to Refunded, records AmountRefundedCents, writes an
    // IamAuditLog row, publishes InvoiceRefundedEvent (billing:refund). VALIDATION_FAILED when the invoice has
    // no Stripe id or is not Paid (which also rejects a second refund).
    Task<Result<InvoiceDto>> RefundInvoiceAsync(
        Guid invoiceId, Guid? actorAdminId = null, CancellationToken ct = default);
}
```

### 3.2 `IBillingTierService` — tier + limit catalog + entitlement resolution (global + tenant read)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IBillingTierService
{
    // Public tier catalog (IsPublic, ordered by SortOrder) with limits — drives the pricing/upgrade UI.
    Task<Result<IReadOnlyList<TierDto>>> GetPublicTiersAsync(CancellationToken ct = default);

    // Resolves a tenant's effective entitlement: active tier key, commercial flags, and the full LimitKey→value map.
    // Self-host returns the unlimited/founder profile. This is the single source feature-gating + quota checks read.
    Task<Result<EntitlementDto>> GetEntitlementAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Resolves one limit value for a tenant (-1 = unlimited). Convenience over GetEntitlementAsync for hot paths.
    Task<Result<long>> GetLimitAsync(
        Guid broadcasterId, string limitKey, CancellationToken ct = default);

    // True iff the tenant's active tier Key is >= the required tier Key in SortOrder ranking. Backs FeatureFlag.MinTierId.
    Task<Result<bool>> IsTierAtLeastAsync(
        Guid broadcasterId, string requiredTierKey, CancellationToken ct = default);
}
```

### 3.3 `IUsageMeteringService` — cost-driver counters + quota enforcement (tenant, append-only)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IUsageMeteringService
{
    // Increments the current-period UsageRecord for (broadcaster, metricKey) by quantity (append/accumulate under
    // the (BroadcasterId, MetricKey, PeriodStart) unique row). Publishes UsageQuotaExceededEvent on first crossing.
    // Self-host = no-op success. quantity must be > 0 (VALIDATION_FAILED otherwise).
    Task<Result> RecordAsync(
        Guid broadcasterId, string metricKey, long quantity, CancellationToken ct = default);

    // Pre-flight quota check WITHOUT incrementing. Returns Allowed=false + Remaining when used+requested > limit.
    // Returns QUOTA_EXCEEDED via the DTO (not a failed Result) so callers branch on data, not error strings.
    Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId, string metricKey, long requestedQuantity, CancellationToken ct = default);

    // Current-period usage snapshot across every metered key vs the tenant's limits — drives the usage widget.
    Task<Result<IReadOnlyList<UsageMetricDto>>> GetCurrentUsageAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Flushes unreported UsageRecords to Stripe metered billing and stamps ReportedToStripe=true.
    // Called by the metering background job (SaaS); idempotent. Returns count reported.
    Task<Result<int>> ReportUnbilledUsageToStripeAsync(CancellationToken ct = default);
}
```

### 3.4 `IInviteCodeService` — invite codes + founders badge (global codes, tenant grants)

```csharp
namespace NomNomzBot.Application.Contracts.Billing;

public interface IInviteCodeService
{
    // Validates a code without consuming it (exists, not expired, RedemptionCount < MaxRedemptions).
    // Returns the would-be grants for UI preview. NOT_FOUND on unknown code.
    Task<Result<InviteCodeValidationDto>> ValidateAsync(
        string code, CancellationToken ct = default);

    // Redeems a code for the calling tenant: atomically increments RedemptionCount (guarded against over-redeem),
    // grants the founders badge (if GrantsFoundersBadge) and/or tier (if GrantsTierId, via ISubscriptionService.GrantTierAsync),
    // publishes InviteCodeRedeemedEvent (+ FoundersBadgeGrantedEvent). ALREADY_EXISTS if this tenant already redeemed it;
    // RATE_LIMITED/VALIDATION_FAILED if exhausted/expired.
    Task<Result<RedeemInviteCodeResultDto>> RedeemAsync(
        Guid broadcasterId, string code, CancellationToken ct = default);

    // Reads the tenant's founders badge (or null DTO when none). No mutation.
    Task<Result<FoundersBadgeDto?>> GetFoundersBadgeAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // ── Platform-admin (Plane-C) operations ──
    // Creates an invite code. Returns the generated/persisted code. VALIDATION_FAILED on bad maxRedemptions/tier.
    Task<Result<InviteCodeDto>> CreateInviteCodeAsync(
        CreateInviteCodeRequest request, CancellationToken ct = default);

    // Paginated invite-code list with live redemption counts for the admin console.
    Task<Result<PagedList<InviteCodeDto>>> ListInviteCodesAsync(
        PaginationParams pagination, CancellationToken ct = default);

    // Expires a code now (sets ExpiresAt) so it can no longer be redeemed; existing grants are untouched.
    Task<Result> RevokeInviteCodeAsync(
        Guid inviteCodeId, CancellationToken ct = default);

    // Admin-grants a founders badge directly (no invite). Publishes FoundersBadgeGrantedEvent.
    Task<Result<FoundersBadgeDto>> GrantFoundersBadgeAsync(
        Guid broadcasterId, CancellationToken ct = default);
}
```

### 3.5 `IResourceQuotaService` — the one write-path seam for every limited resource

Backs §8. NEAR_FREE keys check the registry's uniform safety baseline; COST_DRIVING keys delegate to `IBillingTierService`; a live `TenantLimitOverride` wins over both.

```csharp
public interface IResourceQuotaService
{
    // Does resultingCount (the count AFTER the write under evaluation) still fit the limit? No mutation.
    // NOT_FOUND for a key that is not in LimitedResourceRegistry.
    Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId, string limitKey, long resultingCount, CancellationToken ct = default);

    // The real current count/gauge for a key with a broadcaster-wide source (custom_commands, timers, the two
    // storage-bytes keys). The SAME number a write path uses before CheckAsync(count + 1).
    // NOT_SUPPORTED for response_variations_per_trigger (evaluated per trigger, not channel-wide).
    Task<Result<long>> GetCurrentCountAsync(
        Guid broadcasterId, string limitKey, CancellationToken ct = default);

    // Truthful usage report across every registry entry with a count source. Drives GET .../billing/limits.
    Task<Result<IReadOnlyList<ResourceUsageDto>>> GetUsageReportAsync(
        Guid broadcasterId, CancellationToken ct = default);
}
```

### 3.6 `IEntitlementGrantService` — comps (tenant, platform-admin)

```csharp
public interface IEntitlementGrantService
{
    // Every LIVE (unexpired, not soft-deleted) grant for the tenant, newest first.
    Task<Result<IReadOnlyList<EntitlementGrantDto>>> ListGrantsAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // The counted diff between the tenant's current resolved entitlement and the target tier (limit keys that
    // would really change). Call before IssueGrantAsync.
    Task<Result<EntitlementGrantPreviewDto>> PreviewGrantAsync(
        Guid broadcasterId, Guid tierId, CancellationToken ct = default);

    // Issues a time-boxed comp with a mandatory reason. Recomputes the diff; PREVIEW_STALE (409) when it no longer
    // matches request.ConfirmedChangedLimitCount. Grant + IamAuditLog row persist in one transaction.
    Task<Result<EntitlementGrantDto>> IssueGrantAsync(
        Guid broadcasterId, IssueEntitlementGrantRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

### 3.7 `IBillingTierAdminService` — tier catalogue authoring (platform-admin)

```csharp
public interface IBillingTierAdminService
{
    Task<Result<IReadOnlyList<TierDto>>> ListAllTiersAsync(CancellationToken ct = default);   // public + internal
    Task<Result<TierChangePreviewDto>> PreviewTierChangeAsync(Guid tierId, CancellationToken ct = default); // tenants on the tier
    Task<Result<TierDto>> CreateTierAsync(CreateTierRequest request, Guid? actorUserId, CancellationToken ct = default);
    // PREVIEW_STALE when request.ConfirmedAffectedTenantCount no longer matches a fresh count. Audited.
    Task<Result<TierDto>> UpdateTierAsync(Guid tierId, UpdateTierRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

### 3.8 `IPricedUnitAdminService` — usage-unit pricing (platform-admin)

```csharp
public interface IPricedUnitAdminService
{
    Task<Result<IReadOnlyList<PricedUnitDto>>> ListPricedUnitsAsync(CancellationToken ct = default);
    // Upsert by UnitKey. Always writes an IamAuditLog row naming the acting operator.
    Task<Result<PricedUnitDto>> AuthorPricedUnitAsync(AuthorPricedUnitRequest request, Guid? actorUserId, CancellationToken ct = default);
}
```

Per-tenant quota exceptions (`TenantLimitOverride`) are written by `IPlatformAdminService` (`ListTenantLimitOverridesAsync` / `SetTenantLimitOverrideAsync` / `ClearTenantLimitOverrideAsync`, identity-auth spec), not by a billing service; `LimitedResourceRegistry` resolution (§8.3) reads them.

---

## 4. DTOs / contracts

All in `NomNomzBot.Application.DTOs.Billing` (records, Newtonsoft.Json-serialized). Money is integer cents.

```csharp
namespace NomNomzBot.Application.DTOs.Billing;

// ── Responses ──
public record SubscriptionDto(
    Guid Id, Guid BroadcasterId, string TierKey, string TierDisplayName,
    string Status, bool CancelAtPeriodEnd, DateTimeOffset? CurrentPeriodEnd,
    DateTimeOffset? TrialEndsAt, DateTimeOffset? GracePeriodEndsAt,
    bool IsInviteOnlyGrant, bool AllowsCustomBotName, bool PrioritySupport);

public record TierLimitDto(string LimitKey, long LimitValue);          // -1 = unlimited

public record TierDto(
    Guid Id, string Key, string DisplayName, int PriceCents, string Currency,
    bool AllowsCustomBotName, bool PrioritySupport, int SortOrder,
    IReadOnlyList<TierLimitDto> Limits);

public record EntitlementDto(
    string TierKey, bool AllowsCustomBotName, bool PrioritySupport,
    IReadOnlyDictionary<string, long> Limits);                         // LimitKey → value (-1 unlimited)

public record CheckoutSessionDto(string CheckoutUrl, string StripeSessionId);
public record BillingPortalDto(string PortalUrl);

public record QuotaCheckDto(bool Allowed, string MetricKey, long Used, long Limit, long Remaining);
// One LimitedResourceRegistry entry with its real current count (GET .../billing/limits). Class is carried so a UI
// never mistakes a NEAR_FREE abuse floor for a paid ceiling.
public record ResourceUsageDto(
    string LimitKey, ResourceClass Class, string DisplayName, long CurrentCount, long Limit, long SafetyBaseline);
public record UsageMetricDto(
    string MetricKey, long Used, long Limit, long Remaining,
    DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd);

public record InvoiceDto(
    Guid Id, string? Number, string Status, int AmountDueCents, int AmountPaidCents,
    string Currency, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt, DateTimeOffset? PaidAt, string? HostedInvoiceUrl);

public record FoundersBadgeDto(Guid Id, DateTimeOffset GrantedAt, bool IsActive, string? InviteCode);

public record InviteCodeDto(
    Guid Id, string Code, int MaxRedemptions, int RedemptionCount,
    bool GrantsFoundersBadge, Guid? GrantsTierId, string? GrantsTierKey, DateTimeOffset? ExpiresAt);

public record InviteCodeValidationDto(
    bool IsValid, string Code, bool GrantsFoundersBadge, string? GrantsTierKey,
    int RemainingRedemptions, DateTimeOffset? ExpiresAt);

public record RedeemInviteCodeResultDto(
    bool GrantedFoundersBadge, string? GrantedTierKey, FoundersBadgeDto? FoundersBadge);

// ── Requests ──
public record StartCheckoutRequest(string TierKey, string? SuccessUrl, string? CancelUrl);
public record ChangeTierRequest(string TierKey, bool AtPeriodEnd);
public record CancelSubscriptionRequest(bool AtPeriodEnd, string? Reason);
public record CreateInviteCodeRequest(
    int MaxRedemptions, bool GrantsFoundersBadge, Guid? GrantsTierId, DateTimeOffset? ExpiresAt);

// Entitlement grants and priced units (admin). Tier authoring uses CreateTierRequest / UpdateTierRequest / TierChangePreviewDto.
public record EntitlementGrantDto(
    Guid Id, Guid BroadcasterId, Guid GrantedTierId, string GrantedTierKey, string Reason,
    DateTime ExpiresAt, DateTime IssuedAt, Guid? IssuedByAdminId);
public record EntitlementGrantPreviewDto(
    string CurrentTierKey, string GrantedTierKey, int ChangedLimitCount, IReadOnlyList<string> ChangedLimitKeys);
public record IssueEntitlementGrantRequest(
    Guid TierId, string Reason, DateTime ExpiresAt, int ConfirmedChangedLimitCount);
public record PricedUnitDto(
    Guid Id, string UnitKey, string Currency, long PriceMinorUnitsPerBatch, long BatchSize);
public record AuthorPricedUnitRequest(
    string UnitKey, string Currency, long PriceMinorUnitsPerBatch, long BatchSize);

// ── Inbound integration (webhook → service, not exposed as a request body schema) ──
public record StripeSubscriptionEventDto(
    string StripeEventId, string EventType, string StripeCustomerId, string StripeSubscriptionId,
    string? StripePriceId, string Status, DateTimeOffset? CurrentPeriodStart,
    DateTimeOffset? CurrentPeriodEnd, DateTimeOffset? TrialEnd, bool CancelAtPeriodEnd);

public record StripeInvoiceEventDto(
    string StripeEventId, string EventType, string StripeInvoiceId, string StripeCustomerId,
    string? StripeSubscriptionId, string? Number, string Status, int AmountDueCents, int AmountPaidCents,
    string Currency, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt, DateTimeOffset? PaidAt, string? HostedInvoiceUrl);
```

---

## 5. Controller endpoints

All under `api/v1/`. Tenant endpoints (`BillingController`, §5.1) sit on the **management plane**; platform-admin endpoints (`AdminBillingController`, §5.3) sit on the **platform IAM plane (Plane-C)**.

**Role gate** — **Gate-1** = `[Authorize]` + tenant resolution (`ICurrentTenantService`/`IChannelAccessService`) is pure entry only (any authenticated caller, channel must exist); it cannot distinguish the per-route floor. **Gate-2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey, ct)` enforces the per-route floor named in the gate column **before** the service call, returning `FORBIDDEN` (403) when the caller's resolved level is below the floor (owner-level billing control — mods cannot change billing). Controllers apply it as `[RequireAction("<key>")]`. The two billing action keys are `billing:read` (every GET plus invite validation) and `billing:manage` (every state change), both seeded at the Broadcaster floor. **Plane-C rows** (§5.3) are enforced by `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, targetBroadcasterId, …)`; the ASP.NET `[Authorize(Policy = "<key>")]` policy name **is** the permission key verbatim (`billing:read`/`billing:write`/`billing:refund`, replacing the legacy `[Authorize(Roles = "admin")]` gate). Floors are seeded global `ActionDefinitions` (schema B.3 / Domain C); a broadcaster may raise a floor via `ChannelActionOverride` but never below the seeded `FloorLevel`.

### 5.1 `BillingController` — tenant self-serve

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/channels/{channelId}/billing")] [Authorize] [Tags("Billing")]`

**All billing endpoints — reads included — are Broadcaster-floor.** Billing is owner-level control: only the channel owner sees subscription/usage/invoice state or mutates it; mods/editors never read or write billing. Reads gate on action key `billing:read`, writes on `billing:manage`.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/subscription` | — | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:read` |
| GET | `/tiers` | — | `StatusResponseDto<List<TierDto>>` | management / Broadcaster (public catalog) · `billing:read` |
| GET | `/entitlement` | — | `StatusResponseDto<EntitlementDto>` | management / Broadcaster · `billing:read` |
| GET | `/usage` | — | `StatusResponseDto<List<UsageMetricDto>>` | management / Broadcaster · `billing:read` |
| GET | `/limits` | — | `StatusResponseDto<List<ResourceUsageDto>>` | management / Broadcaster · `billing:read` |
| GET | `/invoices` | `[FromQuery] PageRequestDto` | `PaginatedResponse<InvoiceDto>` | management / Broadcaster · `billing:read` |
| POST | `/checkout` | `StartCheckoutRequest` | `StatusResponseDto<CheckoutSessionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/change-tier` | `ChangeTierRequest` | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/cancel` | `CancelSubscriptionRequest` | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/resume` | — | `StatusResponseDto<SubscriptionDto>` | management / Broadcaster · `billing:manage` |
| POST | `/portal` | — | `StatusResponseDto<BillingPortalDto>` | management / Broadcaster · `billing:manage` |
| GET | `/founders-badge` | — | `StatusResponseDto<FoundersBadgeDto?>` | management / Broadcaster · `billing:read` |
| POST | `/invite/validate` | `{ "code": string }` | `StatusResponseDto<InviteCodeValidationDto>` | management / Broadcaster · `billing:read` |
| POST | `/invite/redeem` | `{ "code": string }` | `StatusResponseDto<RedeemInviteCodeResultDto>` | management / Broadcaster · `billing:manage` |

### 5.2 `BillingWebhookController` — Stripe inbound

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/billing/webhooks/stripe")] [AllowAnonymous] [Tags("Billing")]`

| Verb | Route | Request | Response | Auth |
|---|---|---|---|---|
| POST | `/` | raw body + `Stripe-Signature` header | `StatusResponseDto<object>` (200 ack) | **Anonymous**; authenticated by HMAC signature verification against the Stripe webhook secret (in-box `HMACSHA256`, constant-time compare). Invalid signature → 400. Routes by event type: `customer.subscription.*` → `StripeSubscriptionEventDto` → `ISubscriptionService.ApplyStripeSubscriptionEventAsync`; `invoice.*` (`invoice.paid`/`invoice.payment_failed`) → `StripeInvoiceEventDto` → `ISubscriptionService.ApplyStripeInvoiceEventAsync` (Invoice upsert). Idempotent by `StripeEventId`. |

### 5.3 `AdminBillingController` — platform admin (Plane-C)

`[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/admin/billing")] [Authorize] [Tags("Admin")]`

Plane-C IAM gate per the §5 **Role gate** preamble (`AuthorizePlatformAsync` + `[Authorize(Policy = "<key>")]` where the policy name is the permission key verbatim). The `targetBroadcasterId` passed to `AuthorizePlatformAsync` is the route `{broadcasterId}` on the channel-scoped grant actions and `null` for the platform-global invite-code actions. Reads gate on `billing:read`; every billing write (invite create/revoke, tier create/edit, tier/founder grants, comps, priced units) gates on `billing:write`; refunds gate on `billing:refund`. Billing never gates on `iam:manage` — the `platform-billing` role holds the billing keys and nothing else.

Per-tenant quota overrides are not on this controller: `GET/PUT /api/v1/admin/tenants/{broadcasterId}/limits` and `DELETE .../limits/{limitKey}` live on `PlatformAdminController` (`tenant:read` / `tenant:quota:manage`), and feed §8.3.

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/invites` | `[FromQuery] PageRequestDto` | `PaginatedResponse<InviteCodeDto>` | platform · `billing:read` |
| POST | `/invites` | `CreateInviteCodeRequest` | `StatusResponseDto<InviteCodeDto>` | platform · `billing:write` |
| POST | `/invites/{inviteCodeId}/revoke` | — | `StatusResponseDto<object>` | platform · `billing:write` |
| POST | `/channels/{broadcasterId}/grant-tier` | `{ "tierId": guid, "isInviteOnlyGrant": bool }` | `StatusResponseDto<SubscriptionDto>` | platform · `billing:write` |
| POST | `/channels/{broadcasterId}/grant-founder` | — | `StatusResponseDto<FoundersBadgeDto>` | platform · `billing:write` |
| POST | `/invoices/{invoiceId}/refund` | — | `StatusResponseDto<InvoiceDto>` | platform · `billing:refund` |
| GET | `/channels/{broadcasterId}/invoices` | — | `StatusResponseDto<List<InvoiceDto>>` | platform · `billing:read` |
| GET | `/tiers` | — | `StatusResponseDto<List<TierDto>>` | platform · `billing:read` |
| GET | `/tiers/{tierId}/preview` | — | `StatusResponseDto<TierChangePreviewDto>` | platform · `billing:read` |
| POST | `/tiers` | `CreateTierRequest` | `StatusResponseDto<TierDto>` | platform · `billing:write` |
| PUT | `/tiers/{tierId}` | `UpdateTierRequest` | `StatusResponseDto<TierDto>` | platform · `billing:write` |
| GET | `/channels/{broadcasterId}/grants` | — | `StatusResponseDto<List<EntitlementGrantDto>>` | platform · `billing:read` |
| GET | `/channels/{broadcasterId}/grants/preview?tierId=` | — | `StatusResponseDto<EntitlementGrantPreviewDto>` | platform · `billing:read` |
| POST | `/channels/{broadcasterId}/grants` | `IssueEntitlementGrantRequest` | `StatusResponseDto<EntitlementGrantDto>` | platform · `billing:write` |
| GET | `/priced-units` | — | `StatusResponseDto<List<PricedUnitDto>>` | platform · `billing:read` |
| POST | `/priced-units` | `AuthorPricedUnitRequest` | `StatusResponseDto<PricedUnitDto>` | platform · `billing:write` |

---

## 6. Pipeline actions

One action — lets pipelines/commands branch on entitlement (e.g. premium-only command). Implements the **single canonical `ICommandAction`** (`NomNomzBot.Application.Abstractions.Pipeline`, owned by `commands-pipelines.md` §3.13): `string ActionType`, `LocalizedText Category`/`Description` (localization keys), `IReadOnlyList<PipelineActionFieldDescriptor> Fields`, and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`. Parameters are read from `ActionDefinition` (`action.GetString(...)`); there is no config DTO. Discovered by `AddImplementationsOf<ICommandAction>` — no explicit registration. Reads only — never mutates billing.

| Field | Value |
|---|---|
| Class | `RequireTierAction : ICommandAction` in `NomNomzBot.Infrastructure/Billing/PipelineActions/RequireTierAction.cs` (namespace `NomNomzBot.Infrastructure.Billing.PipelineActions`) |
| `ActionType` | `"require_tier"` |
| Parameters | `min_tier` (required; enum `free\|base\|pro\|premium`), `denied_message` (optional text) |
| Behavior | Resolves the channel's entitlement via `IBillingTierService.IsTierAtLeastAsync(broadcasterId, min_tier)`. If satisfied, returns `ActionResult.Success()`. If not, **fail-closed**: returns `ActionResult.Failure(denied_message ?? default text)`, which stops the pipeline. Self-host always satisfies (unlimited profile). No quota increment, no events. |

No metering action is exposed to user pipelines — `sandbox_exec_ms` etc. are metered by the engine/host via `IUsageMeteringService.RecordAsync`, not by author-controlled blocks.

---

## 7. DI registration

`NomNomzBot.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`). The `I<X>Service` implementations in `NomNomzBot.Infrastructure.Billing` (`SubscriptionService`, `BillingTierService`, `UsageMeteringService`, `InviteCodeService`, `ResourceQuotaService`, `EntitlementGrantService`, `BillingTierAdminService`, `PricedUnitAdminService`) are bound scoped by `AddServicesByConvention` (they consume `IApplicationDbContext`/`IUnitOfWork`). Types that do not match the `I<X>Service` convention are registered explicitly:

```csharp
services.AddScoped<Application.Contracts.Billing.IStripeGateway, Billing.StripeGateway>();
services.AddScoped<Application.Contracts.Billing.IStripeWebhookHandler, Billing.StripeWebhookHandler>();
// RequireTierAction is picked up by AddImplementationsOf<ICommandAction>(..., ServiceLifetime.Transient).
```

`IApplicationDbContext` + `AppDbContext` gain the ten `DbSet`s (§1). EF configurations are in `NomNomzBot.Infrastructure/Platform/Persistence/Configurations/` (one `IEntityTypeConfiguration<T>` per entity): `BillingTier`/`TierLimit`/`InviteCode`/`PricedUnit` configured WITHOUT the tenant filter (global); `Subscription`/`Invoice`/`UsageRecord`/`FoundersBadge`/`EntitlementGrant`/`TenantLimitOverride` get `BroadcasterId` + tenant filter; `Subscription`, `Invoice`, `EntitlementGrant`, `TenantLimitOverride` and `PricedUnit` also the soft-delete filter; `[VC:enum]` converters on all status/key text columns; `[PII-shred]` cipher columns mapped as `text`. The cipher columns (`StripeCustomerIdCipher`, `BillingEmailCipher`) encrypt/decrypt at the service layer (never in EF) through `IFieldCipher` (AES-256-GCM AEAD) composed over `ISubjectKeyService.ProtectAsync`/`UnprotectAsync` — the field vault owned by `gdpr-crypto.md` §3.2/§3.4 that **replaces** the retired AES-CBC `IEncryptionService` (which could not crypto-shred). They are keyed by the per-subject DEK from `ISubjectKeyService`: `Subscription.SubjectKeyId guid? FK→CryptoKey` (schema N.3) names the DEK, and destroying it crypto-shreds the customer/email ciphertext. This matches how identity-auth and discord encrypt OAuth tokens via the same field vault. This subsystem only **consumes** `IFieldCipher`/`ISubjectKeyService`; both are registered by `gdpr-crypto.md` §7, not here.

**Deployment-profile adapters (chosen by DI):**

- **Billing provider.** `IStripeGateway` (Infrastructure) wraps all Stripe HTTP/SDK calls behind one interface so the data-plane services stay testable and self-host carries zero Stripe dependency.
  - SaaS (`DeploymentProfile.Mode == saas`): `StripeGateway` (real Stripe API via `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience`, hand-rolled thin client — no heavy SDK unless it earns its place).
  - self-host (`self_host_lite`/`self_host_full`): `NullBillingGateway` — checkout/portal/webhook are no-ops; every channel resolves to the **free/founder unlimited entitlement**; `IUsageMeteringService.RecordAsync` is a no-op; founders badge available (self-host = free, forever).
- **Metering report job.** `UsageBillingReportService : BackgroundService` (`PeriodicTimer`) registered **only in the SaaS profile**, guarded by `IRunOnceGuard` (no-op on lite) to prevent multi-instance double-report. Calls `IUsageMeteringService.ReportUnbilledUsageToStripeAsync`.
- The cipher columns ride the existing field-vault adapter (`local_aes` vs `kms_envelope`, profile-selected by `gdpr-crypto.md`) via `ISubjectKeyService` + `IFieldCipher` — no separate billing adapter.

Seed: `BillingTierSeeder` (`NomNomzBot.Infrastructure/Content/Billing/`, an `ISeeder`) seeds the global reference data. Three **public** hosted plans are seeded — `base` ($3.99, `IsPublic=true`), `pro` ($7.99, `IsPublic=true`), `premium` ($14.99, `IsPublic=true`) — plus the **non-public** `free` marker row (`IsPublic=false`, `PriceCents=0`) used solely as the self-host / unbilled tag; `free` is never surfaced as a cloud plan. `TierLimit` rows are seeded for `base`/`pro`/`premium` for the four COST_DRIVING registry keys only (`tts_max_characters`, `sandbox_exec_ms`, `sound_clip_storage_bytes`, `channel_asset_storage_bytes`); the seeder also backfills any COST_DRIVING key added to the catalogue later. NEAR_FREE keys have no `TierLimit` rows — their value is the registry safety baseline (§8). **Self-host receives no `TierLimit` rows — its unlimited entitlement resolves every COST_DRIVING limit to `-1`.**

---

## 8. Limited resources (`LimitedResourceRegistry`)

Every capped resource is declared once in `LimitedResourceRegistry` (`NomNomzBot.Application.Contracts.Billing`). A registry entry is a `LimitedResourceDescriptor(LimitKey, Class, DisplayName, SafetyBaseline)`. The `Class` decides where the limit comes from. Every write path checks it through `IResourceQuotaService` (§3.5) — never by reading `TierLimit` directly.

### 8.1 The principle — meter cost, never expressiveness

Two classes:

- **NEAR_FREE** — one DB row, effectively free to serve. Capped only against abuse, by a **uniform safety baseline** that is the same for every tenant, self-host included. It is never tier-scaled and never sold as headroom.
- **COST_DRIVING** — maps to a real bill (CPU, TTS, disk, egress, backup). The limit is the tenant's tier `TierLimit` row, read through `IBillingTierService`. Self-host resolves to unlimited (`-1`).

The full template language — `{{if.*}}` conditionals, nesting, pronouns, every namespaced variable, and the `random_response` action — is available to **all** tiers and self-host. Limits never gate expressiveness or the bot's personality.

### 8.2 The registry

| `LimitKey` | Class | Meters | Baseline / tier source |
|---|---|---|---|
| `custom_commands` | NEAR_FREE | live authored `Command` rows per tenant | safety baseline (in the registry) |
| `timers` | NEAR_FREE | live `Timer` rows per tenant | safety baseline |
| `response_variations_per_trigger` | NEAR_FREE | variation-list length of ONE command or timer (per trigger, not channel-wide) | safety baseline |
| `tts_max_characters` | COST_DRIVING | TTS characters per month | `TierLimit` |
| `sandbox_exec_ms` | COST_DRIVING | script CPU time per month | `TierLimit` |
| `sound_clip_storage_bytes` | COST_DRIVING | live gauge: SUM of `SizeBytes` of live sound clips | `TierLimit` |
| `channel_asset_storage_bytes` | COST_DRIVING | live gauge: SUM of `SizeBytes` of live channel assets | `TierLimit` |

`event_responses` is deliberately **not** in the registry (S-EVENTRESPONSE-NO-CREATE): `EventResponse` rows are a fixed, seeded catalogue keyed by event type, never user-created, so a per-channel limit could never be reached. The numeric values live in code (`LimitedResourceRegistry` for baselines, `BillingTierSeeder` for tier limits), not in this spec.

A structural guard keeps the registry honest: an entity carrying `[CountedResource(limitKey, class)]` (`NomNomzBot.Domain.Billing`) must have a matching registry entry with the same class, or the guard test (`LimitedResourceGuardTests`) fails. A limit that nothing enforces is a truthful-data violation, not a feature.

### 8.3 Resolution order

`IResourceQuotaService.CheckAsync(broadcasterId, limitKey, resultingCount)` resolves the limit in this order:

1. A live `TenantLimitOverride` for `(broadcasterId, limitKey)` (unexpired, not soft-deleted). It wins over both other sources. It is a single-tenant operator exception, never a way to reconfigure a tier.
2. NEAR_FREE: the registry `SafetyBaseline`.
3. COST_DRIVING: `IBillingTierService.GetLimitAsync` (tier limit; a live `EntitlementGrant` raises the effective tier; self-host → `-1`).

`allowed = limit == -1 || resultingCount <= limit`. The result is a `QuotaCheckDto`; callers branch on `Allowed`, and a denied write returns `Errors.QuotaExceeded(what, limit)` (`QUOTA_EXCEEDED`, HTTP 403).

### 8.4 Write-path enforcement

Enforcement is **add-time only** and never silently truncates. A create/update path computes the real resulting count and calls `CheckAsync`. Row-counted keys read the current count through `IResourceQuotaService.GetCurrentCountAsync` (the same source the usage report reads), then check `count + 1`.

| Service | Key checked | When |
|---|---|---|
| `CommandService` | `custom_commands`; `response_variations_per_trigger` on the `TemplateResponses` length | before persisting a new command / a longer variation list |
| `TimerManagementService` | `timers`; `response_variations_per_trigger` on the timer's variation list | before persisting a new timer / a longer variation list |
| `SoundClipService` | `sound_clip_storage_bytes` | before storing an upload (`usedBytes + new size`) |
| `ChannelAssetService` | `channel_asset_storage_bytes` | before storing an upload (`usedBytes + new size`) |
| TTS and sandbox metering | `tts_max_characters`, `sandbox_exec_ms` | metered per period through `IUsageMeteringService` (§3.3) |

`GET /channels/{channelId}/billing/limits` (§5.1) returns the truthful usage report for every entry with a count source.

### 8.5 Grandfather on downgrade

These caps gate **adding**, never **keeping**. If a tenant's tier drops below current usage, existing over-limit rows are **not deleted and continue to work**. Only *new* additions are blocked (`QUOTA_EXCEEDED`) until the tenant is back under the cap. The check compares against the cap only on the add path; it never sweeps or truncates existing rows.

---

## 9. Dependencies (from the stack doc)

- **In-box / 2nd-party only for the data plane:** `Microsoft.EntityFrameworkCore` (+ Npgsql/Sqlite providers via the profile adapter); `Microsoft.Extensions.Http.Resilience` (Stripe `HttpClient` retry/breaker — do not hand-roll); in-box `System.Security.Cryptography` `HMACSHA256` + `CryptographicOperations.FixedTimeEquals` for Stripe webhook signature verification; `IFieldCipher` (AES-256-GCM AEAD) over `ISubjectKeyService` (the crypto-shred-capable field vault from `gdpr-crypto.md` §3.2/§3.4, keyed by `Subscription.SubjectKeyId FK→CryptoKey`) for the `[PII-shred]` cipher columns — consumed, not registered here, and superseding the retired `IEncryptionService`; `Newtonsoft.Json` for app JSON DTOs.
- **`[VC:enum]`/`[VC:JSON]` converters:** hand-rolled `ValueConverter<T,string>` per the persistence decision — no 3rd-party EF-Json package.
- **Background metering:** in-box `BackgroundService` + `PeriodicTimer`; SaaS run-once via `IRunOnceGuard` (`DistributedLock.Postgres` or hand-rolled `pg_try_advisory_lock`).
- **Stripe:** thin hand-rolled `IStripeGateway` over `HttpClient` (the genuine external integration; the Stripe.net SDK is not adopted — §10 decision 1). The surface stays behind the interface so the implementation is swappable without touching any contract here. No new 3rd-party NuGet beyond what the stack doc already lists.
- **No** new dependency is introduced by this subsystem; it composes the stack doc's existing approved set.

---

## 10. Decisions (resolved)

1. **Stripe client is a thin hand-rolled `IStripeGateway` over `HttpClient`.** This is the design — consistent with the "hand-roll the Twitch/Helix client" precedent and the minimal-deps rule, with webhook-event typing/parsing done against the `StripeSubscriptionEventDto`/`StripeInvoiceEventDto` shapes (§4). The Stripe.net SDK is not adopted. Because the interface and every service signature are independent of the implementation, the `StripeGateway` impl is swappable behind `IStripeGateway` if a later, deliberate decision elevates the SDK — that swap changes no contract here.
2. **Hosted is paid-only; seeded tier prices are the shipped values, tunable as data.** There is **no free hosted tier** — the cloud entry plan is `base`. `BillingTier.PriceCents` seeds the monetization figures (**$3.99/$7.99/$14.99 → `399`/`799`/`1499` cents for `base`/`pro`/`premium`**); the `free` row is `PriceCents=0`, `IsPublic=false`, and exists only as the self-host / unbilled marker (never a cloud plan). Limits follow the `LimitedResourceRegistry` model (§8): NEAR_FREE limits are a uniform safety baseline held in the registry (self-host included, never tier-scaled); only COST_DRIVING limits are `TierLimit` rows, seeded for the three hosted tiers by `BillingTierSeeder` — self-host gets no rows and resolves every COST_DRIVING limit to `-1`. Tier prices and `TierLimit` values are reference data with no schema or interface impact, so they are re-tunable by editing the seed or through the admin tier editor (`AdminBillingController`, §5.3) without a contract change. They are flagged for owner review before go-live as a business pricing call, but coding proceeds against the shipped values now.

---

<!-- merged-from: design/spec/quotes.md | last change 2026-10-28 -->

# Interface Specification — Quotes Subsystem

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content; `Commands` G.2, `NamedCounters` G.4); commands `commands-pipelines.md` (`IBuiltinCommand`/`IBuiltinCommandCatalog` §3.10, `ICommandAction` §3.13, `ITemplateResolver`); platform `platform-conventions.md` (`ITenantSequenceAllocator`, `IEventBus`).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`; Newtonsoft.Json for app JSON; surrogate PK `Guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; PolyForm Noncommercial header on every source file.

> **Why.** `!quote` is a baseline engagement feature on every major bot (StreamElements, Nightbot, Fossabot) and the corpus had none. Quotes are channel content (Domain G) — a numbered, searchable library of memorable lines, addable from chat by mods and surfaced via a built-in command, a pipeline action (quote-of-the-day on a timer), and the dashboard.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Quotes are per-channel numbered** (`#1, #2, …`). The number is **monotonic and stable** — allocated via `ITenantSequenceAllocator` (gap-free per channel), and a deleted quote's number is **never reused** (the soft-deleted row keeps it). |
| D2 | **`!quote` is a built-in command** (`IBuiltinCommand`, toggleable per channel like every built-in): no arg → random; `<n>` → that quote; `add <text>` / `edit <n> <text>` / `del <n>` → mod-gated mutations. |
| D3 | **Quote-of-the-day rides a pipeline action** (`post_quote`), so a timer or command can post a random/specific quote — no dedicated scheduler. |
| D4 | **Schema addition:** **G.5 `Quote`** (soft-delete). No other schema change. |

---

## 1. Entities

Domain G. PK `Guid`/UUIDv7, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`Quote`** | **G.5 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Number int` (per-channel monotonic, D1); `Text string(500)`; `QuotedDisplayName string(100)?` (who said it); `ContextGame string(100)?` (game/category at the time); `QuotedAt DateTime?` (when said — defaults to creation); `UserId Guid?` FK→`Users.Id` (the resolved local user the quote is attributed to; null when `QuotedDisplayName` never resolved to a known chatter, including every quote that predates the column); `CreatedByUserId Guid?` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Number)`. **Index** `(BroadcasterId, Number)`. |

A free-text search over `Text`/`QuotedDisplayName` uses a `(BroadcasterId)` filtered `ILIKE`/`to_tsvector` read (provider-appropriate; no new column).

---

## 2. Domain events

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

---

## 3. Service interface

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

---

## 4. Built-in command + pipeline action

**Built-in `!quote`** (`IBuiltinCommand`, `BuiltinKey="quote"`, toggle row `ChannelBuiltinCommands` G.2a):
- `!quote` → `GetRandomAsync`, renders `#{number}: "{text}" — {quotedDisplayName} ({contextGame})`.
- `!quote <n>` → `GetAsync(n)`.
- `!quote add <text>` → `AddAsync` (`quotes:write`, **Vip**); replies with the new `#number`. Sent as a reply with no text, it stores the replied-to line credited to its author.
- `!quote edit <n> <text>` → `EditAsync` (`quotes:write`, **Vip**); `!quote del <n>` → `DeleteAsync` (`quotes:delete`, **Moderator**).
- Default min-permission: read sub-commands `Everyone`; the mutating sub-commands self-gate on `quotes:write` / `quotes:delete`.

**Pipeline action `post_quote`** (`ICommandAction`, canonical contract): config `{ number:int? }` — null → random, else that quote; writes the rendered line to `ctx.Variables["quote"]` and (when used as a message step) posts it. Lets a timer run quote-of-the-day. Fails closed (`ActionResult.Fail`) if the channel has no quotes.

---

## 5. REST surface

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

---

## 6. DI & testing

`NomNomzBot.Infrastructure/Quotes/DependencyInjection.cs` (`AddQuotes()`): `IQuoteService` → `QuoteService` (Scoped); `QuoteRepository` (Scoped); the `!quote` `IBuiltinCommand` and the `post_quote` `ICommandAction` registered with their catalogs (auto-discovery / transient per the commands-pipelines convention).

**Tests (prove behavior):** `AddAsync` assigns `Number = previousMax + 1` and persists the full shape (Text/QuotedDisplayName/ContextGame), publishing `QuoteAddedEvent`; deleting `#2` then adding a new quote yields `#(max+1)`, **never** reusing `2`; `GetRandomAsync` returns only non-deleted quotes and fails `QUOTES_EMPTY` on an empty channel; the `!quote add` built-in is **Moderator-gated** (a viewer is rejected) while `!quote`/`!quote <n>` are open; `post_quote` renders and posts a quote and fails closed when none exist.

---

## 7. Decisions (resolved)

Per-channel monotonic numbering via `ITenantSequenceAllocator`, numbers never reused (D1); `!quote` is a toggleable built-in with mod-gated mutations (D2); quote-of-the-day via the `post_quote` action on a timer (D3); schema delta G.5 `Quote` (D4).

---

<!-- merged-from: design/2026-06-16-economy.md | last change 2026-09-30 -->

# Economy & Currency — Design

**Status:** built (currency, ledger, jars, games, 18+ gate); open items are in `SHORTCOMINGS-EXECUTION-PLAN.md`.

Source: design dialogue 2026-06-16 (decisions via Q&A).

## Currency
- **Per-channel by default** — each channel its own currency (name/icon configurable) and balances.
- **Shared "savings jar" (optional):** a pooled account 2+ channels opt into — collab goals, shared rewards, cross-channel events. Rides the **federation trust model** (mutual consent between channels; authz stays local — a partner can't drain your jar beyond agreed rules). Contributions/withdrawals **audited**.

## Earning (all sources, configurable)
- Watch time (presence), chat activity, Twitch events (follows / subs / bits / raids), mini-games + redemptions. **Configurable per channel** (rates, caps), opt-in per the fundamental.
- **Anti-abuse:** anti-AFK farming (presence checks), rate caps, anti-bot — never reward idle/scripted farming.

## Games
- **Mini-games:** opt-in, low gate.
- **Gambling** (slots/duels/heists/wagers): opt-in **AND** behind a per-viewer **18+ age-consent gate** — one-time confirmation stored as a consent record (GDPR consent + audit), required before participating. **Off by default** (TOS/legal-sensitive).

## Spending (configurable catalog)
- Broadcaster-defined catalog + costs: custom rewards, song-request priority/skip, mini-games/gambling, TTS/alerts/fun triggers. Any sink is just **catalog data**, gated by role/permission.

## Leaderboards
- Per-channel rankings (and per-jar for shared pools). Opt-out respected (GDPR).

---

<!-- merged-from: design/2026-06-16-monetization.md | last change 2026-10-28 -->

# Monetization & Tiers — Design (implemented; spec/monetization-billing.md is the contract; BillingTierSeeder seeds these prices)
Source: design dialogue 2026-06-16.

## Model
- **Self-host: free, forever** (BYO infra). SaaS is the paid product.
- **SaaS (RESTRICTED — you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it; that right is reserved to NoMercy Labs; running it for yourself, your friends and your community is always free): tiered subscription**, economies of scale — marginal cost/user drops as shared infra amortizes across users. Target steady-state ~$1 cost / ~$2+ charge per user.
- Tiers (final): **$3.99 base / $7.99 pro / $14.99 premium.** There is **no free hosted tier** — SaaS is paid-only from Base up; self-host is the only free path.
- **Tier limits are drawn around real cost drivers** — sandboxed execution time, widget/asset hosting, event-store retention, queue/quota sizes — so each tier covers its own cost (the "minimum per tier that doesn't lose money").

## No free hosted tier — generous entry instead
- **There is no $0 cloud plan.** SaaS is paid-only; the **only** free path is **self-host** (free forever, full features, unlimited).
- **The paid entry tier (Base) is generous** = every *core* feature works. Commands, basic widgets, moderation, SR, the essential bot.
- The paywall gates **scale + convenience + advanced + support**, **never core capability.**
- Why: self-host already covers anyone who wants free, so the hosted product sells *convenience* (no infra) from the first paid tier. Base is priced low ($3.99) to stay land-and-expand; convert up on scale / custom-bot / support.

## Premium gates
- Custom bot name (own bot identity).
- Higher limits / quotas (more widgets, longer history, bigger queues, more execution).
- Advanced features.
- Priority support / uptime SLA.
- **Not** AI — AI is never marketed as a selling point (it can power features quietly, never the headline).

## Launch
- **Invite-only** at the start — controlled scale while cost-per-user is high early on.
- **Founders badge** — cosmetic status perk for early invite adopters (loyalty + community).

---
