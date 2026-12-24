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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Giveaways.EventHandlers;

/// <summary>
/// The giveaway chat reactions (giveaways.md §5/D7) in every chat of the streamer: (1) while a
/// <c>keyword</c>-mode giveaway is OPEN, a message that IS the keyword (trimmed, case-insensitive) enters the
/// chatter through the full <c>EnterAsync</c> path (eligibility, dedupe, cost, tickets — a rejected entry is
/// simply silent in chat); (2) while a claim window is armed, any message from a <c>drawn</c> winner marks
/// their win <c>claimed</c>. The two are looked up apart: a drawn giveaway can wait for its winner while the
/// next one is open. Giveaways live on the channel that owns the config (D1), so a Kick or YouTube message
/// looks there.
/// </summary>
public sealed class GiveawayKeywordListener(
    IServiceScopeFactory scopeFactory,
    IUserService userService,
    IChannelRegistry registry,
    ILogger<GiveawayKeywordListener> logger
) : IEventHandler<ChatMessageReceivedEvent>
{
    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || string.IsNullOrWhiteSpace(@event.Message))
            return;

        // Bot-side standing (J.12): a muted/shadowbanned chatter cannot enter or claim giveaways.
        ChannelContext? channel = registry.Get(@event.BroadcasterId);
        if (channel?.ModerationStandingFor(@event.Provider, @event.UserId) is not null)
            return;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            registry,
            db,
            @event.BroadcasterId,
            cancellationToken
        );

        // Two cheap reads on (BroadcasterId, Status) decide whether this message matters at all.
        Giveaway? entered = await OpenForKeywordAsync(
            db,
            ownerChannelId,
            @event.Message.Trim(),
            cancellationToken
        );
        IQueryable<GiveawayWinner> waitingWinners = WaitingWinners(db, ownerChannelId);
        bool claimWindowArmed = await waitingWinners.AnyAsync(cancellationToken);
        if (entered is null && !claimWindowArmed)
            return;

        Result<UserDto> user = await userService.GetOrCreateAsync(
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName,
            @event.Provider,
            cancellationToken
        );
        if (user.IsFailure || !Guid.TryParse(user.Value.Id, out Guid viewerUserId))
            return;

        // The claim goes first, so a failing entry never costs a winner their prize.
        if (claimWindowArmed)
            await ClaimAsync(db, waitingWinners, viewerUserId, cancellationToken);
        if (entered is not null)
            await EnterAsync(
                scope.ServiceProvider.GetRequiredService<IGiveawayService>(),
                entered,
                viewerUserId,
                new(@event.Provider, @event.UserId),
                cancellationToken
            );
    }

    private static async Task<Giveaway?> OpenForKeywordAsync(
        IApplicationDbContext db,
        Guid ownerChannelId,
        string message,
        CancellationToken cancellationToken
    )
    {
        List<Giveaway> open = await db
            .Giveaways.AsNoTracking()
            .Where(giveaway =>
                giveaway.BroadcasterId == ownerChannelId
                && giveaway.Status == GiveawayStatus.Open
                && giveaway.EntryMode == GiveawayEntryMode.Keyword
            )
            .ToListAsync(cancellationToken);
        return open.Find(giveaway =>
            string.Equals(message, giveaway.Keyword, StringComparison.OrdinalIgnoreCase)
        );
    }

    private static IQueryable<GiveawayWinner> WaitingWinners(
        IApplicationDbContext db,
        Guid ownerChannelId
    ) =>
        db.GiveawayWinners.Where(winner =>
            winner.Status == GiveawayWinnerStatus.Drawn
            && db.Giveaways.Any(giveaway =>
                giveaway.Id == winner.GiveawayId
                && giveaway.BroadcasterId == ownerChannelId
                && giveaway.Status == GiveawayStatus.Drawn
                && giveaway.ClaimWindowMinutes != null
            )
        );

    // Any chat message from a drawn winner inside the window IS the response the claim window asks for.
    private async Task ClaimAsync(
        IApplicationDbContext db,
        IQueryable<GiveawayWinner> waitingWinners,
        Guid viewerUserId,
        CancellationToken cancellationToken
    )
    {
        List<GiveawayWinner> wins = await waitingWinners
            .Where(winner => winner.ViewerUserId == viewerUserId)
            .ToListAsync(cancellationToken);
        if (wins.Count == 0)
            return;

        foreach (GiveawayWinner win in wins)
            win.Status = GiveawayWinnerStatus.Claimed;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Giveaway winners {WinnerIds} claimed by chatting within the window",
            wins.Select(win => win.Id)
        );
    }

    private async Task EnterAsync(
        IGiveawayService giveaways,
        Giveaway giveaway,
        Guid viewerUserId,
        EntrantAccount account,
        CancellationToken cancellationToken
    )
    {
        Result<GiveawayEntryDto> entry = await giveaways.EnterAsync(
            giveaway.BroadcasterId,
            giveaway.Id,
            viewerUserId,
            account,
            cancellationToken
        );
        // A rejected entry (ineligible / duplicate / broke) is deliberately silent in chat —
        // spamming per-viewer rejections would drown the room while a giveaway runs.
        if (entry is { IsFailure: true, ErrorCode: not ("ALREADY_ENTERED" or "NOT_ELIGIBLE") })
            logger.LogDebug(
                "Giveaway keyword entry failed for {UserId}: {Error} ({Code})",
                viewerUserId,
                entry.ErrorMessage,
                entry.ErrorCode
            );
    }
}
