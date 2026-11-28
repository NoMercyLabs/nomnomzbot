# R6 first cut: permission coverage by surface

Made 2026-11-28 by script over the R1 dump (`rest.json`, `script-grants.json`). Status: facts only. The rule choices wait for the R8 gate.

## REST (996 routes)
| Class | Routes | Reading |
|---|---|---|
| Anonymous | 72 | login, callbacks, public pages, overlay assets |
| IAM action key on the route | 719 | the normal channel permission path |
| Platform policy, no action key | 139 | admin: tenant, billing, iam, featureflag, trust-safety, compliance, content, gallery |
| Authorize only (no key, no policy) | 66 | self-service: identity link, logout, gdpr, own voice, own profile, favorite emotes, automation v1 (`chat`, `invoke`, `refresh`), channel create, widget gallery submit |
| Marked destructive | 46 | |

Note: 205 = 139 + 66 authed routes with no action key. Admin routes use platform policies (for example `iam:manage` 32, `platform:defaults:manage` 13), a second permission vocabulary beside channel IAM keys.

## Script SDK grants (153)
- Floor tier: `tos` 131, `low` 22. Side-effecting: 139.
- 126 grants are `actions.invoke:<type>`. They inherit the action's own check only through the grant key, not through the IAM action key of the matching REST route.
- 3 grants have no bridge handler (`vars.read`, `vars.write`, `args.get`).

## Open questions for R6 (not settled by this cut)
1. Is the IAM action key of a REST route the same string as the grant key a script needs for the same capability? Today the two vocabularies differ (`reward:manage` against `reward.update` and `actions.invoke:<type>`). Capability rows must carry one key.
2. The 66 authorize-only routes: each needs a reason (self-service by design) or a key.
3. Owner rule 2026-10-13 ("this is just a normal IAM permission or user role") says a critical capability uses the same IAM check as anywhere, with no extra prompt. The plan's critical-capability text must follow that rule.
4. Surfaces with no permission check at all (overlay `actions.invoke` runs as the channel owner) need the owner-scope rule written down.

## Next
- Join each REST action key to its pipeline action and script grant by capability id (R4).
- Check every grant of tier `tos` against the lowest role that holds the matching IAM key.
