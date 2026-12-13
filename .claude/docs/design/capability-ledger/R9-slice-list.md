# R9: slice list with decisions taken on defaults

Written 2026-11-28. Basis: your rule that a decision with a recommendation is mine to take and report. Each decision below is reversible until its slice starts. Say "no" to any one and the slices that depend on it stop.

## Decisions taken (my recommendation each, reasons in the cited file)
| # | decision | taken as | reason |
|---|---|---|---|
| D1 | pilot rows | `reward` (R2 pilot) and `obs.switch_scene` (R5) | both traced end to end; the OBS one exposes the key mismatch |
| D2 | tree | the 25-domain tree in `R7-R9-proposal.md` | 137 controller domains is too many to read |
| D3 | design | option C, one catalogue | `R7-R9-proposal.md` R8 |
| D4 | currency | one `economy.currency.adjust`, signed amount, optional `viewer`, always records the actor; `grant_currency` and `deduct_currency` become presets | `R5-trace-currency-adjust.md` |
| D5 | X Live | stays a platform row, state `not possible: vendor does not offer it`, until X ships a live API | `R3-vendor-x-live-index.md`; the row keeps the slot, nothing is removed |
| D6 | outside callers | no new alias. Count tokens, webhooks and Stream Deck profiles first; migrate saved scripts and pipelines with a dry run | your 2026-10-28 no-alias rule |
| D7 | timer firing | is an event (`timer.fired`) | every other schedule-like trigger is one; the default is expose |
| D8 | Discord gateway | separate hosted service in the same process first, split later if load needs | smallest step; open question stays in R8 notes |

## Slices, in order
S-CAP-SEC-1/2 were dropped (Stoney, 2026-11-29: scripts run as the streamer, no per-action check).

1. **S-CAP-1: catalogue model plus the `timer` spike.**
4. **S-CAP-2: parity test in report mode** (counts only).
5. **S-CAP-3: generator** for pipeline actions and script members from the catalogue.
6. **S-CAP-4: typed option unions** in the generated typings, plus the options route reachable from scripts and overlays (`R1b-pickers-reach.md`).
7. **S-CAP-5..n: one slice per domain** in R4 gap order: economy, obs, billing, music, discord, tts. The `tts` slice adds the missing `tts.speak` REST door.
8. **S-CAP-MIG: name migration** with a dry-run count.
9. **S-CAP-EV: missing events** (`timer.fired`, quote edited and deleted, giveaway closed, 17 Helix and 5 EventSub gaps from R3, 4 VTS events).
10. **S-CAP-VENDOR: vendor coverage slices**, one per vendor, each reading the vendor page for permission bits and quota: YouTube (45 gaps, quota budget per channel), Discord (237 REST gaps, 76 gateway events), Spotify, VTS.

## Why this file and not the execution plan
`SHORTCOMINGS-EXECUTION-PLAN.md` has uncommitted edits from other work in the tree. Committing it by pathspec would sweep those in. These slices go into the plan when that file is clean or its owner commits. Until then this file is the list.

## Not done
Counting outside callers (tokens, webhooks, Stream Deck profiles) from the database tables. That needs a read of the schema and a query against a real database. It is the first step of S-CAP-MIG.
