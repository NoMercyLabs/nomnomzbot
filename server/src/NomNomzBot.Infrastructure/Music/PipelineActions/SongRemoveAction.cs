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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Takes one song out of the queue. A paid song is refunded, and <c>song_restore</c> can put it back.
///
/// Usage example:
///   { "type": "song_remove", "song": "{args.1}" }
/// </summary>
public sealed class SongRemoveAction(IMusicService music, ISongRequestQueueEditor editor)
    : ICommandAction
{
    public string ActionType => "song_remove";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_remove.description");

    public IReadOnlyList<string> OutputVariables => QueuedSongLookup.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.song_remove.song.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string broadcasterId = ctx.BroadcasterId.ToString();
        string? text = action.GetString("song");
        MusicQueue queue = await music.GetQueueAsync(broadcasterId, ctx.CancellationToken);
        if (QueuedSongLookup.Find(queue, text) is not { } song)
            return ActionResult.Failure(QueuedSongLookup.NotFoundMessage(text));

        Result removed = await editor.RemoveAsync(broadcasterId, song.Ref, ctx.CancellationToken);
        if (removed.IsFailure)
            return ActionResult.Failure(
                removed.ErrorMessage ?? "The song could not be taken out of the queue.",
                removed.ErrorCode
            );

        QueuedSongLookup.Publish(ctx.Variables, song.Item);
        return ActionResult.Success($"{song.Item.TrackName} is out of the queue");
    }
}
