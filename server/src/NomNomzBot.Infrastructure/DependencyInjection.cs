// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.Platform;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Integrations.ChannelAccess;
using NomNomzBot.Infrastructure.Integrations.Kick;
using NomNomzBot.Infrastructure.Integrations.YouTube;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.Playback;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.ChannelOps;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Platform.Messaging;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Platform.Persistence.Repositories;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Platform.Resilience;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Platform.Transport;
using NomNomzBot.Infrastructure.Platform.Transport.Helix;
using NomNomzBot.Infrastructure.Platform.Transport.LivePlaylist;
using NomNomzBot.Infrastructure.Tts;
using NomNomzBot.Infrastructure.Webhooks;

namespace NomNomzBot.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // FIRST hosted service, on purpose: the host starts hosted services in registration order, and the
        // song-request queue must be back from the database before any chat worker can take a request whose
        // save would replace the rows the restore has not read yet (it is [RegisteredByHand], so the worker
        // scan skips it).
        services.AddHostedService<SongRequestQueueRestoreHostedService>();

        // Interceptors (scoped so they can resolve scoped services like ICurrentTenantService)
        services.AddScoped<PlatformConnectionInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<TenantStampInterceptor>();
        services.AddScoped<TemplateSyntaxInterceptor>();
        services.TryAddSingleton<AccessChangeSignal>();
        services.AddScoped<AccessChangeInterceptor>();

        // ── Deployment profile (platform-conventions §3.3, deployment-distribution §2) ────────
        // Resolve the deployment mode ONCE, here at registration time (before the host is built), so every
        // provider-specific adapter below is DI-selected from it — the DB provider, cache, bus, KEK, run-once
        // guard, and rate-limiter store. The mode is forced by config/env (Deployment:Mode / App:DeploymentMode)
        // or auto-detected by probing Postgres + Redis reachability (both up ⇒ full, else lite). The single-row
        // DeploymentProfile (P.12) is persisted + the resolved event emitted at boot by DeploymentProfileService.
        (DeploymentMode mode, bool _) = DeploymentModeResolver.Resolve(configuration);
        DbProviderKind dbProvider = DeploymentModeResolver.DbProviderFor(mode);
        CacheProviderKind cacheProvider = DeploymentModeResolver.CacheProviderFor(mode);

        // Expose the resolved mode so services can branch on it without re-resolving — e.g. the self-host
        // first-owner admin bootstrap (the owner == the admin only on self-host).
        services.AddSingleton(new DeploymentContext(mode));

        services.AddSingleton<IInfraReachabilityProbe, InfraReachabilityProbe>();
        services.AddSingleton<IDeploymentProfileService, DeploymentProfileService>();

        // The bound-listen-port carrier (deployment-distribution §6): the Api host resolves the actual port (smart
        // self-host port handling) before binding and publishes it here; the self-host mDNS advertiser reads it so
        // the LAN announcement carries the real port. Always registered (the Api sets it on every profile); only the
        // advertiser that consumes it is self-host-gated below.
        services.AddSingleton<IListenEndpointAccessor, ListenEndpointAccessor>();

        // mDNS / DNS-SD LAN advertiser (deployment-distribution §6) — SELF-HOST ONLY. A cloud bot has no LAN to be
        // discovered on, so on SaaS the service is simply not added (no no-op shim). It is excluded from the hosted
        // worker auto-scan below so this profile gate is the single place that decides whether it runs.
        if (mode is DeploymentMode.SelfHostLite or DeploymentMode.SelfHostFull)
            services.AddHostedService<MdnsAdvertiserHostedService>();

        // IPC dev-mode local socket listener (stream-admin.md §7) — NEVER on SaaS. Same pattern as the mDNS
        // advertiser: excluded from the hosted-worker auto-scan so this profile gate is the single place that
        // decides whether it runs. Binds a Unix domain socket (POSIX) / named pipe (Windows), never TCP.
        if (mode is not DeploymentMode.Saas)
        {
            services.AddSingleton<
                Services.Ipc.IIpcListenerFactory,
                Services.Ipc.LocalIpcListenerFactory
            >();
            services.AddHostedService<Services.Ipc.IpcDevModeListenerService>();
        }

        // DbContext provider — SQLite (lite, a file beside the binary) or Npgsql (full/SaaS). The interceptors +
        // the query-filter warning suppression are identical on both; only the provider + its migration set differ.
        string? connectionString =
            configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetSection("Database:ConnectionString").Value;
        string sqliteConnectionString =
            configuration.GetConnectionString("SqliteConnection")
            ?? SelfHostDataPaths.SqliteConnectionString;

        // Build the Npgsql data source once and register it as a singleton so there is exactly one
        // connection pool for the lifetime of the application. Building it inside AddDbContext's
        // options factory would create a new pool on every DbContext scope (per request), quickly
        // exhausting Postgres' max_connections.
        if (dbProvider == DbProviderKind.Postgres && connectionString is not null)
        {
            Npgsql.NpgsqlDataSourceBuilder dataSourceBuilder = new(connectionString);
            dataSourceBuilder.EnableDynamicJson();
            services.AddSingleton(dataSourceBuilder.Build());
        }

        services.AddDbContext<AppDbContext>(
            (serviceProvider, options) =>
            {
                if (dbProvider == DbProviderKind.Sqlite)
                {
                    options.UseSqlite(
                        sqliteConnectionString,
                        sqliteOptions =>
                        {
                            sqliteOptions.MigrationsAssembly("NomNomzBot.Migrations.Sqlite");
                        }
                    );

                    // S038: WAL + busy-timeout on every connection this DbContext opens — see the
                    // interceptor's own doc comment for why this is the common-path fix, not an edge case
                    // (SQLite is the self-host default runtime).
                    options.AddInterceptors(new SqliteResilienceInterceptor());
                }
                else
                {
                    Npgsql.NpgsqlDataSource dataSource =
                        serviceProvider.GetRequiredService<Npgsql.NpgsqlDataSource>();

                    options.UseNpgsql(
                        dataSource,
                        npgsqlOptions =>
                        {
                            npgsqlOptions.MigrationsAssembly(
                                typeof(AppDbContext).Assembly.FullName
                            );
                            // S038: transient Postgres blips (connection reset, brief unreachability)
                            // otherwise surface as a hard 500 on whatever request happened to be mid-query.
                            npgsqlOptions.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null);
                        }
                    );
                }

                options.AddInterceptors(
                    // First, so the rows it adds or deletes get the stamps of the ones below.
                    serviceProvider.GetRequiredService<PlatformConnectionInterceptor>(),
                    serviceProvider.GetRequiredService<AuditableEntityInterceptor>(),
                    serviceProvider.GetRequiredService<SoftDeleteInterceptor>(),
                    serviceProvider.GetRequiredService<TenantStampInterceptor>(),
                    serviceProvider.GetRequiredService<TemplateSyntaxInterceptor>(),
                    // After the soft-delete stamp, so a delete is seen in its stored form.
                    serviceProvider.GetRequiredService<AccessChangeInterceptor>()
                );

                // All soft-deletable dependents (Command, Reward, Widget, etc.) and their
                // principal Channel share the same DeletedAt == null query filter, so EF's
                // PossibleIncorrectRequiredNavigationWithQueryFilterInteraction warning is a
                // false positive here. Suppress it to keep startup logs clean.
                options.ConfigureWarnings(w =>
                    w.Ignore(
                        Microsoft
                            .EntityFrameworkCore
                            .Diagnostics
                            .CoreEventId
                            .PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning
                    )
                );
            }
        );

        services.AddScoped<IApplicationDbContext>(provider =>
            provider.GetRequiredService<AppDbContext>()
        );

        // Run-once guard (platform-conventions §3.8) — selected by DATABASE PROVIDER, not deployment mode: any
        // Postgres-backed profile (self_host_full AND saas) can legitimately run two overlapping instances against
        // the same database (zero-downtime deploy topology), so both get the cross-process pg advisory-lock guard.
        // Only SQLite (self_host_lite) — where a second process against one file DB is not a supported topology —
        // keeps the in-process no-op. Rate-limiter counter store (§3.7) — in-memory per-instance on lite, Redis
        // cluster-wide on full/SaaS.
        if (dbProvider == DbProviderKind.Postgres)
        {
            services.AddSingleton<IRunOnceGuard, PostgresRunOnceGuard>();
            // Same axis for the EventSub inbox (twitch-eventsub §10.1): two overlapping instances each hold
            // a conduit shard, so their notifications meet in the shared database and only the lease holder
            // processes them. SQLite has one instance, which processes what it receives directly.
            services.AddSingleton<IEventSubInbox, DatabaseEventSubInbox>();
        }
        else
            services.AddSingleton<IRunOnceGuard, NoOpRunOnceGuard>();

        // EventBus (singleton -- resolves scoped handlers internally via IServiceProvider).
        // IEventBus is the JournalingEventBusDecorator over the concrete EventBus: every publish is captured to
        // the event store journal and post-commit hooks fire before delegation to live handlers (event-store §7).
        services.AddSingleton<EventLogger>();
        services.AddSingleton<IChannelOnboardingGate, ChannelOnboardingGate>();
        // Registered before the services that start such work, so a stop drains it after they stopped.
        services.AddSingleton<DetachedWork>();
        services.AddHostedService(sp => sp.GetRequiredService<DetachedWork>());
        services.AddSingleton<EventBus>();
        services.AddSingleton<IEventBus>(sp => new EventStore.JournalingEventBusDecorator(
            sp.GetRequiredService<EventBus>(),
            sp.GetRequiredService<DetachedWork>(),
            sp,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<EventStore.JournalingEventBusDecorator>>()
        ));

        // ── Auto-discovery (D5, backend-structure §4) ────────────────────────
        // One hand-rolled reflection scan binds every pluggable marker by convention.
        // Drop a file → it is live next boot; no marker is added to a DI list by hand.
        Assembly infrastructure = typeof(DependencyInjection).Assembly;

        // Domain event handlers (scoped — per-event work, resolved by EventBus per scope).
        services.AddOpenGenericHandlers(
            infrastructure,
            typeof(IEventHandler<>),
            ServiceLifetime.Scoped
        );

        // The bot's daily new-recipient whisper count must outlive each scoped handler run.
        services.AddSingleton<WhisperRecipientCap>();

        // Pipeline actions + conditions (transient — stateless strategies, multi-binding).
        // CapturingCommandAction is a decorator built by hand per pipeline test-run, never resolved from DI —
        // exclude it from the multi-binding so DI validation (it needs a per-run CaptureSink) never sees it.
        services.AddImplementationsOf<ICommandAction>(
            infrastructure,
            ServiceLifetime.Transient,
            typeof(CapturingCommandAction)
        );
        services.AddImplementationsOf<ICommandCondition>(infrastructure, ServiceLifetime.Transient);

        // What a ban (or an opted-in timeout) takes off the stream: one purge per content place, found by scan.
        services.AddImplementationsOf<IViewerContentPurge>(infrastructure, ServiceLifetime.Scoped);
        services.AddScoped<ViewerContentPurgeSettings>();

        // What taking back all access ends besides the stored connections: one part per kind of link or key.
        services.AddImplementationsOf<IChannelAccessPart>(infrastructure, ServiceLifetime.Scoped);

        // Pipeline resource-picker option providers (scoped — multi-binding consumed by the registry below,
        // S-RICH-PICKERS). One implementation per PipelineActionFieldKind resource-picker kind; the registry
        // keys them by Kind at construction, never a hand-written switch.
        services.AddImplementationsOf<Application.Contracts.Pipeline.IPipelineOptionProvider>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        services.AddScoped<
            Application.Contracts.Pipeline.IPipelineOptionRegistry,
            PipelineOptionRegistry
        >();

        // Music providers (scoped — multi-binding consumed as IEnumerable<IMusicProvider>).
        services.AddImplementationsOf<IMusicProvider>(infrastructure, ServiceLifetime.Scoped);

        // Platform-template kinds (scoped — consumed as IEnumerable<IPlatformTemplateInstaller>).
        services.AddImplementationsOf<Application.Contracts.PlatformContent.IPlatformTemplateInstaller>(
            infrastructure,
            ServiceLifetime.Scoped
        );

        // Remembers each channel's last active Spotify device across the (scoped, per-request) provider
        // instances that observe it — must outlive a single request to be useful.
        services.AddSingleton<ILastActiveSpotifyDeviceTracker, LastActiveSpotifyDeviceTracker>();
        services.AddSingleton<ISpotifyRateLimitCooldowns, SpotifyRateLimitCooldowns>();

        // Federation inbound handlers (scoped — multi-binding consumed as IEnumerable<IFederationInboundHandler>).
        // The registered Types ARE the closed inbound accept-set (federation-oidc.md §3.7): moderation ships the
        // ban handler, economy the reserved trust/savings handlers. Drop a handler class → its type is accepted.
        services.AddImplementationsOf<Application.Contracts.Federation.IFederationInboundHandler>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        // The inbound translator (routes envelope → handler per resolved target) and the inbound gateway (the
        // fail-closed verify → trust → replay → journal → apply sequence). Explicit: neither matches the
        // I<X>Service convention scan. Transport (outbound bus, subscribe) stays a separate, deployment-variant
        // registration once the mTLS/Redis/WebSocket adapters land.
        services.AddScoped<
            Application.Contracts.Federation.IFederationInboundTranslator,
            Federation.FederationInboundTranslator
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationInboundGateway,
            Federation.FederationInboundGateway
        >();
        // Per-message envelope signer (rsa-sha256) + its config-backed signing key. Explicit: the …Signer /
        // …Provider names do not match the I<X>Service scan. Scoped signer (it verifies against the scoped
        // DbContext); singleton key provider (a stateless IConfiguration reader).
        services.AddScoped<
            Application.Contracts.Federation.IFederationEventSigner,
            Federation.FederationEventSigner
        >();
        services.AddSingleton<
            Application.Contracts.Federation.IFederationSigningKeyProvider,
            Federation.FederationSigningKeyProvider
        >();
        // WP-XTR-12 signed road: the inbound receiver in front of the gateway, the outbound sender, and the
        // handshake through the hosted origin (the origin service itself is bound by the I<X>Service scan).
        services.AddSingleton<
            Application.Contracts.Federation.IFederationDescriptorSigner,
            Federation.FederationDescriptorSigner
        >();
        services.AddSingleton<
            Application.Contracts.Federation.IFederationDescriptorPublisher,
            Federation.FederationDescriptorPublisher
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationInboundReceiver,
            Federation.FederationInboundReceiver
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationOutboundSender,
            Federation.FederationOutboundSender
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationHandshakeClient,
            Federation.FederationHandshakeClient
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationPeerIntake,
            Federation.FederationPeerIntake
        >();
        services.AddScoped<
            Application.Contracts.Federation.IFederationPeerImporter,
            Federation.FederationPeerImporter
        >();
        services.AddHttpClient(
            Federation.FederationWire.HttpClientName,
            client => client.Timeout = TimeSpan.FromSeconds(15)
        );
        // Another server gives this address, so it dials through the egress guard: public addresses only, no
        // redirects, https only, and a small answer.
        services
            .AddHttpClient(
                Federation.FederationWire.PeerHttpClientName,
                client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.MaxResponseContentBufferSize = Federation
                        .FederationWire
                        .MaxPeerAnswerBytes;
                }
            )
            .ConfigurePrimaryHttpMessageHandler(Sandbox.EgressHttpClient.CreateHandler)
            .AddHttpMessageHandler(() => new Sandbox.EgressSchemeHandler());

        // §3.10 manage surface (music-sr.md) — capability-gating front over the registered providers;
        // scoped because it delegates to the scoped IMusicProvider instances. Explicit registration:
        // the interface does not match the I<X>Service convention scan.
        services.AddScoped<IMusicProviderManageApi, MusicProviderManageApi>();

        // Runtime-observed integration capabilities (e.g. spotify.premium from a player-403) —
        // singleton observation cache feeding IntegrationStatusDto.Capabilities. Explicit: the
        // interface does not match the I<X>Service convention scan.
        services.AddSingleton<
            Application.Integrations.Services.IIntegrationCapabilityStore,
            Integrations.InMemoryIntegrationCapabilityStore
        >();

        // Third-party emote providers (singleton — stateless HTTP-fetch adapters, multi-bound + registry-indexed).
        services.AddImplementationsOf<Application.Chat.Services.IThirdPartyEmoteProvider>(
            infrastructure,
            ServiceLifetime.Singleton
        );
        // 7TV paint theming: the global catalogue (singleton — holds its own in-memory cache of the whole
        // paint set) and the per-chatter resolver on top of it. Not "*Service" name-convention, so explicit.
        services.AddSingleton<
            Application.Chat.Services.ISevenTvPaintCatalogue,
            Chat.Providers.SevenTvPaintCatalogue
        >();
        services.AddSingleton<
            Application.Chat.Services.ISevenTvUserPaintResolver,
            Chat.Providers.SevenTvUserPaintResolver
        >();
        services.AddSingleton<
            Application.Chat.Services.IThirdPartyEmoteProviderRegistry,
            ThirdPartyEmoteProviderRegistry
        >();
        // Warms the third-party emote cache the decoration pipeline reads; driven by ChatDecorationRefreshService
        // (auto-discovered as a hosted worker). Stateless → singleton.
        services.AddSingleton<Chat.Jobs.ChatEmoteCacheWarmer>();
        // Warms the Helix badge + cheermote caches; scoped (they use the scoped Helix client — resolved per worker scope).
        services.AddScoped<Chat.Jobs.ChatBadgeCacheWarmer>();
        services.AddScoped<Chat.Jobs.ChatCheermoteCacheWarmer>();
        services.AddScoped<Chat.Jobs.ChatTwitchEmoteCacheWarmer>();

        // Chat-decoration pipeline: the ordered adapters (multi-binding, discovered) + the thin orchestrator that runs
        // them per message. Scoped to match the per-message orchestrator and the scoped services some adapters use
        // (the link-preview adapter resolves the scoped ILinkPreviewService); the adapters are stateless.
        services.AddImplementationsOf<Application.Chat.Services.IChatDecorationAdapter>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        // One short in-process hold for the sets every chat line reads; shared by all the decoration readers.
        services.AddMemoryCache();
        services.AddSingleton<ChatSharedSetCache>();
        services.AddSingleton<ChatParticipantsCache>();
        // Badge + cheermote resolvers (cache-only; not name-convention "*Service", so registered explicitly). Singleton.
        services.AddSingleton<Application.Chat.Services.IChatBadgeResolver, ChatBadgeResolver>();
        services.AddScoped<Application.Chat.Services.IChatIdentityService, ChatIdentityService>();
        services.AddSingleton<
            Application.Chat.Services.ICheermoteResolver,
            ChatCheermoteResolver
        >();
        // Per-channel chat-colour memory backing the mention-colour step (cache-only). Stateless → singleton.
        services.AddSingleton<Application.Chat.Services.IChatColorMemory, ChatColorMemory>();
        // Holds the names per channel in the process, so it must be one instance.
        services.AddSingleton<Application.Chat.Services.IChatterNameMemory, ChatterNameMemory>();
        services.AddSingleton<
            Application.Chat.Services.IChatColorAssignmentService,
            ChatColorAssignmentService
        >();
        // The channel's relay accounts, cached per channel for the chat hot path → singleton.
        services.AddSingleton<
            Application.Chat.Services.IChatRelayAccountService,
            ChatRelayAccountService
        >();
        // Typed @target to login (a display name such as a Korean one is not a login); reads the user table.
        services.AddScoped<
            Application.Chat.Services.IMentionTargetResolver,
            MentionTargetResolver
        >();
        // Per-channel pre-mute volume memory so unmute restores the real prior level (cache-only). Stateless → singleton.
        services.AddSingleton<Application.Music.Services.IMuteVolumeMemory, MuteVolumeMemory>();
        // Per-channel memory of an in-flight play_track_once interruption, so PlayOnceResumeHandler can put
        // the prior playback context back once the interrupting track is over (cache-only). Singleton — must
        // outlive the scoped pipeline-action execution that wrote it.
        services.AddSingleton<
            Application.Music.Services.IPlayOnceResumeTracker,
            PlayOnceResumeTracker
        >();
        // The song-request queue must outlive the scoped MusicService instance that mutates it — one instance
        // per HTTP request / chat dispatch would otherwise reset the queue on every call. Singleton, keyed
        // per-tenant internally (Music.ISongRequestQueueStore); every FairQueue<T> mutation is lock-protected.
        services.AddSingleton<ISongRequestQueueStore, SongRequestQueueStore>();
        // Singleton: it remembers since when each waiting song's requester is away, across chatter polls.
        services.AddSingleton<AbsentRequesterSweep>();
        // Every line a music step or notice sends goes through here, so it is tagged as a fun reply.
        services.AddScoped<MusicChat>();
        // A notice nobody asked for goes to the chat the song request came from.
        services.AddScoped<SongRequestChat>();
        // The engine factory is a singleton: each engine command opens its own scope for the scoped providers
        // and the YouTube dispatcher (EngineLease), so no DbContext outlives a command.
        services.AddSingleton<IPlaybackEngineFactory, PlaybackEngineFactory>();
        services.AddSingleton<IHeldSpotifyStore, HeldSpotifyStore>();
        services.AddSingleton<IOwnerVolumeStore, OwnerVolumeStore>();
        services.AddSingleton<IYouTubeOffSwitch, YouTubeOffSwitch>();
        services.AddSingleton<PlaybackDirectorRegistry>();
        services.AddSingleton<IPlaybackInputSink>(sp =>
            sp.GetRequiredService<PlaybackDirectorRegistry>()
        );
        services.AddSingleton<IPlaybackStateReader>(sp =>
            sp.GetRequiredService<PlaybackDirectorRegistry>()
        );
        services.AddSingleton<IPlaybackReportSink>(sp =>
            sp.GetRequiredService<PlaybackDirectorRegistry>()
        );
        services.AddSingleton<IEngineFeed>(sp => sp.GetRequiredService<PlaybackDirectorRegistry>());
        services.AddSingleton<IPlaybackRequesterEraser>(sp =>
            sp.GetRequiredService<PlaybackDirectorRegistry>()
        );
        // Bot audio (TTS) ducks the music while it speaks; the director applies the level.
        services.AddSingleton<IMusicDuckScheduler, MusicDuckScheduler>();
        services.AddSingleton<
            Application.Sound.Services.IOverlayAudioLane,
            Sound.OverlayAudioLane
        >();
        // Song requests a limit refused, kept 15 minutes so a moderator's !permit can admit them.
        services.AddSingleton<RefusedSongRequestStore>();
        // Songs a moderator just removed or banned, kept 2 minutes so Undo can put them back.
        services.AddSingleton<RemovedSongRequestStore>();
        // What an erasure stops in the running bot before it changes the database.
        services.AddScoped<Identity.IPersonLiveWork, PersonLiveSongs>();
        // The running volume ease of each channel, shared by every request-scoped MusicService.
        services.AddSingleton<VolumeEaseHolder>();

        // Same reasoning as the queue store above: must outlive the scoped MusicService that reads/writes
        // it. Kept warm by every real GetNowPlayingAsync read (poller-cadence for an actively streaming
        // channel) so Pause/Play/the play-pause toggle can publish their state-changed event immediately
        // off a known-fresh snapshot instead of a second live provider round trip in the critical path.
        services.AddSingleton<INowPlayingCache, NowPlayingCache>();
        // The overlay YouTube player's own reports, the video pushed to it and the one waiting behind it:
        // singleton, because the scoped provider and the scoped report service must see the same state.
        services.AddSingleton<IYouTubePlayerStateStore, YouTubePlayerStateStore>();
        services.AddSingleton<
            MediaShare.Playback.IMediaPlayerStateStore,
            MediaShare.Playback.MediaPlayerStateStore
        >();
        // Also by its own type: the end of a lockdown starts the waiting item through it.
        services.AddScoped<MediaShare.Playback.MediaShareAutoStartHandler>();
        // The Data API quota belongs to the one app key, so its cooldown outlives the scoped provider.
        services.AddSingleton<IYouTubeQuotaCooldown, YouTubeQuotaCooldown>();
        // The deployment's daily quota counter: moderation spends its share, polling keeps the rest.
        services.AddSingleton<IYouTubeQuotaBudget, YouTubeQuotaBudget>();
        services.AddSingleton<Application.Music.Services.IMusicWriteQueue, MusicWriteQueue>();
        services.AddSingleton<IYouTubeVideoCache, YouTubeVideoCache>();
        services.AddScoped<IYouTubePlayerDispatcher, YouTubePlayerDispatcher>();
        services.AddScoped<
            Application.Music.Services.IYouTubePlayerReportService,
            YouTubePlayerReportService
        >();
        // S001b — durable mirror of the fair queue (write-through on every mutation) + the once-at-startup
        // restore that replays it back into the (freshly empty) singleton store above before any live
        // traffic can reach it.
        services.AddScoped<ISongRequestQueuePersistence, SongRequestQueuePersistence>();
        services.AddMainChannelMusic();
        // A manual or raid shoutout inside Twitch's global cooldown waits here (in memory, per stream
        // session) and the worker releases it once the cooldown has passed.
        services.AddSingleton<IShoutoutQueue, Stream.ShoutoutQueue>();
        services.AddScoped<IShoutoutSender, Stream.ShoutoutSender>();
        // A known streamer's first chat of a stream waits here for the old bot's auto-shoutout gates.
        services.AddSingleton<IAutoShoutoutScheduler, Stream.AutoShoutout.AutoShoutoutScheduler>();
        services.AddSingleton<
            IYouTubeAutoShoutoutScheduler,
            Stream.AutoShoutout.YouTubeAutoShoutoutScheduler
        >();
        services.AddScoped<IYouTubeShoutoutSender, Stream.YouTubeShoutoutSender>();
        services.AddScoped<
            Application.Raids.IRaidHistoryReader,
            Stream.RaidSuggestions.RaidHistoryReader
        >();
        services.AddScoped<
            Application.Raids.IRaidScoringRulesStore,
            Stream.RaidSuggestions.RaidScoringRulesStore
        >();
        services.AddScoped<
            Application.Obs.Services.IObsSceneSoundDelayStore,
            Obs.ObsSceneSoundDelayStore
        >();
        services.AddScoped<Stream.RaidSuggestions.RaidSuggestionService>();
        services.AddScoped<Application.Raids.ILiveChannelSearch, Stream.LiveChannelSearch>();
        // A stream stop asked for during a raid countdown waits here, in memory, for Twitch's commit.
        services.AddSingleton<
            Application.Raids.IOutgoingRaidStreamGate,
            Stream.OutgoingRaidStreamGate
        >();
        // Who to shout out this stream: chatters who stream often. Twitch lookups and "Not now" dismissals
        // live in the singleton state so they outlive one request.
        services.AddSingleton<Stream.ShoutoutSuggestions.ShoutoutSuggestionState>();
        services.AddScoped<
            IShoutoutSuggestionService,
            Stream.ShoutoutSuggestions.ShoutoutSuggestionService
        >();
        // An ad break waits here for its duration to pass; the worker then tells chat the break ended.
        services.AddSingleton<IAdBreakEndScheduler, Stream.AdBreak.AdBreakEndScheduler>();
        // A live channel's ad schedule is read once a minute; chat and the overlays hear the warnings before an ad.
        services.AddSingleton<IAdScheduleWarner, Stream.AdBreak.AdScheduleWarner>();
        // The ad scheduler follows the channel's policy for live channels. The chat rate and the big moments it reads
        // live in the singleton signal, fed by an auto-discovered event handler; it acts only for a channel that chose a mode.
        services.AddSingleton<
            Application.AdScheduler.IChannelActivitySignal,
            Stream.AdBreak.ChannelActivitySignal
        >();
        services.AddSingleton<IAdSchedulerService, Stream.AdBreak.AdSchedulerService>();
        services.AddScoped<
            Application.AdScheduler.IAdSchedulerPolicyService,
            Stream.AdBreak.AdSchedulerPolicyService
        >();
        // A live channel's new clips are found by reading its clips once a minute (Twitch has no clip-created event).
        services.AddSingleton<Stream.Clips.IClipDetector, Stream.Clips.ClipDetector>();
        // Scoped: it resolves the channel's feature toggles through the scoped IFeatureService (cache-backed, so the
        // hot path stays cheap). Consumes the singleton adapters + cache fine.
        services.AddScoped<Application.Chat.Services.IChatMessageDecorator, ChatMessageDecorator>();
        // Scoped: reads the channel's link-filter allowlist through the scoped db context, for chat-HTML links.
        services.AddScoped<Application.Chat.Services.IChatLinkAllowlist, ChatLinkAllowlist>();
        // Operator chat sender (scoped — resolves the operator identity via ITwitchIdentityResolver; chat-client.md §3.3).
        services.AddScoped<Application.Chat.Services.IOperatorChatSender, OperatorChatSender>();
        // Who may send as the bot from the dashboard: the broadcaster, with the channel's own custom bot only.
        services.AddScoped<Application.Chat.Services.IChatSenderPolicy, ChatSenderPolicy>();
        services.AddScoped<ChannelChatReader>();
        services.AddScoped<Identity.KickBotSetup>();
        // Operator message deleter (scoped — deletes AS the operator so Twitch attributes it to them; chat-client.md §3.5).
        // Not an I<X>Service, so it is registered explicitly rather than by AddServicesByConvention.
        services.AddScoped<IOperatorMessageDeleter, OperatorMessageDeleter>();
        // Dashboard moderation on a non-Twitch channel (YouTube, Kick): routes through the channel's own
        // chat platform and its moderator roster. Not an I<X>Service, so it is registered explicitly.
        services.AddScoped<IChannelPlatformModerator, ChannelPlatformModerator>();
        services.AddScoped<ModerationRefusalNote>();
        // Who authorizes the system's EventSub topics on a channel with no broadcaster token: the highest-ranked
        // connected team member. Not an I<X>Service, so it is registered explicitly.
        services.AddScoped<IEventSubActingModeratorSelector, EventSubActingModeratorSelector>();
        // "Every channel I moderate" for the network ban fan-out and the mass-ban consent sweep (chat-client.md §3.5).
        services.AddScoped<IOperatorModeratedChannelResolver, OperatorModeratedChannelResolver>();
        // Composer emote catalogue (scoped — reads the warm decoration cache + fetches Twitch emotes; chat-client.md §3.2).
        services.AddScoped<ChatEmoteOwnerDirectory>();
        services.AddScoped<ChatPersonalEmotes>();
        services.AddSingleton<ChatPersonalEmoteRefresher>();
        services.AddScoped<Application.Chat.Services.IChatEmoteCatalogue, ChatEmoteCatalogue>();
        services.AddScoped<Application.Chat.Services.IChatHintService, ChatHintService>();
        // The out-of-process CLI runner behind the widget build service (esbuild). Not an I<X>Service, so it is
        // registered explicitly; IWidgetBuildService -> EsbuildWidgetBuildService is convention-bound.
        services.AddScoped<Widgets.Bundling.IProcessRunner, Widgets.Bundling.ProcessRunner>();
        // The narrow type-stripping seam the settings reader needs (a code script and a widget read their
        // NomNomz.defineSettings call through it). It is the same scoped esbuild service, not a second instance.
        services.AddScoped<Application.Widgets.Services.ITypeScriptStripper>(sp =>
            sp.GetRequiredService<Application.Widgets.Services.IWidgetBuildService>()
        );
        // The script build boundary: TypeScript + relative imports -> one plain-JavaScript program for Jint. Shares the
        // esbuild binary and process runner with the widget build. Not an I<X>Service, so register explicitly.
        services.AddScoped<IScriptBundler, CustomCode.EsbuildScriptBundler>();
        // The curated multi-file dependency allowlist (dev-platform.md §4.2) — deny-by-default, no npm. A singleton:
        // it is a stateless, immutable policy. Not an I<X>Service, so register explicitly.
        services.AddSingleton<
            Application.Widgets.Services.IWidgetDependencyAllowlist,
            Widgets.Bundling.WidgetDependencyAllowlist
        >();
        // The Vue SFC compiler (Jint + the vendored @vue/compiler-sfc bundle). A SINGLETON: parsing the ~778 kb
        // bundle is expensive, so it keeps a pool of pre-warmed engines. Not an I<X>Service, so register explicitly.
        services.AddSingleton<
            Application.Widgets.Services.IVueSfcCompiler,
            Widgets.Bundling.JintVueSfcCompiler
        >();
        // The typed settings-schema catalogue for the first-party widgets (one schema per widget type) — immutable
        // reference data, so a SINGLETON. Not an I<X>Service, so register explicitly.
        services.AddSingleton<
            Application.Widgets.Services.IWidgetSettingsSchemaProvider,
            Content.Widgets.WidgetSettingsSchemaProvider
        >();
        // Seed providers rebuild a widget's state from its true source when an overlay joins (one per gallery widget).
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.GoalSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.EventTickerSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.SubTrainSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.TopCheerersSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.LabelsSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.LuckyFeatherSeedProvider
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            Widgets.RecentFollowersSeedProvider
        >();
        // One seed provider class serves both live-game overlays; each registration is keyed by its widget natural key.
        foreach (string gameWidgetKey in new[] { "raffle", "drop_game" })
            services.AddScoped<Application.Widgets.Services.IWidgetSeedProvider>(
                sp => new Games.LiveGameSeedProvider(
                    gameWidgetKey,
                    sp.GetRequiredService<Games.LiveGameFrameStore>(),
                    sp.GetRequiredService<TimeProvider>()
                )
            );
        // The real overlay-attachment tracker lives in NomNomzBot.Api next to the SignalR hub that owns its
        // writes, so it cannot be registered here — TryAdd only fills the gap for an Infrastructure-only DI
        // container (this project's own composition tests); the API host's own registration (after
        // AddInfrastructure) always wins in the running application.
        services.TryAddSingleton<
            Application.Widgets.Services.IOverlayPresenceRegistry,
            Widgets.NoOpOverlayPresenceRegistry
        >();
        // Every outbound HttpClient the factory builds (provider fetches, OAuth, Twitch, TTS, webhooks…) sends
        // the product User-Agent by default, stamped with the running build version. A client may still override.
        services.ConfigureHttpClientDefaults(builder =>
            builder.ConfigureHttpClient(client =>
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd(Platform.Http.AppUserAgent.Value);
                // A bounded ceiling by default, not by each registration remembering one. HttpClient's own
                // default is 100s, which behaves less like a timeout than a hang — and a resilience
                // pipeline's per-attempt timeout does NOT cover the wait for a rate-limiter permit, so a
                // queued request rides this ceiling. The one client that omitted it ("spotify") blocked the
                // full 100s behind the music poller's backlog and surfaced as unhandled 500s. A client that
                // genuinely needs longer overrides this at registration, which runs after the defaults.
                client.Timeout = TimeSpan.FromSeconds(30);
            })
        );

        services
            .AddHttpClient(
                ChatEmoteHttpClient.Name,
                // Generous overall ceiling; the resilience pipeline owns the per-attempt 10s timeout + retries.
                client => client.Timeout = TimeSpan.FromSeconds(30)
            )
            .AddChatEmoteResilienceHandler();

        // Overlay image optimizer: a fetched URL is caller-chosen, so redirects are off here and followed by hand
        // (each hop re-checked against the host allow-list). No resilience handler: a retry would re-download.
        services
            .AddHttpClient(
                Overlays.Images.OverlayImageSourceFetcher.ClientName,
                client => client.Timeout = TimeSpan.FromSeconds(15)
            )
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { AllowAutoRedirect = false }
            );
        services.AddSingleton(_ => new Overlays.Images.OverlayImageDiskCache(
            SelfHostDataPaths.OverlayImageCacheDirectory
        ));
        services.AddSingleton<
            Application.Overlays.Services.IOverlayImageOptimizer,
            Overlays.Images.OverlayImageOptimizer
        >();

        // The alejo.io pronoun reference client — fetched once at boot by PronounSeeder to keep the seeded
        // pronoun set current (the resilience pipeline owns the per-attempt 10s timeout + retries).
        services.AddSingleton<
            Application.Identity.Services.IAlejoPronounClient,
            Identity.Providers.AlejoPronounClient
        >();
        services
            .AddHttpClient(
                Identity.AlejoHttpClient.Name,
                client => client.Timeout = TimeSpan.FromSeconds(30)
            )
            .AddAlejoResilienceHandler();

        // Pronoun provider + self-service.
        services.AddSingleton<
            Application.Identity.Services.IPronounProvider,
            Identity.Providers.AlejoPronounProvider
        >();
        services.AddScoped<
            Application.Identity.Services.IPronounResolutionService,
            Identity.Services.PronounResolutionService
        >();
        services.AddScoped<
            Application.Identity.Services.IPronounSelfService,
            Identity.Services.PronounSelfService
        >();

        // Sound clip library (spec §3, §4, §5).
        services.AddScoped<Application.Sound.Services.ISoundClipService, Sound.SoundClipService>();
        services.AddScoped<
            Application.Sound.Services.IChannelAudioMixService,
            Sound.ChannelAudioMixService
        >();
        services.AddScoped<
            Application.Widgets.Services.IOverlayThemeColorService,
            Widgets.OverlayThemeColorService
        >();
        services.AddScoped<
            Application.Widgets.Services.IOverlayLookService,
            Widgets.OverlayLookService
        >();
        // No-op fallback; the API host replaces this with the SignalR-backed OverlaySettingsNotifierAdapter.
        services.AddScoped<
            Application.Widgets.Services.IOverlaySettingsNotifier,
            Widgets.NullOverlaySettingsNotifier
        >();
        services.AddScoped<Application.Sound.Services.ISoundClipStore, Sound.DiskSoundClipStore>();
        // The one-time re-measure of stored MP3 clips; its hosted gate rides the AddHostedWorkers scan.
        services.AddScoped<Sound.SoundClipDurationRepair>();
        // The one-time payment of points from history; EarningHistoryBackfillService runs it per channel.
        services.AddScoped<Economy.EarningHistoryPayer>();

        // The purge of deleted channels past their restore window: rows and files.
        services.AddSingleton<Identity.ChannelFiles>();
        services.AddScoped<Identity.ChannelPurgeService>();

        // Channel media asset library (images/audio for overlay widgets — sound-clip twin).
        services.AddScoped<
            Application.Assets.Services.IChannelAssetService,
            Assets.ChannelAssetService
        >();
        services.AddScoped<
            Application.Assets.Services.IChannelAssetStore,
            Assets.DiskChannelAssetStore
        >();
        // No-op fallback; the API host replaces this with the SignalR-backed SoundClipOverlayNotifierAdapter.
        services.AddScoped<
            Application.Sound.Services.ISoundClipOverlayNotifier,
            Sound.NullSoundClipOverlayNotifier
        >();
        // No-op fallback; the API host replaces this with the SignalR-backed WidgetEventNotifierAdapter
        // (drives the widget_event pipeline action's overlay push — widgets-overlays.md §6).
        services.AddScoped<
            Application.Widgets.Services.IWidgetEventNotifier,
            Widgets.NullWidgetEventNotifier
        >();
        // No-op fallback; the API host replaces it with the SignalR-backed RealTimeNotifierAdapter.
        services.AddScoped<
            Application.Abstractions.Eventing.IRealTimeNotifier,
            Widgets.NullRealTimeNotifier
        >();
        // No-op fallback; the API host replaces this with the SignalR-backed OverlayRetractionNotifierAdapter
        // (drives OverlayModerationRetractionHandler's overlay push — widgets-overlays.md §2a).
        services.AddScoped<
            Application.Widgets.Services.IOverlayRetractionNotifier,
            Widgets.NullOverlayRetractionNotifier
        >();
        // No-op fallback; the API host replaces this with the SignalR-backed EventResponseOverlayNotifierAdapter
        // (drives an EventResponse's `overlay` ResponseType — commands-pipelines.md §3.2.1).
        services.AddScoped<IEventResponseOverlayNotifier, NullEventResponseOverlayNotifier>();
        // No-op fallback; the API host replaces this with the SignalR-backed RenderedAlertReplayer (re-sends
        // an activity event's captured overlay alerts on a dashboard replay).
        services.AddScoped<
            Application.Widgets.Services.IRenderedAlertReplayer,
            Widgets.NullRenderedAlertReplayer
        >();
        // No-op fallback for the generic overlay event feed; the API host replaces it with the hub-backed adapter.
        // The OverlayEventFeedHook that drives it is auto-registered by the IJournalPostCommitHook scan below.
        services.AddScoped<
            Application.Overlays.Services.IOverlayEventFeed,
            Overlays.NullOverlayEventFeed
        >();
        // play_sound + stop_sound auto-discovered via ICommandAction scan.

        // Custom data sources: management CRUD + the single ingest path + auto-discovered presets. The egress
        // fetcher is the one SSRF-gated GET seam shared by the poll ingress and the dashboard's test-fetch preview.
        services.AddScoped<
            Application.CustomEvents.Services.ICustomDataEgressFetcher,
            CustomEvents.CustomDataEgressFetcher
        >();
        services.AddScoped<
            Application.CustomEvents.Services.ICustomDataSourceService,
            CustomEvents.CustomDataSourceService
        >();
        services.AddScoped<
            Application.CustomEvents.Services.ICustomDataIngestService,
            CustomEvents.CustomDataIngestService
        >();
        services.AddScoped<
            Application.Widgets.Services.IWidgetSeedProvider,
            CustomEvents.CustomDataSeedProvider
        >();
        services.AddScoped<Application.Widgets.Services.IWidgetSeedProvider, SrQueueSeedProvider>();
        // Poll ingress: the SSRF-gated fetcher + its short-scan hosted loop (custom-events.md §6). The attempt
        // tracker is a SINGLETON so the scoped fetcher's per-tick lifetime cannot forget it just attempted a
        // source — that cross-tick memory gates retries by PollIntervalSeconds instead of every scan tick.
        services.AddSingleton<
            CustomEvents.ICustomDataPollAttemptTracker,
            CustomEvents.CustomDataPollAttemptTracker
        >();
        services.AddScoped<
            Application.CustomEvents.Services.ICustomDataPollService,
            CustomEvents.CustomDataPollService
        >();
        // Socket ingress: one long-lived wss client per enabled socket source (Pulsoid/HypeRate heart-rate),
        // IRunOnceGuard-guarded, reconnecting with backoff (custom-events.md D2).
        services.AddSingleton<
            CustomEvents.Sockets.ICustomDataSocketFrameSource,
            CustomEvents.Sockets.ClientWebSocketDataFrameSource
        >();
        services.AddSingleton<
            Application.CustomEvents.Services.ICustomDataSourcePreset,
            CustomEvents.Presets.PulsoidPreset
        >();
        services.AddSingleton<
            Application.CustomEvents.Services.ICustomDataSourcePreset,
            CustomEvents.Presets.HypeRatePreset
        >();

        // Webhook HMAC primitives (stateless; not name-convention "*Service", so registered explicitly).
        services.AddSingleton<
            Application.Contracts.Webhooks.IInboundSignatureVerifier,
            InboundSignatureVerifier
        >();
        services.AddSingleton<
            Application.Contracts.Webhooks.IOutboundWebhookSigner,
            OutboundWebhookSigner
        >();

        // Inbound webhook adapters (transient — stateless, multi-binding by WebhookAdapterKind).
        services.AddImplementationsOf<Application.Contracts.Webhooks.IInboundWebhookAdapter>(
            infrastructure,
            ServiceLifetime.Transient
        );

        // Supporter provider adapters (supporter-events.md D2 — transient, stateless, auto-discovered).
        services.AddImplementationsOf<Application.Supporters.Services.ISupporterSource>(
            infrastructure,
            ServiceLifetime.Transient
        );

        // Provider-side ingest provisioning (supporter-events.md D3): OAuth-capable providers whose webhook
        // the BOT registers itself (Patreon w:campaigns.webhook) — the provider mints the endpoint secret.
        services.AddImplementationsOf<Application.Supporters.Services.ISupporterProviderProvisioner>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        services.AddHttpClient(
            Supporters.PatreonWebhookProvisioner.HttpClientName,
            client => client.Timeout = TimeSpan.FromSeconds(15)
        );

        // Poll-mode supporter ingress (supporter-events.md D3): DonorDrive-style public feeds on a ~15 s
        // conditional-GET cadence. The streamer types the feed address, so it dials through the egress guard.
        // Redirects stay on: every hop opens its own checked connection.
        services
            .AddHttpClient(
                Supporters.SupporterPollHostedService.HttpClientName,
                client => client.Timeout = TimeSpan.FromSeconds(10)
            )
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                SocketsHttpHandler handler = Sandbox.EgressHttpClient.CreateHandler();
                handler.AllowAutoRedirect = true;
                return handler;
            });

        // Live-socket supporter ingress (supporter-events.md D3): one stream per enabled socket/ws
        // connection whose provider has a dialect profile; the composite routes each profile to its
        // transport (raw WebSocket or Socket.IO).
        services.AddSingleton<Supporters.Sockets.ClientWebSocketFrameSource>();
        services.AddSingleton<Supporters.Sockets.SocketIoFrameSource>();
        services.AddSingleton<
            Supporters.Sockets.ISocketFrameSource,
            Supporters.Sockets.CompositeFrameSource
        >();
        services.AddSingleton<
            Supporters.Sockets.ISupporterSocketProfile,
            Supporters.Sockets.PallySocketProfile
        >();
        services.AddSingleton<
            Supporters.Sockets.ISupporterSocketProfile,
            Supporters.Sockets.StreamlabsSocketProfile
        >();
        services.AddSingleton<
            Supporters.Sockets.ISupporterSocketProfile,
            Supporters.Sockets.StreamelementsSocketProfile
        >();
        services.AddSingleton<
            Supporters.Sockets.ISupporterSocketProfile,
            Supporters.Sockets.TipeeeSocketProfile
        >();
        services.AddSingleton<
            Supporters.Sockets.ISupporterSocketProfile,
            Supporters.Sockets.TreatstreamSocketProfile
        >();
        services.AddHttpClient(
            Supporters.Sockets.SocketIoFrameSource.HttpClientName,
            client => client.Timeout = TimeSpan.FromSeconds(10)
        );

        // ── Marketplace client (marketplace.md §6) ──────────────────────────
        // The hosted-catalog base URL (D7 — configurable, default = the NoMercy public marketplace) and the
        // two named clients: 10 s for catalog browsing, 60 s for the bundle transfers (download/publish).
        // IMarketplaceService + IMarketplacePublisherTokenService are bound by the I<X>Service scan;
        // the client is not a "*Service", so it is registered explicitly (scoped: it reads the vaulted
        // publisher token through the scoped vault seam).
        services.Configure<Marketplace.MarketplaceOptions>(
            configuration.GetSection(Marketplace.MarketplaceOptions.SectionName)
        );
        services.AddHttpClient(
            Marketplace.HttpMarketplaceClient.BrowseClientName,
            client => client.Timeout = TimeSpan.FromSeconds(10)
        );
        services.AddHttpClient(
            Marketplace.HttpMarketplaceClient.TransferClientName,
            client => client.Timeout = TimeSpan.FromSeconds(60)
        );
        services.AddScoped<
            Application.Marketplace.Services.IMarketplaceClient,
            Marketplace.HttpMarketplaceClient
        >();

        // The single SSRF-hardened egress client (sandbox + outbound webhooks): resolve-then-pin + https-only.
        services
            .AddHttpClient(Sandbox.EgressHttpClient.Name)
            .ConfigurePrimaryHttpMessageHandler(Sandbox.EgressHttpClient.CreateHandler)
            .AddHttpMessageHandler(() => new Sandbox.EgressSchemeHandler());

        // Webhook dispatchers (I*Dispatcher — not the name-convention "*Service", so registered explicitly).
        services.AddScoped<
            Application.Contracts.Webhooks.IInboundWebhookDispatcher,
            InboundWebhookDispatcher
        >();
        services.AddScoped<
            Application.Contracts.Webhooks.IOutboundWebhookDispatcher,
            OutboundWebhookDispatcher
        >();
        services.AddScoped<
            Application.Contracts.Billing.IStripeWebhookHandler,
            Billing.StripeWebhookHandler
        >();

        // Outbound webhook retry drain (scoped processor; the scanned WebhookDeliveryWorker ticks it).
        services.AddScoped<WebhookRetryProcessor>();

        // Analytics — the shared viewer-as-User resolver the per-viewer projections fold through.
        services.AddScoped<Analytics.ViewerResolver>();
        // The live-window resolver (watch-session gating; non-"*Service", so registered explicitly).
        services.AddScoped<
            Application.Contracts.Analytics.ILiveWindowResolver,
            Analytics.LiveWindowResolver
        >();

        // The sandbox script executor — Jint on self-host (Wasmtime SaaS adapter is a separate profile binding).
        services.AddScoped<IScriptExecutor, CustomCode.Jint.JintScriptExecutor>();
        // The script run orchestrator + capability broker (non-"*Service", so registered explicitly).
        services.AddScoped<IScriptRunner, CustomCode.ScriptRunner>();
        // The single construction site for the per-execution host bridge (shared by the live runner + test-run;
        // non-"*Service", so registered explicitly). IScriptTestRunService / IPipelineTestRunService follow the
        // I<X>Service convention and are bound by AddServicesByConvention above.
        services.AddScoped<IScriptHostBridgeFactory, CustomCode.ScriptHostBridgeFactory>();
        services.AddScoped<IScriptCapabilityBroker, CustomCode.ScriptCapabilityBroker>();
        // Finds the triggers that run a script, for the editor's typed getVar (non-"*Service", so registered here).
        services.AddScoped<ICodeScriptTriggerResolver, CustomCode.CodeScriptTriggerResolver>();
        services.AddScoped<IScriptExecutionMeter, CustomCode.ScriptExecutionMeter>();
        services.AddHttpClient<Application.Contracts.Billing.IStripeGateway, Billing.StripeGateway>(
            client => client.Timeout = Billing.StripeGateway.AnswerTimeout
        );
        // The plan of a channel with no subscription, and the sign-up trial, are settings (Billing).
        services.Configure<Billing.BillingOptions>(
            configuration.GetSection(Billing.BillingOptions.SectionName)
        );
        services.AddSingleton<Billing.UnsubscribedTierPolicy>();

        // Event store — projections, post-commit hooks, and upcasters are pluggable multi-bindings discovered
        // by convention (drop a file → it is live next boot), mirroring ICommandAction. Projections + hooks
        // touch the DbContext (scoped); upcasters are pure/stateless (singleton).
        services.AddImplementationsOf<Application.Contracts.EventStore.IProjection>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        services.AddImplementationsOf<Application.Contracts.EventStore.IJournalPostCommitHook>(
            infrastructure,
            ServiceLifetime.Scoped
        );

        // Action-required inbox producers (plan item A0): every subsystem that detects a condition the
        // streamer must fix contributes through one IActionRequiredSource, aggregated by the inbox service.
        services.AddImplementationsOf<Application.Notifications.Services.IActionRequiredSource>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        // No-op fallback; the API host replaces it with the hub-backed ActionRequiredChangeNotifier.
        services.AddSingleton<
            Application.Notifications.Services.IActionRequiredChangeNotifier,
            Notifications.NullActionRequiredChangeNotifier
        >();
        services.AddImplementationsOf<Application.Contracts.EventStore.IEventUpcaster>(
            infrastructure,
            ServiceLifetime.Singleton
        );

        // Content seeders (scoped — multi-binding consumed as IEnumerable<ISeeder> by the
        // SeedRunner, which orders them by ISeeder.Order and runs them in one transaction).
        services.AddImplementationsOf<ISeeder>(infrastructure, ServiceLifetime.Scoped);

        // Also resolvable by its own concrete type: DefaultCommandsSeedOnOnboardingHandler injects it
        // directly to seed just the newly-onboarded channel immediately, without waiting for the next
        // full-startup ISeeder pass.
        services.AddScoped<Content.Commands.DefaultCommandsSeeder>();

        // The raid seeder, the flow importer and the startup heal seeder share it to fill a pipeline's
        // compiled graph from its step rows.
        services.AddScoped<PipelineGraphCacheHealer>();
        services.AddScoped<WrapperPipelineMigrator>();

        // Same shape for event-response defaults (S048b): EventResponseDefaultsSeedOnOnboardingHandler
        // injects the concrete seeder directly for the same immediate-seed-on-onboarding reason.
        services.AddScoped<Content.Commands.EventResponseDefaultsSeeder>();
        services.AddScoped<Content.Commands.RaidResponseFlowSeeder>();
        services.AddScoped<Content.Commands.CheerResponseFlowSeeder>();
        services.AddScoped<Content.Commands.RaidFlowSeeder>();
        services.AddScoped<Content.Commands.RaidStartFlowSeeder>();
        services.AddScoped<Content.Commands.RaidCommitFlowSeeder>();

        // Service impls bound by their I<X>Service interface (scoped); the exclusions live in the method.
        services.AddInfrastructureServicesByConvention();
        services.AddScoped<IHeldTextService, HeldTextService>();
        services.AddSingleton<HeldChatLineLedger>();

        // Ambient outbound-sanction scope. Singleton because the AsyncLocal it wraps is process-wide state,
        // and a scoped instance would hand each DI scope its own empty view of a flow already in progress.
        services.AddSingleton<
            Application.Contracts.Security.IOutboundSanctionAccessor,
            OutboundSanctionAccessor
        >();

        // The song-request history rebuilds. Explicit because AddServicesByConvention only binds interfaces
        // whose name ENDS in "Service", and these two are named for what they do (a backfill, an importer)
        // rather than padded to fit the scan.
        services.AddScoped<
            Application.Music.Services.ISongRequestHistoryBackfill,
            Music.Replay.SongRequestHistoryBackfill
        >();
        services.AddScoped<
            Application.Music.Services.ILegacySongRequestImporter,
            Music.Replay.LegacySongRequestImporter
        >();

        // Repositories (scoped — concrete GenericRepository<T> subclasses, consumed by type).
        services.AddRepositoriesByConvention<GenericRepository<object>>(
            infrastructure,
            ServiceLifetime.Scoped
        );

        // Hosted workers (singleton — long-lived BackgroundService/IHostedService). Every worker rides this
        // scan, so never add AddHostedService<T> for one: that registers it twice and the host runs it twice.
        // A worker that needs a start order, a profile gate or a shared instance carries [RegisteredByHand]
        // and is wired by hand beside its reason.
        services.AddHostedWorkers(infrastructure);

        // Security — envelope encryption (gdpr-crypto spec). Field cipher = AES-256-GCM + AAD over a
        // per-subject DEK; the DEK is wrapped by the deployment KEK held in an OS-native secure store
        // (Windows DPAPI) or derived from Encryption:Key (deterministic CI/dev/headless fallback).
        services.Configure<EncryptionOptions>(
            configuration.GetSection(EncryptionOptions.SectionName)
        );

        // Crypto primitives (stateless, singleton — in-box System.Security.Cryptography).
        services.AddSingleton<IFieldCipher, AesGcmFieldCipher>();

        // KEK-custody adapter (local_aes — OS-native secure store / deterministic config-key fallback).
        // The kms_envelope (Azure Managed-HSM) branch is the SaaS profile variant and is wired there.
        services.AddSingleton<IKeyVault, OsSecureStoreKeyVault>();
        services.AddSharedDataProtection(SelfHostDataPaths.DataProtectionKeysDirectory);

        // DEK registry — persisted in the CryptoKey table (schema Q.1) so wrapped DEKs survive a restart and a
        // token sealed in one process decrypts in the next. Scoped because it owns the (scoped) DbContext.
        services.AddScoped<ISubjectKeyStore, CryptoKeySubjectKeyStore>();

        // DEK lifecycle + token-protection facade. Scoped (not singleton): they compose the scoped DEK store, so
        // a singleton here would captively pin one DbContext for the process lifetime. The crypto itself is
        // stateless; the only per-request state is the store's DbContext.
        services.AddScoped<ISubjectKeyService, SubjectKeyService>();
        services.AddScoped<ITokenProtector, TokenProtector>();

        // KEK-rotation re-wrap pass (reachable via AdminController's security/rotate-encryption-key action).
        // Scoped: composes the scoped DEK registry.
        services.AddScoped<IDekRotationService, DekRotationService>();

        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        // Session revocation (S098b) — immediate logout / impersonation-end invalidation of an in-flight
        // access token via its `sid` claim. Singleton: composes the already-singleton IMemoryCache for the
        // short-lived local check window; the durable side is the shared ICacheService (Redis/memory).
        services.AddSingleton<ISessionRevocationService, SessionRevocationService>();

        // OAuth token vault (identity-auth §3.4) — scoped (DbContext); not I<X>Service-named, so explicit.
        services.AddScoped<
            Application.Identity.Services.IIntegrationTokenVault,
            Identity.IntegrationTokenVault
        >();
        services.AddSingleton<
            Application.Identity.Services.IIntegrationTokenReadAudit,
            Identity.IntegrationTokenReadAudit
        >();

        // Chat extras from Twitch's web API (WP-CHT-06): one gateway on its own short-timeout client, so a
        // slow or broken web API never holds up anything else.
        services.AddSingleton<Twitch.WebApi.TwitchWebCallBudget>();
        services.AddScoped<
            Application.Contracts.Twitch.WebApi.ITwitchWebTokenStore,
            Twitch.WebApi.TwitchWebTokenStore
        >();
        services.AddScoped<
            Application.Contracts.Twitch.WebApi.ITwitchWebCapabilityHealth,
            Twitch.WebApi.TwitchWebCapabilityHealthStore
        >();
        services.AddHttpClient<
            Application.Contracts.Twitch.WebApi.ITwitchWebApiGateway,
            Twitch.WebApi.TwitchWebApiGateway
        >(client => client.Timeout = Twitch.WebApi.TwitchWebApiGateway.Timeout);
        // TwitchWebRecheckService is started by the hosted-worker assembly scan above.

        // System OAuth-app credential resolver (onboarding keystone) — the single DB-vaulted-first → config
        // path the wizard saves to and the live OAuth flows read from. Singleton: creates its own scope per
        // read (IServiceScopeFactory) so it never shares a DbContext with its caller.
        services.AddSingleton<
            ISystemCredentialsProvider,
            Platform.Configuration.SystemCredentialsProvider
        >();

        // The support contact a suspended channel shows; scoped because it reads the request's DbContext.
        services.AddScoped<
            Application.Platform.Services.ISupportContactService,
            Platform.Configuration.SupportContactService
        >();

        services.AddSingleton<IYouTubeApiKeyResolver, YouTubeApiKeyResolver>();

        // Per-channel BYOC credential resolution (S-BYOC-spotify-a) — layers a channel's own OAuth app
        // credentials over the system-level ones above, on the same DB-scoped-per-read pattern. Singleton
        // for the same reason: it creates its own scope per read so it never shares a DbContext with its
        // caller.
        services.AddSingleton<
            IChannelCredentialsResolver,
            Platform.Configuration.ChannelCredentialsResolver
        >();

        // Generic OAuth connect (integrations-oauth §3.2) — provider descriptors registry (singleton, stateless).
        services.AddSingleton<
            Application.Integrations.Services.IOAuthProviderRegistry,
            Integrations.OAuthProviderRegistry
        >();
        // The descriptor-driven connect flow's token-exchange / account-identity HTTP client.
        services.AddHttpClient("integration-oauth");

        // Music-provider token bridge (integrations-oauth → music): after a Spotify/YouTube connect, mirrors the
        // just-vaulted OAuth tokens into the legacy `Service` store the music providers still read from, so a
        // connected music integration is actually usable instead of looping on "reconnect". Scoped — writes
        // through the per-request DbContext. Not an I<X>Service, so it is registered explicitly here.
        services.AddScoped<IMusicProviderTokenMirror, MusicProviderTokenMirror>();

        // Login-provider descriptors (platform-identity §3.2) — data, not a fork. Singleton (static list); the
        // feature-flag lookup inside EnabledAsync is resolved through a fresh scope. Not an I<X>Service, so it
        // is excluded from the convention scan and registered explicitly here.
        services.AddSingleton<
            Application.Identity.Services.ILoginProviderRegistry,
            Identity.LoginProviderRegistry
        >();

        // The Google/YouTube device-flow login provider (platform-identity §3.2). One ILoginIdentityProvider
        // implementation per provider key; the generic auth/{provider}/device[/poll] routes dispatch to it.
        services.AddScoped<
            Application.Identity.Services.ILoginIdentityProvider,
            Identity.Login.GoogleYouTubeLoginProvider
        >();

        // The auth-code + PKCE login providers (platform-identity §10.3). One IAuthCodeLoginProvider
        // implementation per provider key; the generic auth/{provider}/authorize + /callback routes dispatch.
        services.AddScoped<
            Application.Identity.Services.IAuthCodeLoginProvider,
            Identity.Login.KickLoginProvider
        >();
        services.AddScoped<
            Application.Identity.Services.IAuthCodeLoginProvider,
            Identity.Login.GoogleYouTubeLoginProvider
        >();
        services.AddScoped<
            Application.Identity.Services.IAuthCodeLoginProvider,
            Identity.Login.TwitterLoginProvider
        >();

        // ISessionService, IScopeGrantService, IIntegrationOAuthService, IAuthService follow the
        // I<X>Service single-impl convention and are bound scoped by AddServicesByConvention above.

        // Caching — profile-selected (platform-conventions §3.10). Full/SaaS bind the Redis-backed distributed
        // cache + the cross-node rate-limiter store; lite binds the in-process memory cache + a per-instance
        // rate-limiter store. The IEventBus stays the in-process bus on every profile today (the cross-node
        // RedisEventBus is an additive adapter that lands with the SaaS conduit subsystem).
        string? redisConnectionString =
            configuration.GetConnectionString("Redis") ?? configuration["Redis:ConnectionString"];
        if (
            cacheProvider == CacheProviderKind.Redis
            && !string.IsNullOrWhiteSpace(redisConnectionString)
        )
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnectionString;
                options.InstanceName = "nomnomzbot:";
            });
            services.AddSingleton<ICacheService, DistributedCacheService>();

            // One shared multiplexer backs the distributed rate-limiter counter store. S038: AbortOnConnectFail
            // defaults to true, so a Redis blip at boot (or a reconnect attempt later) makes .Connect() THROW —
            // taking the whole process down with it. Force it false: the multiplexer is handed back even while
            // disconnected and keeps retrying in the background, so the bot degrades (falls through to whatever
            // the caller does when a Redis-backed read/write fails) instead of refusing to start or crashing.
            services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
            {
                StackExchange.Redis.ConfigurationOptions redisOptions =
                    StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
                redisOptions.AbortOnConnectFail = false;
                return StackExchange.Redis.ConnectionMultiplexer.Connect(redisOptions);
            });
            services.AddSingleton<IRateLimiterPartitionStore, RedisRateLimiterPartitionStore>();
            services.AddSingleton<RedisHealthCheck>();
        }
        else
        {
            services.AddMemoryCache();
            services.AddDistributedMemoryCache();
            services.AddSingleton<ICacheService, MemoryCacheService>();
            services.AddSingleton<IRateLimiterPartitionStore, InMemoryRateLimiterPartitionStore>();
        }

        // The single clock (platform-conventions §3.11): every service / handler /
        // BackgroundService that reads the current time injects TimeProvider and calls
        // GetUtcNow(). TimeProvider.System is the real clock; tests inject FakeTimeProvider.
        services.AddSingleton(TimeProvider.System);

        // Singleton services (stateful / crypto / engine primitives) — kept explicit:
        // these are NOT per-request scoped, so the convention scan excludes their interfaces.
        services.AddSingleton<ICooldownManager, CooldownManager>();
        services.AddSingleton<IVoiceListenerPresence, VoiceListenerPresence>();
        // Every ITemplateHelperProvider class (one per template namespace) plus the registry over them.
        services.AddTemplateHelpers(infrastructure);
        services.AddSingleton<ITemplateResolver, TemplateResolver>();
        // The viewer surface of the same engine: one instance, two contracts.
        services.AddSingleton<IViewerTemplateResolver>(provider =>
            (TemplateResolver)provider.GetRequiredService<ITemplateResolver>()
        );
        services.AddScoped<ITemplateSampleRenderer, TemplateSampleRenderer>();
        services.AddSingleton<IWebhookBodyTemplateRenderer, WebhookBodyTemplateRenderer>();
        services.AddSingleton<ITemplateHelperValidator, TemplateHelperValidator>();
        // Game outcome RNG (stateless CSPRNG; not an I<X>Service, so registered explicitly).
        services.AddSingleton<
            Application.Economy.Services.IGameRandomizer,
            Economy.CsprngGameRandomizer
        >();

        // PipelineEngine (scoped — IPipelineEngine is not an I<X>Service, registered explicitly)
        services.AddScoped<IPipelineEngine, PipelineEngine>();
        // Tiered/resource-aware per-channel pipeline concurrency cap (S-CONCURRENCY-DRAIN). Scoped: it reads
        // IBillingTierService (DbContext-backed) for SaaS. Explicit: …Provider does not match the I<X>Service
        // scan.
        services.Configure<ScalingOptions>(configuration.GetSection(ScalingOptions.SectionName));
        services.AddScoped<IPipelineConcurrencyLimitProvider, PipelineConcurrencyLimitProvider>();
        // Read-only H.4 PipelineExecution history (S008c) — also matches the I<X>Service convention and
        // would be picked up by AddServicesByConvention below; registered explicitly for clarity here
        // alongside its sibling IPipelineService/IPipelineEngine.
        services.AddScoped<IPipelineExecutionQueryService, PipelineExecutionQueryService>();
        // The ONE event-response execution path every trigger source dispatches through (alert handlers,
        // supporter triggers, stream online/offline, reward redemptions). Not an I<X>Service — explicit.
        services.AddScoped<IEventResponseExecutor, EventResponseExecutor>();
        // Alert handlers start their response here so the overlay alert does not wait for the pipeline.
        services.AddSingleton<DetachedEventResponseRunner>();
        services.AddScoped<IBindingUsageSource, EventResponseBindingUsageSource>();
        // The presentation half of every alert handler, keyed by event type, for the dashboard's activity
        // replay (IActivityReplayService, registered by convention). A replay rebuilds each event from the journal
        // and finds a gift bomb's named recipients; both are concrete, single-use collaborators — explicit.
        services.AddImplementationsOf<IEventResponsePresenter>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        // Every alert handler also offers a typed sample of its own event for a script test run.
        services.AddImplementationsOf<ITriggerSampleSource>(infrastructure, ServiceLifetime.Scoped);
        services.AddScoped<ITriggerSampleCatalog, TriggerSampleCatalog>();
        // Every stream metric (stream-stats?metrics=...) is one registered class; the fact reader is shared per request.
        services.AddImplementationsOf<IStreamMetric>(infrastructure, ServiceLifetime.Scoped);
        // Every admin channel diagnostics section (admin/channels/{id}/diagnostics?sections=...) is one
        // registered class; IChannelDiagnosticsService itself is picked up by the I<X>Service convention.
        services.AddImplementationsOf<Application.Admin.Diagnostics.IChannelDiagnosticSection>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        // Every place a channel's connections are stored (vault, Discord links, OBS, ...) is one registered
        // source the connections section asks for its rows.
        services.AddImplementationsOf<Application.Admin.Diagnostics.IChannelConnectionSource>(
            infrastructure,
            ServiceLifetime.Scoped
        );
        services.AddScoped<Dashboard.Stats.StreamBanFilter>();
        services.AddScoped<Dashboard.Stats.StreamFactReader>();
        services.AddScoped<EventStore.JournaledDomainEventReader>();
        services.AddScoped<Dashboard.Replay.GiftBombChainResolver>();
        services.AddScoped<Dashboard.Replay.ShoutoutReplayPresenter>();
        // Save-time, fail-closed validator (broker-pattern invariant + type registry check).
        services.AddScoped<ICommandConfigValidator, CommandConfigValidator>();
        // S-CONSEQ: counts the pipeline steps that name a keyless resource (sound clip, widget) inside
        // PipelineStep.ConfigJson. Not an I<X>Service — registered explicitly.
        services.AddScoped<IPipelineStepReferenceScanner, PipelineStepReferenceScanner>();
        // The one runner behind every binding surface (commands-pipelines.md section 12). Not an I<X>Service.
        services.AddScoped<ICommandInvoker, CommandInvoker>();
        // For a service that a pipeline step uses too: the invoker needs every step, so it is made on first use.
        services.AddScoped(provider => new Lazy<ICommandInvoker>(
            provider.GetRequiredService<ICommandInvoker>
        ));
        // The blast-radius check behind command delete and disable; it gathers every registered
        // IBindingUsageSource (one per binding surface, registered beside that surface).
        services.AddScoped<ICommandBindingGuard, CommandBindingGuard>();
        services.AddScoped<IBindingUsageSource, Rewards.RewardBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, Giveaways.GiveawayBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, Economy.CatalogItemBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, TimerBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, CommandChainBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, ChatTriggerBindingUsageSource>();
        services.AddScoped<IBindingUsageSource, ScheduledTaskBindingUsageSource>();

        // Identity / tenant — HttpContext accessor + UnitOfWork are framework/infra, kept explicit.
        // The I<X>Service impls (ICurrentTenantService, IChannelAccessService, ICurrentUserService,
        // IAdminService, ICommandService, IChannelService, IRewardService, IWidgetService,
        // IUserService, IModerationService, IAuthService, IPermissionService, ITimerManagementService,
        // IMusicConfigService, ITtsConfigService, IEventResponseService, IPipelineService,
        // IFeatureService, IErasureService, IConsentService) are now discovered by AddServicesByConvention above.
        services.AddHttpContextAccessor();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // D2 bootstrap fix: the platform-owner IamPrincipal + role-assignment mint, shared by AuthService's
        // promotion-time mint and IamPrincipalBackfillSeeder's startup backfill for pre-existing
        // IsPlatformPrincipal users. Not an I<X>Service — registered explicitly.
        services.AddScoped<
            Application.Identity.Services.IPlatformOwnerPrincipalMinter,
            Identity.PlatformOwnerPrincipalMinter
        >();

        // Which dedicated Twitch bot speaks in a channel — read by the bot-moderator status and its inbox item.
        // Not an I<X>Service — registered explicitly.
        services.AddScoped<
            Application.Identity.Services.IChannelTwitchBotResolver,
            Identity.ChannelTwitchBotResolver
        >();
        // The retry window of the moderator self-heal grant is process-wide state, so it is a singleton.
        services.AddSingleton<Identity.BotModeratorGrantBackoff>();
        // The one read of the stored bot-moderator status, shared by the inbox item and the protection status.
        services.AddScoped<
            Application.Identity.Services.IBotModeratorStatusReader,
            Identity.BotModeratorStatusReader
        >();
        // The one answer to "did this channel ban or disconnect the bot?" for callers without a database.
        services.AddScoped<
            Application.Identity.Services.IBotChannelAccessReader,
            Identity.BotChannelAccessReader
        >();

        // Base health-check service — AdminService reports the REAL registered probes. The Api host's
        // AddHealthChecks() call layers the per-profile checks (postgres/redis/lite) onto this same service.
        services.AddHealthChecks();
        // The System panel's CPU figure: a singleton, because each sample is measured against the previous one.
        services.AddSingleton<
            Application.Abstractions.Platform.IProcessCpuSampler,
            Platform.Diagnostics.ProcessCpuSampler
        >();

        // Per-platform channel provisioning (cross-platform chat, item 6) — get-or-create the tenant Channel
        // for a streamer's YouTube/Kick presence. Not an I<X>Service, so registered explicitly.
        services.AddScoped<
            Application.Identity.Services.IPlatformChannelProvisioner,
            Identity.PlatformChannelProvisioner
        >();

        // Startup helpers consumed by concrete type (not pluggable markers) — kept explicit.
        services.AddTransient<StartupReadinessChecker>();
        services.AddScoped<IDatabaseMigrator, DatabaseMigrator>();
        services.AddScoped<SeedRunner>();
        services.AddScoped<SqliteMigrationService>();

        // Singleton on purpose: AutoModerationHandler is scoped (a new one per event), so a cache held
        // on the handler was rebuilt for every chat message and never once hit. Held here it survives
        // between messages; AutoModRuleCacheInvalidator keeps it honest on every rule write.
        services.AddSingleton<IAutoModRuleCache, AutoModRuleCache>();
        // Singleton for the same reason: the follow lookups and their Helix rate budget must outlive the
        // per-message scope. Does not end in "Service", so convention scanning does not reach it;
        // FollowStateService (the IFollowStateService binding) is convention-scanned.
        services.AddSingleton<FollowStateCache>();
        // Consumed by concrete type from the chat-path handler, so convention scanning (I<X>Service ->
        // <X>Service) does not reach it. Separate from SpamDefenseService because deciding and acting
        // are different responsibilities: the decision is pure, acting touches somebody's account.
        services.AddScoped<SpamEnforcementExecutor>();
        // The shared evaluate-and-act core of chat and the suspicious-user message. It opens its own scope per
        // line, so the singleton lifetime is safe.
        services.AddSingleton<Moderation.EventHandlers.SpamDefenseRunner>();
        // The spam check for viewer text that does not come through chat. Its name does not end in
        // "Service", so convention scanning does not reach it.
        services.AddScoped<IViewerTextSpamGate, ViewerTextSpamGate>();
        services.AddSingleton<Moderation.RaidDefence.RaidObservationWindow>();
        services.AddScoped<Moderation.RaidDefence.RaidDefenceActions>();
        services.AddScoped<IRaidSilenceGate, Moderation.RaidDefence.RaidSilenceGate>();
        // Trust collaborators of SpamDefenseService, injected by concrete type (no I<X>Service pair).
        services.AddScoped<StaffMessageEchoes>();
        services.AddScoped<OperatorModeratedSenders>();
        services.AddScoped<AccountAgeGateExecutor>();
        // Follow-spike path (S-SPAM-FOLLOWBOT-WIRE): the tracker holds each channel's follow baseline in
        // memory, so it is a singleton; the sweep reads and writes the DB, so it is scoped. Both are
        // consumed by concrete type from FollowSpikeHandler.
        services.AddSingleton<FollowSpikeTracker>();
        // The chatter-join baseline is in memory too; SpamDefenseService reads it per first message.
        services.AddSingleton<ChatterJoinBurstTracker>();
        // The chat safety meter holds each channel's 60-second windows in memory; the handlers that feed
        // it are found by the IEventHandler<> scan, the reader seam is the same instance.
        services.AddSingleton<Moderation.ChatSafety.ChatSafetyMeter>();
        services.AddSingleton<IChatSafetyMeter>(sp =>
            sp.GetRequiredService<Moderation.ChatSafety.ChatSafetyMeter>()
        );
        services.AddScoped<FollowBotSweepService>();
        // Same split as SpamEnforcementExecutor, one layer further in: SpamCorrelationService decides a
        // reversal is owed, this carries it out. Consumed by concrete type from SpamCorrelationService.
        services.AddScoped<SpamCampaignReversalExecutor>();
        // Same reason: consumed by concrete type from the chat-path handler. Kept apart from
        // SpamDefenseService because correlation is stateful across messages while evaluation is not.
        services.AddScoped<SpamCorrelationService>();
        // LockdownService takes every platform adapter as an IEnumerable; only Twitch has one wired.
        services.AddScoped<
            Moderation.Lockdown.IPlatformLockdownAdapter,
            Moderation.Lockdown.TwitchLockdownAdapter
        >();
        services.AddScoped<Moderation.Lockdown.JoinBurstLockdown>();
        // Mass ban across a moderator's channels: consumed by concrete type from the consent service
        // and the execution worker, so convention scanning does not reach them.
        services.AddScoped<Moderation.MassBan.MassBanLiveChannels>();
        services.AddScoped<Moderation.MassBan.MassBanChannelPlanner>();
        services.AddScoped<Moderation.MassBan.StandingRestriction>();
        services.AddScoped<Moderation.MassBan.OwnBanUndo>();
        services.AddScoped<Moderation.MassBan.MassBanExecutor>();

        // Personality tone renderer for built-in responses (override → tone → neutral, then template-resolve).
        // Stateless over the singleton ITemplateResolver, so registered singleton.
        services.AddSingleton<
            IBuiltinResponseComposer,
            Commands.Builtins.BuiltinResponseComposer
        >();
        // The platform admin's built-in reply texts, cached in the shared ICacheService (A4).
        services.AddSingleton<
            IPlatformBuiltinReplyDefaults,
            Commands.Builtins.PlatformBuiltinReplyDefaultsReader
        >();
        // A channel's own per-slot reply texts, read from the channel registry cache (§11).
        services.AddSingleton<
            IChannelBuiltinReplyOverrides,
            Commands.Builtins.ChannelBuiltinReplyOverridesReader
        >();

        // Built-in commands — scoped because some implementations consume scoped services
        // (e.g. IMusicService). The catalog is also scoped so it receives a consistent
        // IEnumerable<IBuiltinCommand> from the DI container within each request scope.
        services.AddScoped<IBuiltinCommand, Commands.Builtins.UptimeBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.PointsBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.BalanceBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.UpdateUserInfoBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.LurkBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.UnlurkBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.AccountAgeBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.FollowAgeBuiltin>();
        services.AddScoped<IBuiltinCommand, Quotes.Builtins.QuoteBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.SongRequestBuiltin>();
        services.AddScoped<Commands.Builtins.MusicModerationGate>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.SkipBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.PauseBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.ResumeBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.QueueBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.VolumeBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.CurrentSongBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.BangerBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.SongHistoryBuiltin>();
        // Registered as its own concrete type too: HelpBuiltin reuses its listing/compose logic
        // directly (ResolveEnabledTriggersAsync/ComposeListingAsync), and the IBuiltinCommand
        // registration forwards to the same scoped instance so both call paths share one object.
        services.AddScoped<Commands.Builtins.CommandsBuiltin>();
        services.AddScoped<IBuiltinCommand>(sp =>
            sp.GetRequiredService<Commands.Builtins.CommandsBuiltin>()
        );
        services.AddScoped<IBuiltinCommand, Commands.Builtins.HelpBuiltin>();
        // Legacy parity (S068c): !bansong (mod+, blocks the playing track) and !whisper (mod+, DMs
        // a viewer) — both reuse existing domain capability (IBlockedTrackService, IPlatformDirectMessageSender).
        services.AddScoped<IBuiltinCommand, Commands.Builtins.BanSongBuiltin>();
        // !wrongsong on every channel: runs the song_wrong action as the viewer who typed it.
        services.AddScoped<IBuiltinCommand, Commands.Builtins.WrongSongBuiltin>();
        // !voteskip: the vote tallies live as long as the process, one per channel.
        services.AddSingleton<VoteSkipTallies>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.VoteSkipBuiltin>();
        // !soclip: the !so shoutout step plus a random clip of the target on the clip overlay.
        services.AddSingleton(Random.Shared);
        services.AddScoped<Stream.Clips.IShoutoutClipPlayer, Stream.Clips.ShoutoutClipPlayer>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.SoClipBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.CloseQueueBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.OpenQueueBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.ClearSongsBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.LeaderboardBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.PlaylistBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.PollBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.WhisperBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.BotBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.DiscordInviteBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.CoinflipBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.DiceBuiltin>();
        services.AddScoped<IBuiltinCommand, Commands.Builtins.SlotsBuiltin>();
        // Temporary-delegation chat surface (!permit/!unpermit) — permit:issue-gated in-command.
        services.AddScoped<IBuiltinCommand, Identity.Builtins.PermitBuiltin>();
        services.AddScoped<IBuiltinCommand, Identity.Builtins.UnpermitBuiltin>();
        // Broadcaster-only manual community-standing override (!whitelist / !unwhitelist).
        services.AddScoped<IBuiltinCommand, Identity.Builtins.WhitelistBuiltin>();
        services.AddScoped<IBuiltinCommand, Identity.Builtins.UnwhitelistBuiltin>();
        // A live channel's answer to a held mass ban (!allow massban / !disallow massban).
        services.AddScoped<IBuiltinCommand, Moderation.Builtins.AllowBuiltin>();
        services.AddScoped<IBuiltinCommand, Moderation.Builtins.DisallowBuiltin>();
        // Viewer stats (!stats + legacy-parity alias !profile) — composes existing read-models.
        services.AddScoped<IBuiltinCommand, Tts.Builtins.VoiceBuiltin>();
        services.AddScoped<IBuiltinCommand, ViewerData.Builtins.StatsBuiltin>();
        services.AddScoped<IBuiltinCommand, ViewerData.Builtins.ProfileBuiltin>();
        // Media share (!media <url>) — submits a clip/video for the caller.
        services.AddScoped<IBuiltinCommand, MediaShare.Builtins.MediaBuiltin>();
        services.AddScoped<IBuiltinCommand, MediaShare.Builtins.PlayBuiltin>();
        // Reserved in-chat data-subject rights surface (gdpr-crypto.md §9): !forgetme / !mydata /
        // !gdpr over IErasureService. The confirmation tracker is a singleton so the 60s
        // !forgetme window survives across the per-message scopes.
        services.AddSingleton<Identity.Builtins.ErasureConfirmationTracker>();
        services.AddScoped<Identity.Builtins.GdprSelfServiceExecutor>();
        services.AddScoped<IBuiltinCommand, Identity.Builtins.ForgetMeBuiltin>();
        services.AddScoped<IBuiltinCommand, Identity.Builtins.MyDataBuiltin>();
        services.AddScoped<IBuiltinCommand, Identity.Builtins.GdprBuiltin>();
        services.AddScoped<IBuiltinCommandCatalog, BuiltinCommandCatalog>();
        // One probe per feature area; the gate dispatches over them (add a probe type for a new area).
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.SongRequestsFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.MusicPlaybackFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.TtsFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.MediaShareFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.GamesFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.DiscordFeatureProbe>();
        services.AddScoped<IFeatureAreaProbe, Commands.FeatureAreas.PointsFeatureProbe>();
        services.AddScoped<IBuiltinFeatureGate, BuiltinFeatureGate>();
        // Per-channel enable/disable toggle management.
        services.AddScoped<IBuiltinCommandService, BuiltinCommandService>();

        // TTS providers (singleton, multi-binding) — special construction with config args,
        // kept explicit. ITtsService is singleton (stateful queues), also kept explicit.
        // Bounded voice-list fetch: a slow Edge endpoint degrades to the curated fallback, never a hang.
        services.AddHttpClient("edge-tts", client => client.Timeout = TimeSpan.FromSeconds(15));
        // The values Microsoft's free voice checks; they rotate, so they are settings (Tts:Edge).
        services.Configure<EdgeTtsOptions>(configuration.GetSection(EdgeTtsOptions.SectionName));
        services.AddSingleton<ITtsProvider, EdgeTtsProvider>();
        services.AddHttpClient("azure-tts");
        services.AddSingleton<ITtsProvider>(sp => new AzureTtsProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AzureTtsProvider>>(),
            configuration["Azure:Tts:ApiKey"],
            configuration["Azure:Tts:Region"] ?? "westeurope"
        ));
        services.AddHttpClient("elevenlabs-tts");
        services.AddSingleton<ITtsProvider>(sp => new ElevenLabsTtsProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ElevenLabsTtsProvider>>(),
            configuration["ElevenLabs:ApiKey"]
        ));
        services.AddSingleton<ITtsService, TtsService>();
        // The platform default voice (A4), read from the catalogue on every resolve. Not an I<X>Service, so it
        // is registered explicitly rather than by AddServicesByConvention.
        services.AddScoped<IPlatformTtsVoiceDefault, PlatformTtsVoiceDefault>();
        // The pre-made introduction clip of each voice, kept on disk (not an I<X>Service, so registered by hand).
        services.AddSingleton<ITtsVoiceSampleStore, DiskTtsVoiceSampleStore>();

        // Voice catalogue sync (tts.md §7) — pulls each provider's live voice list into the TtsVoice catalogue.
        // Scoped (writes through the scoped DbContext); does not end in "Service", so registered explicitly here.
        services.AddScoped<ITtsVoiceCatalogSync, TtsVoiceCatalogSync>();

        // Light profanity mask for spoken TTS text (tts.md §3.5) — pure + stateless, so singleton. Does not end in
        // "Service", so it is not picked up by AddServicesByConvention; registered explicitly here.
        services.AddSingleton<Application.Contracts.Tts.ITtsProfanityCensor, TtsProfanityCensor>();

        // Spoken-name cleaning for TTS (leetspeak, underscores, decoration) — pure + stateless, so singleton. Does not
        // end in "Service", so registered explicitly here.
        services.AddSingleton<ISpokenNameFormatter, SpokenNameFormatter>();

        // Background runner for fired scheduled pipeline tasks — singleton (one shared set of per-channel queues
        // and run slots). Does not end in "Service", so registered explicitly here.
        services.AddSingleton<IScheduledPipelineDispatcher, ScheduledPipelineDispatcher>();

        // Per-channel TTS dispatch ordering lock — singleton (its whole point is one shared set of gates
        // across every request, not a fresh one per scope). Does not end in "Service", so registered here.
        services.AddSingleton<
            Application.Contracts.Tts.ITtsChannelSerializer,
            TtsChannelSerializer
        >();

        // Per-channel TTS scene reservation (scene_reserve/scene_release) — singleton for the same reason
        // as the serializer above: one shared reservation per channel, not a fresh one per scope.
        services.AddSingleton<
            Application.Contracts.Tts.ITtsSceneReservation,
            TtsSceneReservation
        >();

        // Speech is one set per streamer: these run a linked chat on the main channel.
        services.AddGuarded<ITtsConfigService, TtsConfigService, MainChannelTtsConfigService>();
        services.AddGuarded<
            Application.Contracts.Tts.ITtsDispatchService,
            TtsDispatchService,
            MainChannelTtsDispatchService
        >();

        // Paid TTS lines and the overlay's reports about them — singletons (one shared list per channel); the scoped
        // refund reads them when the overlay queue is cleared. None ends in "Service", so registered here.
        services.AddSingleton<TtsPaidLineLedger>();
        services.AddSingleton<TtsPlaybackReports>();
        services.AddSingleton<Application.Contracts.Tts.ITtsPlaybackReports>(provider =>
            provider.GetRequiredService<TtsPlaybackReports>()
        );
        services.AddScoped<
            Application.Contracts.Tts.ITtsClearedQueueRefund,
            TtsClearedQueueRefund
        >();

        // Pause, resume, skip and clear of the speech; the API host swaps in the hub-backed adapter.
        services.AddScoped<Application.Contracts.Tts.ITtsPlaybackControl, NullTtsPlaybackControl>();

        // BYOK provider factory (tts.md §3.2) — scoped (reads TtsConfig + decrypts through the vault);
        // not convention-scanned (does not end in "Service").
        services.AddScoped<
            Application.Contracts.Tts.IByokTtsProviderFactory,
            ByokTtsProviderFactory
        >();

        // Automation data-plane credential check (automation-api.md §3) — scoped (hash lookup + LastUsedAt);
        // not convention-scanned (does not end in "Service").
        services.AddScoped<
            Application.AutomationApi.Services.IAutomationTokenAuthenticator,
            AutomationApi.AutomationTokenAuthenticator
        >();
        services.AddScoped<AutomationApi.AutomationStepAccess>();

        // Public automation event catalog (automation-api.md D6): descriptors are AUTO-DISCOVERED —
        // exposing a new event = drop an IAutomationEventDescriptor implementation, no engine edit.
        // Each described domain event ALSO gets a typed bridge handler on the bus, so only described
        // events can ever reach the stream (default-deny by construction).
        foreach (
            Type descriptorType in infrastructure
                .GetTypes()
                .Where(t =>
                    !t.IsAbstract
                    && typeof(Application.AutomationApi.Services.IAutomationEventDescriptor).IsAssignableFrom(
                        t
                    )
                )
        )
        {
            services.AddSingleton(
                typeof(Application.AutomationApi.Services.IAutomationEventDescriptor),
                descriptorType
            );
            Application.AutomationApi.Services.IAutomationEventDescriptor descriptor =
                (Application.AutomationApi.Services.IAutomationEventDescriptor)
                    Activator.CreateInstance(descriptorType)!;
            services.AddScoped(
                typeof(IEventHandler<>).MakeGenericType(descriptor.DomainEventType),
                typeof(AutomationApi.Stream.AutomationEventBridgeHandler<>).MakeGenericType(
                    descriptor.DomainEventType
                )
            );
        }

        services.AddSingleton<
            Application.AutomationApi.Services.IAutomationEventRegistry,
            AutomationApi.Events.AutomationEventRegistry
        >();

        // Developer-platform Event Catalog + SDK type emitter (dev-platform.md §1) — REFLECTED from the domain
        // event records: the catalog assembly-scans every IDomainEvent at startup (fail-fast on duplicate wire
        // names), and the emitter turns it into the per-context nnz.d.ts + JSON-schema catalog. Additive to the
        // automation registry above (which is untouched). Both stateless singletons.
        services.AddSingleton<
            Application.DevPlatform.Services.IEventCatalog,
            DevPlatform.EventCatalog
        >();
        services.AddSingleton<
            Application.DevPlatform.Services.ITestEventLibrary,
            DevPlatform.TestEventLibrary
        >();
        services.AddScoped<
            Application.DevPlatform.Services.ISdkTypeEmitter,
            DevPlatform.SdkTypeEmitter
        >();

        // The automation stream (automation-api.md §4.2): per-node session book + the protocol engine.
        services.AddSingleton<
            Application.AutomationApi.Services.IAutomationSessionRegistry,
            AutomationApi.Stream.AutomationSessionRegistry
        >();
        services.AddSingleton<AutomationApi.Stream.AutomationStreamCoordinator>();
        // Plain web JSON for a host without controllers. The API registers its REST settings, which win.
        services.TryAddSingleton(
            new Application.AutomationApi.Dtos.AutomationWireJson(
                new System.Text.Json.JsonSerializerOptions(
                    System.Text.Json.JsonSerializerDefaults.Web
                )
            )
        );

        // OBS control (obs-control.md §8). Two concrete transports — the direct one holds per-channel
        // OBS-WS v5 sockets, the bridge one routes to the leader browser-source — behind a per-channel
        // Mode router that IS the IObsTransport. Election state + in-flight bridge commands are
        // singletons; none of this is convention-scanned.
        services.AddSingleton<
            Obs.Transport.IObsSocketFactory,
            Obs.Transport.ClientObsSocketFactory
        >();
        services.AddSingleton<Obs.Transport.DirectObsTransport>();
        services.AddSingleton<Obs.Bridge.ObsBridgeRoundTrip>();
        services.AddSingleton<Obs.Bridge.BridgeObsTransport>();
        // Every OBS request passes the guard: it holds the broadcast right for all roads at once.
        services.AddSingleton<Obs.Transport.ObsTransportRouter>();
        services.AddSingleton<Application.Obs.Services.IObsTransport>(
            provider => new Obs.Transport.BroadcastGuardedObsTransport(
                new Obs.Transport.MainChannelObsTransport(
                    provider.GetRequiredService<Obs.Transport.ObsTransportRouter>(),
                    provider.GetRequiredService<MainChannelLookup>()
                ),
                provider.GetRequiredService<Obs.ObsBroadcastRight>()
            )
        );
        services.AddSingleton<MainChannelLookup>();
        services.AddSingleton<Obs.ObsBroadcastRight>();
        services.AddBroadcastGuardedSaves();
        services.AddSingleton<
            Application.Obs.Services.IObsBridgeRegistry,
            Obs.Bridge.ObsBridgeRegistry
        >();
        services.AddSingleton<Obs.Bridge.ObsBridgeCommandBook>();
        services.AddSingleton<Obs.Bridge.ObsBridgeEvents>();
        services.AddSingleton<Obs.ObsWidgetWork>();
        services.AddSingleton<Obs.ObsSceneLayoutCoalescer>();

        // Browser-source recovery: the pass (IObsBrowserSourceRecoveryService) is bound scoped by
        // AddServicesByConvention; the debouncing scheduler is not an I<X>Service and its pending timers
        // outlive the scoped event handlers that ask for it, so it is a singleton registered here. Its
        // triggers (WidgetDisconnected / ObsConnectionEstablished / ObsBridgeStateChanged) come from the
        // IEventHandler<> scan.
        services.AddSingleton<
            Application.Obs.Services.IObsBrowserSourceRecoveryScheduler,
            Obs.Recovery.ObsBrowserSourceRecoveryScheduler
        >();

        // VTube Studio (vtube-studio.md §6): the direct transport holds per-channel VTS sockets and
        // the bridge one rides the OBS relay's leader (one relay carries both — D1) — behind a
        // per-channel Mode router that IS the IVtsTransport. The interactive authorizer is scoped.
        services.AddSingleton<Vts.Transport.DirectVtsTransport>();
        services.AddSingleton<Vts.Transport.BridgeVtsTransport>();
        services.AddSingleton<Vts.Transport.VtsTransportRouter>();
        services.AddSingleton<Application.Vts.Services.IVtsTransport>(
            provider => new Vts.Transport.MainChannelVtsTransport(
                provider.GetRequiredService<Vts.Transport.VtsTransportRouter>(),
                provider.GetRequiredService<MainChannelLookup>()
            )
        );
        services.AddScoped<
            Application.Vts.Services.IVtsPluginAuthorizer,
            Vts.Transport.VtsPluginAuthorizer
        >();

        // ── Live games (live-games.md §7): one generic engine over drop-in ILiveGame classes ──
        // Games auto-register by assembly scan (adding a game touches no engine code — D1); the catalog is
        // built once from them and fails fast on a duplicate GameKey. The registry is the singleton holder
        // of live per-channel round state shared by the scoped engine, the chat listener (IEventHandler
        // scan), and the LiveGameRunner wall clock (AddHostedWorkers scan). The two pipeline actions ride
        // the ICommandAction scan.
        services.AddImplementationsOf<Application.Games.ILiveGame>(
            infrastructure,
            ServiceLifetime.Singleton
        );
        services.AddSingleton<Application.Games.Services.ILiveGameCatalog, Games.LiveGameCatalog>();
        services.AddSingleton<Games.LiveGameSessionRegistry>();
        services.AddSingleton<Games.LiveGameFrameStore>();
        services.AddSingleton<Games.LiveGameBlockedWarnings>();
        services.AddScoped<
            Application.Games.Services.ILiveGameStartGate,
            Games.LiveGameStartGate
        >();
        services.AddScoped<
            Application.Games.Services.ILiveGameOverlayResolver,
            Games.LiveGameOverlayResolver
        >();
        services.AddScoped<
            Application.Games.Services.ILiveGameAnnouncer,
            Games.LiveGameAnnouncer
        >();
        services.AddScoped<Games.LiveGameEngine>();
        services.AddScoped<Application.Games.Services.ILiveGameEngine>(sp =>
            sp.GetRequiredService<Games.LiveGameEngine>()
        );

        // Standalone-validation fallback — the API host replaces this with the hub-backed pusher.
        services.TryAddSingleton<
            Application.Obs.Services.IObsBridgePusher,
            Obs.Bridge.UnavailableObsBridgePusher
        >();

        // Spotify HTTP clients with resilience (Music providers themselves are scanned by
        // IMusicProvider above; IMusicService is scanned by AddServicesByConvention).
        services
            .AddHttpClient("spotify")
            .AddSpotifyResilienceHandler()
            .AddHttpMessageHandler<OutboundSanctionHandler>();
        services.AddHttpClient("spotify-auth");

        // YouTube Data API v3 client backing the browser-source song-request provider's search/resolve
        // (music-sr.md §3.5.2). App-level YouTube:ApiKey — no per-user OAuth (music-sr.md decision #8).
        services.AddHttpClient("youtube").AddHttpMessageHandler<BannableSpeechHandler>();

        // Media pop reads the file a Klipy share page shows. A short wait and no redirects: the page is on one
        // known host, and a redirect elsewhere is never followed.
        services
            .AddHttpClient(
                MediaPop.MediaPopSourceService.HttpClientName,
                client => client.Timeout = TimeSpan.FromSeconds(8)
            )
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { AllowAutoRedirect = false }
            );

        // SponsorBlock marks the off-topic intro and outro of a video; a slow answer plays the whole video.
        services.AddHttpClient(
            Music.SponsorBlock.SponsorBlockClient.ClientName,
            client => client.Timeout = TimeSpan.FromSeconds(3)
        );
        services.AddSingleton<
            Music.SponsorBlock.ISponsorBlockClient,
            Music.SponsorBlock.SponsorBlockClient
        >();

        // Keyless YouTube reads (oEmbed, public player data, web search): song requests work with no
        // API key and no OAuth, and spend none of the owner's Data API quota (design/research.md, section youtube-without-oauth-or-key).
        services.AddHttpClient(Music.YouTubeKeyless.YouTubeInnertube.ClientName);
        services.AddSingleton<
            Music.YouTubeKeyless.IYouTubeOEmbedReader,
            Music.YouTubeKeyless.YouTubeOEmbedReader
        >();
        services.AddSingleton<
            Music.YouTubeKeyless.IYouTubePlayerDataReader,
            Music.YouTubeKeyless.YouTubePlayerDataReader
        >();
        services.AddSingleton<
            Music.YouTubeKeyless.IYouTubeArtistChannelReader,
            Music.YouTubeKeyless.YouTubeArtistChannelReader
        >();
        services.AddSingleton<
            Music.YouTubeKeyless.IYouTubeWebSearch,
            Music.YouTubeKeyless.YouTubeWebSearch
        >();
        services.AddSingleton<
            Music.YouTubeKeyless.IYouTubeKeylessResolver,
            Music.YouTubeKeyless.YouTubeKeylessResolver
        >();

        // Keyless oEmbed title read for a YouTube link pasted while another provider is active. Explicit:
        // the interface is not named I<X>Service, so the convention scan does not bind it.
        services.AddHttpClient(YouTubeOEmbedTitleLookup.ClientName);
        services.AddSingleton<IForeignLinkTitleLookup, YouTubeOEmbedTitleLookup>();

        // YouTube live-chat READ transport (cross-platform combined chat, item 6). Stateless over the "youtube"
        // client + the broadcaster's youtube.readonly bearer, so a singleton the future poll worker can inject.
        services.AddSingleton<IYouTubeLiveChatClient, YouTubeLiveChatClient>();

        // The ONE custody path for the broadcaster's YouTube OAuth bearer (vault lookup + transparent
        // refresh) — shared by the music manage surface and the live-chat poller. Scoped: DbContext.
        services.AddScoped<IYouTubeAccessTokenProvider, YouTubeAccessTokenProvider>();

        // Ban-id bookkeeping behind YouTube unban (slice 3b): liveChatBans.delete only accepts the
        // insert-returned resource id, so the platform ledgers every ban it issues. Scoped: DbContext.
        services.AddScoped<IYouTubeLiveChatBanLedger, YouTubeLiveChatBanLedger>();
        // Tells the streamer once per offline period that a bot line to YouTube was not sent. Scoped: DbContext.
        services.AddScoped<IYouTubeOfflineSendNotifier, YouTubeOfflineSendNotifier>();
        services.AddScoped<IYouTubeModerationPauseNotifier, YouTubeModerationPauseNotifier>();

        // Super Sticker id → image URL (S-YT-STICKER-IMAGE): the liveChatMessages API never returns an
        // image URL, so this fetches Google's static reference CSV once and answers from memory — same
        // shape as the 7TV paint catalogue above. Singleton: holds its own in-memory cache.
        services.AddHttpClient(YouTubeSuperStickerHttpClient.Name);
        services.AddSingleton<
            IYouTubeSuperStickerImageResolver,
            YouTubeSuperStickerImageResolver
        >();
        // Stickers are just custom image assets — never surface the raw googleusercontent.com CDN URL from
        // the CSV above. On first sight of a (channel, stickerId), this downloads that CDN image once and
        // stores it through the SAME asset-upload path an operator's own upload takes (IChannelAssetService
        // — content-sniffed, size-capped, quota-checked), the same shape a Voice Trigger's StickerAssetId
        // already takes. Scoped: it uses the scoped asset service/DbContext. The cross-tick memo of already-
        // resolved (channel, stickerId) → OUR asset URL lives separately in the singleton cache below, so a
        // fresh per-tick scope never forgets what was already downloaded.
        services.AddSingleton<YouTubeSuperStickerAssetCache>();
        services.AddScoped<IYouTubeSuperStickerAssetResolver, YouTubeSuperStickerAssetResolver>();

        // ── Discord (discord.md §7) — guild link, notification rules, dispatch + dedupe ──
        // IDiscordGuildService / IDiscordNotificationConfigService / IDiscordNotificationRoleService follow the
        // I<X>Service convention and are bound scoped by AddServicesByConvention above. The dispatcher + gateway
        // are not name-convention services, so they are registered explicitly (both scoped: DbContext + per-tenant
        // token resolution per call). The DiscordGoLiveNotificationHandler + SendDiscordNotificationAction are
        // auto-discovered (IEventHandler<> / ICommandAction scans). The 8 discord:* Gate-2 action keys are seeded
        // by ActionDefinitionSeeder.
        services.AddScoped<
            Application.Contracts.Discord.IDiscordNotificationDispatcher,
            Discord.DiscordNotificationDispatcher
        >();
        // The presence feed's state is one value shared by the gateway host (writer) and the API (reader).
        services.AddSingleton<Discord.Gateway.DiscordPresenceStatus>();
        services.AddSingleton<Application.Contracts.Discord.IDiscordPresenceStatus>(sp =>
            sp.GetRequiredService<Discord.Gateway.DiscordPresenceStatus>()
        );
        // Discord REST/gateway adapter — the only thing that talks to Discord. The named "discord" typed
        // HttpClient carries the resilience handler that honours Discord's 429 Retry-After (like Spotify/Twitch).
        services.AddTransient<OutboundSanctionHandler>();
        // Discord and Spotify writes pass the same sanction rule as Twitch. Their calls are spread over many
        // sites rather than one send, so the check rides the HttpClient and covers calls not yet written.
        services
            .AddHttpClient("discord")
            .AddHttpMessageHandler<BannableSpeechHandler>()
            .AddDiscordResilienceHandler()
            .AddHttpMessageHandler<OutboundSanctionHandler>();
        services.AddScoped<
            Application.Contracts.Discord.IDiscordBotGateway,
            Discord.Gateway.DiscordRestBotGateway
        >();
        // Interactions webhook — Ed25519 signature verifier over Discord:PublicKey (stateless → singleton;
        // reads config per call so a key change applies without restart). The interaction router
        // (IDiscordInteractionService) and the guild directory (IDiscordGuildDirectoryService) follow the
        // I<X>Service convention and are bound scoped by AddServicesByConvention above.
        services.AddSingleton<
            Application.Contracts.Discord.IDiscordInteractionVerifier,
            Discord.Interactions.DiscordInteractionVerifier
        >();
        // The "currently live" role rule (live-role extension): IDiscordLiveRoleService is convention-bound;
        // DiscordLiveRoleOnlineHandler/OfflineHandler are auto-discovered (IEventHandler<> scan); the scanned
        // DiscordLiveRoleReconciliationHostedService self-heals a role stranded by a missed offline event.

        // ChannelRegistry (singleton + hosted service — one instance serves IChannelRegistry
        // AND the hosted lifecycle, so it is [RegisteredByHand] and skipped by the worker scan).
        services.AddSingleton<IChannelRegistry, ChannelRegistry>();
        services.AddHostedService(sp => (ChannelRegistry)sp.GetRequiredService<IChannelRegistry>());
        // Populates the registry from DB on startup so commands and timers fire from the first message.
        // [RegisteredByHand]: it must start after the ChannelRegistry hosted service above.
        services.AddHostedService<ChannelRegistryBootstrapService>();

        services.AddSingleton<IBotModerationMarks, BotModerationMarks>();
        // BotSelfEchoGuard (S009) — singleton so its per-tenant bot-identity cache survives across the
        // scoped DbContext each of the three chat ingests runs under; registered under both its query
        // surface and its cache-invalidation seam so the one instance serves both.
        services.AddSingleton<BotSelfEchoGuard>();
        services.AddSingleton<Application.Contracts.Chat.IBotSelfEchoGuard>(sp =>
            sp.GetRequiredService<BotSelfEchoGuard>()
        );
        services.AddSingleton<Application.Contracts.Chat.IBotIdentityCacheInvalidation>(sp =>
            sp.GetRequiredService<BotSelfEchoGuard>()
        );

        // BotLifecycleService, TimerService, and TokenRefreshService are auto-registered as
        // hosted services by AddHostedWorkers above. Content seeding is no longer a hosted
        // service — it runs once at startup via SeedRunner (backend-structure §5.1).

        // Twitch options
        services.Configure<TwitchOptions>(configuration.GetSection(TwitchOptions.SectionName));

        // Twitch HTTP clients with resilience
        services.AddHttpClient("twitch-auth");

        // The dashboard player's live playlist proxy. The handler follows no redirect (one could leave the
        // Twitch host allowlist) and keeps no cookie jar, so nothing of ours or of an earlier answer reaches Twitch.
        services
            .AddHttpClient(TwitchLivePlaylistProxy.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }
            );
        services.AddSingleton<ITwitchLivePlaylistProxy, TwitchLivePlaylistProxy>();

        // Per-device-code poll rate limiter (singleton) — keeps the Device Code Flow poll within Twitch's
        // interval no matter how fast/many clients call us. Shared state, so it must outlive the scoped auth
        // services that consume it.
        services.AddSingleton<DeviceCodePollThrottle>();

        // Remembers each in-flight device code's REQUESTED scope set so the (separate-request) poll re-sends it.
        // MUST be a singleton for the same reason as the throttle — the scoped auth service that reads it lives
        // for one request, but the start and the polls are different requests (see DeviceCodeScopeMemory).
        services.AddSingleton<DeviceCodeScopeMemory>();

        // The platform app access token (client_credentials) — a process-wide singleton so the long-lived token
        // is minted once and shared by every badge-bearing chat send that rides it. Re-mints on expiry / 401.
        // It resolves the scoped credentials provider in its own scope, so it safely outlives the request scope.
        services.AddSingleton<ITwitchAppTokenProvider, TwitchAppTokenProvider>();

        // ── Helix transport plumbing (twitch-helix.md §3, §7) ────────────────
        // The named "twitch-helix" client carries the full Helix request pipeline:
        //   resilience (retry+breaker+timeout, no 4xx retry) → adaptive header-driven rate limiter →
        //   Client-Id + bearer injection. Order is outermost-first; the auth/limit handlers run closest
        //   to the wire so they see the real status + Ratelimit-* headers. The transport itself resolves
        //   the per-call token and stows it on the request options for the handlers.
        services.AddTransient<TwitchAuthHeaderHandler>();
        services.AddTransient<TwitchRateLimitHandler>();
        // Outermost on every platform client, so a refused text is never retried.
        services.AddSingleton<SplitSpeechMemory>();
        services.AddTransient<BannableSpeechHandler>();
        services
            .AddHttpClient("twitch-helix")
            .AddHttpMessageHandler<BannableSpeechHandler>()
            .AddTwitchResilienceHandler()
            .AddHttpMessageHandler<TwitchRateLimitHandler>()
            .AddHttpMessageHandler<TwitchAuthHeaderHandler>();

        // Adaptive rate limiter — singleton (per-token buckets survive requests). Self-host binds the
        // in-process limiter; the SaaS multi-node variant (delegating to the cross-node IRateLimiter,
        // scaling-qos §4) is an additive adapter that lands with that subsystem.
        services.AddSingleton<ITwitchRateLimiter, TwitchRateLimiter>();

        // Token resolver (scoped — reads Services via the scoped DbContext, refreshes via the auth layer).
        services.AddScoped<ITwitchTokenResolver, TwitchTokenResolver>();

        // Reflects the Helix sub-clients' [RequiresTwitchScope] attributes into the authoritative
        // declared-scope set AuthService.RequiredScopes unions with (singleton — reflected once).
        services.AddSingleton<Identity.TwitchScopeRegistry>();

        // Platform-bot readiness gate (scoped — rides the resolver's DbContext + vault). The single fact the
        // Twitch-dependent background work (EventSub transport, IRC, Helix warmers) checks so it stays dormant
        // on a fresh, un-onboarded install and activates the moment a bot account is authorized — no restart.
        services.AddScoped<IPlatformBotReadinessGate, PlatformBotReadinessGate>();

        // The DTO-agnostic Helix send pipeline every codegen-fed per-endpoint method rides on (scoped).
        // Which rejected sign-ins were reported is process-wide state, so the ledger is a singleton.
        services.AddSingleton<TwitchReauthLedger>();
        services.AddScoped<ITwitchHelixTransport, TwitchHelixTransport>();

        // ── Helix sub-clients (twitch-helix.md §3) — thin, uniform per-category wrappers over the
        // transport, all scoped. Each resolves the tenant Guid → Twitch id, pre-checks scopes, and maps
        // the typed response; local-state sync + domain events stay in the consuming services (SRP).
        services.AddScoped<
            ITwitchChannelsApi,
            Platform.Transport.Helix.SubClients.TwitchChannelsApi
        >();
        services.AddScoped<ITwitchUsersApi, Platform.Transport.Helix.SubClients.TwitchUsersApi>();
        services.AddScoped<
            ITwitchChannelPointsApi,
            Platform.Transport.Helix.SubClients.TwitchChannelPointsApi
        >();
        services.AddScoped<
            ITwitchStreamsApi,
            Platform.Transport.Helix.SubClients.TwitchStreamsApi
        >();
        services.AddScoped<
            ITwitchSubscriptionsApi,
            Platform.Transport.Helix.SubClients.TwitchSubscriptionsApi
        >();
        services.AddScoped<ITwitchSearchApi, Platform.Transport.Helix.SubClients.TwitchSearchApi>();
        services.AddScoped<
            ITwitchModerationApi,
            Platform.Transport.Helix.SubClients.TwitchModerationApi
        >();
        services.AddScoped<
            ITwitchModeratorsApi,
            Platform.Transport.Helix.SubClients.TwitchModeratorsApi
        >();
        services.AddScoped<ITwitchPollsApi, Platform.Transport.Helix.SubClients.TwitchPollsApi>();
        services.AddScoped<
            ITwitchPredictionsApi,
            Platform.Transport.Helix.SubClients.TwitchPredictionsApi
        >();
        services.AddScoped<ITwitchRaidsApi, Platform.Transport.Helix.SubClients.TwitchRaidsApi>();
        services.AddScoped<
            ITwitchEventSubConduitsApi,
            Platform.Transport.Helix.SubClients.TwitchEventSubConduitsApi
        >();
        services.AddScoped<ITwitchChatApi, Platform.Transport.Helix.SubClients.TwitchChatApi>();
        services.AddScoped<
            ITwitchChatAssetsApi,
            Platform.Transport.Helix.SubClients.TwitchChatAssetsApi
        >();
        services.AddScoped<ITwitchBitsApi, Platform.Transport.Helix.SubClients.TwitchBitsApi>();
        services.AddScoped<ITwitchClipsApi, Platform.Transport.Helix.SubClients.TwitchClipsApi>();
        services.AddScoped<ITwitchVideosApi, Platform.Transport.Helix.SubClients.TwitchVideosApi>();
        services.AddScoped<
            ITwitchScheduleApi,
            Platform.Transport.Helix.SubClients.TwitchScheduleApi
        >();
        services.AddScoped<ITwitchAdsApi, Platform.Transport.Helix.SubClients.TwitchAdsApi>();
        services.AddScoped<
            ITwitchCharityApi,
            Platform.Transport.Helix.SubClients.TwitchCharityApi
        >();
        services.AddScoped<ITwitchGoalsApi, Platform.Transport.Helix.SubClients.TwitchGoalsApi>();
        services.AddScoped<
            ITwitchHypeTrainApi,
            Platform.Transport.Helix.SubClients.TwitchHypeTrainApi
        >();
        services.AddScoped<ITwitchTeamsApi, Platform.Transport.Helix.SubClients.TwitchTeamsApi>();
        services.AddScoped<ITwitchGamesApi, Platform.Transport.Helix.SubClients.TwitchGamesApi>();
        services.AddScoped<
            ITwitchContentClassificationApi,
            Platform.Transport.Helix.SubClients.TwitchContentClassificationApi
        >();
        services.AddScoped<
            ITwitchWhispersApi,
            Platform.Transport.Helix.SubClients.TwitchWhispersApi
        >();
        services.AddScoped<
            ITwitchGuestStarApi,
            Platform.Transport.Helix.SubClients.TwitchGuestStarApi
        >();

        // Per-platform DM senders (S065) — multi-bound; callers resolve by Provider (e.g. a giveaway
        // winner's platform). One impl today; add a sibling per platform as its DM API is implemented.
        services.AddScoped<IPlatformDirectMessageSender, TwitchWhisperDirectMessageSender>();

        // Top-level façade (twitch-helix.md §3.1) — composes the scoped sub-clients above into one
        // named-accessor surface for discoverability. Pure passthrough, scoped to share their lifetime.
        services.AddScoped<ITwitchHelixClient, TwitchHelixClient>();

        // ITwitchAuthService → TwitchAuthService is a scoped single-impl service discovered by
        // AddServicesByConvention above. (The legacy ITwitchApiService has been retired — every caller now
        // targets the granular Helix sub-clients / ITwitchHelixClient façade.)

        // Per-connection refresh mutex (S036) — ONE instance for the process so every provider's refresh
        // path (Twitch/Kick/YouTube) serializes against the SAME in-memory table of keys. Singleton by
        // design: a scoped instance would give each request its own empty dictionary and defeat the point.
        services.AddSingleton<Identity.IConnectionRefreshGate, Identity.ConnectionRefreshGate>();
        services.AddSingleton<
            Identity.IProviderTokenRejections,
            Identity.ProviderTokenRejections
        >();

        // Roles & permissions — the effective-level resolver (Gate-2 reads it). Not an I<X>Service, so it is
        // registered explicitly rather than by AddServicesByConvention. Scoped (reads the per-request DbContext).
        services.AddScoped<
            Application.Contracts.Authorization.IRoleResolver,
            Identity.RoleResolver
        >();

        // The memberships an act-as session computes instead of writing (the resolver reads it). Scoped: it
        // memoizes the impersonated user's Twitch moderated list for one request.
        services.AddScoped<
            Application.Contracts.Authorization.IActAsMembershipOverlay,
            Identity.ActAsMembershipOverlay
        >();
        // The owner's "View as" ceiling for one request (X-View-As header); the resolver caps the level with it.
        services.AddScoped<IViewAsScope, HttpViewAsScope>();

        // Twitch management snapshot builder (moderators + editors) — shared by the onboarding seed and the
        // periodic ManagementRoleReconcileService. Not an I<X>Service; scoped (composes IUserService + Helix).
        services.AddScoped<
            Application.Contracts.Authorization.ITwitchManagementSnapshotBuilder,
            Identity.TwitchManagementSnapshotBuilder
        >();

        // Twitch standing snapshot builder (subscribers + VIPs) — the Plane-A sibling, consumed by the periodic
        // CommunityStandingReconcileService. Not an I<X>Service; scoped (composes IUserService + Helix).
        services.AddScoped<
            Application.Contracts.Authorization.ITwitchStandingSnapshotBuilder,
            Identity.TwitchStandingSnapshotBuilder
        >();

        // Twitch identity resolver — the single seam translating tenant/user Guids ↔ Twitch string ids
        // (the invariant: Twitch never receives a Guid). Scoped: reads the per-request DbContext.
        services.AddScoped<ITwitchIdentityResolver, TwitchIdentityResolver>();
        services.AddScoped<ITwitchBotIdentity, TwitchBotIdentity>();

        // Chat platforms (BUILD slice 3 — the thin multi-platform seam): every send site keeps talking
        // to IChatProvider; the router selects the platform by the tenant channel's Channel.Provider.
        // Multi-bound platforms + the router are all scoped (DbContext + per-tenant token resolution).
        // The badge-send gate is a singleton: the per-channel "app-token send rejected" memory must
        // outlive one request so a channel without channel:bot / bot-mod doesn't pay a doomed extra
        // Helix call on every message.
        services.AddSingleton<IHelixBadgeSendGate, HelixBadgeSendGate>();
        // Singleton for the same reason: which channels Twitch refused the bot in outlives one request, so one
        // refusal raises one inbox notice instead of one per message.
        services.AddSingleton<
            Application.Chat.Services.IBotChatSendRefusalReporter,
            BotChatSendRefusalReporter
        >();
        // Live shared-chat session state (singleton): the shared-ban trust web's "active session"
        // precondition — fed by the shared_chat begin/update/end handlers, read at ban time.
        services.AddSingleton<ISharedChatSessionTracker, SharedChatSessionTracker>();
        // Recently removed chat lines (singleton, 2-minute window): the overlay push skips a line whose removal
        // notice or bot-side delete/ban got there first.
        services.AddSingleton<
            Application.Chat.Services.IRetractedChatRegistry,
            RetractedChatRegistry
        >();
        // Re-reads the session from Helix when the tracker is empty (a restart wipes it); scoped for the DbContext.
        services.AddScoped<ISharedChatSessionRestorer, SharedChatSessionRestorer>();
        // Outbound line shaping + pacing (S010): both singleton — the per-queue-key "last line sent"
        // memory and the token-bucket state must outlive the scoped ChatPlatformRouter created per request.
        services.AddSingleton<Application.Contracts.Chat.IOutboundChatShaper, OutboundChatShaper>();
        services.AddSingleton<
            Application.Contracts.Chat.IChatSendQueue,
            TokenBucketChatSendQueue
        >();
        services.AddScoped<IChatPlatform, HelixChatProvider>();
        services.AddScoped<IChatPlatform, YouTubeChatPlatform>();
        services.AddScoped<IChatPlatform, KickChatPlatform>();
        services.AddScoped<IPlatformModeratorRoster, YouTubeModeratorRoster>();
        // Who the unified router can make a moderator; Kick has no API for it, so it has none.
        services.AddScoped<IPlatformModeratorAdder, TwitchModeratorAdder>();
        services.AddScoped<IPlatformModeratorAdder, YouTubeModeratorRoster>();
        // ChatPlatformRouter implements IChatProvider (tenant-keyed), IInboundOriginModerator and IInboundOriginChatSender
        // (S021 — explicit-provider-keyed, for replying on the SAME platform an inbound message arrived
        // on). Registered once as itself and forwarded to both interfaces so the two share one scoped
        // instance — and therefore one provider/bot-line-prefix cache per request — rather than two
        // independently-caching routers.
        services.AddScoped<ChatPlatformRouter>();
        services.AddScoped<IChatProvider>(sp => sp.GetRequiredService<ChatPlatformRouter>());
        services.AddScoped<Application.Chat.Services.IInboundOriginChatSender>(sp =>
            sp.GetRequiredService<ChatPlatformRouter>()
        );
        services.AddScoped<Application.Chat.Services.IInboundOriginModerator>(sp =>
            sp.GetRequiredService<ChatPlatformRouter>()
        );
        // One delivery point for an authored reply (chat, chat overlay, both, none). The overlay sender is a
        // no-op fallback; the API host replaces it with the hub-backed ChatOverlayLineSender.
        services.AddScoped<
            Application.Chat.Services.IChatOverlayLineSender,
            NullChatOverlayLineSender
        >();
        services.AddScoped<
            Application.Chat.Services.IChannelGatedEmoteDetector,
            ChannelGatedEmoteDetector
        >();
        services.AddScoped<Application.Chat.Services.IReplyDispatcher, ReplyDispatcher>();
        services.AddSingleton<
            Application.Chat.Services.IBotMessageTagLedger,
            BotMessageTagLedger
        >();

        // Kick transport + token custody (slice 3b-2c): the client is stateless HTTP over api.kick.com
        // (singleton); the token provider resolves the tenant's vaulted Kick connection and refreshes
        // with OAuth 2.1 rotation (scoped: DbContext + vault).
        services
            .AddHttpClient("kick")
            .AddHttpMessageHandler<BannableSpeechHandler>()
            .AddKickResilienceHandler();
        services.AddSingleton<IKickApiClient, KickApiClient>();
        services.AddScoped<IKickAccessTokenProvider, KickAccessTokenProvider>();

        // Kick chat READ (slice 3b-2c-2): the webhook signature verifier caches Kick's RSA key
        // process-wide (singleton); the ingest translates a verified chat.message.sent into the
        // canonical ChatMessageReceivedEvent (scoped: DbContext + bus). The subscription reconcile
        // worker (KickEventSubscriptionWorker) rides the AddHostedWorkers assembly scan.
        services.AddSingleton<IKickWebhookVerifier, KickWebhookVerifier>();
        // Shared by the send and the webhook, so the bot knows its own lines when they come back.
        services.AddSingleton<KickSentLines>();
        services.AddScoped<KickBotLines>();
        services.AddScoped<IKickWebhookIngest, KickWebhookIngest>();

        // Giveaways (giveaways.md §7): IGiveawayService / IGiveawayCodePoolService bind by the
        // I<X>Service convention; the per-winner fulfillment seam is registered explicitly (scoped:
        // DbContext + ledger + pipeline engine + whisper + protector).
        services.AddScoped<Giveaways.IGiveawayFulfillment, Giveaways.GiveawayFulfillment>();

        // Media share (media-share.md §6): IMediaShareService binds by the I<X>Service convention; the
        // source resolver (URL parse + Twitch/YouTube metadata) is not an I<X>Service, so it's explicit.
        services.AddScoped<
            Application.MediaShare.Services.IMediaSourceResolver,
            MediaShare.MediaSourceResolver
        >();

        // Channel-ops seam (slice 3b — the IPlatformApi third of the platform trio): stream-metadata
        // writes route by Channel.Provider exactly like chat. Same scoping rationale as above.
        services.AddScoped<IPlatformApi, TwitchPlatformApi>();
        services.AddScoped<IPlatformApi, YouTubePlatformApi>();
        services.AddScoped<IPlatformApi, KickPlatformApi>();
        services.AddScoped<IPlatformChannelApi, PlatformApiRouter>();

        // The live YouTube chat session per YouTube tenant — written by the poll worker on go-live/
        // offline, read by the YouTube send path. Process-wide state, so a singleton.
        services.AddSingleton<IYouTubeLiveChatSessionRegistry, YouTubeLiveChatSessionRegistry>();

        // ── Twitch EventSub (twitch-eventsub §7) ─────────────────────────────
        // Per-topic create facts (condition/version/token-owner) — pure, singleton.
        services.AddSingleton<IEventSubConditionBuilder, EventSubConditionBuilder>();

        // Typed fan-out (§3.7): one IEventSubEventTranslator per subscription type, auto-discovered (drop a file
        // → it is live next boot, no DI list to edit), indexed by the singleton registry the dispatcher resolves.
        // One returning subscriber is one act: a resub message takes over the held sub (SubscriptionActPairing).
        services.AddSingleton(sp => new SubscriptionActPairing(
            sp.GetRequiredService<TimeProvider>(),
            SubscriptionActPairing.LiveWindow,
            sp.GetRequiredService<DetachedWork>()
        ));
        services.AddImplementationsOf<IEventSubEventTranslator>(
            infrastructure,
            ServiceLifetime.Singleton
        );
        services.AddSingleton<IEventSubTranslatorRegistry, EventSubTranslatorRegistry>();

        // Second-layer dedupe guard (S-DUPE): the claim is persisted (IdempotencyKeys), not held in an
        // in-process cache, so it is visible across BOTH processes a zero-downtime deploy always runs
        // (scripts/switchover.ps1 overlaps the incoming and outgoing colour) — not just across scopes in one
        // process. Scoped to match its IApplicationDbContext dependency (a singleton here would capture a
        // disposed scoped DbContext on the second call).
        services.AddScoped<IDuplicateNotificationSuppressor, DuplicateNotificationSuppressor>();

        // The notification dispatcher is the single dedupe + journal + fan-out path both transports call.
        // Scoped: journals via the scoped IEventJournal (DbContext + IUnitOfWork).
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();

        // Transport is profile-selected (scaling-qos §6). Self-host/lite → WebSocket (ClientWebSocket).
        // The SaaS conduit+webhook transport and its EventSubWebhookController / IWebhookSignatureVerifier are
        // DEFERRED — they depend on the SaaS deployment-profile axis + conduit provisioner that do not exist
        // yet (the seam IEventSubTransport admits the second impl additively, no rewrite). Self-host is the
        // only profile today, so the WebSocket transport is wired unconditionally.
        services.AddSingleton<IWebSocketChannelFactory, ClientWebSocketChannelFactory>();
        services.AddSingleton<WebSocketEventSubTransport>();
        services.AddSingleton<IEventSubTransport>(sp =>
            sp.GetRequiredService<WebSocketEventSubTransport>()
        );
        // A viewer reading an off-bot channel rides the same transport on its own session and sink.
        services.AddSingleton<IViewerEventSubSessions>(sp =>
            sp.GetRequiredService<WebSocketEventSubTransport>()
        );
        // A moderator reads the channels they moderate on their own token; the frames join the bot pipeline.
        services.AddSingleton<ModeratorChatCoordinator>(sp =>
            new(
                sp.GetRequiredService<IViewerEventSubSessions>(),
                sp.GetRequiredService<TwitchEventSubHostedService>(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ModeratorChatCoordinator>>(),
                sp.GetRequiredService<TimeProvider>()
            )
        );
        services.AddSingleton<Application.Chat.Services.IModeratorChatReaders>(sp =>
            sp.GetRequiredService<ModeratorChatCoordinator>()
        );
        services.AddSingleton<Application.Chat.Services.IExternalChatRelay, ExternalChatRelay>();
        // The hub-backed pusher lives in NomNomzBot.Api and replaces this fallback (registered after AddInfrastructure).
        services.TryAddSingleton<
            Application.Chat.Services.IExternalChatPush,
            UnavailableExternalChatPush
        >();
        services.AddSingleton<EventSubOutageLedger>();

        // The conduit + shard owner behind the zero-downtime blue/green handover (twitch-eventsub §10).
        // Inert without an app secret: EnsureConduitAsync then fails no_token and the per-owner sessions stay.
        // Opt-in via EventSub:Conduits:Enabled until the blue/green takeover is proven against live Twitch: the
        // first conduit deploy (2026-09-29) left the bot deaf for 18 minutes. Unregistered, the hosted service
        // never enters conduit mode and the per-owner WebSocket sessions carry everything.
        if (configuration.GetValue<bool>("EventSub:Conduits:Enabled"))
            services.AddSingleton<
                IEventSubConduitShardCoordinator,
                EventSubConduitShardCoordinator
            >();

        // Reconnect gap backfill (twitch-eventsub §7): sweeps redemptions + follows for the window a dropped
        // WebSocket session silently missed, deterministically deduped, then replayed through the ordinary
        // IEventBus path. Scoped — touches the scoped Helix sub-clients and the scoped journal.
        services.AddScoped<IEventSubGapBackfillService, EventSubGapBackfillService>();

        // The lifecycle host: one instance behind ITwitchEventSubService + IEventSource + IHostedService.
        services.AddSingleton<TwitchEventSubHostedService>();
        services.AddSingleton<ITwitchEventSubService>(sp =>
            sp.GetRequiredService<TwitchEventSubHostedService>()
        );
        services.AddSingleton<IEventSubHandoverReadiness>(sp =>
            sp.GetRequiredService<TwitchEventSubHostedService>()
        );
        services.AddSingleton<IEventSource>(sp =>
            sp.GetRequiredService<TwitchEventSubHostedService>()
        );
        // The chat-ingest lease doubles as the blue/green "which instance is active" signal.
        services.AddSingleton<IActiveInstanceGate>(sp =>
            sp.GetRequiredService<TwitchEventSubHostedService>()
        );
        services.AddHostedService(sp => sp.GetRequiredService<TwitchEventSubHostedService>());
        // Registered AFTER the EventSub host on purpose: hosted services stop in reverse order, so the
        // "going offline" probe runs while a blue/green successor still holds its standby claim.
        services.AddHostedService<BotShutdownAnnouncementService>();

        // ── Event store (event-store §7) ─────────────────────────────────────
        // Journal, allocator, subscriber, projection runner all touch the DbContext / IUnitOfWork (scoped).
        // The upcaster registry is pure over the singleton upcaster set (singleton). EventJournalRepository is
        // self-registered scoped by AddRepositoriesByConvention above (it derives from GenericRepository<T>).
        services.AddScoped<
            Application.Contracts.EventStore.ITenantSequenceAllocator,
            EventStore.TenantSequenceAllocator
        >();
        services.AddScoped<
            Application.Contracts.EventStore.IEventJournal,
            EventStore.EventJournalService
        >();
        // No-op fallback; the API host replaces it with the hub-backed EventJournalChangeNotifier.
        services.AddSingleton<
            Application.Contracts.EventStore.IEventJournalChangeNotifier,
            EventStore.NullEventJournalChangeNotifier
        >();
        // Journal payload-encryption seam (gdpr-crypto §3.4): seals PII-bearing payloads under the subject DEK on
        // append, opens them on read. Scoped — composes the scoped ISubjectKeyService (DbContext-backed registry).
        services.AddScoped<
            Application.Contracts.EventStore.IEventPayloadProtector,
            EventStore.EventPayloadProtector
        >();
        services.AddScoped<
            Application.Contracts.EventStore.IEventStoreSubscriber,
            EventStore.EventStoreSubscriber
        >();
        // The acting principal of a change (person, API key or system). Singleton: it only reads the request
        // claims and the ambient sanction, and the singleton event bus decorator reads it on the publishing flow.
        services.AddSingleton<
            Application.Contracts.EventStore.IJournalActorAccessor,
            EventStore.JournalActorAccessor
        >();
        services.AddScoped<
            Application.Contracts.EventStore.IProjectionRunner,
            EventStore.ProjectionRunner
        >();
        services.AddSingleton<
            Application.Contracts.EventStore.IEventUpcasterRegistry,
            EventStore.EventUpcasterRegistry
        >();

        // EventType → CLR type lookup for replay (a closed reflection scan over NomNomzBot.Domain only, built
        // once — see DomainEventTypeRegistry's own doc comment for why this is safe against a crafted import).
        // ImportReplayProjection itself is auto-discovered by the AddImplementationsOf<IProjection> scan above.
        services.AddSingleton<EventStore.DomainEventTypeRegistry>();

        // Owner-gated legacy backfill — imports the legacy NoMercy bot's channel history onto the journal and
        // rebuilds projections from it. The locator (which legacy file to read) is a stateless seam; the service
        // composes the importer + projection runner.
        services.AddSingleton<
            EventStore.LegacyImport.ILegacyDatabaseLocator,
            EventStore.LegacyImport.DefaultLegacyDatabaseLocator
        >();
        services.AddScoped<Analytics.ChannelEventActorBackfill>();
        services.AddScoped<
            Application.Contracts.EventStore.ILegacyChannelImportService,
            EventStore.LegacyImport.LegacyChannelImportService
        >();

        return services;
    }

    /// <summary>
    /// Every save of a pipeline, or of something that starts one, passes the broadcast guard: what is saved later
    /// runs with no person behind it. A new service that saves a pipeline id belongs in this list.
    /// </summary>
    private static void AddBroadcastGuardedSaves(this IServiceCollection services)
    {
        services.AddScoped<Obs.BroadcastPipelineGuard>();
        services.AddGuarded<IPipelineService, PipelineService, BroadcastGuardedPipelineService>();
        services.AddGuarded<ICommandService, CommandService, BroadcastGuardedCommandService>();
        services.AddGuarded<
            IChatTriggerService,
            ChatTriggerService,
            BroadcastGuardedChatTriggerService
        >();
        services.AddGuarded<
            ITimerManagementService,
            TimerManagementService,
            BroadcastGuardedTimerManagementService
        >();
        services.AddGuarded<
            IEventResponseService,
            EventResponseService,
            BroadcastGuardedEventResponseService
        >();
        services.AddGuarded<
            IScheduledPipelineService,
            ScheduledPipelineService,
            BroadcastGuardedScheduledPipelineService
        >();
        services.AddGuarded<
            Application.Rewards.Services.IRewardService,
            Rewards.RewardService,
            Rewards.BroadcastGuardedRewardService
        >();
        services.AddGuarded<
            Application.Economy.Services.ICatalogService,
            Economy.CatalogService,
            Economy.BroadcastGuardedCatalogService
        >();
        services.AddGuarded<
            Application.Giveaways.Services.IGiveawayService,
            Giveaways.GiveawayService,
            Giveaways.BroadcastGuardedGiveawayService
        >();
        services.AddGuarded<
            IChatFilterService,
            ChatFilterService,
            BroadcastGuardedChatFilterService
        >();
        services.AddGuarded<
            Application.Contracts.Webhooks.IInboundWebhookEndpointService,
            InboundWebhookEndpointService,
            BroadcastGuardedInboundWebhookEndpointService
        >();
        services.AddGuarded<
            Application.AutomationApi.Services.IAutomationApiTokenService,
            AutomationApi.AutomationApiTokenService,
            AutomationApi.BroadcastGuardedAutomationApiTokenService
        >();
    }

    /// <summary>
    /// Music is one per streamer: each of these runs on the main channel, whichever linked channel asks.
    /// </summary>
    internal static void AddMainChannelMusic(this IServiceCollection services)
    {
        services.AddScoped<MainChannel>();
        services.AddGuarded<
            Application.Music.Services.IMusicService,
            MusicService,
            MainChannelMusicService
        >();
        services.AddGuarded<
            Application.Music.Services.IMusicConfigService,
            MusicConfigService,
            MainChannelMusicConfigService
        >();
        services.AddGuarded<
            Application.Music.Services.IBlockedTrackService,
            BlockedTrackService,
            MainChannelBlockedTrackService
        >();
        services.AddGuarded<
            Application.Music.Services.IMusicHistoryReader,
            MusicHistoryReader,
            MainChannelMusicHistoryReader
        >();
        services.AddGuarded<
            Application.Music.Services.ISongRequestQueueEditor,
            SongRequestQueueEditor,
            MainChannelSongRequestQueueEditor
        >();
        services.AddGuarded<
            Application.Music.Services.ISongRequestIntakeService,
            SongRequestIntakeService,
            MainChannelSongRequestIntakeService
        >();
    }

    // No factory: the container cannot look inside one, so a service that needs itself would hang the start.
    internal static void AddGuarded<TService, TInner, TGuard>(this IServiceCollection services)
        where TService : class
        where TInner : class, TService
        where TGuard : class, TService
    {
        services.AddKeyedScoped<TService, TInner>(Obs.BroadcastPipelineGuard.Unguarded);
        services.AddScoped<TService, TGuard>();
    }

    /// <summary>
    /// Binds every Infrastructure service impl to its I&lt;X&gt;Service interface (scoped). Singletons,
    /// deployment-variant and special-construction interfaces stay explicit in <see cref="AddInfrastructure"/>
    /// and are excluded here so the scan never picks a wrong binding. Ambiguity (two impls of one interface)
    /// throws at build time, the DeploymentProfile case.
    /// </summary>
    public static IServiceCollection AddInfrastructureServicesByConvention(
        this IServiceCollection services
    )
    {
        return services.AddServicesByConvention(
            typeof(DependencyInjection).Assembly,
            ServiceLifetime.Scoped,
            typeof(IJwtTokenService), // singleton crypto
            typeof(ICacheService), // deployment-variant: Redis vs in-memory (ambiguity)
            typeof(ITtsService), // singleton — stateful TTS queues
            typeof(IHeldTextService), // required by every reward handler host
            typeof(ITtsConfigService), // the main-channel service wraps these two, see AddInfrastructure
            typeof(Application.Contracts.Tts.ITtsDispatchService),
            // The broadcast guard wraps these: see AddBroadcastGuardedSaves.
            typeof(IPipelineService),
            typeof(ICommandService),
            typeof(IChatTriggerService),
            typeof(ITimerManagementService),
            typeof(IEventResponseService),
            typeof(IScheduledPipelineService),
            typeof(Application.Rewards.Services.IRewardService),
            typeof(Application.Economy.Services.ICatalogService),
            typeof(Application.Giveaways.Services.IGiveawayService),
            typeof(IChatFilterService),
            typeof(Application.Contracts.Webhooks.IInboundWebhookEndpointService),
            typeof(Application.AutomationApi.Services.IAutomationApiTokenService),
            // The main channel wraps these: see AddMainChannelMusic.
            typeof(Application.Music.Services.IMusicService),
            typeof(Application.Music.Services.IMusicConfigService),
            typeof(Application.Music.Services.IBlockedTrackService),
            typeof(Application.Music.Services.ISongRequestIntakeService),
            typeof(ITwitchEventSubService), // singleton + hosted (shared TwitchEventSubHostedService instance)
            typeof(ISubjectKeyService), // crypto envelope — wired explicitly below
            typeof(IDeploymentProfileService), // singleton — boot detector + Current accessor (wired explicitly above)
            typeof(Application.Chat.Services.IChatColorAssignmentService), // singleton — the dev-catalog sample stub is a second impl
            typeof(Application.Chat.Services.IChatRelayAccountService) // singleton — the Twitch translator (singleton) asks it per line
        );
    }

    /// <summary>
    /// Discovers <see cref="IEventHandler{TEvent}"/> implementations in <paramref name="assembly"/>
    /// (e.g. the Api layer's hub broadcasters) and registers them scoped, via the same
    /// assembly-scan convention used for the Infrastructure handlers (backend-structure §4).
    /// </summary>
    public static IServiceCollection AddEventHandlersFromAssembly(
        this IServiceCollection services,
        Assembly assembly
    )
    {
        return services.AddOpenGenericHandlers(
            assembly,
            typeof(IEventHandler<>),
            ServiceLifetime.Scoped
        );
    }
}

/// <summary>
/// Service for running EF Core migrations at startup (development only).
/// </summary>
public interface IDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken);

    /// <summary>The migration ids not yet applied to the database, in the order they would apply.</summary>
    Task<IReadOnlyList<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken);
}

public sealed class DatabaseMigrator(AppDbContext dbContext) : IDatabaseMigrator
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await dbContext.Database.MigrateAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetPendingMigrationsAsync(
        CancellationToken cancellationToken
    )
    {
        return [.. await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)];
    }
}
