# Internal docs index

These are internal design and planning notes. The published docs site is a separate repo (`nomnomzbot-docs`).

Stoney, 2026-12-13: "Reduce the 14,000 markdown files to under 200. This is a full cleanup and a full reinventorization as my CTO." Then: "If the real count is 290, then your new target is 50."

The count went from 255 tracked files (plus 27 untracked scratch files) to 40. `INVENTORY.md` lists every old file and what happened to it.

## How to find an old file

Every merged file is a section of its new home. The section starts with a marker line:

`<!-- merged-from: <old path> | last change <date> -->`

Find it with `grep -rn "merged-from: design/spec/economy.md" .claude/docs`. Old links inside the text still use the old names. The last copy of every old file is in git at commit `d9585a876`.

## Files

| File | What it holds |
|---|---|
| `design/PRODUCT-ALIGNMENT.md` | Binding product statement (decisions D1 to D12). It wins over any other doc. |
| `design/SHORTCOMINGS-EXECUTION-PLAN.md` | The work queue. Open work lives here. |
| `design/LEGACY-PARITY-LEDGER.md` | Legacy parity ledger (read by `scripts/check-parity-ledger.py`). |
| `design/dashboard-owner-words.md` | Stoney's dashboard words, verbatim. |
| `design/*-research-*.md` (3) | Research papers (read by `scripts/check-research-coverage.py`). |
| `design/benchmarks.md` | All benchmarks, one section each (read by `scripts/check-benchmark-ledger.py`). |
| `design/capability-ledger.md` | Finished capability research R0 to R9 and per-domain notes. |
| `design/decisions-and-plans.md` | Dated design notes, decisions, owner questions, roadmap, earlier plans. |
| `design/audits.md` | Dated audits, findings ledgers, UI placement, consistency plan, admin map. |
| `design/spec/*.md` (16) | One spec per domain: platform, identity, data, twitch, commands-pipelines, code, widgets, music, sound-tts, moderation, economy, chat, frontend, design-system, integrations, admin. |
| `reference/architecture.md` | Repository layout, tech stack, backend, pipeline engine, Twitch. |
| `reference/frontend.md` | Frontend architecture and design-system pointer. |
| `reference/operations.md` | Environment variables, common tasks, local URLs, setup wizard. |
| `INVENTORY.md` | The 2026-12-13 inventory: one row per old file. |

Skills are in `.claude/skills/` (one `SKILL.md` per skill plus `README.md`). The `spec-editor` agent is in `.claude/agents/`.

## Old names that code comments still use

Source comments name specs by their old short name, for example `economy.md section 4`. Those names still resolve: grep for the marker above. Examples of moved names:

- `frontend-design-system.md` is now `spec/design-system.md`.
- `frontend-ia.md` and `frontend-vue-page-map.md` are now sections of `spec/frontend.md`.
- `raid-recap.md` is now a section of `spec/widgets.md`.
- `_GAP-AUDIT.md`, `_READINESS.md`, `_INDEX.md` are now sections of `spec/platform.md`.
- `2026-06-16-database-schema.md` is now the first section of `spec/data.md`.

## Rules for new docs

Add a section to the matching file. Do not add a new file unless a script needs one. Keep the count low.
