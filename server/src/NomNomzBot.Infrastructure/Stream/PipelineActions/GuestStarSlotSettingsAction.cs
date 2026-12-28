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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Changes the sound, the camera, the volume or the live state of a guest who has a slot. An empty field stays as
/// it is on Twitch.
/// Usage: { "type": "guest_star_slot_settings", "user_id": "{args.1}", "audio": "off", "volume": 60 }
/// </summary>
public sealed class GuestStarSlotSettingsAction(
    ITwitchGuestStarApi guestStar,
    IPipelinePersonService people
) : ICommandAction
{
    private const int MaxVolume = 100;
    private const string Failed = "The guest was not changed";

    public string ActionType => "guest_star_slot_settings";

    public IReadOnlyList<string> OutputVariables => GuestStarStep.SlotVariables;

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.guest_star_slot_settings.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            GuestStarStep.GuestField(new("pipeline.guest_star_slot_settings.user_id.help")),
            GuestStarStep.SwitchField("live", new("pipeline.guest_star_slot_settings.live.help")),
            GuestStarStep.SwitchField("audio", new("pipeline.guest_star_slot_settings.audio.help")),
            GuestStarStep.SwitchField("video", new("pipeline.guest_star_slot_settings.video.help")),
            new(
                "volume",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.guest_star_slot_settings.volume.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<SlotChange> change = ReadChange(action);
        if (change.IsFailure)
            return TwitchStepFailure.From(change, Failed);

        Result<GuestStarTarget> target = await GuestStarStep.FindTargetAsync(
            guestStar,
            people,
            ctx,
            action.GetString("user_id")
        );
        if (target.IsFailure)
            return TwitchStepFailure.From(target, Failed);

        Result<TwitchGuestStarGuest> held = GuestStarStep.FindInSlot(target.Value);
        if (held.IsFailure)
            return TwitchStepFailure.From(held, Failed);

        string slot = held.Value.SlotId;
        Result changed = await guestStar.UpdateSlotSettingsAsync(
            ctx.BroadcasterId,
            target.Value.Session.Id,
            slot,
            change.Value.Audio,
            change.Value.Video,
            change.Value.Live,
            change.Value.Volume,
            ctx.CancellationToken
        );
        if (changed.IsFailure)
            return TwitchStepFailure.From(changed, Failed);

        GuestStarStep.RememberGuest(ctx, target.Value.Guest);
        ctx.Variables[GuestStarStep.SlotVariable] = slot;
        return ActionResult.Success($"{target.Value.Guest.DisplayName} in slot {slot} changed");
    }

    private static Result<SlotChange> ReadChange(ActionDefinition action)
    {
        Result<bool?> live = GuestStarStep.ReadSwitch(
            ModerationStep.ReadChoice(action, "live"),
            "live"
        );
        Result<bool?> audio = GuestStarStep.ReadSwitch(
            ModerationStep.ReadChoice(action, "audio"),
            "the sound"
        );
        Result<bool?> video = GuestStarStep.ReadSwitch(
            ModerationStep.ReadChoice(action, "video"),
            "the camera"
        );
        Result<int?> volume = GuestStarStep.ReadNumber(
            action.GetString("volume"),
            "volume",
            0,
            MaxVolume
        );
        Result[] read = [live, audio, video, volume];
        if (Array.Find(read, field => field.IsFailure) is { } wrong)
            return Result.Failure<SlotChange>(wrong.ErrorMessage, wrong.ErrorCode);

        SlotChange change = new(live.Value, audio.Value, video.Value, volume.Value);
        return (change == new SlotChange(null, null, null, null)) switch
        {
            true => Result.Failure<SlotChange>(
                "fill in at least one of live, sound, camera or volume.",
                "VALIDATION_FAILED"
            ),
            false => Result.Success(change),
        };
    }

    /// <summary>What to change; null leaves a setting as it is.</summary>
    private sealed record SlotChange(bool? Live, bool? Audio, bool? Video, int? Volume);
}
