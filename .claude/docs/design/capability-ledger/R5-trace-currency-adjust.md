# R5 trace: `currency.adjust` (change a viewer's balance)

Built 2026-11-28 from reads of `CurrencyController.cs:197-218`, `CurrencyAccountService.cs:310-329`, `GrantCurrencyAction.cs` (whole file), `DeductCurrencyAction.cs:57-71` (Grep), and a Grep of `PostLedgerEntryAsync|AdminAdjustAsync` over `server/src`.

## One owner primitive
`ICurrencyAccountService.PostLedgerEntryAsync` is the single atomic write (interface comment, line 19). 19 call sites use it. Three of them are the user-facing doors for "change a balance":

| door | caller of the primitive | subject (whose balance) | entry type | source type | actor recorded | key checked |
|---|---|---|---|---|---|---|
| REST `POST .../accounts/{viewerUserId}/adjust` | `AdminAdjustAsync` | viewer id from the route | `AdminAdjust` | none | yes, the caller | `economy:account:adjust` |
| action `grant_currency` | direct | the triggering viewer (`ctx.TriggeredByUserId`) | `EarnPipeline` | `Pipeline` | no (`ActorUserId: null`) | none in the action; `pipelines:write` from script and overlay |
| action `deduct_currency` | direct | the triggering viewer | `SpendPipeline` | `Pipeline` | no | same as grant |

## Same or different (ten points, short form)
1. **Name:** three names for one verb (`adjust`, `grant`, `deduct`). D.
2. **Arguments:** REST takes viewer (route), amount, reason. Actions take `amount` (positive int) and `reason` only. **No target viewer on the actions.** D.
3. **Subject:** REST picks any viewer. The actions credit or debit the viewer who triggered the pipeline. From a script or overlay, `OwnerActionService` sets the triggering user to the channel owner (`OwnerActionService.cs:151-154`), so `actions.invoke:grant_currency` changes the **owner's** balance and can never target a viewer. M for "grant 100 to this viewer" from a script. High.
4. **Sign:** REST uses one signed `Amount` (sign convention not read: `?`). Actions use two verbs with a positive amount. D.
5. **Entry type and source:** `AdminAdjust` with no source vs `EarnPipeline` or `SpendPipeline` with source `Pipeline`. Reports and the ledger view see them as different kinds of events. D.
6. **Audit:** REST records who did it. Actions record nobody (`ActorUserId: null`). A script that moves money leaves no actor in the ledger. High for the R6 privacy and safety review.
7. **Idempotency:** `IdempotencyKey: null` on all three. A retried script or pipeline run posts twice. Medium.
8. **Permission:** REST key `economy:account:adjust`. Actions: none inside; script and overlay use `pipelines:write` (`R6-script-reach-correction.md`). D, and the weakest check guards the money write.
9. **Events:** `PublishMovementAsync` is called in the transfer path (line 305-306). Whether `PostLedgerEntryAsync` publishes a movement event for all three: not read (`?`).
10. **Dropdowns and arguments:** the amount is a `Number` field and the reason a `Text` field. A target-viewer picker does not exist because there is no target field. M.

## Verdict
Not the same capability today. One owner method, three adapters that differ in subject, entry type, actor and permission. Recommended under option C: one capability `currency.adjust` with fields `viewer` (default: the triggering viewer), a signed `amount`, `reason`, and an optional idempotency key. The two action names become aliases of it with a preset sign, or are folded in (Stoney gate: names, R7). The ledger always records the actor, which for a script is the script owner.

## Answers to open questions
- "Should `grant_currency` and `deduct_currency` take a target viewer?" The plan's default is expose, and this trace shows the current form cannot reach a viewer from a script at all. Recommended: yes, an optional `viewer` field, default the triggering viewer (keeps every saved pipeline working).
- "One `currency.adjust` with a signed amount, or two names?" Recommended: one capability, signed amount; keep `grant_currency` and `deduct_currency` as thin preset views so saved pipelines keep working. Stoney to confirm in R7.

## Not read
The sign handling in `PostLedgerEntryAsync` (lines 115 on), `AdminAdjustCommand` validation, whether a movement event is published, the other 16 call sites, the `deduct_currency` fields.
