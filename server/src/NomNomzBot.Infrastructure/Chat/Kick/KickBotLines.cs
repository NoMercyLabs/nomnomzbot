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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>
/// Whether a line from Kick is the bot's own: first by what the bot sent (<see cref="KickSentLines"/>), then by
/// the accounts <see cref="IBotSelfEchoGuard"/> knows. Kick never tells which account the bot of the app uses,
/// so the first line matched by its id teaches it. After a restart, when the ids are gone, that account and the
/// mark still tell the bot's lines apart.
/// </summary>
public sealed class KickBotLines(
    KickSentLines sentLines,
    IBotSelfEchoGuard accounts,
    IBotIdentityCacheInvalidation accountCache,
    IApplicationDbContext db
)
{
    private const string AppBotAccountKey = "kick.app_bot_account";

    public async Task<bool> IsBotLineAsync(
        Guid channelId,
        string messageId,
        string senderId,
        string text,
        CancellationToken ct
    )
    {
        KickSentLine? sent = await sentLines.FindAsync(channelId, messageId, text, ct);
        if (sent is { MatchedById: true, Sender: KickChatSender.AppBot })
            await RememberAppBotAccountAsync(channelId, senderId, ct);

        return sent is not null
            || await accounts.ShouldSuppressAsync(
                channelId,
                AuthEnums.Platform.Kick,
                senderId,
                text,
                ct
            );
    }

    /// <summary>The account the bot of the app wrote from in this channel, or null while none was seen.</summary>
    internal static Task<string?> AppBotAccountAsync(
        IApplicationDbContext db,
        Guid channelId,
        CancellationToken ct
    ) => AppBotAccountRows(db, channelId).Select(row => row.Value).FirstOrDefaultAsync(ct);

    // Never from the text or the mark alone: a viewer can paste both.
    private async Task RememberAppBotAccountAsync(
        Guid channelId,
        string accountId,
        CancellationToken ct
    )
    {
        Configuration? row = await AppBotAccountRows(db, channelId).FirstOrDefaultAsync(ct);
        if (row?.Value == accountId)
            return;

        if (row is null)
        {
            row = new() { BroadcasterId = channelId, Key = AppBotAccountKey };
            db.Configurations.Add(row);
        }
        row.Value = accountId;
        await db.SaveChangesAsync(ct);
        accountCache.InvalidateTenant(channelId);
    }

    private static IQueryable<Configuration> AppBotAccountRows(
        IApplicationDbContext db,
        Guid channelId
    ) =>
        db
            .Configurations.IgnoreQueryFilters()
            .Where(row => row.BroadcasterId == channelId && row.Key == AppBotAccountKey)
            .OrderBy(row => row.Id);
}
