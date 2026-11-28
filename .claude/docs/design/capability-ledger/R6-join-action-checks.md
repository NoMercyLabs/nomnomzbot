# R6 join, all areas: which actions check anything themselves

Checked 2026-11-28. Reads: Grep over `NomNomzBot.Infrastructure/**/*Action*.cs` for `IPermissionService|IAuthorization|IPermissionChecker|HasPermission|CanAsync|RequireAction|IsAllowed|ActionAuthorizer` (1 hit, a comment) and for `IRoleResolver|ctx.UserRole|IsBroadcaster|IsModerator` (13 hits in 5 files: `PlayGameAction.cs`, `PermitAction.cs`, `UnpermitAction.cs`, `WhitelistActions.cs`, `ActionAuthorizationService.cs`), plus `WhitelistActions.cs:123-141`.

## Finding
- 0 of the 125 actions call an IAM key check. The one Grep hit for key-style checks is a comment (`WhitelistActions.cs:126`): "enforced in-action since a pipeline has no `[RequireAction]` floor of its own". That sentence is the code's own statement of the gap.
- 5 actions inject `IRoleResolver`: `permit`, `unpermit`, `whitelist`, `unwhitelist`, `play_game`. For `whitelist` the comment says Broadcaster-only is enforced in the action. For the other 4 I read only the constructor, not the check: `?`.
- That means 120 of 125 actions have no permission check of their own, and 5 have an ad hoc role check. The `ActionAuthorizationService` (3 hits) is a separate class; what it guards: not read.
- These in-action checks use the triggering user. From a script or overlay the triggering user is the channel owner (`OwnerActionService`), so the check passes as Broadcaster. The check protects chat-triggered pipelines, not the script path.

## Meaning
This generalizes `R6-join-obs-floors.md`: the OBS gap is the rule, not an exception. Every REST key with a tier (such as Critical) has no counterpart on the action path. Three styles of check exist today: REST keys (996 routes), an ad hoc role check in 5 actions, and `pipelines:write` plus a tier label on the invoke path. Under option C there must be one: the capability's key, checked on every surface with the acting identity (for a script, the script's grant, not the owner).

## Slice check (first failing test for S-CAP)
A test that runs `OwnerActionService.RunAsync` for a Mod-level user with `grant_currency`, `obs_request` and `run_code`, and expects a denial where the REST twin key is above Mod. It fails today. It becomes the guard that no action can be added without a key.

## Update: `ActionAuthorizationService` read (Grep, lines 25-42, 130-196)
- It is the IAM key authority, not an action guard. `AuthorizeActionAsync` allows a caller when their resolved level meets the key's level, or the broadcaster delegated that capability. Every key row carries `FloorLevel` and `FloorTier`; a channel override is clamped between the floor and Broadcaster (`SetActionOverrideAsync`, line 190-196), so a broadcaster cannot lower a key below its floor.
- So floors and tiers are real data on the key. The gap is only that the action path calls this service with one key (`pipelines:write` in `OwnerActionService`) and never with the key of the capability it runs. The fix is small in shape: the invoke path asks `AuthorizeActionAsync(<capability key>)` for the acting identity.
- This closes the question "do floor tiers fold into key tiers": yes, on the key row. They are not folded on the action path.

## Not done
Read the 4 role checks. The per-area key and tier table for every action (needs the R7 capability ids to be final; the by-name twin column in `R4-action-table.md` is the interim).
