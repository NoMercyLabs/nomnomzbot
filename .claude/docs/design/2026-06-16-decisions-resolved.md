# Design Decisions — Resolved

Binding. Every item is settled. Where an item names a prerequisite, it is a hard ordering dependency, not a deferral. Items 1, 2, 3, 6, 9 came from the owner; the rest follow project convention.

## Platform decisions

1. **Rate limiting.** One `IRateLimiterPartitionStore` with two adapters: Redis-backed (SaaS), in-memory ASP.NET Core `RateLimiter` (self-host/lite). Tiers: PRODUCT-ALIGNMENT D11.
2. **Scripts.** Jint is not a security boundary. Lite is single-trusted-operator only. Jint (self-host) and Wasmtime x86_64-Cranelift (SaaS) sit behind one `IScriptExecutor`. A multi-user lite must move to Wasmtime plus per-tenant process isolation.
3. **OIDC issuer.** OpenIddict, feature-gated: only when federation or multi-user SSO is on. Single-user self-host is JWT resource-server only (no authorize/token/JWKS surface).
4. **Signing.** The HS256 to RS256/ES256 migration (`JsonWebTokenHandler` 8.19.1, JWKS) is a hard dependency of any federation/SSO work.
5. **StackExchange.Redis.** Stay pinned at 2.13.17. A 3.x bump needs a reply-shape audit first (RESP3 default flip).
6. **Wasmtime.** An advisory subscription plus fast-patch SLA is mandatory for the SaaS edge. x86_64-Cranelift only; never Winch or aarch64-Cranelift. Keep host-call budget, wall-clock watchdog, WIT value-in/value-out, fail-closed unknown action/condition, SSRF egress allowlist.
7. **Logging.** Serilog stays (`Serilog.AspNetCore` plus console sink, `Program.cs` `UseSerilog`). Lite: console output, no custom file provider.
8. **Multi-instance.** `IRunOnceGuard` (no-op on lite; `pg_try_advisory_lock` / DistributedLock.Postgres on SaaS) is a hard dependency of any multi-instance SaaS deploy.
9. **DataProtection (CVE-2026-40372).** Pin >= 10.0.7 on all profiles. Persist the key ring to the database and rotate it on every deploy (mandatory on SaaS-on-Linux).
10. **Crypto-shred.** O(1) DEK destroy is the committed erasure for `[PII-shred]` ciphertext. Row-level scrub plus a one-subject-per-event invariant is scheduled work that gates only the plaintext (`[PII-scrub]`) and multi-subject (gift sub, raid) paths.

## Seams: one canonical owner each

- CryptoKey DEK lifecycle: `gdpr-crypto.md` (`ISubjectKeyService`, `IFieldCipher`, `IKeyVault`, `IKdf`).
- Plane-C IAM authorization: `roles-permissions.md` (`IPlatformIamService.AuthorizePlatformAsync`; `IIamAuditWriter` is the internal sink only).
- `IScriptExecutor`: `custom-code.md` (`CodeExecutorKind` and `ScriptRuntimeKind` stay two enums).
- `TtsApprovalQueueEntry`: `tts.md` (schema P.1a).
- `Channels.SongRequestPageToken`: `music-sr.md` (schema A.2).
- `ICommandAction`: `commands-pipelines.md` section 3.13.

## Owner gaps: one canonical shape each

1. `IamPrincipal` is created through `IPlatformIamService.CreatePrincipalAsync` (`roles-permissions.md` section 3).
2. Twitch diagnostics authz: `AuthorizeActionAsync("twitch:diagnostics:read")` in the service body (management, Moderator 10, read-only).
3. Two enums: `EventSubTransportKind { WebSocket, Conduit, Webhook }` (wire) and `EventSubTransportMode { WebSocket, ConduitWebhook }` (deployment selector).
4. Journal append: event-store `IEventJournal.AppendAsync` plus `ITenantSequenceAllocator`; eventsub journals through it.
5. `BuiltinCommandContext(Guid BroadcasterId, Guid TriggeringUserId, CommunityRole TriggeringUserRole, ...)` binds every built-in `ExecuteAsync`.
6. custom-code events inherit `DomainEventBase`; `BroadcasterId` comes from the base.
7. `code:script:author`: `Plane=management`, `FloorLevel=40 (Broadcaster)`, `FloorTier=critical`.
8. TTS client dispatch: `IOverlayClient.TtsSpeak(TtsSpeakPayload)` (widgets-overlays section 7); the utterance carries the bot-synthesized `AudioUrl`. No browser voice.
9. `EventJournal.Source` includes `federation`.
10. `IFederationInboundTranslator.TranslateAndApplyAsync` maps `FederationEventEnvelope.PayloadJson` by `FederatedEventType` (`moderation.ban.shared` to `SharedChatBanIssuedEvent`) and fails closed on unknown type or schema.
11. Cross-instance inbound apply uses `Origin=federation`; same-instance Twitch-native uses `Origin=shared_chat`.
12. `ApplyInboundSharedBanAsync` checks the active shared-chat session itself, not the caller.
