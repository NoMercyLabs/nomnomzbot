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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// The one way a music step or a music notice writes to chat. Every line is tagged as a fun reply before it is
/// sent, so it can be hidden with the other fun and music bot replies. The words go out unchanged.
/// </summary>
public sealed class MusicChat(IChatProvider chat, IBotMessageTagLedger tags)
{
    /// <summary>A step's line: it answers the chat message that asked, when one did.</summary>
    public Task<bool> SendAsync(PipelineExecutionContext ctx, string text)
    {
        Tag(ctx.BroadcasterId, text, AskingMessageOf(ctx));
        return chat.SendMessageAsync(ctx.BroadcasterId, text, ctx.CancellationToken);
    }

    /// <summary>A notice nobody asked for in chat.</summary>
    public Task<bool> SendAsync(
        Guid broadcasterId,
        string text,
        CancellationToken cancellationToken
    )
    {
        Tag(broadcasterId, text, answersMessageId: null);
        return chat.SendMessageAsync(broadcasterId, text, cancellationToken);
    }

    /// <summary>A step's line sent as the platform's reply to the asking message.</summary>
    public Task<bool> ReplyAsync(PipelineExecutionContext ctx, string text)
    {
        Tag(ctx.BroadcasterId, text, AskingMessageOf(ctx));
        return chat.SendReplyAsync(ctx.BroadcasterId, ctx.MessageId, text, ctx.CancellationToken);
    }

    private static string? AskingMessageOf(PipelineExecutionContext ctx) =>
        string.IsNullOrEmpty(ctx.MessageId) ? null : ctx.MessageId;

    private void Tag(Guid broadcasterId, string text, string? answersMessageId) =>
        tags.Tag(broadcasterId, text, new(BotReplyKinds.Fun, answersMessageId));
}
