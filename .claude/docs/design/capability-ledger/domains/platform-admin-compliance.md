# Domains: platform and admin, compliance, setup and diagnostics (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route lists read this turn). Status: DRAFT, coarse: one row per group, route names only. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

25 domains, 162 routes (sum checked: `action_defaults_admin` 3, `action_permissions` 3, `admin` 23, `admin_billing` 17, `admin_channel_diagnostics` 2, `admin_spam_defense` 2, `admin_support` 5, `admin_trust_safety` 8, `builtin_reply_defaults_admin` 3, `event_response_defaults_admin` 3, `compliance` 6, `egress_allowlist` 5, `feature_flag_admin` 6, `features` 2, `gdpr` 9, `platform_admin` 19, `platform_analytics` 1, `platform_content` 10, `platform_templates` 4, `system` 12, `trust_policy` 3, `twitch_diagnostics` 3, `dashboard` 7, `notifications` 2, `ipc_dev_mode` 4 = 162).

Pipeline and script: no action or grant by these names. I did not grep each action name for this group; the earlier greps over `ActionType =>` showed no platform or admin action (`?` for names outside my patterns).

IAM keys: the ledger's key column is blank for most `admin*`, `platform_*`, `system`, `gdpr`, `compliance`, `feature_flag_admin` and `ipc_dev_mode` rows. A blank means my extractor found no `RequireAction` attribute: these use a policy or role gate (`R9-slice-list.md` (no-key routes) covers the no-key class; whether these 150 routes are in it: `?`). Keys that do exist: `roles:*`, `egress:allowlist:*`, `feature:*`, `trust:policy:*`, `twitch:diagnostics:read`, `dashboard:*`, `notifications:dismiss`.

## Rule check (plan lines 196-203)
The plan says: `withheld` is not allowed on a user surface; the default is expose; risk is handled by permission; the only fixed reasons for `not possible` are: wrong direction, needed context cannot exist there, would send a secret to untrusted code, vendor does not offer it. So every "W" or "withheld" proposal below is a draft word that must become either **expose under the IAM key** (the owner's 2026-10-13 rule) or **not possible with reason 3 (secret to untrusted code)**. Credential and secret-rotation routes get reason 3. Everything else: expose under its key. Operator-console routes are not user surfaces: they leave the user ledger, with a note, until Stoney says otherwise (section 1 of the plan was not re-read for the exact wording of this exclusion: `?`).

## Classes and proposals

| class | domains (routes) | proposal |
|---|---|---|
| **Platform-operator only** (about 99 routes): the host operator, not a channel owner | `admin` (23), `admin_billing` (17), `admin_channel_diagnostics` (2), `admin_spam_defense` (2), `admin_support` (5), `admin_trust_safety` (8), `platform_admin` (19), `platform_analytics` (1), `platform_content` (10), `platform_templates` (4, `dashboard:read` key on reads), `action_defaults_admin`, `builtin_reply_defaults_admin`, `event_response_defaults_admin` (9), `feature_flag_admin` (6) | Not a user capability. Reason class `not possible: operator console` (fixed reason 3 of the 4? to confirm against the plan's four reasons in R2 close). Reads of `platform_analytics` might still feed an operator-only script; out of scope. Decision for Stoney in R6 (impersonation, tenant erase and key rotation live here, so W). |
| **Own-channel settings** | `features` (2), `trust_policy` (3), `egress_allowlist` (5), `engagement` (in the stream group), `action_permissions` (3), `twitch_diagnostics` (3), `dashboard` (7), `notifications` (2) | Same as other channel config: reads open on every surface, writes under the IAM key. Keys already exist. Pipeline and script M for all 25. `egress_allowlist` governs script and webhook outbound calls: a script that edits its own allowlist is a W (privilege). |
| **Subject rights (GDPR, compliance)** | `gdpr` (9), `compliance` (6) | Consent, erasure and export. Proposed `withheld` for script and pipeline (legal workflow, and erasure is irreversible). Dashboard and REST keep them. Reason needs R6 sign-off. Note: `gdpr.request_erasure` and `compliance.request_erasure` look like two routes to one capability (`?`). |
| **Setup wizard** | `system` (12): credentials saves (Discord, Kick, Spotify, Twitch, YouTube), shared Twitch app, wizard, status, complete setup | Install-time plumbing. Credential saves are secrets: W. Reads (`get_status`, `get_wizard`) not a user feature. Count: 5 credential routes plus `use_shared_twitch_app` hold secrets. |
| **Dev tooling** | `ipc_dev_mode` (4: create, list, revoke key) | Key issue: W. |

## Findings
1. **About 99 of 162 routes are operator-only**, so the plan's "every user feature on every surface" does not apply to them. The risk is the opposite: they must be marked as such in the ledger with a reason, not left as `M` (a gap that is never closed). Proposal: add a fourth fixed reason alongside the plan's four if none fits; the plan's 4 fixed reasons were not re-read here: `?`.
2. **Permission gate differs by class**: operator routes use a policy or role (blank in the key column), channel routes use `RequireAction` keys. R6's join table needs the policy name for each operator route. High.
3. **Two erasure front doors**: `gdpr.request_erasure` (viewer-facing?) and `compliance.request_erasure` (channel-facing?), both with preview, list and export. Same capability twice or two different owners: R2 reverse walk (`?`).
4. **Impersonation lives here**: `platform_admin.impersonate`, `end_impersonation`, `begin_tenant_access`. Never reachable by script or pipeline. Matches the project's impersonation notes (not mode-gated, full identity swap).
5. **`twitch_diagnostics.start_scope_regrant` is a `do` under the read key** `twitch:diagnostics:read`. Key too weak for the verb. Low.
6. **`dashboard.replay_activity` and `build_stream_recap`** are `do` routes with their own keys (`dashboard:replay`, `dashboard:recap:build`). A recap build could be a pipeline action ("end of stream, build the recap"). Medium, not read.
7. **`notifications.get_action_required_items`** is the surface for "health goes to who can act" (memory rule). A script or pipeline cannot read it. Low.

## Not read
Owner services, the gate on each operator route (policy names), what the four fixed "not possible" reasons say (open the plan section again before closing), events (feature flag changed, tenant suspended, erasure completed), option sources, chat built-ins.
