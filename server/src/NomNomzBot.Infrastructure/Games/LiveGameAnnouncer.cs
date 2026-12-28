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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Games;

/// <summary>
/// Speaks the three live-round lines (<see cref="BuiltinResponseSlots.LiveGame"/>) in the channel's
/// personality through the same composer every built-in reply uses, so a streamer can re-word them. The
/// engine calls it directly, not through the domain events: the line needs the manifest (join word, lobby
/// seconds) and the startup sweep, which publishes the same cancel event, must stay silent.
/// </summary>
public sealed class LiveGameAnnouncer(
    IBuiltinResponseComposer composer,
    IApplicationDbContext db,
    IChatProvider chat,
    ILogger<LiveGameAnnouncer> logger
) : ILiveGameAnnouncer
{
    private const string MinPlayersUnmet = "min_players_unmet";

    public Task AnnounceOpenedAsync(
        LiveGameAudience audience,
        LiveGameManifest manifest,
        TimeSpan lobbyWindow,
        long minBet,
        CancellationToken ct = default
    ) =>
        SayAsync(
            audience,
            manifest.RequiresEntryFee switch
            {
                true => BuiltinResponseSlots.LiveGame.OpenedBet,
                false => BuiltinResponseSlots.LiveGame.Opened,
            },
            $"{manifest.DisplayName} is open! Type {JoinWord(manifest)} to join.",
            new()
            {
                ["game.name"] = manifest.DisplayName,
                ["game.join"] = JoinWord(manifest),
                ["game.lobby"] = ((int)lobbyWindow.TotalSeconds).ToString(),
                ["game.minbet"] = minBet.ToString(),
            },
            ct
        );

    public Task AnnounceSettledAsync(
        LiveGameAudience audience,
        LiveGameManifest manifest,
        LiveGameSummary summary,
        CancellationToken ct = default
    )
    {
        string names = summary.WinnerNames.Count switch
        {
            0 => "-",
            _ => string.Join(", ", summary.WinnerNames),
        };
        return SayAsync(
            audience,
            BuiltinResponseSlots.LiveGame.Settled,
            $"{manifest.DisplayName} is over. Winners: {names}. Paid out: {summary.TotalPaidOut}.",
            new()
            {
                ["game.name"] = manifest.DisplayName,
                ["game.winners"] = summary.WinnerCount.ToString(),
                ["game.winnernames"] = names,
                ["game.payout"] = summary.TotalPaidOut.ToString(),
            },
            ct
        );
    }

    public Task AnnounceCancelledAsync(
        LiveGameAudience audience,
        LiveGameManifest manifest,
        string reason,
        CancellationToken ct = default
    ) =>
        SayAsync(
            audience,
            (reason == MinPlayersUnmet) switch
            {
                true => BuiltinResponseSlots.LiveGame.CancelledFewPlayers,
                false => BuiltinResponseSlots.LiveGame.Cancelled,
            },
            $"{manifest.DisplayName} was canceled. Any bets are refunded.",
            new() { ["game.name"] = manifest.DisplayName },
            ct
        );

    public Task AnnounceWaitAsync(
        LiveGameAudience audience,
        LiveGameManifest manifest,
        int seconds,
        CancellationToken ct = default
    ) =>
        SayAsync(
            audience,
            BuiltinResponseSlots.LiveGame.Wait,
            $"Next drop in {seconds} s.",
            new() { ["game.name"] = manifest.DisplayName, ["game.wait"] = seconds.ToString() },
            ct
        );

    /// <summary>The first chat word of the game, always with its "!" so the line names what to type.</summary>
    private static string JoinWord(LiveGameManifest manifest)
    {
        string word = manifest.InputKeywords.FirstOrDefault() ?? manifest.DisplayName;
        return word.StartsWith('!') ? word : $"!{word}";
    }

    private async Task SayAsync(
        LiveGameAudience audience,
        string slot,
        string neutralFallback,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        // Chat is a courtesy: a failed line must never fail, stall or roll back the round it describes.
        try
        {
            string? stored = await db
                .Channels.AsNoTracking()
                .Where(c => c.Id == audience.MainChannelId)
                .Select(c => c.Personality)
                .FirstOrDefaultAsync(ct);
            string line = await composer.ComposeAsync(
                new()
                {
                    BroadcasterId = audience.MainChannelId,
                    Personality = PersonalityTone.Normalize(stored),
                    BuiltinKey = BuiltinResponseSlots.LiveGame.Key,
                    Slot = slot,
                    NeutralFallback = neutralFallback,
                    Variables = variables,
                },
                ct
            );
            if (string.IsNullOrWhiteSpace(line))
                return;
            foreach (Guid chatChannelId in audience.Chats)
                await SendAsync(chatChannelId, line, slot, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(ex, slot, audience.MainChannelId);
        }
    }

    // One chat that cannot be reached must not keep the line from the other chats.
    private async Task SendAsync(Guid chatChannelId, string line, string slot, CancellationToken ct)
    {
        try
        {
            await chat.SendMessageAsync(chatChannelId, line, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(ex, slot, chatChannelId);
        }
    }

    private void LogFailure(Exception ex, string slot, Guid channelId) =>
        logger.LogWarning(
            ex,
            "Live game announcement {Slot} failed for {BroadcasterId}",
            slot,
            channelId
        );
}
