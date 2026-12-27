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

using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Twitch identity/login + bot OAuth (identity-auth §3.1). Builds the Twitch authorize URLs, exchanges the
/// code, upserts the <c>User</c> (and the owning <c>Channel</c> tenant root on first login) keyed by
/// <see cref="Guid"/> with the Twitch ids in attribute columns, vaults the Twitch tokens via
/// <see cref="IIntegrationTokenVault"/> (no flat <c>Service</c> row), opens a session via
/// <see cref="ISessionService"/>, and issues the platform JWT. The bot flows manage the shared/custom
/// <c>BotAccount</c> + per-channel <c>ChannelBotAuthorization</c>.
/// </summary>
public sealed class AuthService : IAuthService
{
    private const string PlatformBotProvider = AuthEnums.IntegrationProvider.Twitch + "_bot";

    private const string TwitchProvider = AuthEnums.IntegrationProvider.Twitch;

    private readonly IApplicationDbContext _db;
    private readonly ITwitchAuthService _twitchAuth;
    private readonly ITwitchDeviceCodeService _deviceCode;
    private readonly IIntegrationTokenVault _vault;
    private readonly ISessionService _sessions;
    private readonly ISessionRevocationService _sessionRevocation;
    private readonly IEventBus _eventBus;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly HttpClient _http;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuthService> _logger;
    private readonly string _baseUrl;

    // Twitch user id of the account to promote to platform admin on login (§12 first-admin bootstrap).
    private readonly string? _initialAdminTwitchId;

    // Self-host makes the first onboarded account the platform admin (the owner IS the admin); SaaS does not.
    private readonly bool _isSelfHost;

    // D2 bootstrap fix: mints the IamPrincipal + platform-super-admin role assignment on promotion.
    // Extracted to NomNomzBot.Infrastructure.Identity.PlatformOwnerPrincipalMinter so
    // IamPrincipalBackfillSeeder can reuse the identical, idempotent row-building logic for pre-existing
    // IsPlatformPrincipal users that predate this fix — never duplicated.
    private readonly IPlatformOwnerPrincipalMinter _principalMinter;

    // A channel's own (white-label) bot is a plan feature: the tier's AllowsCustomBotName decides it.
    private readonly IBillingTierService _billingTiers;

    // SelfHostLite is single-streamer: a second login attaches to the existing channel instead of creating one.
    private readonly DeploymentMode _deploymentMode;

    // Progressive scopes (identity-auth §3.4a; CLAUDE.md "Progressive scopes"): a fresh streamer login must
    // NOT request the whole catalogue up front — a 79-scope, 2301-char authorize URL made Twitch's own
    // upstream 502 (oversized authorize request), not a scope the code got wrong. This is the base grant a
    // login/device-code start actually requests: identity + the two scopes basic chat operation cannot work
    // without at all (the self-host single-account fallback where the streamer's own account IS the bot).
    // Every other scope — every Helix-gated feature (TwitchScopeRegistry.AllDeclaredScopes) and every
    // EventSub-only residual (TwitchScopeRegistry.ResidualEventSubScopes) — is requested on demand: reactively
    // via ScopeNotificationService.RecordMissingScopeAsync (a live 403), or proactively via the dashboard's
    // "N more permissions" banner (GetMissingScopesAsync) and its one-click additive re-grant
    // (BuildRegrantScopeSetAsync → StartTwitchDeviceLoginForScopesAsync), which never forces a logout.
    private readonly string[] _requiredScopes;

    private static readonly string[] BotScopes =
    [
        "user:read:chat",
        "user:write:chat",
        // The chatbot badge: a send on the platform's APP access token earns the bot its badge only when the
        // bot account has granted `user:bot`. With it (and bot-is-mod, which BotJoinOnOnboardingHandler ensures)
        // HelixChatProvider rides the badge-bearing app token; without it, it falls back to this user token.
        "user:bot",
        "chat:read",
        "chat:edit",
        // The bot's own whisper inbox: user.whisper.message is a bot-owned EventSub topic riding the bot's
        // token, so the scope must be granted on THIS identity — the streamer-side grant above only covers
        // the single-account self-host. Without it the platform-plane subscribe 403s (that one topic only).
        "user:read:whispers",
        // Answering a whisper: Send Whisper signs as the bot's own token. A bot signed in before this scope
        // existed gets the existing missing-scope card (additive re-grant), never a logout.
        "user:manage:whispers",
    ];

    public AuthService(
        IApplicationDbContext db,
        ITwitchAuthService twitchAuth,
        ITwitchDeviceCodeService deviceCode,
        IIntegrationTokenVault vault,
        ISessionService sessions,
        ISessionRevocationService sessionRevocation,
        IEventBus eventBus,
        ISystemCredentialsProvider credentials,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        DeploymentContext deploymentContext,
        TimeProvider timeProvider,
        TwitchScopeRegistry scopeRegistry,
        IPlatformOwnerPrincipalMinter principalMinter,
        IBillingTierService billingTiers,
        ILogger<AuthService> logger
    )
    {
        _billingTiers = billingTiers;
        _db = db;
        _twitchAuth = twitchAuth;
        _deviceCode = deviceCode;
        _vault = vault;
        _sessions = sessions;
        _sessionRevocation = sessionRevocation;
        _eventBus = eventBus;
        _credentials = credentials;
        _http = httpClientFactory.CreateClient("twitch-auth");
        _timeProvider = timeProvider;
        _principalMinter = principalMinter;
        _logger = logger;
        _baseUrl = configuration["App:BaseUrl"] ?? "http://localhost:5080";
        _initialAdminTwitchId = configuration["App:InitialAdminTwitchId"];
        _isSelfHost = deploymentContext.IsSelfHost;
        _deploymentMode = deploymentContext.Mode;

        // The base streamer LOGIN grant is intentionally minimal (see MinimalLoginScopes above) — the full
        // catalogue (scopeRegistry.FullCatalogue) is requested on demand instead, never up front.
        _requiredScopes = TwitchLoginScopes.For(TwitchLoginRole.Broadcaster);
    }

    // ─── User OAuth ──────────────────────────────────────────────────────────

    public async Task<Result<string>> GetTwitchOAuthUrl(
        TwitchLoginRole role,
        string? state = null,
        string? baseUrl = null,
        Guid? broadcasterHint = null,
        CancellationToken cancellationToken = default,
        Guid? userHint = null
    ) =>
        await BuildAuthorizeUrlAsync(
            await RequestedLoginScopesAsync(role, broadcasterHint, userHint, cancellationToken),
            state,
            baseUrl,
            // A streamer or moderator always sees Twitch's account picker, so a browser that is still
            // signed in as another Twitch account never silently signs the wrong one in.
            forceVerify: role is TwitchLoginRole.Broadcaster or TwitchLoginRole.Moderator,
            cancellationToken
        );

    private async Task<string[]> RequestedLoginScopesAsync(
        TwitchLoginRole role,
        Guid? broadcasterHint,
        Guid? userHint,
        CancellationToken ct
    )
    {
        if (role == TwitchLoginRole.Broadcaster)
            return broadcasterHint switch
            {
                { } channel => await WidenedStreamerScopesAsync(channel, ct),
                _ => TwitchLoginScopes.For(role),
            };

        // A plain sign-in stores no token, so it has no earlier grant to keep.
        if (role == TwitchLoginRole.Person)
            return TwitchLoginScopes.For(role);

        return userHint switch
        {
            { } person => await WidenedPersonalScopesAsync(role, person, ct),
            _ => TwitchLoginScopes.For(role),
        };
    }

    /// <summary>
    /// A viewer or moderator sign-in asks the role's scopes plus every scope the person's own personal
    /// Twitch connection holds, so signing in again never narrows that grant. Rows match by the person's
    /// Twitch account id, so a null-channel connection of another account (the platform bot an admin
    /// connected) never lends its scopes, and a channel connection is never read.
    /// </summary>
    private async Task<string[]> WidenedPersonalScopesAsync(
        TwitchLoginRole role,
        Guid userId,
        CancellationToken ct
    )
    {
        SortedSet<string> union = new(
            TwitchLoginScopes.For(role),
            StringComparer.OrdinalIgnoreCase
        );

        string? twitchUserId = await _db
            .Users.Where(u => u.Id == userId)
            .Select(u => u.TwitchUserId)
            .FirstOrDefaultAsync(ct);
        if (twitchUserId is null)
            return [.. union];

        List<List<string>> held = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.BroadcasterId == null
                && c.Provider == TwitchProvider
                && c.DeletedAt == null
                && c.ProviderAccountId == twitchUserId
            )
            .Select(c => c.Scopes)
            .ToListAsync(ct);
        foreach (string scope in held.SelectMany(scopes => scopes))
            union.Add(scope);

        return [.. union];
    }

    /// <summary>
    /// The ADDITIVE streamer scope set for a known channel: <c>base ∪ currently-granted ∪ recorded-missing</c>.
    /// This is what makes the redirect re-auth equivalent to the device-code re-grant
    /// (<c>BuildRegrantScopeSetAsync</c>): a runtime-detected gap outside the base set still gets requested,
    /// and an extra scope the connection already holds (e.g. <c>user:bot</c> on a single-account self-host) is
    /// re-consented rather than silently dropped by the narrower base list. Deliberately NOT the full
    /// catalogue (<see cref="TwitchScopeRegistry.FullCatalogue"/>, ~79 scopes) — that is what made a fresh
    /// login's authorize URL 502 on Twitch's end (<see cref="_requiredScopes"/>'s own doc comment); this GET
    /// redirect must stay short for the same reason, so it only widens by what's ACTUALLY been recorded
    /// missing, never every proactively-detected-but-unexercised gap. A scope the code needs but has never hit
    /// a live 403 for (e.g. a feature that was never called) stays invisible here by design — the caller must
    /// fall back to the device-code re-grant (unbounded scope count, no GET URL) to close those; see
    /// IntegrationsController.regrantScopesInner's isWeb branch on the frontend.
    /// </summary>
    private async Task<string[]> WidenedStreamerScopesAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        SortedSet<string> union = new(_requiredScopes, StringComparer.OrdinalIgnoreCase);

        List<string>? granted = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.BroadcasterId == broadcasterId
                && c.Provider == AuthEnums.IntegrationProvider.Twitch
                && c.DeletedAt == null
            )
            .Select(c => c.Scopes)
            .FirstOrDefaultAsync(ct);
        foreach (string scope in granted ?? [])
            union.Add(scope);

        List<string> recordedGaps = await _db
            .ChannelMissingScopes.Where(m => m.BroadcasterId == broadcasterId)
            .Select(m => m.Scope)
            .ToListAsync(ct);
        foreach (string scope in recordedGaps)
            union.Add(scope);

        return [.. union];
    }

    public async Task<Result<AuthResultDto>> HandleTwitchCallbackAsync(
        OAuthCallbackDto callback,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    )
    {
        string redirectUri = callback.RedirectUri ?? $"{_baseUrl}/api/v1/auth/twitch/callback";
        TokenResult? tokens = await _twitchAuth.ExchangeCodeAsync(
            callback.Code,
            redirectUri,
            cancellationToken
        );
        if (tokens is null)
            return Result.Failure<AuthResultDto>(
                "Failed to exchange authorization code.",
                "TOKEN_EXCHANGE_FAILED"
            );

        return await EstablishStreamerSessionAsync(tokens, context, cancellationToken);
    }

    /// <summary>
    /// Turn already-acquired streamer tokens into a live session: fetch the Twitch user, upsert the User +
    /// owning Channel, run the first-admin bootstrap, vault the tokens, fire the registration/onboarded events,
    /// and open a session + issue the JWT. Shared by the auth-code callback and the Device Code Flow poll, so
    /// both logins converge here. The connection is stamped with the client id alone — no secret, the only
    /// credential the no-secret device login has.
    /// </summary>
    private async Task<Result<AuthResultDto>> EstablishStreamerSessionAsync(
        TokenResult tokens,
        AuthContextDto context,
        CancellationToken cancellationToken
    )
    {
        TwitchUserInfo? twitchUser = await GetUserFromTokenAsync(
            tokens.AccessToken,
            cancellationToken
        );
        if (twitchUser is null)
            return Result.Failure<AuthResultDto>(
                "Failed to fetch Twitch user info.",
                "USER_FETCH_FAILED"
            );

        (User user, bool isNewUser) = await UpsertTwitchUserAsync(twitchUser, cancellationToken);

        // Best-effort chat color sync (design-system §2): populate User.Color so the dashboard can derive the
        // dynamic accent from the streamer's Twitch chat color. Failures are swallowed — the login must still
        // succeed even when the /helix/chat/color call is unavailable or the scope is not yet granted.
        string? chatColor = await GetChatColorFromTokenAsync(
            tokens.AccessToken,
            twitchUser.Id,
            cancellationToken
        );
        if (chatColor is not null)
            user.Color = chatColor;

        return await FinishStreamerSessionAsync(
            user,
            isNewUser,
            twitchUser,
            tokens,
            context,
            cancellationToken
        );
    }

    // ─── Viewer login (identity only) ────────────────────────────────────────

    /// <summary>
    /// The sign-in of a viewer, a moderator or a plain person: writes their own User row and opens a session.
    /// It never creates or onboards a channel. A plain person's token is not stored.
    /// </summary>
    public async Task<Result<AuthResultDto>> HandleTwitchViewerCallbackAsync(
        OAuthCallbackDto callback,
        AuthContextDto context,
        CancellationToken cancellationToken = default,
        Guid? arrivingUserId = null,
        Guid? arrivingChannelId = null,
        TwitchLoginRole role = TwitchLoginRole.Viewer
    )
    {
        string redirectUri = callback.RedirectUri ?? $"{_baseUrl}/api/v1/auth/twitch/callback";
        TokenResult? tokens = await _twitchAuth.ExchangeCodeAsync(
            callback.Code,
            redirectUri,
            cancellationToken
        );
        if (tokens is null)
            return Result.Failure<AuthResultDto>(
                "Failed to exchange authorization code.",
                "TOKEN_EXCHANGE_FAILED"
            );

        return await EstablishPersonalSessionAsync(
            tokens,
            role,
            context,
            arrivingUserId,
            arrivingChannelId,
            cancellationToken
        );
    }

    // Every sign-in that is not a streamer's: the person's own row and a session, never a new channel.
    private async Task<Result<AuthResultDto>> EstablishPersonalSessionAsync(
        TokenResult tokens,
        TwitchLoginRole role,
        AuthContextDto context,
        Guid? arrivingUserId,
        Guid? arrivingChannelId,
        CancellationToken cancellationToken
    )
    {
        TwitchUserInfo? twitchUser = await GetUserFromTokenAsync(
            tokens.AccessToken,
            cancellationToken
        );
        if (twitchUser is null)
            return Result.Failure<AuthResultDto>(
                "Failed to fetch Twitch user info.",
                "USER_FETCH_FAILED"
            );

        (User user, _) = await UpsertTwitchUserAsync(twitchUser, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        if (role != TwitchLoginRole.Person)
            await KeepLoginTokenAsync(null, user, twitchUser, tokens, cancellationToken);

        // A channel is kept only for the same person: a cookie of someone else never lends its channel.
        Guid? channelId = arrivingUserId == user.Id ? arrivingChannelId : null;
        if (channelId is null && role == TwitchLoginRole.Person)
            channelId = await _db.Channels.TwitchSignInChannelAsync(user.Id, cancellationToken);

        Result<SessionTokensDto> session = await _sessions.CreateSessionAsync(
            user.Id,
            channelId,
            context,
            cancellationToken
        );
        if (session.IsFailure)
            return session.WithValue<AuthResultDto>(null!);

        return Result.Success(AuthResults.Of(session.Value, user));
    }

    /// <summary>
    /// Saves a login's Twitch grant on a channel's connection. With no channel it is the person's own grant,
    /// bound to their account, so the composer sends as them (<c>TwitchTokenResolver.GetUserTokenAsync</c>).
    /// </summary>
    private async Task VaultTwitchTokenAsync(
        Guid? broadcasterId,
        User user,
        TwitchUserInfo twitchUser,
        TokenResult tokens,
        CancellationToken cancellationToken
    )
    {
        string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, cancellationToken);
        Result<IntegrationConnectionDto> connection = await _vault.UpsertConnectionAsync(
            new(
                broadcasterId,
                TwitchProvider,
                twitchUser.Id,
                twitchUser.Login,
                tokens.Scopes,
                clientId,
                IsByok: false,
                user.Id,
                SettingsJson: null
            ),
            cancellationToken
        );
        if (connection.IsFailure)
            return;

        await _vault.StoreTokensAsync(
            connection.Value.Id,
            new(tokens.AccessToken, tokens.RefreshToken, AppToken: null, tokens.ExpiresAt),
            tokens.Scopes,
            cancellationToken
        );
    }

    /// <summary>Find or create the User for a Twitch account and refresh its live profile fields.</summary>
    private async Task<(User User, bool IsNew)> UpsertTwitchUserAsync(
        TwitchUserInfo twitchUser,
        CancellationToken cancellationToken
    )
    {
        bool isNewUser = false;
        User? user = await _db.Users.FirstOrDefaultAsync(
            u => u.TwitchUserId == twitchUser.Id,
            cancellationToken
        );
        if (user is null)
        {
            isNewUser = true;
            user = new()
            {
                TwitchUserId = twitchUser.Id,
                Platform = AuthEnums.Platform.Twitch,
                Username = twitchUser.Login,
                UsernameNormalized = twitchUser.Login.ToLowerInvariant(),
                DisplayName = twitchUser.DisplayName,
                ProfileImageUrl = twitchUser.ProfileImageUrl,
                BroadcasterType = twitchUser.BroadcasterType,
                Type = twitchUser.Type,
                AccountCreatedAt = twitchUser.AccountCreatedAt,
                Enabled = true,
            };
            _db.Users.Add(user);
        }
        else
        {
            user.Username = twitchUser.Login;
            user.UsernameNormalized = twitchUser.Login.ToLowerInvariant();
            user.DisplayName = twitchUser.DisplayName;
            user.ProfileImageUrl = twitchUser.ProfileImageUrl;
            user.Type = twitchUser.Type; // revocable — re-read live each login
            user.BroadcasterType = twitchUser.BroadcasterType; // "" again when affiliate is lost
            if (twitchUser.AccountCreatedAt is not null)
                user.AccountCreatedAt = twitchUser.AccountCreatedAt; // immutable Twitch fact
        }
        user.LastSeenAt = _timeProvider.GetUtcNow().UtcDateTime;

        // Keep the primary Twitch identity live + enriched from Helix (platform-identity §3.1).
        UserIdentity identity = await PrimaryIdentityWriter.EnsureAsync(
            _db,
            _timeProvider,
            user.Id,
            AuthEnums.Platform.Twitch,
            twitchUser.Id,
            twitchUser.Login,
            twitchUser.DisplayName,
            twitchUser.ProfileImageUrl,
            cancellationToken: cancellationToken
        );
        identity.LastLoginAt = user.LastSeenAt;

        return (user, isNewUser);
    }

    private async Task<Result<AuthResultDto>> FinishStreamerSessionAsync(
        User user,
        bool isNewUser,
        TwitchUserInfo twitchUser,
        TokenResult tokens,
        AuthContextDto context,
        CancellationToken cancellationToken
    )
    {
        // First-admin bootstrap (§12): the configured App:InitialAdminTwitchId match (any deployment), OR — on
        // self-host, where the owner IS the admin — the FIRST account to onboard when no platform principal
        // exists yet. No raw SQL, idempotent.
        bool anyPlatformPrincipalExists = await _db.Users.AnyAsync(
            u => u.IsPlatformPrincipal,
            cancellationToken
        );
        if (
            AdminBootstrap.ShouldPromote(
                user.IsPlatformPrincipal,
                _initialAdminTwitchId,
                user.TwitchUserId!,
                _isSelfHost,
                anyPlatformPrincipalExists
            )
        )
        {
            user.IsPlatformPrincipal = true;
            await MintPlatformOwnerPrincipalAsync(user.Id, cancellationToken);
            _logger.LogInformation(
                "Bootstrapped platform admin (self-host first owner or configured id): {TwitchUserId}",
                user.TwitchUserId
            );
        }

        await _db.SaveChangesAsync(cancellationToken);

        // Upsert the owning Channel (tenant root). A streamer's own channel = their Twitch user id.
        // SelfHostLite is single-streamer: a 2nd login reuses the existing owner's channel rather than
        // creating a second one. The new user's JWT will carry the owner's broadcasterId, giving them
        // viewer-level access to the single-channel dashboard.
        // A YouTube or Kick channel of the same streamer never stands in for the Twitch one.
        // A channel past its restore window is gone: the owner starts again as a new streamer.
        DateTime signedInAt = _timeProvider.GetUtcNow().UtcDateTime;
        await ExpiredChannels.ReleaseTwitchIdAsync(
            _db,
            twitchUser.Id,
            signedInAt,
            cancellationToken
        );
        DateTime expiredBefore = ChannelDeletionPolicy.DeletedBefore(signedInAt);
        IQueryable<Channel> twitchChannels = _db
            .Channels.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == AuthEnums.Platform.Twitch
                && (c.DeletedAt == null || c.DeletedAt > expiredBefore)
            );
        Channel? channel = await twitchChannels
            .Where(c => c.OwnerUserId == user.Id)
            .OrderByDescending(c => c.TwitchChannelId == twitchUser.Id)
            .ThenBy(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (channel is null && _deploymentMode == DeploymentMode.SelfHostLite)
            channel = await twitchChannels
                .OrderBy(c => c.CreatedAt)
                .FirstOrDefaultAsync(c => c.IsOnboarded, cancellationToken);

        if (channel is null)
        {
            channel = new()
            {
                OwnerUserId = user.Id,
                TwitchChannelId = twitchUser.Id,
                ExternalChannelId = twitchUser.Id,
                Name = twitchUser.Login,
                NameNormalized = twitchUser.Login.ToLowerInvariant(),
                DeploymentMode = await _db.ModeForNewChannelAsync(
                    _deploymentMode,
                    cancellationToken
                ),
            };
            await _db.FollowOwnerAsync(channel, signedInAt, cancellationToken);
            _db.Channels.Add(channel);
        }

        // The owner signing in installs the bot on their own channel — a brand-new one, or a moderator-mode
        // tenant a moderator opened before the owner ever signed in. The SelfHostLite fallback channel of a
        // different owner is never touched, and a deleted channel stays deleted: only a restore brings it back.
        if (channel.OwnerUserId == user.Id && channel.DeletedAt is null)
            await ChannelOnboardingWriter.OnboardAsync(
                _db,
                channel,
                twitchUser.DisplayName,
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken
            );
        await _db.SaveChangesAsync(cancellationToken);

        Guid broadcasterId = channel.Id;

        // The connection is stamped with the client id that owns it, so there must be one. Only the id is read:
        // the no-secret device login has no secret (this is the shipped public id or a BYOC override).
        string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, cancellationToken);
        if (string.IsNullOrWhiteSpace(clientId))
            return Result.Failure<AuthResultDto>(
                "Twitch client id is not configured.",
                "TWITCH_NOT_CONFIGURED"
            );

        // The channel's connection belongs to the channel's own Twitch account. Anyone else keeps their
        // token as their personal connection, and so does the owner of a deleted channel: that channel
        // holds no access until it is restored and connected again.
        bool opensOwnChannel =
            channel.TwitchChannelId == twitchUser.Id && channel.DeletedAt is null;
        await KeepLoginTokenAsync(
            opensOwnChannel ? broadcasterId : null,
            user,
            twitchUser,
            tokens,
            cancellationToken
        );

        if (isNewUser)
            await _eventBus.PublishAsync(
                new UserRegisteredEvent
                {
                    BroadcasterId = broadcasterId,
                    UserId = user.Id,
                    TwitchUserId = twitchUser.Id,
                    Username = twitchUser.Login,
                    Platform = AuthEnums.Platform.Twitch,
                },
                cancellationToken
            );

        // Re-published on EVERY successful streamer session — not just a brand-new channel. The auto-discovered
        // onboarding seed handlers (rewards, moderator roster, memberships, subscriber/VIP standing, channel
        // info, owner profile, event responses, banned-user import, bot mod-join, default commands, EventSub
        // subscribe) are all documented idempotent — the same guarantee OnboardedChannelSeedBackfillService
        // relies on to safely re-fire this event for every onboarded channel at startup — so re-auth of an
        // EXISTING channel is a safe repair path that keeps their seeded state in sync without a restart.
        // FIRE-AND-FORGET, deliberately: awaiting this made SIGNING IN take 13-19 seconds on the live box.
        // The handler set is a full repair sweep — rewards, moderator roster, memberships, standings, channel
        // info, banned-user import, bot mod-join, default commands and the EventSub subscribe of ~74 topics
        // (each failing one costing a round-trip) — and none of it is needed to hand the operator their
        // tokens. The session below depends only on state already committed above, so the login returns at
        // once and the repair completes behind it. Handler failures are logged, never propagated, and the
        // whole set is idempotent (it re-fires on every sign-in and at startup), so nothing is lost if a
        // handler dies mid-sweep.
        // Only the channel's own account sets off the sweep: the event names that person as the owner.
        if (opensOwnChannel)
            _eventBus.PublishFireAndForget(
                new ChannelOnboardedEvent
                {
                    BroadcasterId = broadcasterId,
                    OwnerUserId = user.Id,
                    TwitchChannelId = twitchUser.Id,
                    Name = twitchUser.Login,
                }
            );

        // Open a session + issue the rotating refresh token + access JWT.
        Result<SessionTokensDto> session = await _sessions.CreateSessionAsync(
            user.Id,
            broadcasterId,
            context,
            cancellationToken
        );
        if (session.IsFailure)
            return session.WithValue<AuthResultDto>(null!);

        _logger.LogInformation("User {UserId} authenticated via Twitch OAuth", user.Id);
        return Result.Success(AuthResults.Of(session.Value, user));
    }

    /// <summary>
    /// Saves the login's token on the channel's connection, or on the person's own when
    /// <paramref name="broadcasterId"/> is null. A plain re-login carries the login minimum only, so it never
    /// replaces a healthy grant of the same account that holds more.
    /// </summary>
    private async Task KeepLoginTokenAsync(
        Guid? broadcasterId,
        User user,
        TwitchUserInfo twitchUser,
        TokenResult tokens,
        CancellationToken cancellationToken
    )
    {
        IntegrationConnection? stored = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && (broadcasterId != null || c.ProviderAccountId == twitchUser.Id)
                    && c.Provider == AuthEnums.IntegrationProvider.Twitch
                    && c.DeletedAt == null,
                cancellationToken
            );
        if (
            broadcasterId is { } channelId
            && await LoginLeavesTwitchOffAsync(stored, channelId, tokens.Scopes, cancellationToken)
        )
        {
            _logger.LogInformation(
                "Twitch login for {BroadcasterId}: the channel disconnected Twitch, so it stays off",
                broadcasterId
            );
            return;
        }

        if (LoginTokenNarrowsStoredGrant(stored, twitchUser.Id, tokens.Scopes))
        {
            _logger.LogInformation(
                "Twitch login of {UserId} carries fewer scopes than the stored grant; the stored token is kept",
                user.Id
            );
            return;
        }

        await VaultTwitchTokenAsync(broadcasterId, user, twitchUser, tokens, cancellationToken);
    }

    /// <summary>
    /// A streamer who disconnected Twitch may still sign in with it. Such a login (the login minimum, nothing
    /// more) does not connect Twitch again; the reconnect on the Integrations page asks for more and does. With
    /// no other platform connected the login connects Twitch, so a channel is never left without one.
    /// </summary>
    private async Task<bool> LoginLeavesTwitchOffAsync(
        IntegrationConnection? stored,
        Guid broadcasterId,
        string[] tokenScopes,
        CancellationToken cancellationToken
    ) =>
        stored is { Status: AuthEnums.IntegrationStatus.Revoked }
        && !tokenScopes.Except(_requiredScopes, StringComparer.OrdinalIgnoreCase).Any()
        && await StreamingPlatformService.HasOtherPlatformAsync(
            _db,
            broadcasterId,
            AuthEnums.IntegrationProvider.Twitch,
            cancellationToken
        );

    private static bool LoginTokenNarrowsStoredGrant(
        IntegrationConnection? stored,
        string twitchAccountId,
        string[] tokenScopes
    ) =>
        stored is { Status: AuthEnums.IntegrationStatus.Connected }
        && (stored.ProviderAccountId is null || stored.ProviderAccountId == twitchAccountId)
        && stored.Scopes.Except(tokenScopes, StringComparer.OrdinalIgnoreCase).Any();

    /// <summary>
    /// D2 bootstrap fix: promoting a user to platform owner must mint a REAL <c>IamPrincipal</c> + a
    /// <c>platform-super-admin</c> role assignment, not just the <c>IsPlatformPrincipal</c> marker. Without
    /// this, <c>PlatformIamService</c> had nothing to attribute audited Plane-C writes to for the self-host
    /// owner, and deciding "is this SaaS" from "does any <c>IamPrincipal</c> row exist" meant creating a
    /// second principal (e.g. a service account) would flip a self-host deployment into default-deny and lock
    /// the owner out. Idempotent: re-running bootstrap for an already-minted owner adds neither a duplicate
    /// principal nor a duplicate assignment. Delegates the actual row-building to
    /// <see cref="IPlatformOwnerPrincipalMinter"/> (shared with the startup backfill seeder). Internal so
    /// NomNomzBot.Infrastructure.Tests can exercise it directly without driving the full Twitch login flow.
    /// </summary>
    internal Task MintPlatformOwnerPrincipalAsync(Guid userId, CancellationToken ct) =>
        _principalMinter.MintAsync(userId, ct);

    // ─── Device Code Flow login (no client secret) ─────────────────────────────

    // A login only proves who signs in, so it asks the login minimum in every mode. A returning streamer
    // keeps the full stored grant because EstablishStreamerSessionAsync never saves a narrower token over it.
    public Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginAsync(
        CancellationToken cancellationToken = default,
        TwitchLoginRole role = TwitchLoginRole.Broadcaster
    ) => StartDeviceLoginAsync(TwitchLoginScopes.For(role), cancellationToken);

    public Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginForScopesAsync(
        IReadOnlyList<string> scopes,
        CancellationToken cancellationToken = default
    )
    {
        if (scopes.Count == 0)
            return Task.FromResult(
                Result.Failure<DeviceCodeStartDto>("No scopes requested.", "NO_SCOPES")
            );
        return StartDeviceLoginAsync([.. scopes], cancellationToken);
    }

    public Task<Result<DeviceCodeStartDto>> StartBotDeviceLoginAsync(
        CancellationToken cancellationToken = default
    ) => StartDeviceLoginAsync(BotScopes, cancellationToken);

    public async Task<Result<DeviceCodeStartDto>> StartChannelBotDeviceLoginAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Result entitled = await RequireCustomBotEntitlementAsync(broadcasterId, cancellationToken);
        if (entitled.IsFailure)
            return entitled.WithValue<DeviceCodeStartDto>(null!);
        return await StartDeviceLoginAsync(BotScopes, cancellationToken);
    }

    private async Task<Result<DeviceCodeStartDto>> StartDeviceLoginAsync(
        string[] scopes,
        CancellationToken cancellationToken
    )
    {
        DeviceCodeResult? code = await _deviceCode.RequestDeviceCodeAsync(
            scopes,
            cancellationToken
        );
        if (code is null)
            return Result.Failure<DeviceCodeStartDto>(
                "Twitch client id is not configured.",
                "TWITCH_NOT_CONFIGURED"
            );

        int expiresIn = (int)(code.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;
        return Result.Success(
            new DeviceCodeStartDto(
                code.DeviceCode,
                code.UserCode,
                code.VerificationUri,
                code.Interval,
                expiresIn
            )
        );
    }

    public async Task<Result<DeviceLoginPollDto>> PollTwitchDeviceLoginAsync(
        string deviceCode,
        AuthContextDto context,
        CancellationToken cancellationToken = default,
        TwitchLoginRole role = TwitchLoginRole.Broadcaster
    )
    {
        DevicePollOutcome outcome = await _deviceCode.PollOnceAsync(
            deviceCode,
            TwitchLoginScopes.For(role),
            cancellationToken
        );
        if (outcome.Status != DevicePollStatus.Authorized || outcome.Tokens is null)
            return Result.Success(new DeviceLoginPollDto(MapPollStatus(outcome.Status)));

        Result<AuthResultDto> session = role switch
        {
            TwitchLoginRole.Broadcaster => await EstablishStreamerSessionAsync(
                outcome.Tokens,
                context,
                cancellationToken
            ),
            _ => await EstablishPersonalSessionAsync(
                outcome.Tokens,
                role,
                context,
                arrivingUserId: null,
                arrivingChannelId: null,
                cancellationToken
            ),
        };
        // Twitch already authorized this device code — from here the flow must never fall back to an HTTP
        // failure. The KMP poll loop tolerates any non-200 response silently for up to the code's full 30-
        // minute expiry window (a transient network blip must not abort a real approval), so a genuinely
        // terminal post-authorization failure (Helix user lookup down, DB write rejected, …) has to surface
        // as a terminal DeviceLoginStatus.Error poll result (still HTTP 200) instead — exactly like the
        // transport-level terminal statuses (expired/denied) already do. Without this, the operator approves
        // on twitch.tv and the dashboard just keeps showing "waiting for approval" forever.
        if (session.IsFailure)
        {
            _logger.LogWarning(
                "Device login authorized by Twitch but session establishment failed: {Error} ({Code})",
                session.ErrorMessage,
                session.ErrorCode
            );
            return Result.Success(new DeviceLoginPollDto(DeviceLoginStatus.Error));
        }

        return Result.Success(new DeviceLoginPollDto(DeviceLoginStatus.Authorized, session.Value));
    }

    public Task<Result<DeviceBotPollDto>> PollBotDeviceLoginAsync(
        string deviceCode,
        CancellationToken cancellationToken = default
    ) =>
        PollBotDeviceCoreAsync(
            deviceCode,
            (botUser, tokens, ct) => EstablishSharedBotAsync(botUser, tokens, ct),
            "shared",
            cancellationToken
        );

    public async Task<Result<DeviceBotPollDto>> PollChannelBotDeviceLoginAsync(
        Guid broadcasterId,
        string deviceCode,
        CancellationToken cancellationToken = default
    )
    {
        // Refused before Twitch is polled, so no token is ever issued to a channel whose plan lacks its own
        // bot. Terminal Error (HTTP 200), never a failure the poll loop would tolerate until the code expires.
        Result entitled = await RequireCustomBotEntitlementAsync(broadcasterId, cancellationToken);
        if (entitled.IsFailure)
        {
            _logger.LogWarning(
                "Channel bot device login refused for {BroadcasterId}: {Error} ({Code})",
                broadcasterId,
                entitled.ErrorMessage,
                entitled.ErrorCode
            );
            return Result.Success(
                new DeviceBotPollDto(DeviceLoginStatus.Error, ErrorCode: entitled.ErrorCode)
            );
        }

        return await PollBotDeviceCoreAsync(
            deviceCode,
            (botUser, tokens, ct) => EstablishChannelBotAsync(broadcasterId, botUser, tokens, ct),
            "channel",
            cancellationToken
        );
    }

    /// <summary>
    /// A channel may register its own bot only when its plan allows it (<c>AllowsCustomBotName</c>; self-host
    /// always does). Fails <c>NOT_ENTITLED</c> otherwise, and passes on the entitlement lookup's own failure.
    /// </summary>
    private async Task<Result> RequireCustomBotEntitlementAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        Result<EntitlementDto> entitlement = await _billingTiers.GetEntitlementAsync(
            broadcasterId,
            cancellationToken
        );
        if (entitlement.IsFailure)
            return Result.Failure(entitlement.ErrorMessage, entitlement.ErrorCode);
        return entitlement.Value.AllowsCustomBotName switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "This channel's plan does not include its own bot account.",
                "NOT_ENTITLED"
            ),
        };
    }

    /// <summary>
    /// The half both bot device polls share: poll Twitch, resolve the approving account, then hand off to the
    /// caller's establishment step. Only that step differs — shared platform bot vs one channel's own bot —
    /// and keeping the rest here means the terminal-vs-transient status handling below cannot drift between
    /// them.
    /// </summary>
    private async Task<Result<DeviceBotPollDto>> PollBotDeviceCoreAsync(
        string deviceCode,
        Func<TwitchUserInfo, TokenResult, CancellationToken, Task<Result<BotStatusDto>>> establish,
        string kind,
        CancellationToken cancellationToken
    )
    {
        DevicePollOutcome outcome = await _deviceCode.PollOnceAsync(
            deviceCode,
            BotScopes,
            cancellationToken
        );
        if (outcome.Status != DevicePollStatus.Authorized || outcome.Tokens is null)
            return Result.Success(new DeviceBotPollDto(MapPollStatus(outcome.Status)));

        TwitchUserInfo? botUser = await GetUserFromTokenAsync(
            outcome.Tokens.AccessToken,
            cancellationToken
        );
        // Same terminal-vs-transient distinction as the streamer poll above: once Twitch has authorized the
        // device code, a failure fetching the bot's identity or establishing the shared bot must still surface
        // as a terminal DeviceLoginStatus.Error poll result (HTTP 200) — never a Result.Failure the controller
        // turns into a non-200 the poll loop tolerates silently until the code expires.
        if (botUser is null)
        {
            _logger.LogWarning(
                "Bot device login authorized by Twitch but the Helix user lookup failed."
            );
            return Result.Success(new DeviceBotPollDto(DeviceLoginStatus.Error));
        }

        Result<BotStatusDto> bot = await establish(botUser, outcome.Tokens, cancellationToken);
        if (bot.IsFailure)
        {
            _logger.LogWarning(
                "Bot device login authorized by Twitch but establishing the {Kind} bot failed: {Error} ({Code})",
                kind,
                bot.ErrorMessage,
                bot.ErrorCode
            );
            return Result.Success(
                new DeviceBotPollDto(DeviceLoginStatus.Error, ErrorCode: bot.ErrorCode)
            );
        }

        return Result.Success(new DeviceBotPollDto(DeviceLoginStatus.Authorized, bot.Value));
    }

    /// <summary>Map the transport's poll status to the wire string the client loops on.</summary>
    private static string MapPollStatus(DevicePollStatus status) =>
        status switch
        {
            DevicePollStatus.Pending => DeviceLoginStatus.Pending,
            DevicePollStatus.SlowDown => DeviceLoginStatus.SlowDown,
            DevicePollStatus.Expired => DeviceLoginStatus.Expired,
            DevicePollStatus.Denied => DeviceLoginStatus.Denied,
            _ => DeviceLoginStatus.Error,
        };

    public async Task<Result<AuthResultDto>> RefreshTokenAsync(
        string refreshToken,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    )
    {
        Result<SessionTokensDto> rotated = await _sessions.RotateAsync(
            refreshToken,
            context,
            cancellationToken
        );
        if (rotated.IsFailure)
            return rotated.WithValue<AuthResultDto>(null!);

        User? user = await _db
            .AuthSessions.Where(s => s.Id == rotated.Value.SessionId)
            .Select(s => s.User)
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
            return Result.Failure<AuthResultDto>("User not found.", "NOT_FOUND");

        return Result.Success(AuthResults.Of(rotated.Value, user));
    }

    public Task<Result> LogoutAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default
    ) => LogoutCoreAsync(userId, sessionId, cancellationToken);

    private async Task<Result> LogoutCoreAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken
    )
    {
        Result revoke = await _sessions.RevokeSessionAsync(
            sessionId,
            AuthEnums.RefreshTokenRevokedReason.Logout,
            cancellationToken
        );
        if (revoke.IsFailure)
            return revoke;

        // S098b: revoking the refresh-token session is not enough on its own — the access JWT already
        // handed out for this session stays valid (and usable) for up to its full 60-minute lifetime
        // unless its `sid` is separately marked revoked, checked on every bearer-authenticated request.
        await _sessionRevocation.RevokeAsync(sessionId, cancellationToken);

        await _eventBus.PublishAsync(
            new UserLoggedOutEvent
            {
                UserId = userId,
                SessionId = sessionId,
                Reason = AuthEnums.RefreshTokenRevokedReason.Logout,
            },
            cancellationToken
        );
        _logger.LogInformation(
            "User {UserId} logged out of session {SessionId}",
            userId,
            sessionId
        );
        return Result.Success();
    }

    public Task<Result<int>> LogoutAllAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        _sessions.RevokeAllForUserAsync(
            userId,
            AuthEnums.RefreshTokenRevokedReason.Logout,
            cancellationToken
        );

    // ─── Platform (shared) bot ─────────────────────────────────────────────────

    public Task<Result<string>> GetTwitchBotOAuthUrl(
        string? state = null,
        string? baseUrl = null,
        CancellationToken cancellationToken = default
    ) => BuildAuthorizeUrlAsync(BotScopes, state, baseUrl, forceVerify: true, cancellationToken);

    public async Task<Result<BotStatusDto>> HandleTwitchBotCallbackAsync(
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    )
    {
        Result<(TwitchUserInfo Bot, TokenResult Tokens)> exchange =
            await ExchangeCodeForAccountAsync(callback, cancellationToken);
        if (exchange.IsFailure)
            return exchange.WithValue<BotStatusDto>(null!);
        (TwitchUserInfo botUser, TokenResult tokens) = exchange.Value;

        return await EstablishSharedBotAsync(botUser, tokens, cancellationToken);
    }

    /// <summary>
    /// Connect the shared platform bot from already-acquired bot tokens: upsert the BotAccount, vault the
    /// platform connection (BroadcasterId=null), and fire the authorized event. Shared by the auth-code bot
    /// callback and the Device Code Flow bot poll. Stamped with the client id alone (no secret).
    /// </summary>
    private async Task<Result<BotStatusDto>> EstablishSharedBotAsync(
        TwitchUserInfo botUser,
        TokenResult tokens,
        CancellationToken cancellationToken
    )
    {
        // The shared bot is a PLATFORM identity, not a per-channel one: on this deployment NoMercy Labs owns
        // the nomz_bot account and the Twitch client it speaks through. Both endpoints that reach here are
        // [AllowAnonymous] — necessarily so, since the first-run wizard has no one signed in yet and a
        // device-code poll carries no JWT — which meant ANY visitor could complete the bot device flow with
        // their own Twitch account and install themselves as the platform's shared bot. That happened live on
        // 2026-09-04: a channel account landed beside nomz_bot, both rows active, leaving every "which
        // account is the bot" lookup non-deterministic.
        //
        // First-run stays open so the wizard works. Re-authorizing the SAME bot stays open so an expired
        // grant can be renewed. Silently REPLACING an established shared bot from an anonymous endpoint is
        // the case that must not exist — a genuine change of bot identity is an admin action against the
        // existing bot, not a stranger completing an OAuth dance. A channel that wants its own bot uses the
        // per-channel custom path (HandleTwitchChannelBotCallbackAsync), which is scoped to that channel.
        Result slot = await EnsureSharedBotSlotAvailableAsync(botUser, cancellationToken);
        if (slot.IsFailure)
            return slot.WithValue<BotStatusDto>(null!);

        BotAccount bot = await UpsertBotAccountAsync(
            AuthEnums.BotIdentityType.Shared,
            botUser,
            cancellationToken
        );

        string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, cancellationToken);
        if (string.IsNullOrWhiteSpace(clientId))
            return Result.Failure<BotStatusDto>(
                "Twitch client id is not configured.",
                "TWITCH_NOT_CONFIGURED"
            );

        // Platform connection: BroadcasterId=null (shared across all channels).
        Result<IntegrationConnectionDto> connection = await _vault.UpsertConnectionAsync(
            new(
                BroadcasterId: null,
                PlatformBotProvider,
                botUser.Id,
                botUser.Login,
                tokens.Scopes,
                clientId,
                IsByok: false,
                ConnectedByUserId: null,
                SettingsJson: null
            ),
            cancellationToken
        );
        if (connection.IsFailure)
            return connection.WithValue<BotStatusDto>(null!);

        bot.ConnectionId = connection.Value.Id;
        await _db.SaveChangesAsync(cancellationToken);

        await _vault.StoreTokensAsync(
            connection.Value.Id,
            new(tokens.AccessToken, tokens.RefreshToken, AppToken: null, tokens.ExpiresAt),
            tokens.Scopes,
            cancellationToken
        );

        await _eventBus.PublishAsync(
            new BotAccountAuthorizedEvent
            {
                BroadcasterId = Guid.Empty,
                BotAccountId = bot.Id,
                IdentityType = AuthEnums.BotIdentityType.Shared,
                BotUsername = botUser.Login,
            },
            cancellationToken
        );

        _logger.LogInformation("Shared bot {BotLogin} connected via Twitch OAuth", botUser.Login);
        return Result.Success(
            new BotStatusDto(true, botUser.Login, botUser.DisplayName, botUser.ProfileImageUrl)
        );
    }

    public async Task<Result<BotStatusDto>> GetBotStatusAsync(
        CancellationToken cancellationToken = default
    )
    {
        BotAccount? bot = await _db
            .BotAccounts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                b =>
                    b.IdentityType == AuthEnums.BotIdentityType.Shared
                    && b.IsActive
                    && b.DeletedAt == null,
                cancellationToken
            );
        if (bot?.ConnectionId is null)
            return Result.Success(new BotStatusDto(false, null, null, null));

        // The token must still decrypt for the bot to count as connected.
        Result<DecryptedTokenDto> access = await _vault.GetAccessTokenAsync(
            bot.ConnectionId.Value,
            cancellationToken
        );
        if (access.IsFailure)
            return Result.Success(new BotStatusDto(false, null, null, null));

        return Result.Success(
            new BotStatusDto(
                true,
                bot.BotUsername,
                bot.BotUsername,
                await FindBotPictureAsync(bot.BotUserId, cancellationToken)
            )
        );
    }

    /// <summary>The bot's own Twitch picture, read from its user row; null while that row has none.</summary>
    private async Task<string?> FindBotPictureAsync(
        string botUserId,
        CancellationToken cancellationToken
    ) =>
        await _db
            .Users.Where(u => u.TwitchUserId == botUserId)
            .Select(u => u.ProfileImageUrl)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Result> DisconnectBotAsync(CancellationToken cancellationToken = default)
    {
        BotAccount? bot = await _db
            .BotAccounts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                b => b.IdentityType == AuthEnums.BotIdentityType.Shared && b.DeletedAt == null,
                cancellationToken
            );
        if (bot is null)
            return Result.Success();

        if (bot.ConnectionId is not null)
            await _vault.RevokeConnectionAsync(
                bot.ConnectionId.Value,
                "bot_disconnect",
                cancellationToken
            );

        bot.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new BotAccountDisconnectedEvent
            {
                BroadcasterId = Guid.Empty,
                BotAccountId = bot.Id,
                Reason = "bot_disconnect",
            },
            cancellationToken
        );
        _logger.LogInformation("Shared bot disconnected");
        return Result.Success();
    }

    // ─── Custom (white-label) per-channel bot ──────────────────────────────────

    public async Task<Result<string>> GetTwitchChannelBotOAuthUrl(
        Guid broadcasterId,
        string? state = null,
        string? baseUrl = null,
        CancellationToken cancellationToken = default
    )
    {
        Result entitled = await RequireCustomBotEntitlementAsync(broadcasterId, cancellationToken);
        if (entitled.IsFailure)
            return entitled.WithValue<string>(null!);
        return await BuildAuthorizeUrlAsync(
            BotScopes,
            state,
            baseUrl,
            forceVerify: true,
            cancellationToken
        );
    }

    public async Task<Result<BotStatusDto>> HandleTwitchChannelBotCallbackAsync(
        Guid broadcasterId,
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    )
    {
        // Checked again here, before the code is exchanged: the plan can change between start and callback,
        // and a refused channel must never hold a bot token it is not entitled to.
        Result entitled = await RequireCustomBotEntitlementAsync(broadcasterId, cancellationToken);
        if (entitled.IsFailure)
            return entitled.WithValue<BotStatusDto>(null!);

        Result<(TwitchUserInfo Bot, TokenResult Tokens)> exchange =
            await ExchangeCodeForAccountAsync(callback, cancellationToken);
        if (exchange.IsFailure)
            return exchange.WithValue<BotStatusDto>(null!);
        (TwitchUserInfo botUser, TokenResult tokens) = exchange.Value;

        return await EstablishChannelBotAsync(broadcasterId, botUser, tokens, cancellationToken);
    }

    /// <summary>
    /// Establishes a channel's OWN bot (<c>IdentityType=custom</c>) from already-acquired tokens: upserts the
    /// BotAccount, vaults a connection scoped to THIS broadcaster, and records the ChannelBotAuthorization.
    /// Shared by the redirect callback above and the channel-scoped device flow — the two differ only in how
    /// the tokens were obtained, so the establishment lives here once.
    /// <para>
    /// This is the path a channel that wants its own bot must take. It is emphatically NOT
    /// <see cref="EstablishSharedBotAsync"/>: that one owns the single platform-wide bot identity, and a
    /// channel reaching it overwrites the bot every other channel speaks through (the 2026-09-04 incident).
    /// </para>
    /// </summary>
    internal async Task<Result<BotStatusDto>> EstablishChannelBotAsync(
        Guid broadcasterId,
        TwitchUserInfo botUser,
        TokenResult tokens,
        CancellationToken cancellationToken = default
    )
    {
        // The system bot is a platform identity. Upserting by Twitch user id would find its shared BotAccount,
        // bind this channel to it and re-point the shared account at this channel's connection.
        bool isSystemBot = await _db
            .BotAccounts.IgnoreQueryFilters()
            .AnyAsync(
                b =>
                    b.BotUserId == botUser.Id
                    && b.Platform == AuthEnums.Platform.Twitch
                    && b.IdentityType == AuthEnums.BotIdentityType.Shared,
                cancellationToken
            );
        if (isSystemBot)
        {
            _logger.LogWarning(
                "Refused to register the system bot {BotLogin} as the own bot of channel {ChannelId}",
                botUser.Login,
                broadcasterId
            );
            return Result.Failure<BotStatusDto>(
                $"{botUser.Login} is the shared system bot and cannot be a channel's own bot. Sign in with a different Twitch account, or keep using the shared bot.",
                "SYSTEM_BOT_NOT_ALLOWED"
            );
        }

        if (await IsChannelOwnerAccountAsync(broadcasterId, botUser.Id, cancellationToken))
        {
            _logger.LogWarning(
                "Refused to register streamer account {BotLogin} as the own bot of channel {ChannelId}",
                botUser.Login,
                broadcasterId
            );
            return Result.Failure<BotStatusDto>(
                $"{botUser.Login} is your streamer account, not a bot account. Sign out of Twitch, sign in with the bot account, and try again.",
                "BOT_IS_STREAMER"
            );
        }

        BotAccount bot = await UpsertBotAccountAsync(
            AuthEnums.BotIdentityType.Custom,
            botUser,
            cancellationToken
        );

        // Only the id is read: the device sign-in works without a secret.
        string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, cancellationToken);
        if (string.IsNullOrWhiteSpace(clientId))
            return Result.Failure<BotStatusDto>(
                "Twitch client id is not configured.",
                "TWITCH_NOT_CONFIGURED"
            );

        Result<IntegrationConnectionDto> connection = await _vault.UpsertConnectionAsync(
            new(
                broadcasterId,
                PlatformBotProvider,
                botUser.Id,
                botUser.Login,
                tokens.Scopes,
                clientId,
                IsByok: false,
                ConnectedByUserId: null,
                SettingsJson: null
            ),
            cancellationToken
        );
        if (connection.IsFailure)
            return connection.WithValue<BotStatusDto>(null!);

        bot.ConnectionId = connection.Value.Id;

        ChannelBotAuthorization? authorization = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                a => a.BroadcasterId == broadcasterId && a.BotAccountId == bot.Id,
                cancellationToken
            );
        if (authorization is null)
        {
            authorization = new()
            {
                BroadcasterId = broadcasterId,
                BotAccountId = bot.Id,
                AuthorizedAt = _timeProvider.GetUtcNow().UtcDateTime,
                IsActive = true,
            };
            _db.ChannelBotAuthorizations.Add(authorization);
        }
        else
        {
            authorization.IsActive = true;
            authorization.DeletedAt = null;
        }

        await EndReplacedBotsAsync(broadcasterId, bot, cancellationToken);
        await StoreBotChoiceAsync(broadcasterId, AuthEnums.BotChoice.Own, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        await _vault.StoreTokensAsync(
            connection.Value.Id,
            new(tokens.AccessToken, tokens.RefreshToken, AppToken: null, tokens.ExpiresAt),
            tokens.Scopes,
            cancellationToken
        );

        await _eventBus.PublishAsync(
            new BotAccountAuthorizedEvent
            {
                BroadcasterId = broadcasterId,
                BotAccountId = bot.Id,
                IdentityType = AuthEnums.BotIdentityType.Custom,
                BotUsername = botUser.Login,
            },
            cancellationToken
        );

        _logger.LogInformation(
            "Custom bot {BotLogin} connected for channel {ChannelId}",
            botUser.Login,
            broadcasterId
        );
        return Result.Success(
            new BotStatusDto(true, botUser.Login, botUser.DisplayName, botUser.ProfileImageUrl)
        );
    }

    /// <summary>
    /// One channel has one bot of its own. The stored sign-in is one row per channel and now holds the new
    /// bot, so an earlier bot must not point at it: another channel would speak as the wrong account.
    /// </summary>
    private async Task EndReplacedBotsAsync(
        Guid broadcasterId,
        BotAccount connected,
        CancellationToken cancellationToken
    )
    {
        List<ChannelBotAuthorization> replaced = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a =>
                a.BroadcasterId == broadcasterId
                && a.BotAccountId != connected.Id
                && a.DeletedAt == null
            )
            .ToListAsync(cancellationToken);
        foreach (ChannelBotAuthorization authorization in replaced)
            End(authorization);

        List<BotAccount> earlier = await _db
            .BotAccounts.IgnoreQueryFilters()
            .Where(b => b.Id != connected.Id && b.ConnectionId == connected.ConnectionId)
            .ToListAsync(cancellationToken);
        foreach (BotAccount bot in earlier)
            bot.ConnectionId = await FindSignInElsewhereAsync(
                broadcasterId,
                bot.BotUserId,
                cancellationToken
            );
    }

    /// <summary>A sign-in of this bot that another channel holds; null when there is none.</summary>
    private Task<Guid?> FindSignInElsewhereAsync(
        Guid broadcasterId,
        string botUserId,
        CancellationToken cancellationToken
    ) =>
        _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.Provider == PlatformBotProvider
                && connection.ProviderAccountId == botUserId
                && connection.BroadcasterId != null
                && connection.BroadcasterId != broadcasterId
                && connection.Status != AuthEnums.IntegrationStatus.Revoked
                && connection.DeletedAt == null
            )
            .OrderBy(connection => connection.CreatedAt)
            .Select(connection => (Guid?)connection.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private void End(ChannelBotAuthorization authorization)
    {
        authorization.IsActive = false;
        authorization.DeletedAt = _timeProvider.GetUtcNow().UtcDateTime;
    }

    /// <summary>Records who speaks in this channel, or null for nobody; the caller saves.</summary>
    private async Task StoreBotChoiceAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken
    )
    {
        Channel? channel = await _db
            .Channels.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == broadcasterId, cancellationToken);
        if (channel is not null)
            channel.BotChoice = choice;
    }

    public async Task<Result<BotStatusDto>> GetChannelBotStatusAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // Only a CUSTOM bot is a channel's own. An authorization that points at the shared system account
        // (written by the old connect flow) reads exactly like no authorization at all.
        ChannelBotAuthorization? authorization = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == broadcasterId && a.IsActive && a.DeletedAt == null)
            .Join(
                _db.BotAccounts.IgnoreQueryFilters(),
                a => a.BotAccountId,
                b => b.Id,
                (a, b) => new { Authorization = a, Bot = b }
            )
            .Where(x => x.Bot.IdentityType == AuthEnums.BotIdentityType.Custom)
            .Select(x => x.Authorization)
            .FirstOrDefaultAsync(cancellationToken);
        // No own bot: the shared bot speaks here only where the streamer picked it and the channel is served.
        bool usesSharedBot = authorization is null;
        if (usesSharedBot)
        {
            bool served =
                await ChannelVoices.IsSharedBotAsync(_db, broadcasterId, cancellationToken)
                && await ChannelOpenness
                    .OpenChannels(_db)
                    .IgnoreQueryFilters()
                    .AnyAsync(
                        c =>
                            c.Id == broadcasterId
                            && c.DeletedAt == null
                            && c.Enabled
                            && c.Status == AuthEnums.ChannelStatus.Active,
                        cancellationToken
                    );
            if (!served)
                return Result.Success(
                    new BotStatusDto(false, null, null, null, UsesSharedBot: true)
                );
        }

        BotAccount? bot = usesSharedBot switch
        {
            true => await _db
                .BotAccounts.IgnoreQueryFilters()
                .FirstOrDefaultAsync(
                    b =>
                        b.IdentityType == AuthEnums.BotIdentityType.Shared
                        && b.Platform == AuthEnums.Platform.Twitch
                        && b.IsActive
                        && b.DeletedAt == null,
                    cancellationToken
                ),
            false => await _db
                .BotAccounts.IgnoreQueryFilters()
                .FirstOrDefaultAsync(b => b.Id == authorization!.BotAccountId, cancellationToken),
        };
        if (bot?.ConnectionId is null)
            return Result.Success(
                new BotStatusDto(false, null, null, null, UsesSharedBot: usesSharedBot)
            );

        Result<DecryptedTokenDto> access = await _vault.GetAccessTokenAsync(
            bot.ConnectionId.Value,
            cancellationToken
        );
        if (access.IsFailure)
            return Result.Success(
                new BotStatusDto(false, null, null, null, UsesSharedBot: usesSharedBot)
            );

        return Result.Success(
            new BotStatusDto(
                true,
                bot.BotUsername,
                bot.BotUsername,
                await FindBotPictureAsync(bot.BotUserId, cancellationToken),
                UsesSharedBot: usesSharedBot
            )
        );
    }

    public async Task<Result> DisconnectChannelBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<ChannelBotAuthorization> authorizations = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == broadcasterId && a.DeletedAt == null)
            .ToListAsync(cancellationToken);
        foreach (ChannelBotAuthorization authorization in authorizations)
            End(authorization);

        // Losing the own bot is no consent to the shared one, so the streamer is asked again.
        await StoreBotChoiceAsync(broadcasterId, null, cancellationToken);
        if (authorizations.Count == 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        List<Guid> botIds = [.. authorizations.Select(a => a.BotAccountId)];
        List<BotAccount> bots = await _db
            .BotAccounts.IgnoreQueryFilters()
            .Where(b => botIds.Contains(b.Id))
            .ToListAsync(cancellationToken);
        // The shared system bot and any bot another channel still uses keep their token: a channel action
        // must never revoke a connection other channels depend on.
        List<Guid> usedElsewhere = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a =>
                botIds.Contains(a.BotAccountId)
                && a.BroadcasterId != broadcasterId
                && a.IsActive
                && a.DeletedAt == null
            )
            .Select(a => a.BotAccountId)
            .ToListAsync(cancellationToken);
        IEnumerable<Guid> kept = bots.Where(b =>
                b.IdentityType == AuthEnums.BotIdentityType.Shared || usedElsewhere.Contains(b.Id)
            )
            .Select(b => b.ConnectionId)
            .OfType<Guid>();
        IEnumerable<Guid> ended = bots.Select(b => b.ConnectionId).OfType<Guid>().Except(kept);
        foreach (Guid connectionId in ended)
            await _vault.RevokeConnectionAsync(
                connectionId,
                "channel_bot_disconnect",
                cancellationToken
            );

        await _db.SaveChangesAsync(cancellationToken);

        foreach (BotAccount bot in bots)
            await _eventBus.PublishAsync(
                new BotAccountDisconnectedEvent
                {
                    BroadcasterId = broadcasterId,
                    BotAccountId = bot.Id,
                    Reason = "channel_bot_disconnect",
                },
                cancellationToken
            );

        _logger.LogInformation("Custom bot disconnected for channel {ChannelId}", broadcasterId);
        return Result.Success();
    }

    // ─── Helpers ───────────────────────────────────────────────────────────────

    private async Task<Result<string>> BuildAuthorizeUrlAsync(
        string[] scopes,
        string? state,
        string? baseUrl,
        bool forceVerify,
        CancellationToken cancellationToken
    )
    {
        SystemAppCredentials? app = await _credentials.GetAsync(TwitchProvider, cancellationToken);
        if (app is null)
            return Result.Failure<string>(
                "Twitch app credentials are not configured. Finish setup before starting an OAuth flow.",
                "TWITCH_NOT_CONFIGURED"
            );

        string publicBaseUrl = (string.IsNullOrWhiteSpace(baseUrl) ? _baseUrl : baseUrl).TrimEnd(
            '/'
        );
        string clientId = Uri.EscapeDataString(app.ClientId);
        string scope = Uri.EscapeDataString(string.Join(' ', scopes));
        string redirectUri = Uri.EscapeDataString($"{publicBaseUrl}/api/v1/auth/twitch/callback");
        string stateParam = (state is not null) switch
        {
            true => $"&state={Uri.EscapeDataString(state)}",
            false => string.Empty,
        };
        string verify = forceVerify ? "&force_verify=true" : string.Empty;

        return Result.Success(
            "https://id.twitch.tv/oauth2/authorize"
                + $"?client_id={clientId}"
                + $"&redirect_uri={redirectUri}"
                + "&response_type=code"
                + $"&scope={scope}"
                + verify
                + stateParam
        );
    }

    public async Task<Result<ExternalIdentityProof>> ProveTwitchIdentityAsync(
        OAuthCallbackDto callback,
        CancellationToken cancellationToken = default
    )
    {
        Result<(TwitchUserInfo Account, TokenResult Tokens)> exchange =
            await ExchangeCodeForAccountAsync(callback, cancellationToken);
        if (exchange.IsFailure)
            return exchange.WithValue<ExternalIdentityProof>(null!);

        TwitchUserInfo account = exchange.Value.Account;
        return Result.Success(
            new ExternalIdentityProof(
                AuthEnums.Platform.Twitch,
                account.Id,
                account.Login,
                account.DisplayName,
                account.ProfileImageUrl,
                ConnectionId: null
            )
        );
    }

    private async Task<Result<(TwitchUserInfo, TokenResult)>> ExchangeCodeForAccountAsync(
        OAuthCallbackDto callback,
        CancellationToken cancellationToken
    )
    {
        string redirectUri = callback.RedirectUri ?? $"{_baseUrl}/api/v1/auth/twitch/callback";
        TokenResult? tokens = await _twitchAuth.ExchangeCodeAsync(
            callback.Code,
            redirectUri,
            cancellationToken
        );
        if (tokens is null)
            return Result.Failure<(TwitchUserInfo, TokenResult)>(
                "Failed to exchange authorization code.",
                "TOKEN_EXCHANGE_FAILED"
            );

        TwitchUserInfo? account = await GetUserFromTokenAsync(
            tokens.AccessToken,
            cancellationToken
        );
        if (account is null)
            return Result.Failure<(TwitchUserInfo, TokenResult)>(
                "Failed to fetch Twitch user info.",
                "USER_FETCH_FAILED"
            );

        return Result.Success((account, tokens));
    }

    /// <summary>
    /// Guards the single shared-bot slot. The shared bot is a PLATFORM identity — on this deployment NoMercy
    /// Labs owns the <c>nomz_bot</c> account and the Twitch client it speaks through — but both endpoints
    /// that reach it are <c>[AllowAnonymous]</c>, and necessarily so: the first-run wizard has nobody signed
    /// in yet, and a device-code poll carries no JWT. That left the slot open to ANY visitor completing the
    /// bot device flow with their own Twitch account. It happened live on 2026-09-04 — a channel account
    /// landed beside <c>nomz_bot</c>, both rows active and both pointing at the same <c>twitch_bot</c>
    /// connection, so every "which account is the bot" lookup became order-dependent.
    /// <para>
    /// First run (no shared bot yet) stays open so the wizard works, and re-authorizing the SAME bot stays
    /// open so an expired grant can be renewed. Only a silent TAKEOVER is refused: changing bot identity is
    /// an admin action against the existing bot, not a stranger finishing an OAuth dance. A channel that
    /// wants its own bot uses the per-channel custom path, which is scoped to that channel.
    /// </para>
    /// </summary>
    internal async Task<Result> EnsureSharedBotSlotAvailableAsync(
        TwitchUserInfo candidate,
        CancellationToken cancellationToken = default
    )
    {
        BotAccount? incumbent = await _db
            .BotAccounts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                b =>
                    b.IdentityType == AuthEnums.BotIdentityType.Shared
                    && b.Platform == AuthEnums.Platform.Twitch
                    && b.IsActive
                    && b.DeletedAt == null,
                cancellationToken
            );

        if (incumbent is null || incumbent.BotUserId == candidate.Id)
            return Result.Success();

        _logger.LogWarning(
            "Refused to replace the shared bot {Incumbent} with {Candidate}: the shared bot is a platform identity and cannot be taken over through the anonymous device flow.",
            incumbent.BotUsername,
            candidate.Login
        );

        return Result.Failure(
            $"A shared bot ({incumbent.BotUsername}) is already connected. Disconnect it from the admin plane before connecting a different one.",
            "SHARED_BOT_ALREADY_CONNECTED"
        );
    }

    /// <summary>True when the Twitch account is the channel itself or the account of its owner.</summary>
    private Task<bool> IsChannelOwnerAccountAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken cancellationToken
    ) =>
        _db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == broadcasterId)
            .AnyAsync(
                c =>
                    c.TwitchChannelId == twitchUserId
                    || _db.Users.Any(u => u.Id == c.OwnerUserId && u.TwitchUserId == twitchUserId),
                cancellationToken
            );

    private async Task<BotAccount> UpsertBotAccountAsync(
        string identityType,
        TwitchUserInfo botUser,
        CancellationToken cancellationToken
    )
    {
        BotAccount? bot = await _db
            .BotAccounts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.BotUserId == botUser.Id, cancellationToken);
        if (bot is null)
        {
            bot = new()
            {
                IdentityType = identityType,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = botUser.Id,
                BotUsername = botUser.Login,
                IsActive = true,
            };
            _db.BotAccounts.Add(bot);
        }
        else
        {
            bot.BotUsername = botUser.Login;
            bot.IsActive = true;
            bot.DeletedAt = null;
        }
        await _db.SaveChangesAsync(cancellationToken);
        return bot;
    }

    private async Task<TwitchUserInfo?> GetUserFromTokenAsync(
        string accessToken,
        CancellationToken ct
    )
    {
        string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, ct);
        if (string.IsNullOrWhiteSpace(clientId))
        {
            _logger.LogWarning("Cannot fetch Twitch user: no client id is configured.");
            return null;
        }

        HttpRequestMessage request = new(HttpMethod.Get, "https://api.twitch.tv/helix/users");
        request.Headers.Add("Authorization", $"Bearer {accessToken}");
        request.Headers.Add("Client-Id", clientId);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                // Log WHY so a "Failed to fetch Twitch user info." login failure is diagnosable instead of a
                // silent null: the Helix status + body (e.g. "invalid OAuth token") and the client-id suffix,
                // which surfaces a token/Client-Id client mismatch.
                string detail = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning(
                    "Twitch GET /helix/users returned {Status} (Client-Id …{ClientIdSuffix}): {Detail}",
                    (int)response.StatusCode,
                    clientId.Length >= 4 ? clientId[^4..] : clientId,
                    detail.Length > 300 ? detail[..300] : detail
                );

                return null;
            }

            HelixDataResponse<HelixUser>? data = await response.Content.ReadFromJsonAsync<
                HelixDataResponse<HelixUser>
            >(cancellationToken: ct);
            HelixUser? user = data?.Data?.FirstOrDefault();
            if (user is null)
                return null;

            return new(
                user.Id,
                user.Login,
                user.DisplayName,
                user.ProfileImageUrl,
                user.BroadcasterType,
                user.Type,
                user.CreatedAt
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Failed to fetch current Twitch user from token");
            return null;
        }
    }

    /// <summary>
    /// Fetches the Twitch user's chat name color from <c>GET /helix/chat/color</c> using their user token.
    /// Returns <c>null</c> (never throws) — callers must treat this as best-effort decoration only.
    /// </summary>
    private async Task<string?> GetChatColorFromTokenAsync(
        string accessToken,
        string twitchUserId,
        CancellationToken ct
    )
    {
        try
        {
            string? clientId = await _credentials.GetClientIdAsync(TwitchProvider, ct);
            if (string.IsNullOrWhiteSpace(clientId))
                return null;

            HttpRequestMessage request = new(
                HttpMethod.Get,
                $"https://api.twitch.tv/helix/chat/color?user_id={twitchUserId}"
            );
            request.Headers.Add("Authorization", $"Bearer {accessToken}");
            request.Headers.Add("Client-Id", clientId);

            HttpResponseMessage response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            HelixDataResponse<HelixChatColor>? data = await response.Content.ReadFromJsonAsync<
                HelixDataResponse<HelixChatColor>
            >(cancellationToken: ct);

            string? color = data?.Data?.FirstOrDefault()?.Color;
            return string.IsNullOrWhiteSpace(color) ? null : color;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Best-effort chat color fetch failed; continuing without it");
            return null;
        }
    }

    private sealed class HelixDataResponse<T>
    {
        [JsonPropertyName("data")]
        public List<T>? Data { get; set; }
    }

    private sealed class HelixChatColor
    {
        [JsonPropertyName("user_id")]
        public string UserId { get; set; } = null!;

        [JsonPropertyName("color")]
        public string? Color { get; set; }
    }

    private sealed class HelixUser
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = null!;

        [JsonPropertyName("login")]
        public string Login { get; set; } = null!;

        [JsonPropertyName("display_name")]
        public string DisplayName { get; set; } = null!;

        [JsonPropertyName("profile_image_url")]
        public string? ProfileImageUrl { get; set; }

        [JsonPropertyName("broadcaster_type")]
        public string BroadcasterType { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }
    }
}
