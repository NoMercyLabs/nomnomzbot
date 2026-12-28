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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>The wire shape of a live cheer alert, so a widget adds a seed frame up exactly like a live one.</summary>
internal sealed record CheerSeedPayload(
    string? UserId,
    string DisplayName,
    int Bits,
    string Message,
    bool Anonymous
);

/// <summary>
/// The cheer board of one channel: the bits summed per cheerer from the channel's own stored <c>channel.cheer</c>
/// rows since a moment (null means all time), biggest first. `top_cheerers` and the `labels` top_cheerer mode both
/// seed from it.
/// </summary>
internal static class CheerBoard
{
    private const string CheerEventType = "channel.cheer";

    // The name the live alert gives a cheer without a cheerer.
    private const string AnonymousName = "Anonymous";

    public static async Task<IReadOnlyList<CheerSeedPayload>> LoadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTimeOffset? from,
        CancellationToken cancellationToken
    )
    {
        // CreatedAt is the write time, never earlier than the cheer itself, so it only narrows the read. The
        // cheer's true moment is the occurredAt kept in Data (a legacy import rewrites CreatedAt).
        DateTime? writtenFrom = from?.UtcDateTime;
        List<ChannelEvent> rows = await db
            .ChannelEvents.AsNoTracking()
            .Where(e =>
                e.ChannelId == broadcasterId
                && e.Type == CheerEventType
                && (writtenFrom == null || e.CreatedAt >= writtenFrom)
            )
            .ToListAsync(cancellationToken);

        HiddenPeople hidden = await db.HiddenFromBoardsAsync(broadcasterId, cancellationToken);

        Dictionary<string, CheerSeedPayload> board = new(StringComparer.Ordinal);
        foreach (ChannelEvent row in rows)
        {
            CheerSeedPayload? cheer = ReadCheer(row, from);
            if (cheer is null || hidden.HasAccount(AuthEnums.Platform.Twitch, cheer.UserId))
                continue;

            board[cheer.DisplayName] = board.TryGetValue(
                cheer.DisplayName,
                out CheerSeedPayload? seen
            ) switch
            {
                true => seen with
                {
                    Bits = (int)Math.Min((long)seen.Bits + cheer.Bits, int.MaxValue),
                },
                false => cheer,
            };
        }

        return [.. board.Values.OrderByDescending(c => c.Bits)];
    }

    private static CheerSeedPayload? ReadCheer(ChannelEvent row, DateTimeOffset? from)
    {
        if (string.IsNullOrEmpty(row.Data))
            return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(row.Data);
            JsonElement root = document.RootElement;
            if (!EventVariables.IsBits(root))
                return null;

            DateTimeOffset when =
                root.TryGetProperty("occurredAt", out JsonElement atElement)
                && atElement.TryGetDateTimeOffset(out DateTimeOffset at)
                    ? at
                    : new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc));
            // The live handler writes `user`, `user.id` and `anonymous`; the fold rewrites the row with
            // `userDisplayName`, `userId` and `isAnonymous`, and keeps no name for an anonymous cheer.
            string? anonymousFlag =
                EventVariables.ReadString(root, "anonymous")
                ?? EventVariables.ReadString(root, "isAnonymous");
            bool anonymous = anonymousFlag == "true";
            string? name =
                EventVariables.ReadString(root, "user")
                ?? EventVariables.ReadString(root, "userDisplayName")
                ?? (anonymous ? AnonymousName : null);
            string? id =
                EventVariables.ReadString(root, "user.id")
                ?? EventVariables.ReadString(root, "userId");
            int bits = EventVariables.ReadInt(root, "bits");
            if (string.IsNullOrEmpty(name) || bits <= 0 || (from is not null && when < from))
                return null;

            return new(string.IsNullOrEmpty(id) ? null : id, name, bits, string.Empty, anonymous);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
