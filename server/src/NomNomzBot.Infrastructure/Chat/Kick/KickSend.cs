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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>One send to Kick, from the request until its answer. Without an answer it counts as lost.</summary>
public sealed class KickSend(TimeProvider clock, string text, KickChatSender sender) : IDisposable
{
    private readonly TaskCompletionSource _answered = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    public string Text => text;
    public KickChatSender Sender => sender;

    /// <summary>The id Kick gave the line, or null while there is none.</summary>
    public string? MessageId { get; private set; }

    /// <summary>The send ended and nobody knows whether Kick posted the line.</summary>
    public bool IsLost { get; private set; }

    public DateTimeOffset EndedAt { get; private set; }

    internal Task Answered => _answered.Task;

    /// <summary>Records Kick's answer. A refusal means the line is not in chat.</summary>
    public void Complete(Result<string> sent)
    {
        string? messageId = sent.IsSuccess ? sent.Value : null;
        bool isRefused = sent.IsFailure && sent.ErrorCode != "SERVICE_UNAVAILABLE";
        End(messageId, isLost: !isRefused && string.IsNullOrEmpty(messageId));
    }

    public void Dispose() => End(messageId: null, isLost: true);

    private void End(string? messageId, bool isLost)
    {
        if (_answered.Task.IsCompleted)
            return;

        MessageId = messageId;
        IsLost = isLost;
        EndedAt = clock.GetUtcNow();
        _answered.TrySetResult();
    }
}
