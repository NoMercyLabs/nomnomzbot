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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tts.PipelineActions;

/// <summary>
/// Pipeline action <c>tts_playback</c>: pauses, resumes, skips or clears the speech on the channel's TTS page,
/// like the buttons on the dashboard.
///
/// Usage example:
///   { "type": "tts_playback", "command": "skip" }
/// </summary>
public sealed class TtsPlaybackAction(
    ITtsPlaybackControl playback,
    IOverlayPresenceRegistry presence,
    IChannelRegistry channels
) : ICommandAction
{
    public string ActionType => "tts_playback";

    public LocalizedText Category => new("pipeline.category.tts");

    public LocalizedText Description => new("pipeline.tts_playback.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "command",
                PipelineActionFieldKind.Enum,
                Required: true,
                Description: new("pipeline.tts_playback.command.help"),
                Options: TtsPlaybackCommands.All
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string command = action.GetString("command") ?? string.Empty;
        if (!TtsPlaybackCommands.All.Contains(command))
            return ActionResult.Failure(
                $"Choose what to do with the speech: {string.Join(", ", TtsPlaybackCommands.All)}."
            );

        Guid speechChannel = PipelineConfigChannel.Of(channels, ctx);
        if (!presence.IsTtsSourceConnected(speechChannel))
            return ActionResult.Failure(
                "No TTS Caption page is open, so there is no speech to control. Add the TTS Caption page as a browser source in OBS, then try again."
            );

        await playback.SendAsync(speechChannel, command, ctx.CancellationToken);
        return ActionResult.Success(command);
    }
}
