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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Stream.RaidSuggestions;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The single definition of what a channel reset removes: the settings in <see cref="Areas"/>, by exact key.
/// The same table holds bans, trust marks, app credentials and the done mark of a one-time payout, so a key
/// that is not listed always stays. The reset and its preview both read <see cref="Rows"/>.
/// </summary>
public static class ChannelResetScope
{
    private static readonly IReadOnlyList<(string CategoryKey, string[] Keys)> Areas =
    [
        (BlastRadiusCategoryKeys.ResetModeration, [ViewerContentPurgeSettings.PurgeOnTimeoutKey]),
        (
            BlastRadiusCategoryKeys.ResetMusic,
            [
                MusicConfigService.ConfigKey,
                PlayerButtonService.ConfigKey,
                SongTitleBlocklistSetting.Key,
            ]
        ),
        (BlastRadiusCategoryKeys.ResetRaids, [RaidScoringRulesStore.ConfigKey]),
        (BlastRadiusCategoryKeys.ResetObs, [ObsSceneSoundDelayStore.ConfigKey]),
        (
            BlastRadiusCategoryKeys.ResetOverlays,
            [IOverlayThemeColorService.ConfigKey, IChannelAudioMixService.MutedConfigKey]
        ),
    ];

    private static readonly List<string> SettingKeys = [.. Areas.SelectMany(area => area.Keys)];

    /// <summary>The rows a reset of this channel removes. Another channel's and the global rows are not in it.</summary>
    public static IQueryable<Configuration> Rows(IApplicationDbContext db, Guid broadcasterId) =>
        db.Configurations.Where(c =>
            c.BroadcasterId == broadcasterId && SettingKeys.Contains(c.Key)
        );

    /// <summary>Counts what <see cref="RemoveAsync"/> would remove, per area, omitting empty areas.</summary>
    public static async Task<IReadOnlyList<BlastRadiusCategoryDto>> CountByAreaAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<string> keys = await Rows(db, broadcasterId)
            .Select(c => c.Key)
            .ToListAsync(cancellationToken);

        return
        [
            .. Areas
                .Select(area => new BlastRadiusCategoryDto(
                    area.CategoryKey,
                    keys.Count(key => area.Keys.Contains(key)),
                    []
                ))
                .Where(category => category.Count > 0),
        ];
    }

    /// <summary>Removes the listed settings in one save, so in one transaction; returns how many rows went.</summary>
    public static async Task<int> RemoveAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<Configuration> rows = await Rows(db, broadcasterId).ToListAsync(cancellationToken);

        db.Configurations.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);

        return rows.Count;
    }
}
