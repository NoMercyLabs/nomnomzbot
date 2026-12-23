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

using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Public SR-page tokens (music-sr.md §3.7) over the <c>Channels.SongRequestPageToken</c> column. Mints a
/// cryptographically-random, URL-safe, non-PII token lazily, rotates it, and resolves it to the channel context the
/// anonymous <c>/sr/{token}</c> page renders. The queue-open fact comes from the music config; the offered
/// providers are the ones the config allows AND the channel can actually use (<see cref="UsableMusicProviders"/>).
/// </summary>
public sealed class SongRequestPageTokenService(
    IApplicationDbContext db,
    IMusicConfigService musicConfig,
    IEnumerable<IMusicProvider> musicProviders
) : ISongRequestPageTokenService
{
    public async Task<Result<SongRequestPageDto>> ResolveAsync(
        string pageToken,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(pageToken))
            return Result.Failure<SongRequestPageDto>("Unknown song-request page.", "NOT_FOUND");

        Channel? channel = await db
            .Channels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.SongRequestPageToken == pageToken, cancellationToken);
        return await ProjectAsync(channel, cancellationToken);
    }

    public async Task<Result<SongRequestPageDto>> ResolveByChannelNameAsync(
        string channelName,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(channelName))
            return Result.Failure<SongRequestPageDto>("Unknown song-request page.", "NOT_FOUND");

        // The shareable name link only works once the operator engaged the SR page (a token exists) —
        // no channel becomes discoverable through a page it never set up.
        // A streamer can have the same name on several platforms: the main channel answers.
        string normalized = channelName.TrimStart('@').ToLowerInvariant();
        Channel? channel = await db
            .Channels.AsNoTracking()
            .Where(c =>
                c.NameNormalized == normalized
                && c.SongRequestPageToken != null
                && c.SongRequestPageToken != ""
            )
            .MainFirst()
            .FirstOrDefaultAsync(cancellationToken);
        return await ProjectAsync(channel, cancellationToken);
    }

    private async Task<Result<SongRequestPageDto>> ProjectAsync(
        Channel? channel,
        CancellationToken cancellationToken
    )
    {
        if (channel is null)
            return Result.Failure<SongRequestPageDto>("Unknown song-request page.", "NOT_FOUND");

        Result<MusicConfigDto> config = await musicConfig.GetConfigAsync(
            channel.Id.ToString(),
            cancellationToken
        );
        bool accepting =
            config is { IsSuccess: true, Value: { IsEnabled: true, RequestsOpen: true } };
        List<string> providers = [];
        if (config.IsSuccess)
        {
            // Allowed is not enough: a provider the bot cannot reach (Spotify never connected, YouTube with no
            // API key) would only ever refuse the viewer's request.
            IReadOnlyList<IMusicProvider> usable = await UsableMusicProviders.ForChannelAsync(
                db,
                musicProviders,
                channel.Id,
                cancellationToken
            );
            HashSet<string> usableKeys = [.. usable.Select(p => p.Provider)];
            if (config.Value.AllowSpotify && usableKeys.Contains("spotify"))
                providers.Add("spotify");
            if (config.Value.AllowYouTube && usableKeys.Contains("youtube"))
                providers.Add("youtube");
        }

        return Result.Success(
            new SongRequestPageDto(channel.Id, channel.Name, accepting, providers)
        );
    }

    public async Task<Result<string>> GetOrCreateAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Channel? channel = await db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterId,
            cancellationToken
        );
        if (channel is null)
            return Result.Failure<string>("Channel not found.", "NOT_FOUND");

        if (string.IsNullOrEmpty(channel.SongRequestPageToken))
        {
            channel.SongRequestPageToken = NewToken();
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(channel.SongRequestPageToken);
    }

    public async Task<Result<string>> RotateAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Channel? channel = await db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterId,
            cancellationToken
        );
        if (channel is null)
            return Result.Failure<string>("Channel not found.", "NOT_FOUND");

        channel.SongRequestPageToken = NewToken();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(channel.SongRequestPageToken);
    }

    // 48-char opaque, URL-safe, not PII (mirrors the OverlayToken precedent; cryptographically random).
    private static string NewToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
}
