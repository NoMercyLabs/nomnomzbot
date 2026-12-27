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
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Makes one queued song the next one to play.
///
/// Usage example:
///   { "type": "song_promote", "song": "{args.1}" }
/// </summary>
public sealed class SongPromoteAction(IMusicService music, ISongRequestQueueEditor editor)
    : ICommandAction
{
    public string ActionType => "song_promote";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_promote.description");

    public IReadOnlyList<string> OutputVariables => QueuedSongLookup.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.song_promote.song.help")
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

        Result promoted = await editor.PromoteAsync(broadcasterId, song.Ref, ctx.CancellationToken);
        if (promoted.IsFailure)
            return ActionResult.Failure(
                promoted.ErrorMessage ?? "The song could not be moved to the front.",
                promoted.ErrorCode
            );

        QueuedSongLookup.Publish(ctx.Variables, song.Item);
        return ActionResult.Success($"{song.Item.TrackName} plays next");
    }
}
