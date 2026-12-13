# Inventory of markdown files under .claude

This table is generated: run `node scripts/gen-inventory.mjs` after adding, moving or removing a markdown file under `.claude` (worktrees excluded). Do not edit the rows by hand. 37 files.

| path | purpose | read by |
|---|---|---|
| `.claude/agents/spec-editor.md` | .claude/agents/spec-editor.md | the agent runner, when that agent type is dispatched |
| `.claude/docs/design/INVENTORY.md` | Inventory of markdown files under .claude | every session that looks for a design document |
| `.claude/docs/design/PRODUCT-ALIGNMENT.md` | Product alignment — the goal every doc and spec realigns to | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/README.md` | Design docs: index and old-name map | every session that looks for a design document |
| `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md` | Execution plan — the slice index (one ordered queue, top to bottom) | every session (the work queue) and the plan check scripts |
| `.claude/docs/design/audits.md` | Audits | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/benchmarks.md` | Benchmarks | scripts/check-benchmark-ledger.py and benchmark work |
| `.claude/docs/design/capability-ledger/R2-rest-ledger.md` | R2: REST route ledger (script-generated, one row per route) | check-coverage.mjs, check-join.mjs, check-actions.mjs and capability work |
| `.claude/docs/design/capability-ledger/capability-ledger.md` | Capability ledger | check-coverage.mjs, check-join.mjs, check-actions.mjs and capability work |
| `.claude/docs/design/debloat-log.md` | De-bloat log (2026-12-13) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/owner-words.md` | Owner words moved out of audits and plans (verbatim, de-bloat 2026-12-13) | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/parity-ledger.md` | Parity ledger | scripts/check-parity-ledger.py and parity slices |
| `.claude/docs/design/research.md` | Research | sessions that work on the named area; Grimoira indexes it |
| `.claude/docs/design/spec/code-execution.md` | Code Execution, Widgets and Dev Platform | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/data-schema.md` | Data Schema, Event Store and Privacy | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/economy-engagement.md` | Economy and engagement | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/frontend.md` | Frontend: design system, information architecture, Vue app, onboarding, editor UX, community dashboard | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/identity-access.md` | Identity, Access and Deployment Profile | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/integrations.md` | Integrations: OAuth, Discord, webhooks, OBS, Stream Deck, VTube Studio, media share | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/moderation.md` | Moderation, spam defense and raid safety | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/music.md` | Music and song requests | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/pipelines-commands.md` | Pipelines and Commands | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/platform-ops.md` | Platform operations: admin, deployment, rollout, scaling, backend structure, marketplace, billing, analytics, stream admin | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/twitch-platform.md` | Twitch and Platform Conventions | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/voice-sound.md` | Voice and sound | builders of that area; mapped from design/README.md |
| `.claude/docs/design/spec/widgets-chat.md` | Widgets, overlays and chat | builders of that area; mapped from design/README.md |
| `.claude/docs/reference.md` | Reference | sessions on demand (Grimoira indexes it); linked from CLAUDE.md |
| `.claude/skills/README.md` | Playbooks | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/browser-sign-in/SKILL.md` | Browser sign-in (sanctioned 2026-10-17) | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/build-server/SKILL.md` | Build & test the server | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/commit-a-slice/SKILL.md` | Commit a slice | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/cto/SKILL.md` | Arc | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/deploy-and-verify/SKILL.md` | Deploy and verify | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/devbox/SKILL.md` | The devbox | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/dispatch-a-builder/SKILL.md` | Dispatch a builder | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/run-the-stack/SKILL.md` | Run the stack | the Claude skill loader, when the skill name matches the task |
| `.claude/skills/watch-ci/SKILL.md` | Push and watch CI | the Claude skill loader, when the skill name matches the task |
