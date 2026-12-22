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

using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Remembers a held chat line in the ledger before the history and the dashboard feed skip it. The command
/// handler runs last, so a moderator approval that lands in between still finds the line and replays it to
/// all three instead of the command running a line nobody stored or saw.
/// </summary>
public sealed class HeldChatLineDropRecorder(IHeldTextService heldText, HeldChatLineLedger ledger)
    : IEventHandler<ChatMessageReceivedEvent>,
        IOrderedEventHandler
{
    /// <summary>Runs after the chat filter (which writes its hold row) and before the history (-50) and the feed.</summary>
    public int Order => -60;

    public async Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId != Guid.Empty && await heldText.IsLineHeldAsync(@event, ct))
            ledger.RememberDropped(@event);
    }
}
