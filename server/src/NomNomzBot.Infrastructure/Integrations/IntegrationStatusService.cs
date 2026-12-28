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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// The catalog of every service a channel can connect, each with its state. The state of a sign-in comes from
/// <see cref="IConnectionStateService"/>; the own bot and OBS are no sign-in, so they are read here. The
/// request-specific connect URLs are layered on by the integrations controller. Shared by the integrations list
/// endpoint and the dashboard render manifest.
/// </summary>
public sealed class IntegrationStatusService : IIntegrationStatusService
{
    private const string CustomBotId = "custom_bot";
    private const string ObsId = "obs";

    private readonly IApplicationDbContext _db;
    private readonly IMusicService _music;
    private readonly IConnectionStateService _states;

    public IntegrationStatusService(
        IApplicationDbContext db,
        IMusicService music,
        IConnectionStateService states
    )
    {
        _db = db;
        _music = music;
        _states = states;
    }

    private static readonly Dictionary<
        string,
        (string Name, string Category, string Description)
    > Meta = new()
    {
        [AuthEnums.IntegrationProvider.Twitch] = (
            "Twitch",
            "Platform",
            "Chat, alerts, channel points and moderation on Twitch"
        ),
        [AuthEnums.IntegrationProvider.Kick] = (
            "Kick",
            "Platform",
            "Chat, alerts and stream info on Kick"
        ),
        // The white-label bot of this channel. The shared platform bot is managed in the admin panel, not here.
        [CustomBotId] = (
            "Custom Bot",
            "Platform",
            "White-label bot — messages appear from your own bot account instead of NomNomzBot"
        ),
        [AuthEnums.IntegrationProvider.KickBot] = (
            "Kick bot account",
            "Platform",
            "Your own bot account that chats on Kick"
        ),
        [AuthEnums.IntegrationProvider.Spotify] = (
            "Spotify",
            "Music",
            "Now playing overlays and song request commands"
        ),
        [AuthEnums.IntegrationProvider.Discord] = (
            "Discord",
            "Social",
            "Cross-post alerts and notifications to Discord"
        ),
        [AuthEnums.IntegrationProvider.YouTube] = (
            "YouTube",
            "Video",
            "YouTube live stream management and stats"
        ),
        [ObsId] = ("OBS", "Streaming", "Scene switching, sources, and OBS remote control"),
        [AuthEnums.IntegrationProvider.Patreon] = (
            "Patreon",
            "Supporters",
            "Alerts and thanks for your Patreon members"
        ),
        [AuthEnums.IntegrationProvider.Shopify] = (
            "Shopify",
            "Supporters",
            "Alerts for orders in your Shopify shop"
        ),
        [AuthEnums.IntegrationProvider.Treatstream] = (
            "TreatStream",
            "Supporters",
            "Alerts for treats viewers send you"
        ),
    };

    public async Task<Result<List<ChannelIntegrationDto>>> GetStatusesAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Dictionary<string, ConnectionStateDto> states = new(
            await _states.GetStatesAsync(broadcasterId, cancellationToken)
        )
        {
            [CustomBotId] = await ReadCustomBotAsync(broadcasterId, cancellationToken),
            [ObsId] = await ReadObsAsync(broadcasterId, cancellationToken),
        };

        // S003 — only Spotify reports what its last live call was told; it qualifies a working sign-in.
        string? spotifyAuthStatus = states[AuthEnums.IntegrationProvider.Spotify].Connected switch
        {
            true => await _music.GetActiveProviderAuthStatusAsync(
                broadcasterId.ToString(),
                cancellationToken
            ),
            false => null,
        };

        List<ChannelIntegrationDto> result =
        [
            .. Meta.Select(entry =>
            {
                ConnectionStateDto state = states[entry.Key];
                return new ChannelIntegrationDto(
                    entry.Key,
                    entry.Value.Name,
                    entry.Value.Category,
                    entry.Value.Description,
                    state.Connected,
                    state.Connected || state.NeedsReauth ? state.AccountName : null,
                    entry.Key == AuthEnums.IntegrationProvider.Spotify ? spotifyAuthStatus : null,
                    state.NeedsReauth,
                    state.DecryptFailed,
                    state.LoginOnly
                );
            }),
        ];

        return Result.Success(result);
    }

    // The channel's own bot: an active authorization to a CUSTOM bot account. The shared system bot is never one,
    // so a channel on the shared bot reads as not connected here.
    private async Task<ConnectionStateDto> ReadCustomBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        string? login = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == broadcasterId && a.IsActive && a.DeletedAt == null)
            .Join(
                _db.BotAccounts.IgnoreQueryFilters()
                    .Where(b => b.IdentityType == AuthEnums.BotIdentityType.Custom),
                a => a.BotAccountId,
                b => b.Id,
                (_, b) => b.BotUsername
            )
            .FirstOrDefaultAsync(cancellationToken);

        return WithoutSignIn(CustomBotId, login is not null, login);
    }

    // Linked means switched on: opening the setup page already stores a row, and closing OBS does not unlink it.
    private async Task<ConnectionStateDto> ReadObsAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        Guid main = await ConfigOwner.ResolveAsync(_db, broadcasterId, cancellationToken);
        bool linked = await _db
            .ObsConnections.IgnoreQueryFilters()
            .AnyAsync(
                c => c.BroadcasterId == main && c.DeletedAt == null && c.IsEnabled,
                cancellationToken
            );

        return WithoutSignIn(ObsId, linked, null);
    }

    private static ConnectionStateDto WithoutSignIn(
        string id,
        bool connected,
        string? accountName
    ) =>
        new(
            id,
            connected,
            NeedsReauth: false,
            DecryptFailed: false,
            LoginOnly: false,
            accountName,
            Scopes: [],
            ConnectionId: null
        );
}
