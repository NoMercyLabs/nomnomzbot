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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// No Audio Source page is open. While the channel is live this is critical, with or without other overlay
/// pages: sounds have nowhere to play. While offline it is a warning, and only when other overlay pages are open,
/// because sounds then stay silent. TTS has its own item (<see cref="TtsSourceMissingSource"/>). The item clears the moment an
/// Audio Source page connects; the overlay hub signals the inbox on every page join and leave, and the stream
/// online and offline handlers signal it once the live state is saved. The live item is keyed to the open
/// stream, so dismissing it hides only that stream's item and never the offline warning.
/// </summary>
public sealed class AudioSourceMissingSource(
    IApplicationDbContext db,
    IOverlayPresenceRegistry presence,
    TimeProvider clock
) : IActionRequiredSource
{
    private const string Key = "audio-source-missing";
    private const string LiveKeyPrefix = Key + ":live:";

    public string SourceKey => "audio_sources";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [Key];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        if (presence.IsAudioSourceConnected(channelId))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        bool live = await db
            .Channels.AsNoTracking()
            .AnyAsync(c => c.Id == channelId && c.IsLive, cancellationToken);
        if (live)
        {
            string? streamId = await db
                .Streams.AsNoTracking()
                .Where(s => s.ChannelId == channelId && s.EndedAt == null)
                .OrderByDescending(s => s.StartedAt)
                .Select(s => s.Id)
                .FirstOrDefaultAsync(cancellationToken);
            string liveId = LiveKeyPrefix + (streamId ?? "none");
            return Result.Success<List<ActionRequiredItemDto>>(
                dismissedKeys.Contains(liveId) ? [] : [ToItem(liveId, live: true)]
            );
        }

        return Result.Success<List<ActionRequiredItemDto>>(
            (presence.IsOverlayConnected(channelId) && !dismissedKeys.Contains(Key)) switch
            {
                true => [ToItem(Key, live: false)],
                false => [],
            }
        );
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private ActionRequiredItemDto ToItem(string id, bool live) =>
        new(
            Id: id,
            Kind: "audio_source_missing",
            Severity: live ? "critical" : "warning",
            TitleKey: live switch
            {
                true => "attention_audio_source_missing_live_title",
                false => "attention_audio_source_missing_title",
            },
            MessageKey: live switch
            {
                true => "attention_audio_source_missing_live_message",
                false => "attention_audio_source_missing_message",
            },
            Parameters: new(),
            DetectedAt: clock.GetUtcNow().UtcDateTime,
            DeepLinkRoute: live ? DeepLinkRoutes.Tts : DeepLinkRoutes.Overlays,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
}
