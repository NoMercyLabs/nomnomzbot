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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using ConfigEntity = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// System-level setup and readiness endpoints.
/// These are mostly anonymous — the system must be configurable before any user can log in.
/// Once setup is complete, destructive actions require admin authentication.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/system")]
[AllowAnonymous]
[Tags("System")]
public class SystemController : BaseController
{
    private readonly IAuthService _authService;
    private readonly IApplicationDbContext _db;
    private readonly IConfiguration _config;
    private readonly ITokenProtector _protector;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly IHostEnvironment _env;
    private readonly ITwitchOAuthStateService _oauthState;
    private readonly IDeploymentProfileService _deployment;

    public SystemController(
        IAuthService authService,
        IApplicationDbContext db,
        IConfiguration config,
        ITokenProtector protector,
        ISystemCredentialsProvider credentials,
        IHostEnvironment env,
        ITwitchOAuthStateService oauthState,
        IDeploymentProfileService deployment
    )
    {
        _authService = authService;
        _db = db;
        _config = config;
        _protector = protector;
        _credentials = credentials;
        _env = env;
        _oauthState = oauthState;
        _deployment = deployment;
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// <see cref="OnboardingComplete"/> is the ONLY gate the client routes onboarding vs. login off. It means
    /// the operator has made a DELIBERATE, RECORDED decision about at least one platform's app — either BYOC
    /// (their own client id, saved) or an explicit "use the shared app" choice — never an incidental config/env
    /// fallback (the shipped public Twitch client id) alone. It is deployment-level setup, not who is signed in
    /// and not whether the platform bot is authorized. Bot authorization is per-channel work that happens after
    /// login; its live state is <see cref="SystemChecks.PlatformBot"/>, reported separately so the wizard can
    /// still show it without it ever blocking the client from reaching the login screen.
    /// </summary>
    // IsSaas is true only for the hosted deployment. The dashboard hides the operator Billing page when it is false.
    public record SystemStatusDto(bool OnboardingComplete, SystemChecks Checks, bool IsSaas);

    public record SystemChecks(
        CheckItem TwitchApp,
        CheckItem PlatformBot,
        CheckItem? Spotify,
        CheckItem? Discord,
        CheckItem? YouTube
    );

    /// <summary>
    /// One readiness check. <see cref="Ready"/> means the area is <em>usable now</em>; <see cref="Ok"/> means the
    /// <em>full</em> credential set is present. For Twitch the two diverge: a client id alone makes the bot fully
    /// functional via the secret-free Device Code Flow (<see cref="Ready"/> = true), while a client secret is the
    /// pure enhancement that <em>also</em> unlocks the one-tap redirect sign-in (<see cref="Ok"/> = true). For
    /// every other area the two coincide. The frontend routes onboarding off these: <see cref="Ready"/> gates
    /// whether the flow can start at all; <see cref="Ok"/> picks the smoother redirect login over device-code.
    /// </summary>
    public record CheckItem(bool Ok, bool Ready, string Status, string? Detail);

    public record SaveCredentialRequest(string ClientId, string ClientSecret);

    // The bot token is nullable so a client that only knows the app keys keeps working.
    public record SaveDiscordCredentialRequest(
        string ClientId,
        string ClientSecret,
        string? BotToken
    );

    // ── System readiness ─────────────────────────────────────────────────────

    /// <summary>
    /// Returns system readiness status. Anonymous — must be callable before any user can log in.
    /// </summary>
    [HttpGet("status")]
    [ProducesResponseType<StatusResponseDto<SystemStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        SetupState st = await ComputeSetupStateAsync(ct);
        bool hasTwitchClientId = st.HasTwitchClientId;
        bool hasTwitchSecret = st.HasTwitchSecret;
        bool hasPlatformBot = st.HasPlatformBot;
        bool hasSpotify = st.HasSpotify;
        bool hasDiscord = st.HasDiscord;
        bool hasYouTube = st.HasYouTube;

        // Onboarding is deployment-level configuration ONLY: at least one platform's app has a RECORDED
        // DECISION (today just Twitch — kick/youtube/twitter join this OR as they land). A shipped config/env
        // default (the public Twitch client id) is never enough on its own — that is an incidental fallback,
        // not a choice the operator made, and on a completely empty database it must NOT complete onboarding.
        // It is NOT gated on the platform bot: bot authorization is per-channel work that belongs after login,
        // never a reason to keep the operator locked out of the login screen. A client secret is never
        // required either — the client id alone is enough via the secret-free Device Code Flow.
        bool onboardingComplete = st.HasTwitchDecision;

        SystemChecks checks = new(
            // Ok = redirect-capable (secret present); Ready = usable now (client id present → device-code works).
            TwitchApp: new(
                Ok: hasTwitchSecret,
                Ready: hasTwitchClientId,
                Status: !hasTwitchClientId ? "missing"
                    : hasTwitchSecret ? "ready_redirect"
                    : "ready_device",
                Detail: !hasTwitchClientId switch
                {
                    true => (
                        _env.IsDevelopment() switch
                        {
                            true => "Set TWITCH_CLIENT_ID in .env (a client secret is optional)",
                            false => "Not configured",
                        }
                    ),
                    false => hasTwitchSecret switch
                    {
                        true =>
                            "Client ID and secret are set — one-tap redirect sign-in is available",
                        false =>
                            "Ready via the secret-free device-code flow — add a client secret to also enable one-tap redirect sign-in",
                    },
                }
            ),
            PlatformBot: new(
                Ok: hasPlatformBot,
                Ready: hasPlatformBot,
                Status: hasPlatformBot ? "connected" : "disconnected",
                Detail: hasPlatformBot switch
                {
                    true => "Bot account is authorized",
                    false => "Authorize the bot's Twitch account",
                }
            ),
            Spotify: new(
                Ok: hasSpotify,
                Ready: hasSpotify,
                Status: hasSpotify ? "configured" : "not configured",
                Detail: hasSpotify switch
                {
                    true => "Client ID and secret are set",
                    false => "Optional — each channel connects its own Spotify app on Integrations",
                }
            ),
            Discord: new(
                Ok: hasDiscord,
                Ready: hasDiscord,
                Status: hasDiscord ? "configured" : "not configured",
                Detail: hasDiscord switch
                {
                    true => "Client ID, secret and bot token are set",
                    false => "Optional — configure to enable Discord integration",
                }
            ),
            YouTube: new(
                Ok: hasYouTube,
                Ready: hasYouTube,
                Status: hasYouTube ? "configured" : "not configured",
                Detail: hasYouTube switch
                {
                    true => "Client ID and secret are set",
                    false => "Optional — configure so channels can connect their YouTube account",
                }
            )
        );

        return Ok(
            new StatusResponseDto<SystemStatusDto>
            {
                Data = new(
                    onboardingComplete,
                    checks,
                    _deployment.Current.Mode == Domain.Enums.Deployment.DeploymentMode.Saas
                ),
            }
        );
    }

    /// <summary>
    /// The self-describing onboarding wizard: the ordered steps, each with its copy, step-by-step instructions, the
    /// exact redirect URI to register, the API call that satisfies it, the input fields, and its live completion
    /// state. A dashboard renders the entire first-time-setup flow from this single call.
    /// </summary>
    [HttpGet("setup/wizard")]
    [ProducesResponseType<StatusResponseDto<SetupWizardDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWizard(CancellationToken ct)
    {
        SetupState st = await ComputeSetupStateAsync(ct);
        // The credential card shows the EXACT redirect URI the bot will send (every provider), so what the owner
        // registers matches byte-for-byte. Same shared resolver every OAuth controller uses.
        string baseUrl = Request.ResolvePublicOrigin(_config);

        return Ok(
            new StatusResponseDto<SetupWizardDto>
            {
                Data = SetupWizard.Build(
                    st.HasTwitchClientId,
                    st.HasTwitchSecret,
                    // The Twitch step's Complete/onboarding gate: a RECORDED decision (BYOC or explicit shared
                    // choice), never the shipped client id resolving on its own.
                    st.HasTwitchDecision,
                    st.HasPlatformBot,
                    st.HasDiscord,
                    st.HasYouTube,
                    baseUrl
                ),
            }
        );
    }

    private async Task<SetupState> ComputeSetupStateAsync(CancellationToken ct)
    {
        // Two Twitch facts the onboarding hinges on, kept distinct because a secret is OPTIONAL:
        //   • a client id alone makes the bot fully functional via the secret-free Device Code Flow, so it is
        //     what "Twitch is ready" actually means (the shipped public client or a BYOC override);
        //   • a client SECRET (both fields present) is the pure enhancement that additionally unlocks the
        //     one-tap redirect sign-in. GetAsync returns non-null only when BOTH fields resolve.
        bool hasTwitchClientId = !string.IsNullOrWhiteSpace(
            await _credentials.GetClientIdAsync("twitch", ct)
        );
        bool hasTwitchSecret = await _credentials.GetAsync("twitch", ct) is not null;
        // The onboarding gate: a DELIBERATE, RECORDED decision (BYOC saved, or the shared app explicitly
        // chosen) — never satisfied by the shipped config/env client id resolving on its own.
        bool hasTwitchDecision = await _credentials.IsAppDecisionRecordedAsync("twitch", ct);

        // The optional providers stay "configured = both fields" — they have no device-code path, so a secret
        // is genuinely required to use them at all.
        bool hasSpotify = await _credentials.GetAsync("spotify", ct) is not null;
        // Discord posts with the app's bot token; the app keys alone cannot send a message.
        bool hasDiscord =
            await _credentials.GetAsync("discord", ct) is not null
            && !string.IsNullOrWhiteSpace(
                await _credentials.GetValueAsync("discord", "bot_token", ct)
            );
        bool hasYouTube = await _credentials.GetAsync("youtube", ct) is not null;

        // The platform bot is "configured" exactly when its account is authorized and the vaulted token still
        // decrypts — the same fact the bot's Twitch calls depend on. GetBotStatusAsync reads the canonical
        // BotAccount + token vault (the rebuild's source of truth), not the retired flat Service table.
        Result<BotStatusDto> botStatus = await _authService.GetBotStatusAsync(ct);
        bool hasPlatformBot = botStatus is { IsSuccess: true, Value.Connected: true };

        return new(
            hasTwitchClientId,
            hasTwitchSecret,
            hasTwitchDecision,
            hasPlatformBot,
            hasSpotify,
            hasDiscord,
            hasYouTube
        );
    }

    private sealed record SetupState(
        bool HasTwitchClientId,
        bool HasTwitchSecret,
        bool HasTwitchDecision,
        bool HasPlatformBot,
        bool HasSpotify,
        bool HasDiscord,
        bool HasYouTube
    );

    // ── Platform bot OAuth ───────────────────────────────────────────────────

    /// <summary>Get the OAuth URL to authorize the platform bot account.</summary>
    [HttpGet("setup/bot/oauth-url")]
    [ProducesResponseType<StatusResponseDto<BotOAuthUrlDto>>(StatusCodes.Status200OK)]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> GetBotOAuthUrl(CancellationToken ct)
    {
        // Same first-run-window lock as the credential writes: completing this OAuth flow RE-POINTS the
        // platform bot identity to whichever Twitch account authorizes, so once setup is complete only a
        // platform admin may mint the (state-nonced) authorize URL — otherwise any visitor could hijack
        // the bot account. Anonymous only while setup is still open (the bootstrap window).
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        string publicBaseUrl = Request.ResolvePublicOrigin(_config);

        // Issue a single-use bot-flow CSRF state nonce so the callback routes the setup-wizard bot auth
        // correctly and cannot be triggered by a forged state (§5).
        string state = await _oauthState.IssueAsync(new("bot"), ct);
        Result<string> url = await _authService.GetTwitchBotOAuthUrl(
            state,
            baseUrl: publicBaseUrl,
            cancellationToken: ct
        );
        if (url.IsFailure)
            return ResultResponse(url);
        return Ok(new StatusResponseDto<BotOAuthUrlDto> { Data = new(url.Value) });
    }

    /// <summary>Check the platform bot connection status.</summary>
    [HttpGet("setup/bot/status")]
    [ProducesResponseType<StatusResponseDto<BotStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBotStatus(CancellationToken ct)
    {
        Result<BotStatusDto> result = await _authService.GetBotStatusAsync(ct);
        return ResultResponse(result);
    }

    // ── Integration credentials ──────────────────────────────────────────────

    /// <summary>Save system-level Twitch app credentials.</summary>
    [HttpPut("setup/credentials/twitch")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveTwitchCredentials(
        [FromBody] SaveTwitchCredentialRequest request,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("twitch.client_id", request.ClientId, ct);
        // The Twitch secret is OPTIONAL: the bot logs in secret-free via the Device Code Flow on the client id
        // alone (the secret only re-enables the redirect/authorization-code flow). Storing an empty secret would
        // make the system look secret-configured and then fail the redirect exchange instead of falling back to
        // device code — so only persist a secret that was actually supplied.
        if (!string.IsNullOrWhiteSpace(request.ClientSecret))
            await UpsertSystemConfig(
                "twitch.client_secret",
                request.ClientSecret,
                secure: true,
                ct: ct
            );
        if (!string.IsNullOrWhiteSpace(request.BotUsername))
            await UpsertSystemConfig("twitch.bot_username", request.BotUsername, ct);
        await _db.SaveChangesAsync(ct);

        return Ok(new StatusResponseDto<object> { Message = "Twitch credentials saved." });
    }

    public record SaveTwitchCredentialRequest(
        string ClientId,
        string ClientSecret,
        string? BotUsername
    );

    /// <summary>
    /// Records the operator's explicit decision to use the shared NomNomzBot public Twitch app (the shipped
    /// client id) instead of BYOC — one click, no fields. This is what completes onboarding on a fresh install
    /// that never saves its own credentials: without it, the shipped config default alone must never finish
    /// onboarding (a deliberate choice is required, per the setup contract).
    /// </summary>
    [HttpPost("setup/credentials/twitch/use-shared")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UseSharedTwitchApp(CancellationToken ct)
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        if (string.IsNullOrWhiteSpace(await _credentials.GetClientIdAsync("twitch", ct)))
            return BadRequestResponse(
                "This bot has no shared Twitch app. Register your own app.",
                "TWITCH_NOT_CONFIGURED"
            );

        await UpsertSystemConfig(
            "twitch.app_decision",
            Infrastructure.Platform.Configuration.SystemCredentialsProvider.SharedAppDecision,
            ct
        );
        await _db.SaveChangesAsync(ct);

        return Ok(
            new StatusResponseDto<object> { Message = "Using the shared NomNomzBot Twitch app." }
        );
    }

    /// <summary>Save system-level Spotify app credentials.</summary>
    [HttpPut("setup/credentials/spotify")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveSpotifyCredentials(
        [FromBody] SaveCredentialRequest request,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("spotify.client_id", request.ClientId, ct);
        await UpsertSystemConfig(
            "spotify.client_secret",
            request.ClientSecret,
            secure: true,
            ct: ct
        );
        await _db.SaveChangesAsync(ct);

        return Ok(new StatusResponseDto<object> { Message = "Spotify credentials saved." });
    }

    /// <summary>
    /// Save system-level Kick app credentials — the same shared-app slot the generic vaulted OAuth flow
    /// (<c>ChannelCredentialsResolver</c> / <c>IntegrationOAuthService</c>) reads for both the streamer's own
    /// Kick connection and the separate Kick bot connection (<c>CredentialsProvider="kick"</c> for both — see
    /// <c>OAuthProviderRegistry</c>), so registering it here unblocks connecting either row.
    /// </summary>
    [HttpPut("setup/credentials/kick")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveKickCredentials(
        [FromBody] SaveCredentialRequest request,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("kick.client_id", request.ClientId, ct);
        await UpsertSystemConfig("kick.client_secret", request.ClientSecret, secure: true, ct: ct);
        await _db.SaveChangesAsync(ct);

        return Ok(new StatusResponseDto<object> { Message = "Kick credentials saved." });
    }

    /// <summary>Save system-level Discord app credentials.</summary>
    [HttpPut("setup/credentials/discord")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveDiscordCredentials(
        [FromBody] SaveDiscordCredentialRequest request,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("discord.client_id", request.ClientId, ct);
        await UpsertSystemConfig(
            "discord.client_secret",
            request.ClientSecret,
            secure: true,
            ct: ct
        );
        if (!string.IsNullOrWhiteSpace(request.BotToken))
            await UpsertSystemConfig("discord.bot_token", request.BotToken, secure: true, ct: ct);
        await _db.SaveChangesAsync(ct);

        return Ok(new StatusResponseDto<object> { Message = "Discord credentials saved." });
    }

    /// <summary>Save system-level YouTube (Google) app credentials.</summary>
    [HttpPut("setup/credentials/youtube")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveYouTubeCredentials(
        [FromBody] SaveCredentialRequest request,
        CancellationToken ct
    )
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("youtube.client_id", request.ClientId, ct);
        await UpsertSystemConfig(
            "youtube.client_secret",
            request.ClientSecret,
            secure: true,
            ct: ct
        );
        await _db.SaveChangesAsync(ct);

        return Ok(new StatusResponseDto<object> { Message = "YouTube credentials saved." });
    }

    /// <summary>
    /// Finalize first-run setup. Once called — or once the system is otherwise ready — the credential
    /// endpoints lock to platform admins, so anonymous callers can no longer repoint the platform's app
    /// credentials. Callable anonymously only while setup is still open (the first-run window).
    /// </summary>
    [HttpPost("setup/complete")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CompleteSetup(CancellationToken ct)
    {
        if (await IsSetupCompleteAsync(ct) && !User.IsInRole("admin"))
            return Forbid();

        await UpsertSystemConfig("system.setup_complete", "true", ct);
        await _db.SaveChangesAsync(ct);
        return Ok(new StatusResponseDto<object> { Message = "Setup marked complete." });
    }

    // Setup is "complete" ONLY once explicitly finalized via POST setup/complete (the wizard's finish step,
    // driven by SetupController.finish() on the frontend). It must NOT be inferred from "Twitch decided + a
    // bot exists" — both facts can be true while the operator is still mid-wizard on the optional steps
    // (Spotify/Discord/YouTube), and inferring completion from them slams the bootstrap window shut while
    // the wizard is still asking for things (the owner-facing 403 this guards against). After the explicit
    // flag is set, credential overwrites require a platform admin — closing the standing hosted-mode hole
    // where anyone could repoint the platform's app.
    private async Task<bool> IsSetupCompleteAsync(CancellationToken ct)
    {
        return await GetSystemConfig("system.setup_complete", ct) == "true";
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // The credential reads (DB-vaulted, AAD-bound unprotect) live in ISystemCredentialsProvider — the one
    // resolution path the live OAuth flows also read from. The controller reads through it so there is a
    // single source of truth; the save endpoints below still own the write side.
    private Task<string?> GetSystemConfig(string key, CancellationToken ct) =>
        _credentials.GetValueAsync(KeyProvider(key), KeyField(key), ct);

    private async Task UpsertSystemConfig(
        string key,
        string value,
        CancellationToken ct,
        bool secure = false
    )
    {
        ConfigEntity? cfg = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == null && c.Key == key,
            ct
        );

        if (cfg is null)
        {
            cfg = new() { BroadcasterId = null, Key = key };
            _db.Configurations.Add(cfg);
        }

        // Secrets seal under the SAME AAD the provider opens them with ("system", provider, field), so the
        // value the wizard saves is the value the OAuth flows decrypt back.
        if (secure)
            cfg.SecureValue = await _protector.ProtectAsync(
                value,
                SystemCredentialsProviderContext(key),
                ct
            );
        else
            cfg.Value = value;
    }

    // The setup keys are "{provider}.{field}"; split them so the read delegates cleanly to the provider.
    private static string KeyProvider(string key)
    {
        int dot = key.IndexOf('.');
        return dot > 0 ? key[..dot] : "system";
    }

    private static string KeyField(string key)
    {
        int dot = key.IndexOf('.');
        return dot > 0 ? key[(dot + 1)..] : key;
    }

    // Reuse the provider's AAD shape so seal (here) and open (provider) agree exactly — one definition.
    private static TokenProtectionContext SystemCredentialsProviderContext(string key) =>
        Infrastructure.Platform.Configuration.SystemCredentialsProvider.ContextFor(key);

    /// <summary>
    /// Returns the full pronoun catalogue. Anonymous — the participant Me screen shows pronouns before login
    /// and allows the user to pick their preferred pronoun without requiring authentication.
    /// </summary>
    [HttpGet("pronouns")]
    [AllowAnonymous]
    [ProducesResponseType<StatusResponseDto<List<PronounDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPronouns(CancellationToken ct)
    {
        List<PronounDto> pronouns = await _db
            .Pronouns.OrderBy(p => p.Name)
            .Select(p => new PronounDto(p.Id, p.Name, p.Subject, p.Object))
            .ToListAsync(ct);

        return Ok(new StatusResponseDto<List<PronounDto>> { Data = pronouns });
    }

    public sealed record PronounDto(int Id, string Name, string Subject, string Object);
}
