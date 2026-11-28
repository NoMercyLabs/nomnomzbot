# Domain: timer (R2, R4 draft)

Built 2026-11-28 from the R1 dump and file reads. Status: DRAFT, same row format as `reward.md`. `?` is never `same`.

Owner: `ITimerManagementService` (`Application/Commands/Services/ITimerManagementService.cs`), 6 methods.
Not the same as `reward.timer.*` (redemption timers, in the reward domain).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| timer.list | get | ListAsync | timers:read | S `GET timers` | M | M | M | ? | M | ? |
| timer.get | get | GetAsync | timers:read | S `GET timers/{id}` | M | M | M | ? | M | ? |
| timer.create | do | CreateAsync | timers:write | S `POST timers` | M | M | M | ? | M | ? |
| timer.update | do | UpdateAsync | timers:write | S `PUT timers/{id}` | M | M | M | ? | M | ? |
| timer.delete | do | DeleteAsync | timers:write | S `DELETE timers/{id}` | M | M | M | ? | M | ? |
| timer.toggle | do | ToggleAsync | timers:write | S `POST timers/{id}/toggle` | M | M | M | ? | M | ? |

Extra REST routes with no owner row yet (platform-default templates): `GET timers/{id}/platform-default` (`timers:read`), `POST timers/{id}/platform-default/restore` (`timers:write`). They need rows (`timer.platform_default.get`, `timer.platform_default.restore`) and an owner-method check: the controller may call another service.

## Events
- Domain events named `*timer*`: 0 (R1 dump `events.json`). A timer firing has no domain event, so no webhook, hub, script or overlay event carries it.
- Pipeline trigger for a timer: `?` (the trigger kind is a free string; check `PipelineTrigger` use for `timer`).

## Differences (R5 first pass)
1. **Pipeline has 0 of 6.** No action lists, creates or toggles a timer. Severity: high for the "every user surface" goal.
2. **Script has 0 of 6.** No grant and no `actions.invoke` route to it. Severity: high.
3. **Automation REST and Stream Deck: 0 hits** for `timer` in `AutomationApi/` and `SdkRuntimeSurface.cs`. Severity: high.
4. **No event when a timer fires.** A streamer cannot react to a timer in code or a pipeline through the event system. Severity: medium. Needs a decision: is firing an event (plan "every event on every surface"), or an internal worker step?
5. **REST has 8 routes and the service 6 methods.** The 2 platform-default routes call `IPlatformDefaultRestoreService.PreviewAsync` and `.RestoreAsync` with `PlatformContentKinds.Timer` (`TimersController.cs:60`, `:80`). That is a shared owner for all platform-default content (commands, timers, and others), so those two rows belong to a cross-domain capability `platform_default.preview|restore` with the content kind as an argument. Timer then has 6 rows plus 2 references. Point 1 of R5 holds. Row grain question: one shared capability, not one per content kind.

## Arguments (first pass)
- Option sources for a timer's interval, message list, minimum chat lines and online-only flag: `?` (no per-argument rows yet).
- The REST request DTO is the argument list; the script and pipeline have none, so every argument cell is `missing` there.
