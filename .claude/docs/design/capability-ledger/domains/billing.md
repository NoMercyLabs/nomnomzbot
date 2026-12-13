# Domain: billing (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## billing` lines 220-237 and `## billing_webhook` line 239) and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked, W withheld (proposal, needs R6 sign-off).

Owner services found (Grep `interface IBilling*|ISubscription*|IEntitlement*` in `Application`): `ISubscriptionService`, `IBillingTierService`, `IBillingTierAdminService`, `IEntitlementGrantService` (all in `Application/Contracts/Billing/`). Method lists not read.

REST: 14 routes in `billing` plus 1 webhook receiver (`billing_webhook.receive`, anonymous, Stripe). Admin side: `admin_billing` has 17 routes (separate draft). Pipeline: 0 actions (Grep `ActionType => "billing|plan|subscription|premium|checkout|invoice"`, 0 hits; no positive control for this exact pattern, but the music and obs greps used the same form and matched). Script: 0 grants. Automation: 0 routes. Deck: no prefix. Events: not read (`?`).

## Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface. Every `W` below must become **expose under `billing:manage`** (default expose, risk handled by permission, owner rule 2026-10-13), except routes that would hand a secret to untrusted code (invite codes, reason 3). The earlier question to Stoney ("should money-moving writes be withheld?") is therefore answered by the plan unless Stoney changes it: no.

## Rows

| id | kind | REST (key) | Pipe | Auto | Script | Proposal |
|---|---|---|---|---|---|---|
| billing.entitlement.get | get | S `GET billing/entitlement` (billing:read) | M | M | M | expose read-only everywhere: gating a pipeline by plan is a real use |
| billing.limits.get | get | S `GET billing/limits` (billing:read) | M | M | M | expose read-only |
| billing.usage.get | get | S `GET billing/usage` (billing:read) | M | M | M | expose read-only |
| billing.tiers.get | get | S `GET billing/tiers` (billing:read) | M | M | M | expose read-only |
| billing.subscription.get | get | S `GET billing/subscription` (billing:read) | M | M | M | expose read-only |
| billing.invoices.get | get | S `GET billing/invoices` (billing:read) | M | M | M | W: money records, REST only |
| billing.founders_badge.get | get | S `GET billing/founders-badge` (billing:read) | M | M | M | expose read-only |
| billing.invite.validate | do (read-only) | S `POST billing/invite/validate` (billing:read) | M | M | M | W: invite codes are secrets |
| billing.invite.redeem | do | S `POST billing/invite/redeem` (billing:manage) | M | M | M | W |
| billing.checkout | do | S `POST billing/checkout` (billing:manage) | M | M | M | W |
| billing.change_tier | do | S `POST billing/change-tier` (billing:manage) | M | M | M | W |
| billing.cancel / resume | do | S 2 routes (billing:manage) | M | M | M | W |
| billing.portal | do | S `POST billing/portal` (billing:manage) | M | M | M | W |
| billing.webhook.receive | do | S `POST billing/webhooks/stripe` (anonymous, signed by vendor) | n/a | n/a | n/a | plumbing: vendor callback, not a user capability |

## Findings
1. **No non-REST surface reaches billing at all**: 14 of 14 routes have M on pipeline, script and automation. For the 6 plain reads (entitlement, limits, usage, tiers, subscription, founders badge) the plan's "every feature on every surface" says add them. Severity: medium (a pipeline cannot branch on "is this channel on plan X" or "limit left").
2. **Money-moving writes** (checkout, change tier, cancel, resume, portal, invite redeem): proposed `withheld`, reason "spends or changes the owner's money; a script or pipeline run must not do it unattended". This is a proposal, not a decision. The standing rule says IAM role, not a special gate (2026-10-13), so the alternative is key `billing:manage` on every surface. Question for Stoney in R6.
3. **`validate_invite` is a POST that only reads** but uses the read key. A `get` by kind. Low.
4. **`saas` mode is restricted** (project rule): any surface that exposes these routes must keep the restriction marker. Not checked per route here.
5. Permission vocabulary is clean inside this domain: 2 keys (`billing:read`, `billing:manage`), each with an `rbac:` twin.

## Not read
Service method lists, DTO shapes, which events exist (subscription changed, limit reached), admin side (`admin_billing`, 17 routes), whether limit-reached is surfaced to a pipeline today, chat built-ins.
