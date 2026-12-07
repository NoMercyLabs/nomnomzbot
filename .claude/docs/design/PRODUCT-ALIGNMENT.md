# Product alignment — the goal every doc and spec realigns to

Owner decisions, 2026-08-22. This file wins over any older sentence in `.claude/docs/**`,
`CLAUDE.md`, `README.md`, `DEPLOY.md`. When a spec disagrees with this file, the spec is wrong.

## The product in one paragraph

NomNomzBot is a free, multi-tenant bot plus ONE uniform management dashboard for
streamers who go live on **Twitch, Kick, YouTube and X (Live) — at the same time**. A streamer has
**one channel with many platform connections**; commands, timers, event responses, settings,
moderation, economy, song requests, TTS and analytics are managed once and fan out to every live
platform; chat, mod queues and alerts fan in to one feed. A viewer is **one human across platforms**
(one identity, one balance, one standing, one ban). Three personas get working surfaces, in this
priority: **streamer → moderator of many channels → viewer**. Self-host is free and needs zero
NoMercy infrastructure; SaaS is for NoMercy Labs only (nobody else may earn money with NomNomzBot) and gives viewers a **free account**.
The bot **types** in chat via each platform's API (Twitch = Helix + EventSub; IRC is retired) and
**speaks** via TTS. We **stabilize the existing feature set before adding features**.

## Decisions (binding)

| # | Decision | Replaces |
|---|---|---|
| D1 | **One channel, many platforms.** `Channel` = the streamer's channel (tenant); each platform is a `PlatformConnection` under it. Config domains are shared with per-platform targets; per-viewer domains resolve to one human. | `platform-identity.md` §9.4 ("no channel-group; two Channel rows = two tenants"), `identity-auth.md` unique `OwnerUserId`, every "one Channel per platform" sentence. |
| D2 | **Any platform can be the first login.** Provider-generic sign-in (device code where the platform has it, code flow otherwise); the first linked platform creates the channel, others attach. Kick/YouTube/X login are shipped scope, not flags. | "Twitch remains the only shipped login provider", "Twitch-first", "login is Twitch-welded". |
| D3 | **X is a sibling streaming platform** (X Live + its chat). Posting tweets/clips is a later announcement-target feature, not now. | `platform-identity.md` §10 "X login-only". |
| D4 | **Free viewer account on SaaS.** Viewers sign in free to manage their own data (balance, TTS voice, pronouns, linked platforms, standing, GDPR) across every streamer on the instance; streamers pay. | "no viewer surface", MyData behind Moderator floor. |
| D5 | **Bot lines in chat carry a user-defined prefix** (none / `*` / `#` / emoji) so viewers can tell bot typing from the streamer typing when the bot uses the streamer's account. | Legacy fixed `"* "`; no marker. |
| D6 | **Vocabulary:** the bot **types** (chat) and **speaks** (TTS) — never "speaks" for chat. | Mixed usage. |
| D7 | **Track split suspended for the remediation campaign.** Claude works backend + frontend; `handoff/*.md` are not used; the design bar is the Sleak skill + shadcn catalogue (the designer's own rules). | `CLAUDE.md` Team & Track Ownership + Handoff TODOs as a hard gate. |
| D8 | **Stabilize before adding.** New feature ideas go to the tracker as ideas; code follows `SHORTCOMINGS-EXECUTION-PLAN.md` top to bottom. | Roadmap items framed as next features. |
| D9 | **No deferred framing.** Specs state decisions; "later / phase 2 / future / TBD" is replaced by a decided slice in the execution plan or deleted. | Scattered "later". |
| D10 | **Security before features.** Shipped security defects go first in the queue (Phase 0-S). Access tokens stay 60 min but logout/impersonation-end must invalidate in-flight tokens via a `sid` revocation check. | "stability first" ordering alone. |
| D11 | **Rate limits are tiered by task type**, never one bucket: read / write-cheap (toggles, config) / write-expensive (synthesis, uploads, fan-out) / auth / anonymous / admin. Cheap dashboard actions must never 429 a normal user. | single `"api"` policy. |
| D12 | **Impersonation = the owner's lowest-level support tool.** Full act-as stays; it is a restricted SaaS action held by the platform owner role only, session-bound (reason, expiry), dual-actor audited, tenant owner notified; self-host exposes no impersonation route. | unscoped mint; "read-only by default" proposal. |

## Glossary (canonical words — use these, retire the aliases)

| Canonical | Meaning | Retired aliases |
|---|---|---|
| **channel** (`BroadcasterId`) | the streamer's one channel spanning platforms; on a platform a user and their channel are one entity (Stoney, 2026-10-30: "users and channels are one and the same entiry, just with different data type access on twitch's side"), so no surface lists them as two kinds of thing | "broadcaster" for the row |
| **tenant** | a person who joined the system: a streamer (full onboarding, owns a channel) or a viewer who signed in, for example to link platforms (Stoney, 2026-10-30: "tenants are people who are actually part of the system"; "people that are viewers on multiple platforms (and link their twitch and youtube together) are also tennants but without the full onboarding as a streamer"). A person who only chats is not a tenant. Code names such as the RLS tenant id stay as they are. | "tenant" for a channel row |
| **platform connection** | one platform's presence under a channel (Twitch/Kick/YouTube/X) | "platform channel", "sibling channel", "presence" |
| **broadcaster** | the human role (owner of the channel) | — |
| **viewer** (= `User`) | one human; `UserIdentity(Provider, ProviderUserId)` links platforms | "chatter", "participant" (UI rung name only) |
| **event response** | "when X happens do Y" config (incl. on-air alerts) | "reaction chain", "alert config", "automatic reaction" |
| **alert** | the on-air viewer-facing notification produced by an event response | "health alert", "ops alert" → **health signal** / **ops notification** |
| **widget** | the artifact (per-widget standalone Vue SPA) | "overlay" for the artifact, "browser source" as a noun |
| **overlay** | the OBS browser-source page rendering widgets | "host page" |
| **system surface** | a channel-owned page not installed from the gallery (TTS, sound) | "system widget" |
| **ManagementRole / CommunityStanding** | the two role ladders; users see NAMES, never level numbers | numeric levels in DTOs/tables |
| **Gate-1 / Gate-2 / Plane-C** | tenant admission / per-action keys / platform IAM — spelled exactly so | "Gate 2", "Plane C", "plane c" |
| **types / speaks** | chat output / TTS output | — |
| **reply command** | a command a user sends as a chat reply to a message; it acts on that message (reply `!bump` to the bot's `!sr` answer, `!quote` to a chat line) | "reply message command", "threaded command" |

## Domain table (dev/prod)

| Purpose | Domain |
|---|---|
| Deployed dev (Proxmox) dashboard + API | `https://dev.nomnomz.bot` (LAN `http://192.168.2.34:5080`; its own isolated LXC since 2026-11-04 — `192.168.2.60` still answers via a TCP relay for the tunnel's sake, but SSH/docker commands must target `.34`) |
| Local-dev tunnel (owner's machine, OAuth redirects) | `https://bot-dev-api.nomercy.tv` — dev convenience only; self-host needs no NoMercy domain |
| Production API: API calls, sign-in callbacks, webhooks (target; live still hands out `nomnomz.bot` on 2026-12-07) | `https://api.nomnomz.bot` |
| Production front end: site, dashboard, overlay pages | `https://nomnomz.bot` |

Stoney, 2026-12-07: "following best practices, api.nomnoms.bot would be the best practice, right? And anything front-end related is just hosted on the normal domain." One setting (`API_BASE_URL`) names both today, so the split needs a second setting. A self-hosted bot keeps one address for both.
