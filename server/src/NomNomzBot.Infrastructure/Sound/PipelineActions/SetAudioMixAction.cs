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
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Sound.PipelineActions;

/// <summary>
/// Pipeline action <c>set_audio_mix</c>: changes the channel's volumes and mute. What the step leaves empty stays
/// as it is, and a number outside 0 to 100 is pulled inside.
/// Usage example: { "type": "set_audio_mix", "master_volume": 60, "muted": "off" }
/// </summary>
public sealed class SetAudioMixAction(
    IChannelRegistry channels,
    IChannelAudioMixService audioMix,
    IOverlayLookService look
) : ICommandAction
{
    public string ActionType => "set_audio_mix";

    public LocalizedText Category => new("pipeline.category.sound");

    public LocalizedText Description => new("pipeline.set_audio_mix.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "master_volume",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.set_audio_mix.master_volume.help")
            ),
            new(
                "tts_volume",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.set_audio_mix.tts_volume.help")
            ),
            new(
                "music_duck_percent",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.set_audio_mix.music_duck_percent.help")
            ),
            new(
                "muted",
                PipelineActionFieldKind.Enum,
                Options: ["on", "off", "toggle"],
                Description: new("pipeline.set_audio_mix.muted.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        int? master = Volume(action, "master_volume");
        int? speech = Volume(action, "tts_volume");
        int? duck = Volume(action, "music_duck_percent");
        string muted = action.GetText("muted").Trim().ToLowerInvariant();
        bool nothingToChange =
            master is null && speech is null && duck is null && muted.Length == 0;
        if (nothingToChange)
            return ActionResult.Failure(
                "This step has nothing to change yet. Fill in a volume or the mute.",
                "VALIDATION_FAILED"
            );

        Guid channel = PipelineConfigChannel.Of(channels, ctx);
        Result<ChannelAudioMixDto> now = await audioMix.GetAsync(channel, ctx.CancellationToken);
        if (now.IsFailure)
            return Unchanged(now);

        bool? mute = muted switch
        {
            "on" => true,
            "off" => false,
            "toggle" => !now.Value.IsMuted,
            _ => null,
        };
        Result<ChannelAudioMixDto> saved = await look.SetAudioMixAsync(
            channel,
            new UpdateChannelAudioMixRequest(
                master ?? now.Value.MasterVolume,
                speech ?? now.Value.TtsVolume,
                duck,
                mute
            ),
            ctx.CancellationToken
        );
        return saved.IsSuccess switch
        {
            true => ActionResult.Success("The volume is changed"),
            false => Unchanged(saved),
        };
    }

    private static ActionResult Unchanged(Result refused) =>
        ActionResult.Failure(
            refused.ErrorMessage ?? "The volume is not changed.",
            refused.ErrorCode
        );

    private static int? Volume(ActionDefinition action, string field) =>
        action.GetDouble(field) switch
        {
            double typed => (int)
                Math.Clamp(typed, AudioMixDefaults.MinVolume, AudioMixDefaults.MaxVolume),
            null => null,
        };
}
