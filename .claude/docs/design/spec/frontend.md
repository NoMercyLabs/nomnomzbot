# Frontend — Interface Specification

**Status:** As built. The dashboard is the Vue 3 app in `dashboard/` (Vite, TypeScript, shadcn-vue, Tailwind). The Kotlin app was removed on 2026-10-21 (commit 6c03ba6ad); never recreate `app/`. The stack and the V-row decisions live in `frontend-vue-foundation.md`; the component rules in `frontend-vue-components.md`; navigation in `frontend-ia.md`; tokens in `frontend-design-system.md`.

## Locked decisions

- **Profile-agnostic, direct-connect.** The dashboard talks REST (v1) and SignalR straight to the bot that served it. There is no broker, so a self-host bot needs no NoMercy infrastructure. `dashboard/src/stores/connections.ts` keeps the list of known bot origins (the served origin and the official origin are always listed). `dashboard/src/api/client.ts` points every call at the chosen bot.
- **One typed client.** Screens call the backend only through `dashboard/src/api/*` (`openapi-fetch` over the generated `schema.d.ts`) and `dashboard/src/realtime/*` (`@microsoft/signalr`). No screen builds a URL or a hub connection itself.
- **The contract is the committed OpenAPI snapshot** `server/openapi/v1.json`. `npm run gen:api` regenerates `dashboard/src/api/schema.d.ts`; the CI dashboard job fails on drift.
- **Server state in TanStack Query, global state in Pinia.** A hub event writes into the query cache. Local state stays in the component.
- **Routing.** Vue Router with web history (`dashboard/src/router/`); guards for sign-in, channel scope and access floors (`accessGuard.ts`, `rungGuard.ts`).
- **i18n.** `vue-i18n`, `en` + `nl` (`dashboard/src/i18n/locales/`). No user-facing string is hardcoded. A runtime switch needs no reload.
- **Design.** shadcn/ui (new-york) ported 1:1 to shadcn-vue (`frontend-design-system.md`). The Sleak skill is loaded before any UI work (CLAUDE.md).
- **Public viewer and OBS pages** (overlays, song request, OAuth landing) are served by the API host and are not the dashboard shell.

## Entry gate (first run)

1. The app asks the anonymous `GET /api/v1/system/status` (`SystemStatus { onboardingComplete, checks }`). `onboardingComplete == false` means no platform credentials exist yet, so the user goes to the setup wizard before any sign-in.
2. The wizard renders from `GET /api/v1/system/setup/wizard` (steps, fields, actions), so a new backend step needs no new client code. Calls are anonymous during the first-run window: `PUT /system/setup/credentials/{provider}`, `POST /system/setup/credentials/twitch/use-shared`, `GET /system/setup/bot/oauth-url`, `GET /system/setup/bot/status`, `POST /system/setup/complete`. Client: `dashboard/src/api/setup.ts`, `system.ts`; view: `dashboard/src/views/site/setup/`.
3. Otherwise a signed-in user lands on the dashboard; a signed-out user lands on sign-in.

## Testing

Tests prove behavior: assert the resulting state, the emitted events and the rendered result, not that a call returned. Gate per CLAUDE.md: `npx vitest run`, `npm run type-check`, `npm run lint` in `dashboard/`.
