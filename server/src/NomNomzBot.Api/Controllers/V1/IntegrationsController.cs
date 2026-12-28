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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Lists connected external integrations (Spotify, Discord, YouTube, OBS, etc.) and handles disconnection.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/integrations")]
[Authorize]
[Tags("Integrations")]
public class IntegrationsController : BaseController
{
    private readonly IApplicationDbContext _db;
    private readonly IConfiguration _config;
    private readonly IDiscordGuildService _discord;
    private readonly IIntegrationStatusService _integrationStatus;
    private readonly IChannelSpotifyCredentialsService _spotifyCredentials;
    private readonly IIntegrationTokenVault _tokenVault;
    private readonly IIntegrationBlastRadiusService _blastRadius;
    private readonly IStreamingPlatformService _platforms;
    private readonly IAuthService _auth;
    private readonly IProviderTokenRevocationService _providerRevocation;
    private readonly IChannelTokenRevocationService _channelRevocation;

    public IntegrationsController(
        IApplicationDbContext db,
        IConfiguration config,
        IDiscordGuildService discord,
        IIntegrationStatusService integrationStatus,
        IChannelSpotifyCredentialsService spotifyCredentials,
        IIntegrationTokenVault tokenVault,
        IIntegrationBlastRadiusService blastRadius,
        IStreamingPlatformService platforms,
        IAuthService auth,
        IProviderTokenRevocationService providerRevocation,
        IChannelTokenRevocationService channelRevocation
    )
    {
        _providerRevocation = providerRevocation;
        _channelRevocation = channelRevocation;
        _auth = auth;
        _platforms = platforms;
        _db = db;
        _config = config;
        _discord = discord;
        _tokenVault = tokenVault;
        _integrationStatus = integrationStatus;
        _spotifyCredentials = spotifyCredentials;
        _blastRadius = blastRadius;
    }

    // ── Spotify BYOC credentials (S-BYOC-spotify-a) ─────────────────────────────
    // The streamer's own Spotify app (client id + secret), layered over the platform's app-level
    // credentials by IChannelCredentialsResolver — every live Spotify OAuth path (authorize, token
    // exchange, refresh) resolves through that one seam. Reuses the integration:read/write action keys
    // (same gate as the rest of this controller's per-channel integration surface).

    /// <summary>The channel's stored Spotify BYOC state: client id (safe to show) + whether a secret is
    /// configured. Never returns the secret itself.</summary>
    [RequireAction("integration:read")]
    [HttpGet("spotify/credentials")]
    [ProducesResponseType<StatusResponseDto<ChannelSpotifyCredentialsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSpotifyCredentials(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        Result<ChannelSpotifyCredentialsDto> result = await _spotifyCredentials.GetAsync(
            tenantId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Store the channel's own Spotify client id + secret (BYOC). Sealed at rest; never echoed
    /// back in plaintext.</summary>
    [RequireAction("integration:write")]
    [HttpPut("spotify/credentials")]
    [ProducesResponseType<StatusResponseDto<ChannelSpotifyCredentialsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSpotifyCredentials(
        string channelId,
        [FromBody] SetChannelSpotifyCredentialsDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        Result<ChannelSpotifyCredentialsDto> result = await _spotifyCredentials.SetAsync(
            tenantId,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Remove the channel's own Spotify credentials — Spotify OAuth falls back to the app-level
    /// configuration.</summary>
    [RequireAction("integration:write")]
    [NotDestructive(
        "Clears the stored Spotify client credentials on the channel; no rows are deleted and they can be re-entered."
    )]
    [HttpDelete("spotify/credentials")]
    [ProducesResponseType<StatusResponseDto<ChannelSpotifyCredentialsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearSpotifyCredentials(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        Result<ChannelSpotifyCredentialsDto> result = await _spotifyCredentials.ClearAsync(
            tenantId,
            ct
        );
        return ResultResponse(result);
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    public record IntegrationDto(
        string Id,
        string Name,
        string Category,
        string Description,
        bool Connected,
        string? ConnectedAs,
        string? OauthUrl,
        string? LastSync,
        bool NeedsReauth,
        bool DecryptFailed,
        bool LoginOnly
    );

    public record IntegrationsResponse(List<IntegrationDto> Integrations);

    // ── List integrations ─────────────────────────────────────────────────────

    /// <summary>List all available integrations and their connection state for the channel.</summary>
    [RequireAction("integration:read")]
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<IntegrationsResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListIntegrations(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        // Connection state comes from the shared IIntegrationStatusService (single source of truth,
        // reused by the render manifest); the controller only layers on the request-derived OAuth
        // connect URL for the providers that expose one.
        Result<List<ChannelIntegrationDto>> statuses = await _integrationStatus.GetStatusesAsync(
            tenantId,
            ct
        );
        if (statuses.IsFailure)
            return ResultResponse(statuses);

        List<IntegrationDto> result =
        [
            .. statuses.Value.Select(s => new IntegrationDto(
                s.Id,
                s.Name,
                s.Category,
                s.Description,
                s.Connected,
                s.ConnectedAs,
                BuildOauthUrl(s.Id, channelId),
                null,
                s.NeedsReauth,
                s.DecryptFailed,
                s.LoginOnly
            )),
        ];

        return Ok(new StatusResponseDto<IntegrationsResponse> { Data = new(result) });
    }

    // ── Disconnect integration ────────────────────────────────────────────────

    /// <summary>
    /// Real, counted blast radius for disconnecting this provider - what STOPS WORKING, not just rows removed (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [RequireAction("integration:read")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{integrationId}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDisconnectBlastRadius(
        string channelId,
        string integrationId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await _blastRadius.GetDisconnectBlastRadiusAsync(tenantId, integrationId, ct)
        );
    }

    /// <summary>Disconnect an external integration (revokes tokens, removes connection state). The confirm
    /// step calls <see cref="GetDisconnectBlastRadius"/> first and shows what stops working before this runs.</summary>
    [RequireAction("integration:write")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{integrationId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Disconnect(
        string channelId,
        string integrationId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        string id = integrationId.ToLower();

        // White-label custom bot is per-channel
        if (id == "custom_bot")
        {
            Result left = await _auth.DisconnectChannelBotAsync(tenantId, ct);
            return left.IsFailure ? ResultResponse(left) : NoContent();
        }

        if (id == "discord")
        {
            // A linked channel shows its main channel's server; that one is disconnected on the main channel.
            Result held = await _platforms.PrepareDisconnectAsync(tenantId, id, ct);
            if (held.IsFailure)
                return ResultResponse(held);

            // Disconnect every linked guild for this tenant through the Discord subsystem, which
            // soft-deletes the connection + its configs/roles and revokes the vaulted bot token.
            List<Guid> connectionIds = await _db
                .DiscordGuildConnections.Where(d => d.BroadcasterId == tenantId)
                .Select(d => d.Id)
                .ToListAsync(ct);

            foreach (Guid connectionId in connectionIds)
                await _discord.DisconnectAsync(tenantId, connectionId, ct);

            return NoContent();
        }

        // The vault holds the login the bot really uses. Spotify also keeps a copy in a legacy Service row, so
        // a disconnect clears both: with only the copy gone, the bot could still play music.
        List<Guid> vaulted = await _db
            .IntegrationConnections.Where(c =>
                c.BroadcasterId == tenantId
                && c.Provider == id
                && c.Status != AuthEnums.IntegrationStatus.Revoked
            )
            .Select(c => c.Id)
            .ToListAsync(ct);
        Service? service = await _db.Services.FirstOrDefaultAsync(
            s => s.BroadcasterId == tenantId && s.Name.ToLower() == id,
            ct
        );

        if (vaulted.Count == 0 && service is null)
            return NotFoundResponse($"Integration '{integrationId}' is not connected.");

        Result ready = await _platforms.PrepareDisconnectAsync(tenantId, id, ct);
        if (ready.IsFailure)
            return ResultResponse(ready);

        foreach (Guid connectionId in vaulted)
        {
            // The provider revoke goes first, while the token is still readable. A refusal there is logged by
            // the revoker and never stops the local removal.
            await _providerRevocation.RevokeAtProviderAsync(tenantId, connectionId, id, ct);
            Result revoked = await _tokenVault.RevokeConnectionAsync(
                connectionId,
                "Disconnected via dashboard",
                ct
            );
            if (revoked.IsFailure)
                return ResultResponse(revoked);
        }

        if (service is not null)
        {
            _db.Services.Remove(service);
            await _db.SaveChangesAsync(ct);
        }

        return NoContent();
    }

    /// <summary>The kill switch: ends every link and key of the channel, and says which services were told, which
    /// refused and which the streamer must clear by hand. Broadcaster only.</summary>
    [RequireAction("integration:revoke-all")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete]
    [ProducesResponseType<StatusResponseDto<ChannelTokenRevocationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeAllTokens(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await _channelRevocation.RevokeAllAsync(tenantId, ct));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The browser-openable connect-start URL for the providers that expose one directly: Discord's bespoke
    /// bot-install start (a real, anonymous redirect route). The own-bot start is NOT here: it needs the
    /// Bearer header and answers JSON, so a popup that opens it gets a 401. The dashboard sends that connect to
    /// its own bot page instead. Spotify and YouTube are NOT here either — they use the generic
    /// <c>POST …/integrations/{provider}/connect</c> (authenticated, returns the provider authorize URL via
    /// <see cref="IntegrationOAuthController"/>), so a GET start URL would point at a route that does not
    /// exist. Twitch/OBS have no OAuth-start.
    /// </summary>
    private string? BuildOauthUrl(string integrationId, string channelId)
    {
        string baseUrl = Request.ResolvePublicOrigin(_config);
        string apiBase = $"{baseUrl}/api/v1";

        return integrationId switch
        {
            "discord" => $"{apiBase}/channels/{channelId}/integrations/discord/callback/start",
            _ => null,
        };
    }
}
