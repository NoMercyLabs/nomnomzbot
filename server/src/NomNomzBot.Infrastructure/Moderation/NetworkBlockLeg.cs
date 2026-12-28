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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// One tenant leg of a network block: a <c>moderation_action</c> Record carrying <c>Origin="network_block"</c>
/// and the block id. The apply fan-out and the later enforcement both write legs in this one shape, so a lift
/// finds and reverses every leg by the block id alone.
/// </summary>
internal static class NetworkBlockLeg
{
    public const string RecordType = ModerationActionRecord.RecordType;

    // The text only a held leg has; every other leg holds a null there.
    private const string HeldMark = $"\"{nameof(LegData.HeldByOther)}\":\"";

    /// <summary>The legs that carry the id of this block, in every channel.</summary>
    public static IQueryable<RecordEntity> Of(IApplicationDbContext db, NetworkBlock block)
    {
        string blockMarker = block.Id.ToString();
        return db
            .Records.IgnoreQueryFilters()
            .Where(record =>
                record.RecordType == RecordType
                && record.DeletedAt == null
                && record.Data.Contains(blockMarker)
            );
    }

    public static RecordEntity Create(Guid channelId, Guid actorPrincipalId, NetworkBlock block) =>
        new()
        {
            BroadcasterId = channelId,
            RecordType = RecordType,
            Data = JsonSerializer.Serialize(
                new LegData
                {
                    Action = "block",
                    TargetUserId = block.TargetTwitchUserId,
                    Reason = block.Reason,
                    Origin = "network_block",
                    NetworkBlockId = block.Id,
                }
            ),
            UserId = actorPrincipalId.ToString(),
        };

    /// <summary>Notes that the block was lifted here, but the account stays banned for a list or nuke.</summary>
    public static void MarkHeld(RecordEntity leg, string holder)
    {
        if (JsonSerializer.Deserialize<LegData>(leg.Data) is not { } data)
            return;
        data.HeldByOther = holder;
        leg.Data = JsonSerializer.Serialize(data);
    }

    /// <summary>
    /// The channels where an account stayed banned when its block was lifted, by the id of the block. One read for
    /// every block together.
    /// </summary>
    public static async Task<ILookup<Guid, Guid>> HeldChannelsAsync(
        IApplicationDbContext db,
        CancellationToken ct
    )
    {
        List<RecordEntity> held = await db
            .Records.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(record =>
                record.RecordType == RecordType
                && record.DeletedAt == null
                && record.Data.Contains(HeldMark)
            )
            .ToListAsync(ct);
        return held.ToLookup(
            leg => JsonSerializer.Deserialize<LegData>(leg.Data)?.NetworkBlockId ?? Guid.Empty,
            leg => leg.BroadcasterId
        );
    }

    /// <summary>The Twitch ban reason every leg uses.</summary>
    public static string BanReason(NetworkBlock block) => block.Reason ?? "Network-wide block.";

    /// <summary>The recorded leg shape — a superset of ModerationService's action data (same JSON reader).</summary>
    private sealed class LegData
    {
        public string Action { get; set; } = null!;
        public string TargetUserId { get; set; } = null!;
        public string Provider { get; set; } = AuthEnums.Platform.Twitch;
        public string? Reason { get; set; }
        public string? Origin { get; set; }
        public Guid? NetworkBlockId { get; set; }

        /// <summary>The <see cref="MassBanHolders"/> that kept the account banned when the block was lifted.</summary>
        public string? HeldByOther { get; set; }
    }
}
