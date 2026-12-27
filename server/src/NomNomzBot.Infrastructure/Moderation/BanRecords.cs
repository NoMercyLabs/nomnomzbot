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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Community;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The <c>ban:</c> row of a person: made when they are banned, gone when they are unbanned. The dashboard, the
/// pipeline, the platform events and the onboarding import all write it here.
/// </summary>
public static class BanRecords
{
    // The bot writes its own ban at once, and the platform tells the same ban again a moment later.
    private static readonly TimeSpan SameBan = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Write(BanEntry ban) => JsonSerializer.Serialize(ban, JsonOptions);

    /// <summary>The ban in a stored row; null when the row holds no readable ban.</summary>
    public static BanEntry? Read(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;

        try
        {
            return JsonSerializer.Deserialize<BanEntry>(value, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Marks the person as banned. The names come from the bot's own user when it knows the person.</summary>
    public static async Task MarkAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string platform,
        BanEntry told,
        CancellationToken ct
    )
    {
        User? user = await db.UsersOnPlatform(platform, told.UserId)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
        BanEntry ban = user switch
        {
            null => told,
            _ => told with
            {
                Username = user.Username,
                DisplayName = user.DisplayName,
                ProfileImageUrl = user.ProfileImageUrl,
            },
        };

        string key = PersonConfigKeys.Ban(platform, told.UserId);
        List<Configuration> rows = await db
            .Configurations.AsNoTracking()
            .Where(c => c.BroadcasterId == broadcasterId && c.Key == key)
            .ToListAsync(ct);
        Configuration? row = rows.MaxBy(c => Read(c.Value)?.BannedAt ?? DateTime.MinValue);
        if (row is null)
        {
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Key = key,
                    Value = Write(ban),
                }
            );
            await db.SaveChangesAsync(ct);
            return;
        }

        // A direct update: an unban that removes the row at the same moment leaves nothing to update.
        string value = Write(Merge(Read(row.Value), ban));
        await db
            .Configurations.Where(c => c.Id == row.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Value, value), ct);
    }

    /// <summary>
    /// Removes the person's mark. <paramref name="liftedAt"/> is the moment of an unban the platform told: a ban
    /// after it stays. Null lifts every ban.
    /// </summary>
    public static async Task ClearAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string platform,
        string platformUserId,
        DateTime? liftedAt,
        CancellationToken ct
    )
    {
        string key = PersonConfigKeys.Ban(platform, platformUserId);
        List<Configuration> rows = await db
            .Configurations.AsNoTracking()
            .Where(c => c.BroadcasterId == broadcasterId && c.Key == key)
            .ToListAsync(ct);
        List<int> lifted =
        [
            .. rows.Where(c =>
                    liftedAt is null
                    || Read(c.Value)?.BannedAt is not { } bannedAt
                    || bannedAt <= liftedAt
                )
                .Select(c => c.Id),
        ];
        if (lifted.Count == 0)
            return;

        await db.Configurations.Where(c => lifted.Contains(c.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>The newest ban wins. The same ban told twice keeps its first moment and the name of the moderator.</summary>
    private static BanEntry Merge(BanEntry? known, BanEntry told)
    {
        if (known?.BannedAt is not { } knownAt || told.BannedAt is not { } toldAt)
            return told;
        if ((knownAt - toldAt).Duration() >= SameBan)
            return toldAt > knownAt ? told : known;

        (BanEntry fuller, BanEntry other) = string.IsNullOrEmpty(known.BannedBy) switch
        {
            true => (told, known),
            false => (known, told),
        };
        return fuller with
        {
            Reason = string.IsNullOrEmpty(fuller.Reason) ? other.Reason : fuller.Reason,
            BannedAt = knownAt < toldAt ? knownAt : toldAt,
        };
    }
}
