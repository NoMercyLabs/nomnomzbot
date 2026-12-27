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

using System.Security.Claims;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Primitives;
using NomNomzBot.Api.Authentication;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Twitch sign-in (redirect + device-code flows), JWT issue/refresh, and session logout.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
[Tags("Auth")]
public class AuthController : BaseController
{
    // The stored flow of a Kick or YouTube sign-in that keeps the streamer permissions.
    private const string StreamerLoginFlow = "streamer_login";

    // The stored flow of link=true: the account that comes back joins the person who is signed in.
    private const string JoinFlow = "join";

    private readonly IUserService _userService;
    private readonly IAuthService _authService;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private readonly TimeProvider _timeProvider;
    private readonly ITwitchOAuthStateService _oauthState;
    private readonly ILoginProviderRegistry _loginProviders;
    private readonly IUserIdentityService _identities;
    private readonly IEnumerable<ILoginIdentityProvider> _loginImpls;
    private readonly IEnumerable<IAuthCodeLoginProvider> _authCodeImpls;
    private readonly IExternalLoginService _externalLogin;
    private readonly ISessionService _sessions;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly IImpersonationSessionService _impersonation;
    private readonly IViewAsScope _viewAs;

    // A context built without services, as in a unit test, has null here despite its annotation.
    // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
    private ILogger SignInLog =>
        HttpContext.RequestServices?.GetService<ILogger<AuthController>>()
        ?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    public AuthController(
        IUserService userService,
        IAuthService authService,
        IConfiguration config,
        IHostEnvironment env,
        TimeProvider timeProvider,
        ITwitchOAuthStateService oauthState,
        ILoginProviderRegistry loginProviders,
        IUserIdentityService identities,
        IEnumerable<ILoginIdentityProvider> loginImpls,
        IEnumerable<IAuthCodeLoginProvider> authCodeImpls,
        IExternalLoginService externalLogin,
        ISessionService sessions,
        ISystemCredentialsProvider credentials,
        IImpersonationSessionService impersonation,
        IViewAsScope viewAs
    )
    {
        _userService = userService;
        _authService = authService;
        _config = config;
        _env = env;
        _timeProvider = timeProvider;
        _oauthState = oauthState;
        _loginProviders = loginProviders;
        _identities = identities;
        _loginImpls = loginImpls;
        _authCodeImpls = authCodeImpls;
        _externalLogin = externalLogin;
        _sessions = sessions;
        _credentials = credentials;
        _impersonation = impersonation;
        _viewAs = viewAs;
    }

    private ILoginIdentityProvider? FindLoginImpl(string key) =>
        _loginImpls.FirstOrDefault(p =>
            string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)
        );

    private IAuthCodeLoginProvider? FindAuthCodeImpl(string key) =>
        _authCodeImpls.FirstOrDefault(p =>
            string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)
        );

    private string GetPublicBaseUrl() => Request.ResolvePublicOrigin(_config);

    /// <summary>Ends a sign-in window that failed on the relay page, so the dashboard names the reason.</summary>
    private RedirectResult RelayFailure(Result failure)
    {
        string reason = Uri.EscapeDataString(failure.ErrorMessage ?? "bot_auth_failed");
        string relay = $"{GetPublicBaseUrl()}/oauth-relay?error={reason}";
        if (failure.ErrorCode is not null)
            relay += $"&error_code={Uri.EscapeDataString(failure.ErrorCode)}";

        return Redirect(relay);
    }

    private static bool IsWebClient(string? client) =>
        string.Equals(client, "web", StringComparison.OrdinalIgnoreCase);

    /// <summary>Sends a web sign-in that did not work back to the login page, with a <see cref="SignInFailure"/> code.</summary>
    private RedirectResult LoginFailure(
        string provider,
        string code,
        string? returnOrigin = null
    ) =>
        Redirect(
            $"{ReturnOriginOrBase(returnOrigin)}/login?error={code}&provider={Uri.EscapeDataString(provider.ToLowerInvariant())}"
        );

    /// <summary>The answer to a callback whose stored state is gone: used before, too old, or never ours.</summary>
    private IActionResult ExpiredSignIn(string provider, string? state) =>
        WebSignInNonce.IsMarked(state) switch
        {
            true => LoginFailure(provider, SignInFailure.Expired),
            false => BadRequest("Invalid or expired OAuth state."),
        };

    /// <summary>The answer to a sign-in that comes back on the callback of another platform than it started at.</summary>
    private IActionResult WrongCallback(TwitchOAuthFlowState flowState, string provider) =>
        IsWebClient(flowState.Client) switch
        {
            true => LoginFailure(
                flowState.Provider ?? provider,
                SignInFailure.Failed,
                flowState.ReturnOrigin
            ),
            false => BadRequest("OAuth state provider mismatch."),
        };

    /// <summary>The answer to a Twitch callback without a code: the person said no, or Twitch had a fault.</summary>
    private IActionResult TwitchSentNoCode(TwitchOAuthFlowState flowState, string? error)
    {
        if (flowState.Flow is not ("bot" or "channel_bot"))
            return IsWebClient(flowState.Client) switch
            {
                true => LoginFailure(
                    AuthEnums.Platform.Twitch,
                    SignInFailure.FromPlatform(error),
                    flowState.ReturnOrigin
                ),
                false => BadRequest("Missing code."),
            };

        if (!string.IsNullOrWhiteSpace(flowState.RedirectUri))
            return Redirect($"{flowState.RedirectUri}?error=bot_auth_failed");

        return RelayFailure(
            Result.Failure("Twitch did not connect the bot account.", "BOT_SIGN_IN_REFUSED")
        );
    }

    /// <summary>The listed dashboard origin a web flow started from, when it is not the public base URL (see <see cref="WebReturnOriginPolicy"/>).</summary>
    private string? CaptureReturnOrigin(string? client)
    {
        if (!IsWebClient(client))
            return null;

        string? origin = WebReturnOriginPolicy.Capture(Request, _config, _env);
        SignInLog.LogInformation(
            "Web sign-in starts on host {Host} (proto {Proto}, referer {HasReferer}); return origin {ReturnOrigin}",
            Request.Headers["X-Forwarded-Host"].ToString() switch
            {
                { Length: > 0 } fh => fh,
                _ => Request.Host.Value,
            },
            Request.Headers["X-Forwarded-Proto"].ToString(),
            Request.Headers.Referer.Count > 0 ? "yes" : "no",
            origin ?? "none"
        );
        return origin;
    }

    /// <summary>
    /// The origin a finished web flow goes back to: the stored return origin when it is still a listed
    /// cross-origin target (the config may have changed during the round-trip), else the public base URL.
    /// </summary>
    private string ReturnOriginOrBase(string? returnOrigin) =>
        WebReturnOriginPolicy.IsCrossOriginTarget(returnOrigin, Request, _config, _env) switch
        {
            true => returnOrigin,
            false => GetPublicBaseUrl(),
        };

    /// <summary>
    /// The request fingerprint for a new login session: client class (web by default; clients may pass
    /// <c>X-Client-Type</c>), source IP, and user-agent.
    /// </summary>
    private AuthContextDto BuildAuthContext()
    {
        string clientType = Request.Headers["X-Client-Type"].ToString();
        if (string.IsNullOrWhiteSpace(clientType))
            clientType = "web";

        string? ip = Request.HttpContext.Connection.RemoteIpAddress?.ToString();
        string? userAgent = Request.Headers.UserAgent.ToString();
        return new(clientType, ip, string.IsNullOrWhiteSpace(userAgent) ? null : userAgent);
    }

    /// <summary>Get the currently authenticated user.</summary>
    [HttpGet("me")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<CurrentUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrentUser(CancellationToken ct)
    {
        Result<CurrentUserDto> result = await _userService.GetCurrentUserAsync(ct);

        // "View as" is a full identity swap: the previewed role never sees the platform-admin flag.
        if (result.IsSuccess && _viewAs.CeilingLevel is not null)
            return ResultResponse(
                Result.Success(result.Value with { IsAdmin = false, PlatformPermissions = [] })
            );

        return ResultResponse(result);
    }

    /// <summary>
    /// The caller's own linked external identities (platform-identity §5), primary first. Self-scoped — no
    /// tenant, no Gate-2 key (same plane as <c>auth/me</c>): the JWT <c>sub</c> is the only input.
    /// </summary>
    [HttpGet("identities")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<UserIdentityDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetMyIdentities(CancellationToken ct)
    {
        string? sub = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out Guid userId))
            return UnauthenticatedResponse();

        return ResultResponse(await _identities.ListAsync(userId, ct));
    }

    /// <summary>
    /// Begin linking another platform identity to the caller's account (platform-identity §4). Self-scoped —
    /// the JWT <c>sub</c> is the target user. Auth-code + PKCE providers (kick / twitter) return the provider's
    /// authorize URL; the shared <c>{provider}/callback</c> finishes the link because the server-side state
    /// carries the caller's id. Device-grant providers (youtube) return the device start, then the client polls
    /// <c>identities/{provider}/link/poll</c> (authenticated). Twitch is the primary sign-in, not linkable here.
    /// </summary>
    [HttpPost("identities/{provider}/link")]
    [Authorize]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> StartIdentityLink(
        string provider,
        [FromQuery] string? redirect_uri,
        [FromQuery] string? client,
        [FromQuery] string? return_to,
        CancellationToken ct
    )
    {
        string? sub = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out Guid userId))
            return UnauthenticatedResponse();

        if (!ClientRedirectPolicy.IsAllowed(redirect_uri))
            return BadRequest("Disallowed redirect_uri.");

        IActionResult? gate = await ValidateEnabledProviderAsync(provider, ct);
        if (gate is not null)
            return gate;

        if (string.Equals(provider, AuthEnums.Platform.Twitch, StringComparison.OrdinalIgnoreCase))
            return BadRequestResponse(
                "Twitch is your primary sign-in and can't be linked as a secondary identity."
            );

        IAuthCodeLoginProvider? authCode = FindAuthCodeImpl(provider);
        if (authCode is not null)
        {
            PkceCodePair pkce = PkceCodePair.Generate();
            string callbackUri = $"{GetPublicBaseUrl()}/api/v1/auth/{provider}/callback";
            string state = await _oauthState.IssueAsync(
                new(
                    "link",
                    redirect_uri,
                    Client: client,
                    Provider: provider.ToLowerInvariant(),
                    CodeVerifier: pkce.Verifier,
                    LinkUserId: userId,
                    ReturnTo: ReturnPathPolicy.Normalize(return_to),
                    ReturnOrigin: CaptureReturnOrigin(client)
                ),
                ct
            );
            Result<Uri> url = await authCode.BuildAuthorizeUrlAsync(
                state,
                callbackUri,
                pkce.Challenge,
                ct
            );
            return url.IsFailure switch
            {
                true => ResultResponse(url),
                false => Ok(
                    new StatusResponseDto<OAuthStartDto> { Data = new(url.Value.ToString(), state) }
                ),
            };
        }

        ILoginIdentityProvider? device = FindLoginImpl(provider);
        if (device is not null)
            return ResultResponse(await device.StartDeviceAsync(ct));

        return NotYetLoginable(provider);
    }

    /// <summary>
    /// Poll a device-grant identity link once (platform-identity §4). Authenticated — the caller is the target
    /// user (JWT <c>sub</c>), so no state nonce is needed. A pending grant surfaces as the loop status; an
    /// approved grant attaches the proven identity to the caller (never mints a session, unlike the login poll).
    /// </summary>
    [HttpPost("identities/{provider}/link/poll")]
    [Authorize]
    [EnableRateLimiting("device-poll")]
    public async Task<IActionResult> PollIdentityLink(
        string provider,
        [FromBody] DevicePollRequest body,
        CancellationToken ct
    )
    {
        string? sub = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out Guid userId))
            return UnauthenticatedResponse();

        IActionResult? gate = await ValidateEnabledProviderAsync(provider, ct);
        if (gate is not null)
            return gate;

        ILoginIdentityProvider? impl = FindLoginImpl(provider);
        if (impl is null)
            return NotYetLoginable(provider);

        Result<ExternalIdentityProof> poll = await impl.PollDeviceAsync(body.DeviceCode, ct);
        if (poll.IsFailure)
        {
            if (poll.ErrorCode == "SERVICE_UNAVAILABLE")
                return ServiceUnavailableResponse(poll.ErrorMessage);

            // pending / slow_down / expired / denied / error — the client loops on this status.
            return Ok(
                new StatusResponseDto<object>
                {
                    Data = new { status = poll.ErrorCode ?? DeviceLoginStatus.Error },
                }
            );
        }

        Result<UserIdentityDto> link = await _identities.LinkAsync(userId, poll.Value, ct);
        if (link.IsFailure)
            return IdentityWriteResponse(link);

        return Ok(
            new StatusResponseDto<object>
            {
                Data = new { status = DeviceLoginStatus.Authorized, identity = link.Value },
            }
        );
    }

    /// <summary>Unlink one of the caller's own external identities (platform-identity §4). Self-scoped.</summary>
    [NotDestructive(
        "Deletes one UserIdentity row; no entity carries a UserIdentityId FK (rows key on UserId, which survives) and the identity can be re-linked."
    )]
    [HttpDelete("identities/{identityId:guid}")]
    [Authorize]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> UnlinkIdentity(Guid identityId, CancellationToken ct)
    {
        string? sub = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out Guid userId))
            return UnauthenticatedResponse();

        return IdentityWriteResponse(await _identities.UnlinkAsync(userId, identityId, ct));
    }

    /// <summary>Make one of the caller's existing identities the primary (platform-identity §4). Self-scoped.</summary>
    [HttpPost("identities/{identityId:guid}/primary")]
    [Authorize]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> SetPrimaryIdentity(Guid identityId, CancellationToken ct)
    {
        string? sub = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out Guid userId))
            return UnauthenticatedResponse();

        return IdentityWriteResponse(await _identities.SetPrimaryAsync(userId, identityId, ct));
    }

    /// <summary>
    /// Maps the self-scoped identity-write error codes to HTTP: <c>IDENTITY_NOT_FOUND</c>→404;
    /// <c>PRIMARY_IDENTITY</c> / <c>LAST_IDENTITY</c> / <c>IDENTITY_ALREADY_LINKED</c> /
    /// <c>PROVIDER_ALREADY_LINKED</c>→409; otherwise the shared <see cref="BaseController.ResultResponse{T}"/> map.
    /// </summary>
    private IActionResult IdentityWriteResponse<T>(Result<T> result)
    {
        if (result.IsSuccess)
            return Ok(new StatusResponseDto<T> { Data = result.Value });

        return result.ErrorCode switch
        {
            "IDENTITY_NOT_FOUND" => NotFoundResponse(result.ErrorMessage),
            "PRIMARY_IDENTITY"
            or "LAST_IDENTITY"
            or "IDENTITY_ALREADY_LINKED"
            or "PROVIDER_ALREADY_LINKED" => ConflictResponse(result.ErrorMessage),
            _ => ResultResponse(result),
        };
    }

    private IActionResult IdentityWriteResponse(Result result)
    {
        if (result.IsSuccess)
            return Ok(new StatusResponseDto<object> { Status = "ok" });

        return result.ErrorCode switch
        {
            "IDENTITY_NOT_FOUND" => NotFoundResponse(result.ErrorMessage),
            "PRIMARY_IDENTITY" or "LAST_IDENTITY" => ConflictResponse(result.ErrorMessage),
            _ => ResultResponse(result),
        };
    }

    /// <summary>
    /// Start the Twitch OAuth flow. Redirects the browser to Twitch's authorization page.
    /// Pass <c>redirect_uri</c> for mobile / desktop-loopback deep-link callbacks (e.g.
    /// <c>nomnomzbot://callback</c>). Pass <c>client=web</c> for the served-web dashboard: a full-page redirect
    /// can't receive a JSON token body, so the callback returns the tokens in the URL fragment + an HttpOnly
    /// cookie instead. A RETURNING operator's re-auth is additive: when the navigation carries a live web
    /// session cookie, the requested scope set widens to <c>base ∪ granted ∪ recorded-missing</c> so a re-grant
    /// clears every recorded gap and never drops an already-held scope (a fresh login gets the base set).
    /// Pass <c>invite</c> on a streamer sign-in to carry an invite code (S-INVITE-TIER): it is held in the
    /// server-side state and redeemed once, after sign-in, on the channel the sign-in opened.
    /// Pass <c>link=true</c> from a live web session to join this Twitch account with the signed-in person
    /// (<see cref="IIdentityJoinService"/>); the role is then always <c>person</c>.
    /// </summary>
    [HttpGet("twitch")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> StartTwitchOAuth(
        [FromQuery] string? redirect_uri,
        [FromQuery] string? client,
        [FromQuery] string? return_to,
        [FromQuery] string? return_route,
        [FromQuery] string? role,
        [FromQuery] string? invite = null,
        CancellationToken ct = default,
        [FromQuery] bool link = false
    )
    {
        if (!ClientRedirectPolicy.IsAllowed(redirect_uri))
            return BadRequest("Disallowed redirect_uri.");

        TwitchLoginRole loginRole = link ? TwitchLoginRole.Person : ParseLoginRole(role);
        // Only a broadcaster sign-in opens a channel; a viewer or moderator runs the identity-only callback.
        bool viewer = loginRole != TwitchLoginRole.Broadcaster;
        AuthSessionDto? arriving = await PeekArrivingSessionAsync(ct);
        if (link && arriving is null)
            return JoinNeedsSession(AuthEnums.Platform.Twitch, client, CaptureReturnOrigin(client));

        // Issue a single-use, server-side CSRF state nonce; only the opaque nonce travels through Twitch, and
        // the flow + optional mobile redirect + client class are held server-side so the callback can route
        // safely (the client class can't be tampered with in the query string on the way back). The return
        // path is normalized to a same-origin relative path (or dropped) BEFORE it enters the state. A viewer
        // or moderator flow also holds the arriving session's person and channel, so the callback can keep it.
        string state = await _oauthState.IssueAsync(
            new(
                loginRole switch
                {
                    _ when link => JoinFlow,
                    TwitchLoginRole.Broadcaster => "user",
                    TwitchLoginRole.Person => "person",
                    _ => "viewer",
                },
                redirect_uri,
                Client: client,
                LinkUserId: link ? arriving?.UserId : null,
                ReturnTo: ReturnPathPolicy.Normalize(return_to),
                ReturnRoute: NormalizeReturnRoute(return_route),
                ReturnOrigin: CaptureReturnOrigin(client),
                ArrivingUserId: viewer ? arriving?.UserId : null,
                ArrivingChannelId: viewer ? arriving?.BroadcasterId : null,
                InviteCode: viewer ? null : NormalizeInviteCode(invite),
                LinkSessionId: link ? arriving?.Id : null
            ),
            ct
        );

        Result<string> authUrl = await _authService.GetTwitchOAuthUrl(
            loginRole,
            state,
            GetPublicBaseUrl(),
            arriving?.BroadcasterId,
            ct,
            userHint: arriving?.UserId
        );
        if (authUrl.IsFailure)
            return IsWebClient(client) switch
            {
                true => LoginFailure(
                    AuthEnums.Platform.Twitch,
                    SignInFailure.AtStart(authUrl.ErrorCode),
                    CaptureReturnOrigin(client)
                ),
                false => ResultResponse(authUrl),
            };
        return Redirect(authUrl.Value);
    }

    /// <summary>
    /// The session of the person arriving on this anonymous navigation, when identifiable — a top-level
    /// browser redirect carries no Authorization header, but the served-web session's HttpOnly refresh cookie
    /// DOES ride along same-origin. Resolved via a read-only session peek (never consumes or rotates the
    /// token); any stale/invalid cookie just means "unknown" and the flow proceeds with the base scopes.
    /// </summary>
    private async Task<AuthSessionDto?> PeekArrivingSessionAsync(CancellationToken ct)
    {
        string? refreshToken = Request.Cookies["nnz_refresh_token"];
        if (string.IsNullOrWhiteSpace(refreshToken))
            return null;

        Result<AuthSessionDto> session = await _sessions.PeekSessionAsync(refreshToken, ct);
        return session.IsSuccess ? session.Value : null;
    }

    /// <summary>The answer to a join without the live web session it belongs to.</summary>
    private IActionResult JoinNeedsSession(string provider, string? client, string? returnOrigin) =>
        IsWebClient(client) switch
        {
            true => LoginFailure(provider, SignInFailure.Expired, returnOrigin),
            false => UnauthenticatedResponse(),
        };

    // False also for a join that comes back in another browser: it must never move the person of that one.
    private async Task<bool> IsJoinOfThisSessionAsync(
        TwitchOAuthFlowState flowState,
        CancellationToken ct
    ) =>
        await PeekArrivingSessionAsync(ct) is { } arriving
        && arriving.UserId == flowState.LinkUserId
        && arriving.Id == flowState.LinkSessionId;

    /// <summary>
    /// Joins the proven account with the signed-in person. The person who became the older one gets a new
    /// session; a person who stays the same gets the answer of a link.
    /// </summary>
    private async Task<IActionResult> FinishJoinAsync(
        IIdentityJoinService joins,
        Guid personId,
        ExternalIdentityProof proof,
        TwitchOAuthFlowState flowState,
        CancellationToken ct
    )
    {
        ExternalIdentityProof account = proof with { Grant = null };
        AuthContextDto context = BuildAuthContext();
        Result<IdentityJoin> join = await joins.JoinAsync(personId, account, context, ct);
        if (join.IsFailure && IsWebClient(flowState.Client))
            return LoginFailure(
                proof.Provider,
                SignInFailure.AtCallback(join.ErrorCode),
                flowState.ReturnOrigin
            );

        IdentityJoin? joined = join.IsSuccess ? join.Value : null;
        if (joined?.NewSession is { } session)
            return await BuildLoginResponseAsync(
                session,
                flowState.Client,
                flowState,
                inviteSuffix: string.Empty,
                ct
            );

        return BuildLinkResponse(
            join.WithValue(joined?.Identity!),
            proof.Provider,
            flowState.Client,
            flowState.RedirectUri,
            flowState.ReturnTo,
            flowState.ReturnOrigin
        );
    }

    /// <summary>
    /// Handle the OAuth callback from Twitch. Exchanges the authorization code for platform tokens and returns
    /// them in a JSON body (S098c: a mobile <c>redirect_uri</c> no longer carries any token in the query string
    /// — mobile is a native client and reads its tokens from this response body like any other native caller).
    /// The served-web flow is the only success path that still redirects, and only the short-lived access
    /// token rides in that redirect's URL fragment. A streamer sign-in that carried an invite code redeems it
    /// once on the channel it opened; the web fragment then adds <c>invite=redeemed</c>, or
    /// <c>invite=failed&amp;invite_reason=...</c>. A failed redeem never blocks the sign-in.
    /// </summary>
    [HttpGet("twitch/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> HandleTwitchCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromServices] IInviteCodeService invites,
        [FromServices] IIdentityJoinService joins,
        CancellationToken ct,
        [FromQuery] string? error = null
    )
    {
        string callbackUri = $"{GetPublicBaseUrl()}/api/v1/auth/twitch/callback";

        // Consume the single-use CSRF state nonce. A missing, expired, or forged nonce is rejected here — the
        // flow, mobile redirect, and channel id come only from the server-side payload, never the query string.
        TwitchOAuthFlowState? flowState = await _oauthState.ConsumeAsync(state, ct);
        if (flowState is null)
            return ExpiredSignIn(AuthEnums.Platform.Twitch, state);
        if (flowState.Provider is not null)
            return WrongCallback(flowState, AuthEnums.Platform.Twitch);
        if (string.IsNullOrEmpty(code))
            return TwitchSentNoCode(flowState, error);
        if (flowState.Flow == JoinFlow && !await IsJoinOfThisSessionAsync(flowState, ct))
            return JoinNeedsSession(
                AuthEnums.Platform.Twitch,
                flowState.Client,
                flowState.ReturnOrigin
            );

        string flow = flowState.Flow;
        string? mobileRedirectUri = flowState.RedirectUri;
        string? channelId = flowState.ChannelId;
        string? client = flowState.Client;

        if (flow == "bot")
        {
            Result<BotStatusDto> botResult = await _authService.HandleTwitchBotCallbackAsync(
                new() { Code = code, RedirectUri = callbackUri },
                ct
            );

            if (botResult.IsFailure)
            {
                if (!string.IsNullOrWhiteSpace(mobileRedirectUri))
                    return Redirect($"{mobileRedirectUri}?error=bot_auth_failed");

                return RelayFailure(botResult);
            }

            if (!string.IsNullOrWhiteSpace(mobileRedirectUri))
                return Redirect($"{mobileRedirectUri}?bot_connected=true");

            return Redirect($"{GetPublicBaseUrl()}/oauth-relay?bot_connected=true");
        }

        if (flow == "channel_bot")
        {
            if (
                string.IsNullOrWhiteSpace(channelId)
                || !Guid.TryParse(channelId, out Guid channelTenantId)
            )
                return BadRequest("Missing or invalid channel_id in state.");

            Result<BotStatusDto> channelBotResult =
                await _authService.HandleTwitchChannelBotCallbackAsync(
                    channelTenantId,
                    new() { Code = code, RedirectUri = callbackUri },
                    ct
                );

            if (channelBotResult.IsFailure)
            {
                if (!string.IsNullOrWhiteSpace(mobileRedirectUri))
                    return Redirect($"{mobileRedirectUri}?error=bot_auth_failed");

                return RelayFailure(channelBotResult);
            }

            if (!string.IsNullOrWhiteSpace(mobileRedirectUri))
                return Redirect($"{mobileRedirectUri}?custom_bot_connected=true");

            // Route through /oauth-relay so popup windows can postMessage the parent and close.
            return Redirect($"{GetPublicBaseUrl()}/oauth-relay?custom_bot_connected=true");
        }

        OAuthCallbackDto callback = new()
        {
            Code = code,
            State = state,
            RedirectUri = callbackUri,
        };
        if (flow == JoinFlow && flowState.LinkUserId is { } joiningUserId)
        {
            Result<ExternalIdentityProof> proof = await _authService.ProveTwitchIdentityAsync(
                callback,
                ct
            );
            return proof.IsFailure switch
            {
                true => TwitchSignInFailed(proof, flowState),
                false => await FinishJoinAsync(joins, joiningUserId, proof.Value, flowState, ct),
            };
        }

        Result<AuthResultDto> result = flow switch
        {
            "viewer" or "person" => await _authService.HandleTwitchViewerCallbackAsync(
                callback,
                BuildAuthContext(),
                ct,
                flowState.ArrivingUserId,
                flowState.ArrivingChannelId,
                flow == "person" ? TwitchLoginRole.Person : TwitchLoginRole.Viewer
            ),
            _ => await _authService.HandleTwitchCallbackAsync(callback, BuildAuthContext(), ct),
        };

        if (result.IsFailure)
            return TwitchSignInFailed(result, flowState);

        string inviteSuffix =
            flow == "user" && flowState.InviteCode is { } inviteCode
                ? await RedeemPendingInviteAsync(invites, result.Value, inviteCode, ct)
                : string.Empty;

        return await BuildLoginResponseAsync(result.Value, client, flowState, inviteSuffix, ct);
    }

    /// <summary>The answer to a Twitch sign-in whose code did not lead to a person.</summary>
    private IActionResult TwitchSignInFailed(Result failure, TwitchOAuthFlowState flowState)
    {
        if (!string.IsNullOrWhiteSpace(flowState.RedirectUri))
            return Redirect(
                $"{flowState.RedirectUri}?error=auth_failed&error_description={Uri.EscapeDataString(failure.ErrorMessage ?? "Authentication failed")}"
            );

        return IsWebClient(flowState.Client) switch
        {
            true => LoginFailure(
                AuthEnums.Platform.Twitch,
                SignInFailure.AtCallback(failure.ErrorCode),
                flowState.ReturnOrigin
            ),
            false => ResultResponse(failure),
        };
    }

    // A closed set of ASCII lower-case letters/digits (ShellRouteSlug's format) — echoed unescaped into a
    // redirect fragment, so anything else is dropped rather than validated further.
    private static string? NormalizeReturnRoute(string? returnRoute) =>
        (
            !string.IsNullOrWhiteSpace(returnRoute)
            && returnRoute.Length <= 64
            && returnRoute.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9')
        ) switch
        {
            true => returnRoute,
            false => null,
        };

    // An invite code is ASCII letters/digits, at most the stored 50 characters; anything else is dropped before
    // it enters the OAuth state.
    private static string? NormalizeInviteCode(string? invite) =>
        (
            !string.IsNullOrEmpty(invite)
            && invite.Length <= 50
            && invite.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')
        ) switch
        {
            true => invite,
            false => null,
        };

    /// <summary>
    /// Redeems the invite a streamer sign-in carried on the channel that person owns, and returns the redirect
    /// fragment part that tells the dashboard how it went.
    /// </summary>
    private static async Task<string> RedeemPendingInviteAsync(
        IInviteCodeService invites,
        AuthResultDto auth,
        string inviteCode,
        CancellationToken ct
    )
    {
        if (!GuidUlidCodec.TryDecode(auth.User.Id, out Guid userId))
            return InviteFailedSuffix("We could not tell which account signed in.");

        Result<RedeemInviteCodeResultDto> redeemed = await invites.RedeemForOwnerAsync(
            userId,
            inviteCode,
            ct
        );
        return redeemed.IsSuccess switch
        {
            true => "&invite=redeemed",
            false => InviteFailedSuffix(
                redeemed.ErrorMessage ?? "The invite could not be redeemed."
            ),
        };
    }

    private static string InviteFailedSuffix(string reason) =>
        $"&invite=failed&invite_reason={Uri.EscapeDataString(reason)}";

    /// <summary>
    /// Turns a successful login into the client-appropriate response — shared by the Twitch callback and the
    /// generic auth-code login callback. A mobile <c>redirect_uri</c> USED to carry both tokens in the
    /// deep-link query; S098c removed that entirely — a deep-link URI is logged by the OS activity manager and
    /// can leak via referrers/history, so no token (access or refresh) travels in a URL any more. Mobile is a
    /// native client: the <c>mobileRedirectUri</c> parameter now only distinguishes "this call originated from
    /// a mobile in-app browser" for logging/telemetry purposes, and the response is the same JSON body native
    /// clients get — <c>accessToken</c> + <c>refreshToken</c> in <c>Data</c>, for the app to read from the HTTP
    /// response and store in its OS keychain. The served-web dashboard alone still uses a redirect: the access
    /// token in the URL fragment (never sent to the server) + the refresh token in an HttpOnly + Secure + Lax
    /// cookie the SPA's JS can't read (XSS can't exfiltrate it).
    /// <para>
    /// A web flow that started on a second listed dashboard origin (<see cref="TwitchOAuthFlowState.ReturnOrigin"/>)
    /// gets no token in a URL to that origin and no cookie here: the login is held under a 60-second single-use
    /// code, and that origin redeems it through <c>web/exchange</c>, which sets the cookie on that origin.
    /// </para>
    /// <para>
    /// <paramref name="inviteSuffix"/> is the invite outcome part of the web fragment (empty when the sign-in
    /// carried no invite); it rides on both web paths.
    /// </para>
    /// </summary>
    private async Task<IActionResult> BuildLoginResponseAsync(
        AuthResultDto auth,
        string? client,
        TwitchOAuthFlowState flowState,
        string inviteSuffix,
        CancellationToken ct
    )
    {
        int expiresIn = (int)(auth.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;
        string returnTo = flowState.ReturnTo ?? "/app";
        string routeSuffix = (flowState.ReturnRoute is not null) switch
        {
            true => $"&return_route={flowState.ReturnRoute}",
            false => string.Empty,
        };

        if (IsWebClient(client))
        {
            string? returnOrigin = flowState.ReturnOrigin;
            bool crossOrigin = WebReturnOriginPolicy.IsCrossOriginTarget(
                returnOrigin,
                Request,
                _config,
                _env
            );
            SignInLog.LogInformation(
                "Web sign-in returns to {Target} (stored return origin {ReturnOrigin})",
                crossOrigin ? returnOrigin : GetPublicBaseUrl(),
                returnOrigin ?? "none"
            );
            if (crossOrigin && returnOrigin is not null)
            {
                string code = await _oauthState.IssueLoginHandoffAsync(new(returnOrigin, auth), ct);
                return Redirect(
                    $"{returnOrigin}{returnTo}#login_code={code}{routeSuffix}{inviteSuffix}"
                );
            }

            SetRefreshTokenCookie(auth.RefreshToken);
            string fragment =
                $"#access_token={Uri.EscapeDataString(auth.AccessToken)}&expires_in={expiresIn}"
                + routeSuffix
                + inviteSuffix;
            // Default to /app, never "/": the refresh-token cookie is scoped Path=/api/v1/auth (deliberately
            // narrow), so it is NEVER sent on a request to "/" — landing there right after this redirect always
            // looks logged-out to the root handler, which then serves the marketing landing page instead of the
            // dashboard (the access_token sitting in the fragment is never read because that page boots no SPA
            // code at all). /app has no such cookie dependency: it always serves the SPA shell directly, which
            // reads the fragment token itself.
            return Redirect($"{GetPublicBaseUrl()}{returnTo}{fragment}");
        }

        return Ok(
            new StatusResponseDto<object>
            {
                Data = new
                {
                    accessToken = auth.AccessToken,
                    refreshToken = auth.RefreshToken,
                    expiresIn,
                    user = auth.User,
                },
            }
        );
    }

    /// <summary>
    /// Stores the refresh token in a hardened cookie for the served-web flow: <c>HttpOnly</c> (JS can't read it,
    /// so XSS can't exfiltrate it), <c>Secure</c> (HTTPS only), <c>SameSite=Lax</c> (sent on the top-level
    /// OAuth-return navigation but not on cross-site sub-requests), scoped to the refresh endpoint path.
    /// Alongside it, sets <see cref="SetSessionMarkerCookie"/> — see that method for why a second cookie exists.
    /// </summary>
    private void SetRefreshTokenCookie(string refreshToken)
    {
        Response.Cookies.Append(
            "nnz_refresh_token",
            refreshToken,
            new()
            {
                HttpOnly = true,
                // Secure when actually served over HTTPS (production / the dev tunnel); relaxed for a plain
                // http://localhost self-host so the cookie still works there. localhost is a trusted origin.
                Secure = Request.IsPublicOriginHttps(_config),
                SameSite = SameSiteMode.Lax,
                Path = "/api/v1/auth",
                Expires = _timeProvider.GetUtcNow().AddDays(30),
            }
        );
        SetSessionMarkerCookie();
    }

    /// <summary>
    /// A second, valueless cookie mirroring <c>nnz_refresh_token</c>'s lifetime but scoped <c>Path=/</c> instead
    /// of <c>/api/v1/auth</c>. The refresh cookie is deliberately narrow-scoped (it's a bearer credential — no
    /// reason to hand it to every request on the origin), but that means the browser never attaches it to a
    /// request for <c>/</c>, so the root route's "is this visitor already signed in" check (<c>Program.cs</c>,
    /// landing-vs-dashboard) can never see it either — every returning signed-in visitor hitting <c>/</c> looked
    /// logged-out and got bounced to the marketing page instead of the dashboard (owner report 2026-09-10:
    /// "session lost persistence"). This cookie carries no secret, only presence; the root route reads it purely
    /// for routing, real authentication still runs on the HttpOnly refresh token via <c>/refresh</c>.
    /// </summary>
    private void SetSessionMarkerCookie() =>
        Response.Cookies.Append(
            "nnz_session",
            "1",
            new()
            {
                HttpOnly = true,
                Secure = Request.IsPublicOriginHttps(_config),
                SameSite = SameSiteMode.Lax,
                Path = "/",
                Expires = _timeProvider.GetUtcNow().AddDays(30),
            }
        );

    /// <summary>
    /// Clears the served-web refresh cookie (and its <see cref="SetSessionMarkerCookie"/> companion) on logout.
    /// Revoking the session server-side is not enough on its own: the browser still holds the cookies and would
    /// silently re-mint an access token via <c>/refresh</c> on the next load (or keep routing <c>/</c> to the
    /// dashboard), so a "logout" that leaves them in place isn't one. Each delete must carry the same
    /// <c>Path</c> the cookie was set with, or the browser keeps the original.
    /// </summary>
    private void ClearRefreshTokenCookie()
    {
        Response.Cookies.Delete(
            "nnz_refresh_token",
            new()
            {
                HttpOnly = true,
                Secure = Request.IsPublicOriginHttps(_config),
                SameSite = SameSiteMode.Lax,
                Path = "/api/v1/auth",
            }
        );
        Response.Cookies.Delete(
            "nnz_session",
            new()
            {
                HttpOnly = true,
                Secure = Request.IsPublicOriginHttps(_config),
                SameSite = SameSiteMode.Lax,
                Path = "/",
            }
        );
        ActAsCookie.Clear(HttpContext, _config);
    }

    /// <summary>
    /// Redeem the <c>login_code</c> a web sign-in handed to a second listed dashboard origin (it arrives in that
    /// page's URL fragment). The code works once and expires after 60 seconds. The request's <c>Origin</c> must be
    /// the origin the code was issued for; a wrong origin is refused and the code is spent all the same. On
    /// success the refresh token is set as the HttpOnly cookie on the calling origin and the access token is
    /// returned in the body.
    /// </summary>
    [HttpPost("web/exchange")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<WebLoginExchangeDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExchangeWebLoginCode(
        [FromBody] WebLoginExchangeRequest body,
        CancellationToken ct
    )
    {
        WebLoginHandoff? handoff = await _oauthState.ConsumeLoginHandoffAsync(body.Code, ct);
        if (handoff is null)
            return UnauthenticatedResponse("Invalid or expired login code.");

        string origin = Request.Headers.Origin.ToString();
        if (!string.Equals(handoff.Origin, origin, StringComparison.OrdinalIgnoreCase))
            return UnauthenticatedResponse("Login code rejected: wrong origin.");

        AuthResultDto auth = handoff.Auth;
        int expiresIn = (int)(auth.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;
        SetRefreshTokenCookie(auth.RefreshToken);
        return Ok(
            new StatusResponseDto<WebLoginExchangeDto>
            {
                Data = new(auth.AccessToken, expiresIn, auth.User),
            }
        );
    }

    /// <summary>
    /// Exchange an OAuth authorization code for platform tokens (mobile / SPA flow).
    /// The client handles the Twitch redirect directly and sends the code + redirect_uri
    /// to this endpoint for server-side token exchange.
    /// </summary>
    [HttpPost("twitch/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ExchangeCode(
        [FromBody] OAuthCallbackDto body,
        CancellationToken ct
    )
    {
        Result<AuthResultDto> result = await _authService.HandleTwitchCallbackAsync(
            body,
            BuildAuthContext(),
            ct
        );

        if (result.IsFailure)
            return ResultResponse(result);

        AuthResultDto auth = result.Value;
        int expiresIn = (int)(auth.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;

        return Ok(
            new StatusResponseDto<object>
            {
                Data = new
                {
                    accessToken = auth.AccessToken,
                    refreshToken = auth.RefreshToken,
                    expiresIn,
                    user = auth.User,
                },
            }
        );
    }

    /// <summary>
    /// Begin the no-secret login (Device Code Flow). Returns a short user code + the twitch.tv/activate URL to
    /// show the operator, plus the device code the client polls with. No Twitch app registration and no client
    /// secret — NomNomzBot's shipped public client id drives it. <c>role</c> works as in the browser start and
    /// is remembered with the device code; without it this is a streamer login.
    /// </summary>
    [HttpPost("twitch/device")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<DeviceCodeStartDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartTwitchDeviceLogin(
        CancellationToken ct,
        [FromQuery] string? role = null
    )
    {
        TwitchLoginRole loginRole = ParseLoginRole(role);
        Result<DeviceCodeStartDto> result = await _authService.StartTwitchDeviceLoginAsync(
            ct,
            loginRole
        );
        if (result.IsSuccess && loginRole != TwitchLoginRole.Broadcaster)
            await _oauthState.RememberDeviceRoleAsync(result.Value.DeviceCode, loginRole, ct);

        return ResultResponse(result);
    }

    private static TwitchLoginRole ParseLoginRole(string? role) =>
        Enum.TryParse(role, true, out TwitchLoginRole parsed) switch
        {
            true => parsed,
            false => TwitchLoginRole.Broadcaster,
        };

    /// <summary>
    /// Poll a streamer device login once. Until the operator approves, the status is <c>pending</c> /
    /// <c>slow_down</c>; on <c>authorized</c> the session is opened and the response carries the platform
    /// tokens + user, which the client establishes exactly as it would after the redirect callback.
    /// </summary>
    [HttpPost("twitch/device/poll")]
    [AllowAnonymous]
    [EnableRateLimiting("device-poll")]
    [ProducesResponseType<StatusResponseDto<DeviceLoginPollDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollTwitchDeviceLogin(
        [FromBody] DevicePollRequest body,
        [FromQuery] string? client,
        CancellationToken ct
    )
    {
        TwitchLoginRole? role = await _oauthState.FindDeviceRoleAsync(body.DeviceCode, ct);
        Result<DeviceLoginPollDto> result = await _authService.PollTwitchDeviceLoginAsync(
            body.DeviceCode,
            BuildAuthContext(),
            ct,
            role ?? TwitchLoginRole.Broadcaster
        );

        if (result.IsFailure)
            return ResultResponse(result);

        // Served-web dashboard: on approval, keep the long-lived refresh token in an HttpOnly + Secure cookie
        // the SPA's JS can never read (XSS can't exfiltrate it) and strip it from the JSON body. The browser
        // attaches the cookie automatically on the same-origin refresh call. Native clients keep the
        // token-in-body custody (a file/keychain vault — no browser XSS surface).
        DeviceLoginPollDto poll = result.Value;
        if (
            string.Equals(client, "web", StringComparison.OrdinalIgnoreCase)
            && poll is { Status: DeviceLoginStatus.Authorized, Auth: not null }
        )
        {
            SetRefreshTokenCookie(poll.Auth.RefreshToken);
            return Ok(
                new StatusResponseDto<DeviceLoginPollDto>
                {
                    Data = poll with { Auth = poll.Auth with { RefreshToken = string.Empty } },
                }
            );
        }

        return ResultResponse(result);
    }

    /// <summary>
    /// The login providers this deployment offers (platform-identity §5). Public — the login screen reads it
    /// before any auth. Each carries the handshake flows the client should run and whether it is currently
    /// enabled (a registered descriptor whose feature flag resolves true); disabled ones are returned so the
    /// client can show "coming soon" rather than a dead button. Twitch is always enabled.
    /// </summary>
    [HttpGet("providers")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<LoginProviderDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetLoginProviders(CancellationToken ct)
    {
        IReadOnlyList<LoginProviderDescriptor> enabled = await _loginProviders.EnabledAsync(ct);
        HashSet<string> enabledKeys = [.. enabled.Select(d => d.Key)];

        List<LoginProviderDto> providers =
        [
            .. _loginProviders.All.Select(d => new LoginProviderDto(
                d.Key,
                d.DisplayName,
                FlowTokens(d.SupportedFlows),
                enabledKeys.Contains(d.Key)
            )),
        ];

        return Ok(new StatusResponseDto<IReadOnlyList<LoginProviderDto>> { Data = providers });
    }

    /// <summary>
    /// Begin the no-secret device login for a provider (platform-identity §5). The literal <c>twitch/device</c>
    /// route is the <c>provider=twitch</c> case (literal segments win in routing), so existing clients are
    /// unaffected; this handles every other enabled provider. 404 <c>UNKNOWN_PROVIDER</c> / 403
    /// <c>PROVIDER_DISABLED</c> gate it.
    /// </summary>
    [HttpPost("{provider}/device")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<DeviceCodeStartDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartDeviceLogin(
        string provider,
        CancellationToken ct,
        [FromQuery] string? role = null
    )
    {
        IActionResult? gate = await ValidateEnabledProviderAsync(provider, ct);
        if (gate is not null)
            return gate;

        if (string.Equals(provider, AuthEnums.Platform.Twitch, StringComparison.OrdinalIgnoreCase))
            return await StartTwitchDeviceLogin(ct, role);

        ILoginIdentityProvider? impl = FindLoginImpl(provider);
        if (impl is null)
            return NotYetLoginable(provider);

        return ResultResponse(await impl.StartDeviceAsync(ct));
    }

    /// <summary>
    /// Poll a provider device login once (platform-identity §5). Delegates the Twitch case to the established
    /// streamer-session flow (incl. the web HttpOnly-cookie custody); other enabled providers plug in with
    /// their login seams.
    /// </summary>
    [HttpPost("{provider}/device/poll")]
    [AllowAnonymous]
    [EnableRateLimiting("device-poll")]
    [ProducesResponseType<StatusResponseDto<DeviceLoginPollDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollDeviceLogin(
        string provider,
        [FromBody] DevicePollRequest body,
        [FromQuery] string? client,
        CancellationToken ct
    )
    {
        IActionResult? gate = await ValidateEnabledProviderAsync(provider, ct);
        if (gate is not null)
            return gate;

        if (string.Equals(provider, AuthEnums.Platform.Twitch, StringComparison.OrdinalIgnoreCase))
            return await PollTwitchDeviceLogin(body, client, ct);

        ILoginIdentityProvider? impl = FindLoginImpl(provider);
        if (impl is null)
            return NotYetLoginable(provider);

        return await PollExternalDeviceLoginAsync(impl, body.DeviceCode, client, ct);
    }

    /// <summary>
    /// Non-Twitch device poll: a pending grant surfaces as the loop status; an approved grant runs the generic
    /// login (<see cref="IExternalLoginService"/>) into a tenant-less session, with the same web HttpOnly-cookie
    /// refresh-token custody as the Twitch path.
    /// </summary>
    private async Task<IActionResult> PollExternalDeviceLoginAsync(
        ILoginIdentityProvider impl,
        string deviceCode,
        string? client,
        CancellationToken ct
    )
    {
        Result<ExternalIdentityProof> poll = await impl.PollDeviceAsync(deviceCode, ct);
        if (poll.IsFailure)
        {
            if (poll.ErrorCode == "SERVICE_UNAVAILABLE")
                return ServiceUnavailableResponse(poll.ErrorMessage);

            // pending / slow_down / expired / denied / error — the client loops on this status.
            return Ok(
                new StatusResponseDto<DeviceLoginPollDto>
                {
                    Data = new(poll.ErrorCode ?? DeviceLoginStatus.Error),
                }
            );
        }

        Result<AuthResultDto> login = await _externalLogin.LoginAsync(
            poll.Value,
            BuildAuthContext(),
            ct
        );
        // Same fix as the Twitch device poll: once the provider authorized the device code, a failure
        // establishing the local session must still surface as a terminal poll status (HTTP 200) — a
        // non-200 here is silently tolerated by the client's poll loop until the device code expires.
        if (login.IsFailure)
            return Ok(
                new StatusResponseDto<DeviceLoginPollDto> { Data = new(DeviceLoginStatus.Error) }
            );

        DeviceLoginPollDto dto = new(DeviceLoginStatus.Authorized, login.Value);
        if (
            string.Equals(client, "web", StringComparison.OrdinalIgnoreCase) && dto.Auth is not null
        )
        {
            SetRefreshTokenCookie(dto.Auth.RefreshToken);
            return Ok(
                new StatusResponseDto<DeviceLoginPollDto>
                {
                    Data = dto with { Auth = dto.Auth with { RefreshToken = string.Empty } },
                }
            );
        }

        return Ok(new StatusResponseDto<DeviceLoginPollDto> { Data = dto });
    }

    /// <summary>
    /// Begin an auth-code + PKCE login for a provider (kick / twitter, platform-identity §10.3): generate the
    /// PKCE pair, stash the verifier + provider key server-side under a single-use state nonce, and 302 the
    /// whole page to the provider's authorize URL. 404 <c>UNKNOWN_PROVIDER</c> / 403 <c>PROVIDER_DISABLED</c> gate it;
    /// a web client goes back to the login page instead. <c>role=broadcaster</c> also asks the streamer
    /// permissions and keeps them for the channel; any other role, or none, asks who the person is.
    /// <c>link=true</c> from a live web session joins the account with the signed-in person, whatever the role.
    /// </summary>
    [HttpGet("{provider}")]
    [HttpGet("{provider}/authorize")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> StartExternalAuthorize(
        string provider,
        [FromQuery] string? redirect_uri,
        [FromQuery] string? client,
        [FromQuery] string? return_to,
        CancellationToken ct,
        [FromQuery] string? role = null,
        [FromQuery] bool link = false
    )
    {
        bool forStreamer =
            !link && string.Equals(role, "broadcaster", StringComparison.OrdinalIgnoreCase);
        if (!ClientRedirectPolicy.IsAllowed(redirect_uri))
            return BadRequest("Disallowed redirect_uri.");

        bool isWeb = IsWebClient(client);
        string? returnOrigin = CaptureReturnOrigin(client);
        IActionResult? gate = await ValidateEnabledProviderAsync(provider, ct);
        if (gate is not null)
            return isWeb ? LoginFailure(provider, SignInFailure.NotSetUp, returnOrigin) : gate;

        IAuthCodeLoginProvider? impl = FindAuthCodeImpl(provider);
        if (impl is null)
            return isWeb switch
            {
                true => LoginFailure(provider, SignInFailure.NotSetUp, returnOrigin),
                false => NotYetLoginable(provider),
            };

        AuthSessionDto? joining = link ? await PeekArrivingSessionAsync(ct) : null;
        if (link && joining is null)
            return JoinNeedsSession(provider, client, returnOrigin);

        PkceCodePair pkce = PkceCodePair.Generate();
        string callbackUri = $"{GetPublicBaseUrl()}/api/v1/auth/{provider}/callback";
        string state = await _oauthState.IssueAsync(
            new(
                forStreamer switch
                {
                    _ when link => JoinFlow,
                    true => StreamerLoginFlow,
                    false => "login",
                },
                redirect_uri,
                Client: client,
                Provider: provider.ToLowerInvariant(),
                CodeVerifier: pkce.Verifier,
                LinkUserId: joining?.UserId,
                ReturnTo: ReturnPathPolicy.Normalize(return_to),
                ReturnOrigin: returnOrigin,
                LinkSessionId: joining?.Id
            ),
            ct
        );

        Result<Uri> url = await impl.BuildAuthorizeUrlAsync(
            state,
            callbackUri,
            pkce.Challenge,
            ct,
            forStreamer
        );
        if (url.IsSuccess)
            return Redirect(url.Value.ToString());

        return isWeb switch
        {
            true => LoginFailure(provider, SignInFailure.AtStart(url.ErrorCode), returnOrigin),
            false => ResultResponse(url),
        };
    }

    /// <summary>
    /// The auth-code login callback (kick / twitter). The literal <c>twitch/callback</c> route wins for Twitch;
    /// this handles every other provider, exchanging the code with the stored PKCE verifier into a session and
    /// responding per the client class (mobile deep-link / served-web fragment+cookie / JSON).
    /// </summary>
    [HttpGet("{provider}/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> HandleExternalCallback(
        string provider,
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromServices] IIntegrationOAuthService connects,
        [FromServices] IIdentityJoinService joins,
        CancellationToken ct,
        [FromQuery] string? error = null
    )
    {
        // Kick sends a channel or bot account connect back here too, so its app needs one redirect address. The
        // state says which connect it is, and the connect callback finishes it, a refusal at Kick included.
        if (await connects.PendingProviderAsync(state, ct) is { } connecting)
            return LocalRedirect(
                $"/api/v1/integrations/{connecting}/callback{Request.QueryString.ToUriComponent()}"
            );

        TwitchOAuthFlowState? flowState = await _oauthState.ConsumeAsync(state, ct);
        if (flowState is null)
            return ExpiredSignIn(provider, state);
        if (
            flowState.CodeVerifier is null
            || !string.Equals(flowState.Provider, provider, StringComparison.OrdinalIgnoreCase)
        )
            return WrongCallback(flowState, provider);

        bool isWeb = IsWebClient(flowState.Client);
        if (string.IsNullOrEmpty(code))
            return isWeb switch
            {
                true => LoginFailure(
                    provider,
                    SignInFailure.FromPlatform(error),
                    flowState.ReturnOrigin
                ),
                false => BadRequest("Missing code."),
            };
        if (flowState.Flow == JoinFlow && !await IsJoinOfThisSessionAsync(flowState, ct))
            return JoinNeedsSession(provider, flowState.Client, flowState.ReturnOrigin);

        IAuthCodeLoginProvider? impl = FindAuthCodeImpl(provider);
        if (impl is null)
            return NotYetLoginable(provider);

        string callbackUri = $"{GetPublicBaseUrl()}/api/v1/auth/{provider}/callback";
        Result<ExternalIdentityProof> proof = await impl.ExchangeCodeAsync(
            code,
            callbackUri,
            flowState.CodeVerifier,
            ct
        );
        if (proof.IsFailure)
        {
            if (!string.IsNullOrWhiteSpace(flowState.RedirectUri))
                return Redirect($"{flowState.RedirectUri}?error=auth_failed");
            return isWeb switch
            {
                true => LoginFailure(
                    provider,
                    SignInFailure.AtCallback(proof.ErrorCode),
                    flowState.ReturnOrigin
                ),
                false => ResultResponse(proof),
            };
        }

        if (flowState.Flow == JoinFlow && flowState.LinkUserId is { } joiningUserId)
            return await FinishJoinAsync(joins, joiningUserId, proof.Value, flowState, ct);

        // A LINK flow attaches the proven identity to the already-authenticated user carried in the state; a
        // plain login turns it into a tenant-less session. Same proof, different destination.
        if (flowState.LinkUserId is { } linkUserId)
        {
            Result<UserIdentityDto> link = await _identities.LinkAsync(linkUserId, proof.Value, ct);
            return BuildLinkResponse(
                link,
                provider,
                flowState.Client,
                flowState.RedirectUri,
                flowState.ReturnTo,
                flowState.ReturnOrigin
            );
        }

        // A plain sign-in stores no token, whatever the platform put in it.
        Result<AuthResultDto> login = await _externalLogin.LoginAsync(
            flowState.Flow == StreamerLoginFlow ? proof.Value : proof.Value with { Grant = null },
            BuildAuthContext(),
            ct
        );
        if (login.IsFailure)
            return isWeb switch
            {
                true => LoginFailure(
                    provider,
                    SignInFailure.AtCallback(login.ErrorCode),
                    flowState.ReturnOrigin
                ),
                false => ResultResponse(login),
            };

        return await BuildLoginResponseAsync(
            login.Value,
            flowState.Client,
            flowState,
            string.Empty,
            ct
        );
    }

    /// <summary>
    /// Turns a link-callback outcome into the client-appropriate response. A mobile <c>redirect_uri</c> and the
    /// served-web dashboard get a deep-link / same-origin redirect carrying <c>linked=&lt;provider&gt;</c> (or
    /// <c>link_error</c>); native clients get a JSON body. No tokens are involved — the identity is already the
    /// caller's, and the session is unchanged.
    /// </summary>
    private IActionResult BuildLinkResponse(
        Result<UserIdentityDto> link,
        string provider,
        string? client,
        string? mobileRedirectUri,
        string? returnTo,
        string? returnOrigin
    )
    {
        if (!string.IsNullOrWhiteSpace(mobileRedirectUri))
        {
            string outcome = link.IsSuccess switch
            {
                true => $"linked={Uri.EscapeDataString(provider)}",
                false => $"link_error={Uri.EscapeDataString(link.ErrorCode ?? "link_failed")}",
            };
            return Redirect(
                $"{mobileRedirectUri}{(mobileRedirectUri.Contains('?') ? '&' : '?')}{outcome}"
            );
        }

        if (string.Equals(client, "web", StringComparison.OrdinalIgnoreCase))
        {
            string fragment = link.IsSuccess switch
            {
                true => $"#linked={Uri.EscapeDataString(provider)}",
                false => $"#link_error={Uri.EscapeDataString(link.ErrorCode ?? "link_failed")}",
            };
            // A link started from the settings page returns to the settings page (validated at issue).
            // Default to /app, never "/" — see BuildLoginResponse's identical fallback for why: the
            // refresh-token cookie's Path=/api/v1/auth scope means "/" always looks logged-out right after a
            // redirect here, serving the marketing landing page instead of the dashboard. /app has no such
            // dependency; it always serves the SPA shell directly. No token rides here, so a listed second
            // dashboard origin the link started from gets the outcome directly.
            return Redirect($"{ReturnOriginOrBase(returnOrigin)}{returnTo ?? "/app"}{fragment}");
        }

        return IdentityWriteResponse(link);
    }

    /// <summary>Wire tokens for the flows a provider supports (<c>device_code</c>/<c>auth_code_pkce</c>/<c>auth_code</c>).</summary>
    private static IReadOnlyList<string> FlowTokens(LoginFlows flows)
    {
        List<string> tokens = [];
        if (flows.HasFlag(LoginFlows.DeviceCode))
            tokens.Add("device_code");
        if (flows.HasFlag(LoginFlows.AuthCodePkce))
            tokens.Add("auth_code_pkce");
        if (flows.HasFlag(LoginFlows.AuthCode))
            tokens.Add("auth_code");
        return tokens;
    }

    /// <summary>404 if the provider is unknown, 403 if it is registered but disabled; otherwise null (proceed).</summary>
    private async Task<IActionResult?> ValidateEnabledProviderAsync(
        string provider,
        CancellationToken ct
    )
    {
        if (_loginProviders.Get(provider).IsFailure)
            return NotFoundResponse($"Unknown login provider '{provider}'.");

        IReadOnlyList<LoginProviderDescriptor> enabled = await _loginProviders.EnabledAsync(ct);
        bool isEnabled = enabled.Any(d =>
            string.Equals(d.Key, provider, StringComparison.OrdinalIgnoreCase)
        );

        return isEnabled ? null : UnauthorizedResponse($"Login provider '{provider}' is disabled.");
    }

    private IActionResult NotYetLoginable(string provider) =>
        StatusCode(
            StatusCodes.Status501NotImplemented,
            new StatusResponseDto<object>
            {
                Status = "error",
                Message = $"Device login for '{provider}' is not yet implemented.",
            }
        );

    /// <summary>
    /// Refresh an expired access token. Custody — cookie (web) vs body (native) — is decided by whether the
    /// request itself carries the <c>nnz_refresh_token</c> HttpOnly cookie; a caller-controlled <c>?client=</c>
    /// query flag is never consulted (S098c — it let any caller flip which custody path a request took). A
    /// cookie-borne refresh additionally requires an allowed Origin: <c>SameSite=Lax</c> alone still lets a
    /// top-level cross-site navigation attach the cookie, so a forged Origin/Referer is rejected outright. A
    /// body-borne (native) refresh carries no ambient browser credential, so it is not subject to that check.
    /// <para>
    /// While an act-as session is open (the <c>nnz_act_as</c> cookie on web, <c>actAsToken</c> in the body on
    /// native), the refresh hands back the SAME impersonated user under the same support session — the response
    /// then carries <c>impersonation</c> and no refresh token, and the operator's own refresh token is left
    /// untouched. Once that session is over the act-as cookie is cleared and the operator's own session is
    /// refreshed instead, so the dashboard reloads as the operator.
    /// </para>
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicyNames.Session)]
    public async Task<IActionResult> RefreshToken(
        [FromBody] RefreshTokenRequest? request,
        [FromQuery] string? client,
        CancellationToken ct
    )
    {
        string? cookieRefreshToken = Request.Cookies["nnz_refresh_token"];
        string? cookieActAsToken = ActAsCookie.Read(Request);
        bool isWebClient =
            !string.IsNullOrWhiteSpace(cookieRefreshToken) || cookieActAsToken is not null;

        if (isWebClient && !HasAllowedOrigin())
            return UnauthenticatedResponse("Refresh rejected: untrusted origin.");

        string? actAsToken = isWebClient ? cookieActAsToken : request?.ActAsToken;
        if (!string.IsNullOrWhiteSpace(actAsToken))
        {
            Result<ImpersonationTokenDto> actAs = await _impersonation.RefreshAsync(actAsToken, ct);
            if (actAs.IsSuccess)
                return ActAsSessionResponse(actAs.Value, isWebClient);
            if (isWebClient)
                ActAsCookie.Clear(HttpContext, _config);
        }

        string? refreshToken = isWebClient ? cookieRefreshToken : request?.RefreshToken;
        if (string.IsNullOrWhiteSpace(refreshToken))
            return UnauthenticatedResponse();

        return await RefreshOperatorSessionAsync(refreshToken, isWebClient, ct);
    }

    /// <summary>
    /// Leave an act-as session from inside it (the Exit button while acting): closes the support session the
    /// act-as token runs under — the same audited end, <c>sid</c> revocation and owner notice as ending it with
    /// the operator's token — clears the act-as cookie, and hands back the OPERATOR's own session. Web gets it
    /// through the normal HttpOnly refresh cookie; native sends its own refresh token in the body. With no
    /// operator refresh token to resume, the session still ends and the response carries no token.
    /// </summary>
    [HttpPost("impersonation/exit")]
    [Authorize]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ExitImpersonation(
        [FromBody] RefreshTokenRequest? request,
        [FromServices] IPlatformAdminService platformAdmin,
        CancellationToken ct
    )
    {
        string? cookieRefreshToken = Request.Cookies["nnz_refresh_token"];
        bool isWebClient = !string.IsNullOrWhiteSpace(cookieRefreshToken);
        if (isWebClient && !HasAllowedOrigin())
            return UnauthenticatedResponse("Exit rejected: untrusted origin.");

        Result ended = await EndActAsSessionAsync(platformAdmin, ct);
        if (ended.IsFailure)
            return ResultResponse(ended);

        string? refreshToken = isWebClient ? cookieRefreshToken : request?.RefreshToken;
        if (string.IsNullOrWhiteSpace(refreshToken))
            return Ok(new StatusResponseDto<object> { Status = "ok" });

        return await RefreshOperatorSessionAsync(refreshToken, isWebClient, ct);
    }

    /// <summary>
    /// Ends the act-as session the current token runs under, through the operator's own end-impersonation path,
    /// and clears the act-as cookie. <c>INVALID_STATE</c> when the token is not an act-as token; a session that
    /// is already over is a success.
    /// </summary>
    private async Task<Result> EndActAsSessionAsync(
        IPlatformAdminService platformAdmin,
        CancellationToken ct
    )
    {
        if (!ImpersonationSessionCheck.TryReadActAs(User, out Guid grantId, out string actor))
            return Result.Failure("This session is not acting as anyone.", "INVALID_STATE");

        Result<Guid> operatorPrincipal = await _impersonation.FindOperatorAsync(grantId, actor, ct);
        Result ended = operatorPrincipal switch
        {
            { IsSuccess: true } => await platformAdmin.EndImpersonationAsync(
                operatorPrincipal.Value,
                grantId,
                ct
            ),
            { ErrorCode: "IMPERSONATION_ENDED" } => Result.Success(),
            _ => operatorPrincipal,
        };
        if (ended.IsSuccess)
            ActAsCookie.Clear(HttpContext, _config);
        return ended;
    }

    /// <summary>
    /// The act-as refresh response: the re-minted act-as token for the SAME target, the target's profile, and the
    /// session it runs under. Never a refresh token — the operator's own one is not consumed while acting.
    /// </summary>
    private IActionResult ActAsSessionResponse(ImpersonationTokenDto token, bool isWebClient)
    {
        if (isWebClient)
            ActAsCookie.Set(HttpContext, _config, token.AccessToken);

        int expiresIn = (int)(token.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;
        return Ok(
            new StatusResponseDto<object>
            {
                Data = new
                {
                    accessToken = token.AccessToken,
                    expiresIn,
                    user = token.User,
                    impersonation = new
                    {
                        sessionId = token.SessionId,
                        expiresAt = token.ExpiresAt,
                    },
                },
            }
        );
    }

    /// <summary>Rotates the operator's own refresh token into a fresh session, per the request's custody.</summary>
    private async Task<IActionResult> RefreshOperatorSessionAsync(
        string refreshToken,
        bool isWebClient,
        CancellationToken ct
    )
    {
        Result<AuthResultDto> result = await _authService.RefreshTokenAsync(
            refreshToken,
            BuildAuthContext(),
            ct
        );

        if (result.IsFailure)
            return ResultResponse(result);

        AuthResultDto auth = result.Value;
        int expiresIn = (int)(auth.ExpiresAt - _timeProvider.GetUtcNow().UtcDateTime).TotalSeconds;

        // Web: rotate the HttpOnly cookie and DON'T hand the refresh token back in the JS-readable body.
        if (isWebClient)
        {
            SetRefreshTokenCookie(auth.RefreshToken);
            return Ok(
                new StatusResponseDto<object>
                {
                    Data = new
                    {
                        accessToken = auth.AccessToken,
                        expiresIn,
                        user = auth.User,
                    },
                }
            );
        }

        return Ok(
            new StatusResponseDto<object>
            {
                Data = new
                {
                    accessToken = auth.AccessToken,
                    refreshToken = auth.RefreshToken,
                    expiresIn,
                    user = auth.User,
                },
            }
        );
    }

    /// <summary>
    /// True when the request's Origin (falling back to the Referer's origin) is trusted for a cookie-borne
    /// refresh: either the origin that SERVED this request — the web dashboard is served by the bot, so its
    /// refresh call is same-origin by construction, and a cross-site forgery cannot forge that origin — or
    /// one of the configured <c>Cors:Origins</c> (the same list the CORS middleware enforces, read here
    /// directly rather than kept as a second copy) for a dashboard hosted elsewhere. Neither header present
    /// is treated as untrusted.
    /// <para>
    /// Requiring the CORS list ALONE is what silently broke session persistence: every deployment whose host
    /// nobody had added — the deployed dev host, a LAN address, any self-hoster's own domain — had its
    /// refresh rejected on every load and was thrown back to the login screen. The match stays exact
    /// (scheme + host + port), so a same-host origin on another scheme or port is still refused.
    /// </para>
    /// </summary>
    private bool HasAllowedOrigin()
    {
        string? origin = Request.Headers.Origin.ToString();
        if (
            string.IsNullOrEmpty(origin)
            && Request.Headers.TryGetValue("Referer", out StringValues referer)
        )
        {
            if (Uri.TryCreate(referer.ToString(), UriKind.Absolute, out Uri? refererUri))
                origin = $"{refererUri.Scheme}://{refererUri.Authority}";
        }

        if (string.IsNullOrEmpty(origin))
            return false;

        // The PUBLIC origin, not Request.Scheme://Request.Host: behind a TLS-terminating proxy the request
        // reaches Kestrel as plain http, so the raw comparison pitted "https://host" against "http://host"
        // and rejected the dashboard's own same-origin refresh on every load of every proxied deployment.
        if (
            string.Equals(GetPublicBaseUrl(), origin, StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                $"{Request.Scheme}://{Request.Host.Value}",
                origin,
                StringComparison.OrdinalIgnoreCase
            )
        )
            return true;

        // Development runs the dashboard dev server and the API on different loopback ports, and that port
        // moves; a hardcoded allowlist strands the developer on a rejected refresh. Loopback carries no
        // cross-site risk, so the policy trusts any loopback origin there — never outside Development.
        return WebReturnOriginPolicy.IsListed(origin, _config, _env);
    }

    /// <summary>
    /// Log out the current session, revoking its refresh tokens. While acting as someone the person logging out
    /// is the OPERATOR: the act-as session ends and the operator's own web session (the refresh cookie) is
    /// revoked — the impersonated user's own sessions are never touched.
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(
        [FromServices] IPlatformAdminService platformAdmin,
        CancellationToken ct
    )
    {
        if (ImpersonationSessionCheck.IsActAsToken(User))
            return await LogoutOperatorWhileActingAsync(platformAdmin, everywhere: false, ct);

        string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        string? sessionId = User.FindFirstValue("sid");
        if (
            !Guid.TryParse(userId, out Guid userGuid)
            || !Guid.TryParse(sessionId, out Guid sessionGuid)
        )
            return UnauthenticatedResponse();

        Result result = await _authService.LogoutAsync(userGuid, sessionGuid, ct);
        ClearRefreshTokenCookie();
        return ResultResponse(result);
    }

    /// <summary>
    /// Log out of all the current user's sessions, revoking every refresh token they hold. While acting as
    /// someone this is the OPERATOR's "everywhere": the act-as session ends and every session of the operator
    /// behind the refresh cookie is revoked — never the impersonated user's.
    /// </summary>
    [HttpPost("logout/all")]
    [Authorize]
    public async Task<IActionResult> LogoutAll(
        [FromServices] IPlatformAdminService platformAdmin,
        CancellationToken ct
    )
    {
        if (ImpersonationSessionCheck.IsActAsToken(User))
            return await LogoutOperatorWhileActingAsync(platformAdmin, everywhere: true, ct);

        string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userId, out Guid userGuid))
            return UnauthenticatedResponse();

        Result<int> result = await _authService.LogoutAllAsync(userGuid, ct);
        ClearRefreshTokenCookie();
        return ResultResponse(result);
    }

    /// <summary>
    /// A logout pressed while acting: ends the act-as session, then revokes the operator's own session(s) found
    /// through the web refresh cookie (a native client drops its own vault). The act-as token's subject and
    /// <c>sid</c> are the impersonated user and the support grant, so the plain logout path would otherwise
    /// revoke the wrong thing and leave the support session open.
    /// </summary>
    private async Task<IActionResult> LogoutOperatorWhileActingAsync(
        IPlatformAdminService platformAdmin,
        bool everywhere,
        CancellationToken ct
    )
    {
        Result ended = await EndActAsSessionAsync(platformAdmin, ct);

        string? cookieRefreshToken = Request.Cookies["nnz_refresh_token"];
        if (!string.IsNullOrWhiteSpace(cookieRefreshToken))
        {
            Result<AuthSessionDto> operatorSession = await _sessions.PeekSessionAsync(
                cookieRefreshToken,
                ct
            );
            if (operatorSession.IsSuccess && everywhere)
                await _authService.LogoutAllAsync(operatorSession.Value.UserId, ct);
            else if (operatorSession.IsSuccess)
                await _authService.LogoutAsync(
                    operatorSession.Value.UserId,
                    operatorSession.Value.Id,
                    ct
                );
        }

        ClearRefreshTokenCookie();
        return ResultResponse(ended);
    }

    // ── Bot account OAuth ─────────────────────────────────────────────────────

    /// <summary>
    /// Start the OAuth flow for the platform-shared bot account. This is a platform-level registration on top
    /// of the operator's account (not a login), so it is Plane-C gated (identity-auth §5,
    /// <c>platform · iam:manage</c> — the policy name is the IAM permission key verbatim, audited on SaaS).
    /// Returns the Twitch authorize URL for the client to open — the resulting token is stored globally (no
    /// per-channel binding). First-run setup uses the wizard's <c>system/setup/bot/oauth-url</c> instead
    /// (before an admin exists).
    /// </summary>
    [HttpGet("twitch/bot")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<OAuthStartDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartBotOAuth(
        [FromQuery] string? redirect_uri,
        CancellationToken ct
    )
    {
        if (!ClientRedirectPolicy.IsAllowed(redirect_uri))
            return BadRequest("Disallowed redirect_uri.");

        string state = await _oauthState.IssueAsync(new("bot", redirect_uri), ct);

        Result<string> authUrl = await _authService.GetTwitchBotOAuthUrl(
            state,
            GetPublicBaseUrl(),
            ct
        );
        if (authUrl.IsFailure)
            return ResultResponse(authUrl);
        return Ok(new StatusResponseDto<OAuthStartDto> { Data = new(authUrl.Value, state) });
    }

    /// <summary>Get the current platform-shared bot account connection status (platform-operator only).</summary>
    [HttpGet("twitch/bot/status")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<BotStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBotStatus(CancellationToken ct)
    {
        Result<BotStatusDto> result = await _authService.GetBotStatusAsync(ct);
        return ResultResponse(result);
    }

    /// <summary>Disconnect the platform-shared bot account, revoking its Twitch token (platform-operator only).</summary>
    [NotDestructive(
        "Clears the bot account's stored authorization; no rows are deleted and the account re-authorizes through the device-code flow."
    )]
    [HttpDelete("twitch/bot")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> DisconnectBot(CancellationToken ct)
    {
        Result result = await _authService.DisconnectBotAsync(ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Begin the bot-account device login (no secret). The operator approves the bot's own Twitch account at
    /// twitch.tv/activate and the client polls until connected. Admin-gated once setup is complete (adding/
    /// replacing a bot later, from Settings) — but the first-time setup wizard authorizes the bot BEFORE the
    /// streamer signs in, so this stays anonymous during that bootstrap window, exactly the same "open until
    /// setup finishes" gate <see cref="SystemController"/>'s setup/* endpoints already use.
    /// </summary>
    [HttpPost("twitch/bot/device")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<DeviceCodeStartDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartBotDeviceLogin(CancellationToken ct)
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        Result<DeviceCodeStartDto> result = await _authService.StartBotDeviceLoginAsync(ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Poll a bot device login once; on <c>authorized</c> the shared bot account is connected + vaulted. Open
    /// during the same setup bootstrap window as <see cref="StartBotDeviceLogin"/> — see its remarks.
    /// </summary>
    [HttpPost("twitch/bot/device/poll")]
    [AllowAnonymous]
    [EnableRateLimiting("device-poll")]
    [ProducesResponseType<StatusResponseDto<DeviceBotPollDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollBotDeviceLogin(
        [FromBody] DevicePollRequest body,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        Result<DeviceBotPollDto> result = await _authService.PollBotDeviceLoginAsync(
            body.DeviceCode,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Begin a bot device login for ONE channel's own bot. The shared start above is admin-only once setup is
    /// complete, so a streamer could never begin connecting their own bot; this one is gated like the channel
    /// poll (Gate-2 <c>channelbot:connect</c> on this channel) and refuses a plan without its own bot.
    /// </summary>
    [HttpPost("twitch/channels/{channelId:guid}/bot/device")]
    [RequireAction("channelbot:connect")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<DeviceCodeStartDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartChannelBotDeviceLogin(
        Guid channelId,
        CancellationToken ct
    ) => ResultResponse(await _authService.StartChannelBotDeviceLoginAsync(channelId, ct));

    /// <summary>
    /// Poll a bot device login for ONE channel; on <c>authorized</c> that channel gets its own custom bot,
    /// vaulted against it and authorized for it, leaving the shared platform bot untouched.
    /// <para>
    /// This is the endpoint the dashboard's channel Integrations page must use. Previously only the shared
    /// flow existed, so a channel connecting "its bot" replaced the platform bot every other channel speaks
    /// through — the 2026-09-04 incident. Unlike that flow this one is authenticated and tenant-scoped: the
    /// caller must already be able to manage this channel, so there is no bootstrap window to leave open.
    /// </para>
    /// </summary>
    [HttpPost("twitch/channels/{channelId:guid}/bot/device/poll")]
    // Who speaks in a channel is the broadcaster's decision, so this has the same key as the browser sign-in.
    [RequireAction("channelbot:connect")]
    [EnableRateLimiting("device-poll")]
    [ProducesResponseType<StatusResponseDto<DeviceBotPollDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollChannelBotDeviceLogin(
        Guid channelId,
        [FromBody] DevicePollRequest body,
        CancellationToken ct
    )
    {
        Result<DeviceBotPollDto> result = await _authService.PollChannelBotDeviceLoginAsync(
            channelId,
            body.DeviceCode,
            ct
        );
        return ResultResponse(result);
    }

    // Mirrors SystemController's own IsSetupCompleteAsync exactly (same two facts, same "explicitly finalized
    // OR (a RECORDED Twitch app decision + platform bot) both present" rule) so this controller's bootstrap-
    // window gate can never drift from the one setup/* already enforces.
    private async Task<bool> IsSetupCompleteAsync(CancellationToken ct)
    {
        if (await _credentials.GetValueAsync("system", "setup_complete", ct) == "true")
            return true;

        bool hasTwitchDecision = await _credentials.IsAppDecisionRecordedAsync("twitch", ct);
        Result<BotStatusDto> botStatus = await _authService.GetBotStatusAsync(ct);
        bool hasPlatformBot = botStatus is { IsSuccess: true, Value.Connected: true };

        return hasTwitchDecision && hasPlatformBot;
    }
}
