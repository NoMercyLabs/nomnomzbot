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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Interfaces;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Queue action: posts the upcoming queue to chat.
///
/// Parameters:
///   max — maximum number of tracks to show (default: 5).
///
/// Usage example:
///   { "type": "song_queue", "max": 5 }
/// </summary>
public sealed class SongQueueAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IChatProvider _chat;
    private readonly ILogger<SongQueueAction> _logger;

    public string ActionType => "song_queue";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_queue.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "max",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.song_queue.max.help")
            ),
        ];

    public SongQueueAction(IMusicService music, IChatProvider chat, ILogger<SongQueueAction> logger)
    {
        _music = music;
        _chat = chat;
        _logger = logger;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int max = action.GetInt("max", 5);
        MusicQueue queue = await _music.GetQueueAsync(
            ctx.BroadcasterId.ToString(),
            ctx.CancellationToken
        );

        if (queue.Queue.Count == 0)
        {
            ctx.RepliedToChat |= await _chat.SendMessageAsync(
                ctx.BroadcasterId,
                "The queue is empty.",
                ctx.CancellationToken
            );
            return ActionResult.Success("queue empty");
        }

        // Titles only, like the !queue command: the artists made one reply fill two chat messages (Stoney, 2026-12-06).
        IEnumerable<string> entries = queue
            .Queue.Take(max)
            .Select(
                (t, i) =>
                    (t.RequestedBy is not null) switch
                    {
                        true => $"{i + 1}. {t.TrackName} ({t.RequestedBy})",
                        false => $"{i + 1}. {t.TrackName}",
                    }
            );

        ctx.RepliedToChat |= await _chat.SendMessageAsync(
            ctx.BroadcasterId,
            "Queue: " + string.Join(" | ", entries),
            ctx.CancellationToken
        );
        return ActionResult.Success($"showed {queue.Queue.Count} tracks");
    }
}
