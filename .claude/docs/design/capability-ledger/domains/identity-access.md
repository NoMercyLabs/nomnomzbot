# Domains: auth, users, roles, permissions, permits, platform_iam (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (`auth` 28 routes, `users` 6, `roles` 5, `permissions` 3, `permits` 4, `platform_iam` 8 = 54 routes) and one Grep this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline: Grep of `ActionType =>` for `user|role|permission|vip|mod|follow|...` found 0 hits. The pattern form matched in the music, chat and moderation greps, so the form works; a name outside my pattern list could still exist (`?`). Script: no grant (`ScriptCapabilityBroker.cs` greps in earlier turns showed `chat`, `music`, `economy`, `tts` only). Automation, Deck: M by rule.

## Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface and says risk is handled by permission. The "withheld" proposal for grant, assign and revoke below is therefore wrong as worded: grants are exposed on every surface under their IAM keys (`roles:manage`, `permit:issue`, `iam:manage`). Self-escalation is a permission-design question (a script holds only the grants its owner gave it), not a reason to hide the capability. Only credentials and tokens (reason 3, secret to untrusted code) are `not possible`.

## auth (28 routes): sign-in plumbing and identity links

| group | routes | key | proposal |
|---|---|---|---|
| login flows: Twitch OAuth start and callback, external authorize and callback, device login start and poll (user, bot, channel bot, Twitch), code exchange, web login code, refresh token, providers list | 14 | anonymous | plumbing: a browser or device handshake, not a user capability. Reason: "sign-in handshake". |
| session: `get_current_user`, `logout`, `logout_all`, `exit_impersonation` | 4 | none | session of the caller; not for script or pipeline (a script has no session). Reason: "acts on the caller's own session". |
| identity links: `get_my_identities`, `unlink_identity`, `set_primary_identity`, `start_identity_link`, `poll_identity_link` | 5 | none | own data, no key. A capability for the UI; script and pipeline `not possible`: needs the person's own browser. |
| bot account: `disconnect_bot`, `start_bot_oauth`, `get_bot_status` (iam:manage); `start/poll_channel_bot_device_login` (integration:write) | 5 | `iam:manage`, `integration:write` | `bot.status.get` could be a read capability on every surface; connect and disconnect are `withheld` (account credentials). |

Count check: the login flows are 14 routes, not 17 (counted by name from the ledger list: providers, refresh, 2 Twitch OAuth, exchange code, 2 bot device, 2 Twitch device, web login code, 2 external, 2 device login). 14 + 4 + 5 + 5 = 28, which matches the ledger.

## users (6 routes)
`users.get_user`, `get_user_channels`, `get_user_profile`, `update_user_profile`, `get_user_stats`: all key `(none)`. `search_users`: `community:read`. Pipeline M, script M. Findings:
1. Five routes have no key. Proposed class "own profile" for `update_user_profile` and `get_user_profile`, but `get_user` and `get_user_stats` take a user id: are they readable by anyone signed in? Not read: `?`. These are two of the 5 open no-key routes in `R9-slice-list.md` (no-key routes) (`GET users/{userId}`).
2. A pipeline or script that needs "who is this viewer" has only the trigger fields. Reads for a viewer profile are a gap (see `community` and `viewer_*` drafts, pending).

## roles, permissions, permits, platform_iam (20 routes): who may do what
- `roles` (5): list, set role, remove role, `effective` (for a user), `effective_me` (no key, own).
- `permissions` (3): grant, list, revoke (`roles:manage`, `roles:read`).
- `permits` (4): list, grant capability, grant role, revoke (`permit:issue`, `roles:read`).
- `platform_iam` (8): assign role, revoke assignment, create, list, deactivate and reactivate principal, effective permissions, list roles (`iam:manage`, `iam:principal:create`).

Findings:
1. **Three overlapping grant models in one area:** per-channel roles (`roles.set_role`), per-channel permission grants (`permissions.grant`), time-limited permits (`permits.grant_*`), plus platform IAM roles. The owner decision (2026-10-13: "this is just a normal IAM permission or user role") supports one model; whether these four are one owner service with four front doors: `?`. R6 must read them. High.
2. **No non-REST reach, by design?** Granting roles from a pipeline or script is a privilege-escalation path. Proposed `withheld` for all grant, assign and revoke routes, reason "changes who may act; a script or pipeline could grant itself power". Reads (`list`, `effective`, `effective_me`) are open to expose. This is a proposal for Stoney, since the IAM rule says no special gates.
3. **Read capabilities worth exposing:** `roles.effective_me` and `roles.effective` let a script check "may this viewer do X" (the same question every pipeline condition asks). Medium.

## Not read
Owner services (`IRoleService`, `IPermitService`, IAM service), exact auth route split (see count note), events (role changed, permit granted or expired, identity linked), option sources (role and permission lists for dropdowns: `GET roles` and `platform_iam.list_roles` can feed them; autocomplete gap `?`), the other no-key routes, chat built-ins (`!permit`, `!mod`?).
