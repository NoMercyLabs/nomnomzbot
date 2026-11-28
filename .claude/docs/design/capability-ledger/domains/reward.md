# Pilot domain: reward (R2, R4, R5 draft)

Built 2026-11-28 from the R1 dump (`R1-csharp-extract.md`) and file reads. Status: DRAFT for Stoney's pilot gate.
Cells marked `?` are not yet checked. A `?` is never counted as `same`.

## Row format used
`id | kind | owner method | permission | surfaces (REST, Auto, SigR, Pipe, Script, Chat, Deck, UI)`
Surface states: S same, D differs, M missing, ? not checked.

## Owner methods (19)
`IRewardService` (12) and `IRedemptionTimerService` (7). Source: `Application/Rewards/Services/`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| reward.create | do | IRewardService.CreateAsync | reward:manage | S `POST rewards` | M | M | M | M | M | ? |
| reward.update | do | UpdateAsync | reward:manage | S `PATCH` and `PUT {rewardId}` | M | M | D `reward.update` (2 of 17 fields) | M | M | ? |
| reward.delete | do | DeleteAsync | reward:manage | S `DELETE {rewardId}` | M | M | M | M | M | ? |
| reward.delete.blast_radius | get | GetDeleteBlastRadiusAsync | reward:manage | S `GET {rewardId}/blast-radius` | M | M | M | M | M | ? |
| reward.availability | get | GetAvailabilityAsync | reward:read | S `GET availability` | M | M | M | M | M | ? |
| reward.list | get | ListAsync | reward:read | S `GET rewards` | M | M | M | M | M | ? |
| reward.get | get | GetAsync | reward:read | S `GET {rewardId}` | M | M | S `reward.get` | M | M | ? |
| reward.redemption.list | get | ListRedemptionsAsync | reward:read | S `GET redemptions` | M | M | M | M | M | ? |
| reward.redemption.fulfill | do | SetRedemptionStatusAsync | reward:redemption:fulfill | S `POST redemptions/{id}/fulfill` | M | S `redemption_fulfill` | S via `actions.invoke:redemption_fulfill` | M | M | ? |
| reward.redemption.refund | do | SetRedemptionStatusAsync | reward:redemption:refund | S `POST redemptions/{id}/refund` | M | S `redemption_refund` | S via `actions.invoke:redemption_refund` | M | M | ? |
| reward.sync | do | SyncWithTwitchAsync | reward:sync | S `POST sync` | M | M | M | M | M | ? |
| reward.import | do | ImportFromTwitchAsync | reward:sync | S `POST import` | M | M | M | M | M | ? |
| reward.recreate | do | RecreateUnderBotAsync | reward:sync | S `POST {rewardId}/recreate` | M | M | M | M | M | ? |
| reward.timer.start | do | IRedemptionTimerService.StartAsync | ? | M (no route) | M | M | M | M | M | ? |
| reward.timer.list | get | ListAsync | reward:read | S `GET redemption-timers` | M | M | M | M | M | ? |
| reward.timer.pause | do | PauseAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.resume | do | ResumeAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.complete | do | CompleteAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.cancel | do | CancelAsync | reward:manage | S | M | M | M | M | M | ? |

Extra REST route with no owner-method row yet: `GET rewards/leaderboard` (`reward:read`). It needs a row (viewer ranking, likely a `reward.leaderboard.get`).
`CompleteDueAsync` is a background worker call: plumbing, with reason.

## Events (R2 mapping)
17 domain events in `Domain/Rewards/Events` (reward lifecycle 6, redemption 3 incl. automatic and power-up, subscription and cheer group 8). Reward-named ones:
`reward.created`, `reward.updated`, `reward.removed`, `reward.redeemed`, `reward.redemption.updated`, `automatic.reward.redeemed`, `custom.power.up.redeemed`, `after.reward.processed`.
Delivery surfaces found:
- EventSub: 7 subscriptions (`channel.channel_points_custom_reward.add|update|remove`, `..._redemption.add|update`, `..._automatic_reward_redemption.add`, `channel.custom_power_up_redemption.add`).
- Outbound webhooks: 6 events (redeemed, redemption updated, automatic redeemed, created, updated, removed). Missing: `CustomPowerUpRedeemedEvent`, `AfterRewardProcessedEvent`.
- Dashboard hub: `RewardRedeemed`, `RedemptionActivity`, `RedemptionStatusChanged`, `RewardChanged`.
- Pipeline trigger: caller `RewardRedeemedHandler`. Redemption update, created, updated and removed as pipeline triggers: `?`.
- Script event subscription and overlay hub for reward events: `?` (R5 test needed).

## Differences found (R5 first pass, 10-point check done only where noted)
1. **Two update routes, one service method.** `PATCH` (`RewardsController.cs:257`) and `PUT` (`:279`) both call `IRewardService.UpdateAsync` (point 1 holds).
   They differ in meaning (point 2): PUT turns an absent limit into 0, PATCH keeps it. That is intended and commented in the code. Both are "same" for the owner method. Severity: none; keep the row to record the rule.
2. **Script `reward.update` takes 2 fields; the REST update request takes 17** (`UpdateRewardRequest`, `RewardDtos.cs:125-175`: title, cost, prompt, response, reply delivery, user input, auto accept, enabled, paused, color, 3 limits, timer duration, TTS, pipeline, target).
   The script patch type documents only visible and paused (`SdkRuntimeSurface.cs:156-170`). Point 2. Severity: high for the "full API from code files" goal.
3. **Pipeline has 2 of 19 reward capabilities.** Only fulfill and refund. No create, update, pause, enable, delete, list, get. Severity: high.
4. **Script has 2 direct plus 2 through `actions.invoke`.** No list, create, delete, redemption list, timers. Severity: high.
5. **Automation REST, Automation WebSocket, Stream Deck and chat commands expose none of the 19.** Search terms: `reward` in `AutomationApi/`, `StreamDeckActions.cs`, `streamDeckActions.ts` (0 hits). Positive control: `reward` in `RewardsController.cs`. Severity: high.
6. **Timer start has an owner method and no route.** Severity: medium.
7. **Outbound webhooks omit 2 reward events** that exist in the domain. Severity: low to medium.
8. **Dashboard client uses 7 reward route literals** of 20. Missing literals: import, sync, recreate, leaderboard, timers (5). They may be used through another file. Check in R4.

## Arguments (R6a first pass)
- Option provider exists for kind `Reward` (`Infrastructure/Rewards/Pipeline/RewardOptionProvider.cs`). `ActionParamsTypeWriter` types it as plain `string` (R0 claim, unchanged): the script editor gets no reward choices.
- Per-argument rows are not yet built for `redemption_fulfill` and `redemption_refund`. Next step of the pilot.

## Row format questions for Stoney
1. Is one row per owner method the right grain, or one row per user-visible action (fulfill and refund share `SetRedemptionStatusAsync`)?
2. Should "permission" show the IAM key only, or key plus lowest role plus danger tier (plan section 6)?
3. Confirm the 8 surface columns here may stand for the 21 in the plan (REST, Auto, Pipe, Script, Chat, Deck, UI are shown; SignalR and webhooks are in the events section).
