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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Marks this moment in the stream, to find it back in the saved video.
/// Usage: { "type": "create_marker", "note": "{args}" }
/// </summary>
public sealed class CreateMarkerAction(ILiveOpsService liveOps) : ICommandAction
{
    // Limit: https://dev.twitch.tv/docs/api/reference/#create-stream-marker
    private const int MaxNoteLength = 140;

    private const string MarkerId = "marker.id";
    private const string MarkerPosition = "marker.position";

    public string ActionType => "create_marker";

    public IReadOnlyList<string> OutputVariables => [MarkerId, MarkerPosition];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.create_marker.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "note",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.create_marker.note.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string note = action.GetString("note")?.Trim() ?? string.Empty;
        if (note.Length > MaxNoteLength)
            return ActionResult.Failure(
                $"The note is longer than {MaxNoteLength} characters. Make it shorter."
            );

        Result<TwitchStreamMarker> marker = await liveOps.CreateMarkerAsync(
            ctx.BroadcasterId,
            note.Length == 0 ? null : note,
            ctx.CancellationToken
        );
        if (marker.IsFailure)
            return Failed(marker);

        string position = marker.Value.PositionSeconds.ToString(CultureInfo.InvariantCulture);
        ctx.Variables[MarkerId] = marker.Value.Id;
        ctx.Variables[MarkerPosition] = position;
        return ActionResult.Success($"marker set at {position} seconds");
    }

    private static ActionResult Failed(Result marker) =>
        marker.ErrorCode switch
        {
            TwitchErrorCodes.MissingScope or TwitchErrorCodes.TextFlagged => LiveOpsStep.Failed(
                marker,
                "stream markers"
            ),
            _ => ActionResult.Failure(
                "Twitch did not set the marker. It works only while you are live and Twitch saves your past "
                    + $"broadcasts, and not in the first seconds. Twitch said: {marker.ErrorMessage}"
            ),
        };
}
