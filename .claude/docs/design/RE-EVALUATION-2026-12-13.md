# Re-evaluation, 2026-12-13

Stoney decides on each row. The verdict is my advice as CTO. It is judged against the product's soul: one bot, one channel across every platform, safe for viewers, free to self-host, finish what exists before adding more.

- **Keep** = do it now, in the work queue.
- **Later** = a real gap, but stabilize first. It waits in the tracker.
- **Drop** = no longer worth doing. Delete the note.

## Open items from batch 3

| Item | Verdict | Why |
|---|---|---|
| #17: no daily ad target, only per hour | Later | Per hour covers the real need. A daily target is a nice-to-have. |
| #17: Kick, YouTube and X show "not supported" | Keep | Multi-platform is the soul. Kick has an ads API; add it first. YouTube and X have none: keep the honest "not supported". |
| #17: only the last error is shown | Later | Enough to act on today. A history list comes with the general activity log. |
| #17: next-ad time and back-off live in memory only | Keep | A restart during a stream loses them, and the bot can start an ad too early. That is real money and a real annoyance. Store them. |
| #16: full vitest suite not re-run after the final edits | Keep | One background run. CI ran it green on a3ca447, so this is a check, not work. |
| #16: !soclip not fired in live chat | Keep | Prove it with the fake-live test path, not the real chat. |
| #19 Option B | Stoney | Still open on the issue. It needs his choice. |

## Open items from the docs cut (round 4)

| Item | Verdict | Why |
|---|---|---|
| Code execution: transpile at runtime or ahead of time | Keep | Two docs say different things. Settle it from the code (esbuild ahead of time is what runs) and delete the other text. |
| `@nomnomzbot/widget` and WidgetTypeGen are named but do not exist | Drop | Remove the names. The emitted SDK types already do this job. |
| S104 may be stale | Keep | Check it against the code; close or rewrite it. One hour. |
| Bamo SDK pain-point list | Keep | Real feedback from a real streamer. This is the measure we said counts. |
| About 500 audit ui-placement rows cut without a row-by-row check | Later | The page sweeps find the same defects from the live UI. Re-check only if a sweep misses one. |

## Backed-up notes outside the repo

Folder: `/home/dev/.nnz-work-2026-12-13/`

| Item | Verdict | Why |
|---|---|---|
| `claude-untracked-backup/` (old copies of the plan, audits, ledgers, specs) | Drop after 30 days | Pre-cut versions. The cut versions are the truth. Keep for 30 days as a safety net, then delete. |
| `claude-scratch-backup/` sound files (eagle calls, raid sounds) | Stoney | His sound picks. Move them to his media, or delete. |
| `chatgpt-codex-prompts.md`, `resume-2026-11-22`, `phase1-rekey-plan.md` | Drop | Codex is not used since 11-17. The resume and the re-key plan are finished work. |
| `reader-first-docs`, `real-sources` | Drop | Inputs for the docs site, which is now its own repo and is done. |

## Other leftovers

| Item | Verdict | Why |
|---|---|---|
| S-MASSBAN-TERM-SWEEP | Keep | Safety. A wrong ban hurts a real person. |
| S-BAN-PURGE-FOLLOWUPS | Keep | Same reason. |
| Orphaned capability-ledger generator scripts | Drop | Their ledger was cut. Delete the scripts. |
| Worktree PIPE-1B | Keep | Pipeline work in flight. Finish and land it. |
| Worktree "dismiss" (needs a Postgres migration) | Keep | Add the Postgres migration, then land it. |
| Worktrees obs-events, agent-ac698dff35f9c36a7, `/workspace/.work-rescue` | Stoney | They hold other sessions' work. Check with those sessions, then land or delete. |
| Docs repo: parked worktree `.claude/worktrees/latest` (obs-events docs, 2026-12-09) | Stoney | Another session's uncommitted docs. Same as above. |
