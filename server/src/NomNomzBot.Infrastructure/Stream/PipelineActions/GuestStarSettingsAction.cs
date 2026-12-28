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
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Changes the Guest Star settings of the channel. An empty field stays as it is on Twitch. New browser source
/// links stay on the dashboard: the old links stop at once and a person must put the new ones in OBS.
/// Usage: { "type": "guest_star_settings", "group_layout": "SCREENSHARE_LAYOUT", "slot_count": 4 }
/// </summary>
public sealed class GuestStarSettingsAction(ITwitchGuestStarApi guestStar) : ICommandAction
{
    // Twitch allows no more than six slots.
    private const int MaxSlots = 6;
    private const string Failed = "The Guest Star settings did not change";

    // The names Twitch takes on write.
    private static readonly IReadOnlyList<string> Layouts =
    [
        "TILED_LAYOUT",
        "SCREENSHARE_LAYOUT",
        "HORIZONTAL_LAYOUT",
        "VERTICAL_LAYOUT",
    ];

    public string ActionType => "guest_star_settings";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.guest_star_settings.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "group_layout",
                PipelineActionFieldKind.Enum,
                Options: Layouts,
                Description: new("pipeline.guest_star_settings.group_layout.help")
            ),
            new(
                "slot_count",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.guest_star_settings.slot_count.help")
            ),
            GuestStarStep.SwitchField(
                "moderator_send_live",
                new("pipeline.guest_star_settings.moderator_send_live.help")
            ),
            GuestStarStep.SwitchField(
                "browser_audio",
                new("pipeline.guest_star_settings.browser_audio.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<UpdateGuestStarSettingsRequest> change = ReadChange(action);
        if (change.IsFailure)
            return TwitchStepFailure.From(change, Failed);

        Result changed = await guestStar.UpdateChannelSettingsAsync(
            ctx.BroadcasterId,
            change.Value,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success("Guest Star settings changed"),
            false => TwitchStepFailure.From(changed, Failed),
        };
    }

    private static Result<UpdateGuestStarSettingsRequest> ReadChange(ActionDefinition action)
    {
        string? layout = ModerationStep.ReadChoice(action, "group_layout")?.ToUpperInvariant();
        if (layout is not null && !Layouts.Contains(layout))
            return Result.Failure<UpdateGuestStarSettingsRequest>(
                "choose one of the group layouts.",
                "VALIDATION_FAILED"
            );

        Result<bool?> moderators = GuestStarStep.ReadSwitch(
            ModerationStep.ReadChoice(action, "moderator_send_live"),
            "moderators can send guests live"
        );
        Result<bool?> browserAudio = GuestStarStep.ReadSwitch(
            ModerationStep.ReadChoice(action, "browser_audio"),
            "separate audio in the browser source"
        );
        Result<int?> slots = GuestStarStep.ReadNumber(
            action.GetString("slot_count"),
            "number of slots",
            1,
            MaxSlots
        );
        Result[] read = [moderators, browserAudio, slots];
        if (Array.Find(read, field => field.IsFailure) is { } wrong)
            return Result.Failure<UpdateGuestStarSettingsRequest>(
                wrong.ErrorMessage,
                wrong.ErrorCode
            );

        UpdateGuestStarSettingsRequest change = new(
            moderators.Value,
            slots.Value,
            browserAudio.Value,
            layout
        );
        return (change == new UpdateGuestStarSettingsRequest()) switch
        {
            true => Result.Failure<UpdateGuestStarSettingsRequest>(
                "fill in at least one setting.",
                "VALIDATION_FAILED"
            ),
            false => Result.Success(change),
        };
    }
}
