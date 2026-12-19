# Inventory of markdown files under .claude

This table is generated: run `node scripts/gen-inventory.mjs` after adding, moving or removing a markdown file under `.claude` (worktrees excluded). Do not edit the rows by hand. 83 files.

| path | purpose | read by |
|---|---|---|
| `.claude/agents/spec-editor.md` | .claude/agents/spec-editor.md | the agent runner, when that agent type is dispatched |
| `.claude/docs/design/INVENTORY.md` | Inventory of markdown files under .claude | every session that looks for a design document |
| `.claude/docs/design/PRODUCT-ALIGNMENT.md` | Product alignment — the goal every doc and spec realigns to | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/RE-EVALUATION-2026-12-13.md` | Re-evaluation, 2026-12-13 | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/README.md` | Design docs: index and old-name map | every session that looks for a design document |
| `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md` | Execution plan — one ordered queue, top to bottom | every session (the work queue) and the plan check scripts |
| `.claude/docs/design/audits.md` | Audits | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/benchmarks.md` | Benchmarks | scripts/check-benchmark-ledger.py and benchmark work |
| `.claude/docs/design/capability-ledger/R2-rest-ledger.md` | R2: REST route ledger (script-generated, one row per route) | check-coverage.mjs, check-join.mjs, check-actions.mjs and capability work |
| `.claude/docs/design/capability-ledger/capability-ledger.md` | Capability ledger | check-coverage.mjs, check-join.mjs, check-actions.mjs and capability work |
| `.claude/docs/design/debloat-log.md` | De-bloat log (2026-12-13) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/owner-punch-list-2026-09-08.md` | Owner punch list — 2026-09-08 | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/owner-vision-2026-12-15.md` | Stoney's vision for NomNomzBot, 2026-12-15 (voice, verbatim) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/owner-words.md` | Owner words moved out of audits and plans (verbatim, de-bloat 2026-12-13) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/parity-ledger.md` | Parity ledger | scripts/check-parity-ledger.py and parity slices |
| `.claude/docs/design/plan-2026-12-19/extra-findings.md` | Open work that the execution plan misses | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/overlay-findings.md` | The overlay editor today: what works and what is missing | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/pipeline-engine-findings.md` | Pipeline engine: what it can and cannot pass between steps | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/pipeline-findings.md` | The pipeline editor today: a true user-flow inventory | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/rows-status.md` | What is really left of each old plan row, checked twice on 2026-12-19 | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/rows.md` | Execution plan — the slice index (one ordered queue, top to bottom) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/plan-2026-12-19/ui-inventory.md` | UI inventory of NomNomzBot | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/research.md` | Research | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/sleak-principles-master-list.md` | Sleak master list: principles of good UI and UX | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/sleak-principles-plain.md` | Good screens: 500 design rules in plain words | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/sleak-ui-inventory-2026-12-18.md` | Sleak UI Inventory | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/spec/action-reach.md` | Every action reachable from every surface | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/chat-box-redesign.md` | Chat Box redesign (for Stoney's approval) | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/code-execution.md` | Code Execution, Widgets and Dev Platform | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/data-schema.md` | Data Schema, Event Store and Privacy | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/economy-engagement.md` | Economy and engagement | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/frontend.md` | Frontend: design system, information architecture, Vue app, onboarding, editor UX, community dashboard | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/identity-access.md` | Identity, Access and Deployment Profile | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/integrations.md` | Integrations: OAuth, Discord, webhooks, OBS, Stream Deck, VTube Studio, media share | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/moderation.md` | Moderation, spam defense and raid safety | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/music.md` | Music and song requests | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/overlay-editor.md` | The overlay editor: gaps, design and build order | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/pipeline-editor.md` | The pipeline editor: design and build order | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/pipelines-commands.md` | Pipelines and Commands | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/platform-ops.md` | Platform operations: admin, deployment, rollout, scaling, backend structure, marketplace, billing, analytics, stream admin | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/twitch-platform.md` | Twitch and Platform Conventions | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/voice-sound.md` | Voice and sound | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/widgets-chat.md` | Widgets, overlays and chat | builders of that area; mapped from design/README.md |
| `.claude/docs/reference.md` | Reference | sessions on demand (Grimoira indexes it); linked from CLAUDE.md |
| `.claude/scratch/chatgpt-codex-prompts.md` | Documentation Writing Guidelines | sessions that work on the named area |
| `.claude/scratch/phase1-rekey-plan.md` | Phase 1 — Identity Re-Key + Persistence Base — Transformation Rules | sessions that work on the named area |
| `.claude/scratch/reader-first-docs/SKILL.md` | Atlas: reader-first documentation | sessions that work on the named area |
| `.claude/scratch/reader-first-docs/references/gate-format.md` | Gate input format | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/RESUME.md` | Resume mark: 2026-11-22, before Stoney's reboot | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-admin-connections-tab.md` | .claude/scratch/resume-2026-11-22/brief-admin-connections-tab.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-build-13b.md` | .claude/scratch/resume-2026-11-22/brief-build-13b.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-build-16a.md` | .claude/scratch/resume-2026-11-22/brief-build-16a.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-command-target-forms.md` | .claude/scratch/resume-2026-11-22/brief-command-target-forms.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-command-target-server-2.md` | .claude/scratch/resume-2026-11-22/brief-command-target-server-2.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-command-target-server.md` | .claude/scratch/resume-2026-11-22/brief-command-target-server.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-fair-double-count.md` | .claude/scratch/resume-2026-11-22/brief-fair-double-count.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-fair-head-after-video.md` | .claude/scratch/resume-2026-11-22/brief-fair-head-after-video.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-fold-tts-style.md` | .claude/scratch/resume-2026-11-22/brief-fold-tts-style.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-handover-skipped-end.md` | .claude/scratch/resume-2026-11-22/brief-handover-skipped-end.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-message-effects.md` | .claude/scratch/resume-2026-11-22/brief-message-effects.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-scout-17.md` | .claude/scratch/resume-2026-11-22/brief-scout-17.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-scout-19c.md` | .claude/scratch/resume-2026-11-22/brief-scout-19c.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-scout-action-types.md` | .claude/scratch/resume-2026-11-22/brief-scout-action-types.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-scout-admin-tools.md` | .claude/scratch/resume-2026-11-22/brief-scout-admin-tools.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-scout-builtin-editors.md` | .claude/scratch/resume-2026-11-22/brief-scout-builtin-editors.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-stream-info-fields.md` | .claude/scratch/resume-2026-11-22/brief-stream-info-fields.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-stream-language-page.md` | .claude/scratch/resume-2026-11-22/brief-stream-language-page.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-twitch-stream-fields.md` | .claude/scratch/resume-2026-11-22/brief-twitch-stream-fields.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/brief-webhook-target-server.md` | .claude/scratch/resume-2026-11-22/brief-webhook-target-server.md | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/requests-2026-11-22-live.md` | Stoney's words, 2026-11-22 (verbatim) | sessions that work on the named area |
| `.claude/scratch/resume-2026-11-22/requests-set-stream-info.md` | Stoney's requests for the "Set stream info" pipeline step (2026-11-22, verbatim) | sessions that work on the named area |
| `.claude/skills/README.md` | Playbooks | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/browser-sign-in/SKILL.md` | Browser sign-in (sanctioned 2026-10-17) | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/build-server/SKILL.md` | Build & test the server | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/commit-a-slice/SKILL.md` | Commit a slice | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/cto/SKILL.md` | Arc | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/deploy-and-verify/SKILL.md` | Deploy and verify | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/devbox/SKILL.md` | The devbox | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/dispatch-a-builder/SKILL.md` | Dispatch a builder | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/run-the-stack/SKILL.md` | Run the stack | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/twitch-shoutout/SKILL.md` | Twitch Shoutout Generator | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/watch-ci/SKILL.md` | Push and watch CI | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/write-teachable-topics.md` | .claude/skills/write-teachable-topics.md | the Claude skill loader, when the skill name matches the task |
