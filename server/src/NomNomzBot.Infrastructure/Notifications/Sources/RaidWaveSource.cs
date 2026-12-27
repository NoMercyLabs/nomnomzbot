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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A wave of strangers that looked like a hate raid, one item per wave. While the bot holds accounts back the
/// item stays until a person releases or dismisses them, so nobody is silenced without the channel knowing. In a
/// watch-only channel the bot held nobody back; that warning stays for <see cref="WatchOnlyWindow"/>.
/// </summary>
public sealed class RaidWaveSource(AppDbContext db, TimeProvider clock) : IActionRequiredSource
{
    private const string KeyPrefix = "raid-wave:";

    /// <summary>How long a watch-only warning stays in the inbox, long enough to cover one stream.</summary>
    public static readonly TimeSpan WatchOnlyWindow = TimeSpan.FromHours(24);

    public string SourceKey => "raid_waves";

    public bool ConcernsModeration => true;

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(RaidWaveSuspectedEvent), nameof(ChannelConfigChangedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - WatchOnlyWindow;
        List<WaveRow> waves = await db
            .RaidWaves.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(w => w.BroadcasterId == channelId && w.State != RaidWaveStates.Released)
            .Where(w =>
                w.Members.Any(m => m.ReleasedAt == null)
                || (
                    w.OpenedAt >= since
                    && w.Members.Any(m => m.ReleasedBy == RaidWaveMember.WatchOnly)
                )
            )
            .OrderByDescending(w => w.OpenedAt)
            .Select(w => new WaveRow(
                w.Id,
                w.OpenedAt,
                w.Members.Count(m => m.ReleasedAt == null),
                w.Members.Count(m => m.ReleasedBy == RaidWaveMember.WatchOnly)
            ))
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. waves.Where(w => !dismissedKeys.Contains(KeyPrefix + w.Id)).Select(ToItem),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(WaveRow wave)
    {
        (int count, string messageKey) = wave.Held switch
        {
            > 0 => (wave.Held, "attention_raid_wave_held_message"),
            _ => (wave.OnlyWatched, "attention_raid_wave_watch_only_message"),
        };
        return new(
            Id: KeyPrefix + wave.Id,
            Kind: "raid_wave",
            Severity: "warning",
            TitleKey: "attention_raid_wave_title",
            MessageKey: messageKey,
            Parameters: new Dictionary<string, string>
            {
                ["count"] = count.ToString(CultureInfo.InvariantCulture),
            },
            DetectedAt: wave.OpenedAt,
            DeepLinkRoute: DeepLinkRoutes.ChatOneChannel,
            SourceUserId: null,
            SourceUserName: null,
            Count: count,
            QueueItemIds: []
        );
    }

    private sealed record WaveRow(Guid Id, DateTime OpenedAt, int Held, int OnlyWatched);
}
