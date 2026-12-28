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
/// Lifts the ban of one song, named by its link or its title, so viewers can request it again. Without a song
/// it is the newest ban.
///
/// Usage example:
///   { "type": "song_unban", "song": "{args}" }
/// </summary>
public sealed class SongUnbanAction(IMusicService music, IBlockedTrackService blockedTracks)
    : ICommandAction
{
    public string ActionType => "song_unban";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_unban.description");

    public IReadOnlyList<string> OutputVariables => ["song.name"];

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.song_unban.song.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<BlockedTrackDto> found = await blockedTracks.FindAsync(
            ctx.BroadcasterId,
            await ToUriWhenLinkAsync(ctx, action.GetText("song")),
            ctx.CancellationToken
        );
        if (found.IsFailure)
            return ActionResult.Failure(found.ErrorMessage!, found.ErrorCode);

        Result lifted = await blockedTracks.UnblockAsync(
            ctx.BroadcasterId,
            found.Value.Id,
            ctx.CancellationToken
        );
        if (lifted.IsFailure)
            return ActionResult.Failure(
                lifted.ErrorMessage ?? "The ban could not be lifted.",
                lifted.ErrorCode
            );

        ctx.Variables["song.name"] = found.Value.Title;
        return ActionResult.Success($"{found.Value.Title} can be requested again");
    }

    /// <summary>A ban is kept under the provider's own URI, and one song has several forms of link.</summary>
    private async Task<string> ToUriWhenLinkAsync(PipelineExecutionContext ctx, string song)
    {
        if (!ChatLinkText.LooksLikeLink(song))
            return song;

        Result<MusicTrack> track = await music.FindTrackByLinkAsync(
            ctx.BroadcasterId.ToString(),
            song,
            ctx.CancellationToken
        );
        return track.IsSuccess ? track.Value.Uri : song;
    }
}
