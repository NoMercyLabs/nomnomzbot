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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>
/// Removes the keys the streamer typed in: the two paid voice services and the own Spotify app. The voice keys
/// are those in the channel's own row: ending a linked channel must not remove the keys of the main channel.
/// </summary>
public sealed class StoredKeysAccessPart(
    IApplicationDbContext db,
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ITtsConfigService tts,
    IChannelSpotifyCredentialsService spotifyApp
) : IChannelAccessPart
{
    public async Task EndAsync(Guid broadcasterId, ChannelAccessEnding ending, CancellationToken ct)
    {
        await EndVoiceKeyAsync(
            ChannelAccessParts.AzureVoiceKey,
            "azure",
            config => config.AzureApiKeyCipher
        );
        await EndVoiceKeyAsync(
            ChannelAccessParts.ElevenLabsVoiceKey,
            "elevenlabs",
            config => config.ElevenLabsApiKeyCipher
        );
        bool hadSpotifyApp = false;
        bool spotifyAppEnded = await ending.EndAsync(
            ChannelAccessParts.OwnSpotifyApp,
            async () =>
            {
                Result<ChannelSpotifyCredentialsDto> stored = await spotifyApp.GetAsync(
                    broadcasterId,
                    ct
                );
                hadSpotifyApp = stored is { IsSuccess: true, Value.ClientId: not null };
                return await spotifyApp.ClearAsync(broadcasterId, ct);
            }
        );
        if (spotifyAppEnded && hadSpotifyApp)
            ending.Disconnected(ChannelAccessParts.OwnSpotifyApp);

        async Task EndVoiceKeyAsync(string part, string provider, Func<TtsConfig, string?> keyOf)
        {
            bool hadKey = false;
            bool ended = await ending.EndAsync(
                part,
                async () =>
                {
                    TtsConfig? config = await db.TtsConfigs.FirstOrDefaultAsync(
                        row => row.BroadcasterId == broadcasterId,
                        ct
                    );
                    hadKey = config is not null && keyOf(config) is not null;
                    if (!hadKey)
                        return Result.Success();
                    return await tts.ClearByokKeyAsync(broadcasterId, provider, ct);
                }
            );
            if (!ended || !hadKey)
                return;
            ending.RemoveByHand(part);
            ending.Disconnected(part);
        }
    }
}
