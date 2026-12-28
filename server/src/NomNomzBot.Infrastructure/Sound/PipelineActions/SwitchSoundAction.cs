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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.PipelineActions;

namespace NomNomzBot.Infrastructure.Sound.PipelineActions;

/// <summary>
/// Pipeline action <c>switch_sound</c>: switches one sound clip on or off and keeps its volume, cooldown and word.
/// Usage example: { "type": "switch_sound", "clip": "&lt;clip id&gt;", "state": "off" }
/// </summary>
public sealed class SwitchSoundAction(IChannelRegistry channels, ISoundClipService clips)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_sound";
    protected override string Noun => "sound";
    protected override string TargetField => "clip";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.SoundClip;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        if (!OwnedIdCodec.TryDecode(target, out Guid id))
            return Missing();

        Result<SoundClipDto> clip = await clips.GetAsync(channel, id, ct);
        return clip.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(clip.Value.DisplayName, clip.Value.IsEnabled)),
            false => clip.ToTyped<SwitchReading>(),
        };
    }

    // A save replaces every setting, so the ones that stay go along.
    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    )
    {
        Guid id = OwnedIdCodec.TryDecode(target, out Guid decoded) ? decoded : Guid.Empty;
        Result<SoundClipDto> clip = await clips.GetAsync(channel, id, ct);
        if (clip.IsFailure)
            return clip;

        SoundClipDto now = clip.Value;
        return await clips.UpdateAsync(
            channel,
            id,
            // The service stores no editor, and a step has none.
            actorUserId: Guid.Empty,
            new UpdateSoundClipRequest(
                now.DisplayName,
                now.DefaultVolume,
                on,
                now.CooldownSeconds,
                now.MinPermissionLevel,
                now.TriggerWord
            ),
            ct
        );
    }
}
