# Domain: economy (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` and source reads this turn. Status: DRAFT, row format of `reward.md`. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

REST domains in this area (5 controllers, 50 routes by `R2-rest-ledger.md`): `currency` (12), `catalog` (9), `economy_leaderboards` (8), `games` (8), `savings_jars` (12, one counted twice by name: `savings_jars` 12 rows listed).

Owner services (6, `Application/Economy/Services/`): `ICurrencyAccountService`, `ICurrencyConfigService`, `ICurrencyEarningService`, `ICatalogService`, `IEconomyLeaderboardService`, `ISavingsJarService`. Games have `IGameService` (used by `PlayGameAction`; interface file not read here).

## The one primitive
`ICurrencyAccountService.PostLedgerEntryAsync` is the single atomic write for every balance change (doc comment `ICurrencyAccountService.cs:19`). Callers found (Grep): `AdminAdjustAsync`, `TransferAsync` path, catalog purchase and refund, games (5 sites), savings jars (2), earning rules, giveaways (2), media share (2), music refund, and the pipeline actions `grant_currency` and `deduct_currency`. Point 1 of R5 holds: there is no second implementation of a balance change.

## Rows (currency, the core)

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| currency.account.get | get | `GetBalanceAsync` / `GetOrCreateAccountAsync` | `economy:account:read` (own: none) | S `GET economy/accounts/{viewerUserId}`, `GET economy/accounts/me` | M | D `check_balance` (balance only) | D `economy.read` (balance only) | ? | M | ? |
| currency.account.list | get | `ListAccountsAsync` | `economy:accounts:read` | S `GET economy/accounts` | M | M | M | ? | M | ? |
| currency.ledger.list | get | `GetLedgerAsync` | `economy:ledger:read` | S `GET .../ledger` | M | M | M | ? | M | ? |
| currency.adjust | do | `AdminAdjustAsync` | `economy:account:adjust` | S `POST .../adjust` | M | D `grant_currency`, `deduct_currency` (trigger user only) | M | ? | M | ? |
| currency.transfer | do | `TransferAsync` | `economy:transfer:write` | S `POST economy/transfer` | M | M | M | ? | M | ? |
| currency.freeze | do | `SetFrozenAsync` | `economy:account:freeze` | S `POST .../freeze` | M | M | M | ? | M | ? |
| currency.config.get / upsert | get / do | `ICurrencyConfigService` | `economy:config:read` / `:write` | S | M | M | M | ? | M | ? |
| currency.earning_rule.list / upsert / delete | get / do / do | `ICurrencyEarningService` (rules) | `economy:earning-rules:*` | S | M | M | M | ? | M | ? |

Other REST domains and their cells (REST all `S`; all other surfaces `M` unless a row says otherwise):
- `catalog`: 9 routes (create, list, get, update, delete, blast-radius, purchase, list purchases, refund). Pipe: M. Script: M.
- `economy_leaderboards`: 8 routes. Pipe: M. Script: M.
- `games`: 8 routes. Pipe: D `play_game` (play only; list via the action's own call to `ListGamesAsync`). Config, consent, history, reset: M.
- `savings_jars`: 12 routes. Pipe: D `jar_contribute` (contribute only). The other 11: M.

Counts: 5 pipeline actions cover 6 of about 50 routes (`check_balance`, `grant_currency`, `deduct_currency`, `jar_contribute`, `play_game`, and the balance read in `economy.read` for scripts). The remaining 44 routes have no action. The script has 1 economy grant (`economy.read`, tier `low`, `ScriptCapabilityBroker.cs:50`).

## Differences (R5 first pass)
1. **`grant_currency` and `deduct_currency` act only on the triggering viewer** (`GrantCurrencyAction.cs:53`, `DeductCurrencyAction.cs:54`): the viewer is read from `ctx.TriggeredByUserId`, and the action has fields `amount` and `reason` only (`GrantCurrencyAction.cs:33-46`). REST `adjust` takes any viewer. A pipeline cannot give currency to a chosen viewer, for example the winner of a poll or the user named in `!give @name`. Severity: high for "one action, same on every surface".
2. **Ledger entry type and actor differ.** The pipeline posts `EarnPipeline` or `SpendPipeline` with `SourceType=Pipeline`, `ActorUserId: null`, `IdempotencyKey: null` (`GrantCurrencyAction.cs:60-73`). `AdminAdjustAsync` goes through the same primitive but with an actor (`CurrencyAccountService.cs:310-315`, arguments not read). A re-run of a pipeline step posts twice: no idempotency key. Severity: medium. Needs a read of how the engine retries a step.
3. **Script reads only the balance.** `economy.read` is one of 27 fixed grants. Ledger, list, adjust, transfer and the rest are out of reach. Severity: high.
4. **Events exist, and 11 are domain events**: `CurrencyCredited`, `CurrencyDebited`, `CurrencyEarned`, `CatalogItemPurchased`, `CatalogPurchaseRefunded`, `GamePlayed`, `JarContributed`, `JarWithdrawn`, `JarGoalReached`, `SavingsJarInviteSent`, `SavingsJarMembershipChanged` (`Domain/Economy/Events/EconomyEvents.cs`), plus 3 live-game events (`LiveGameEvents.cs`). Which of them reach webhooks, the hub, script and overlay: `?` (not traced here). A missing event: none for catalog item create, update or delete, earning-rule changes or a config change (no class found by name). Severity: low to medium.
5. **Statistics shown above count `get` and `do` per REST route.** The grain is one row per owner method. `currency.adjust` has two pipeline actions for one method with different signs. That is a duplicate-by-direction question for R7 (one `currency.adjust` with a signed amount, or two names).
6. **`check_balance` returns the balance of the triggering user only** (read in `CheckBalanceAction.cs:56`, arguments not read here). Script `economy.read` accepts a viewer argument (`ScriptHostBridge.cs:457-461`). Two surfaces, one method, different inputs. Severity: medium.

## Not read in this draft
Chat built-ins for balance, give, gamble and shop (Grep for the key names found 0 matches in `Commands/Builtins`, so the names differ: `?`). Stream Deck: allowlist has no economy prefix, so `M` is by rule (`StreamDeckActions.cs:28`) and no action has an `economy_` prefix. `IGameService` and the games routes' input records. Which of the 11 events reach which delivery surface. Option sources for `reason`, `amount` limits and `game` pick-lists.

## Questions for Stoney
1. Should `grant_currency` and `deduct_currency` take a target viewer (default: the triggering viewer)? This is a change of an existing action. The default keeps old pipelines working.
2. One `currency.adjust` with a signed amount, or keep two names?
