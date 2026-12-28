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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Gives a ready guest a slot, moves a guest to another slot, or takes a guest out of their slot. The slot a guest
/// leaves is found by the guest, so a step never names the slot of somebody else by mistake.
///
/// Usage examples:
///   { "type": "guest_star_slot", "command": "assign", "user_id": "{args.1}", "slot": "{args.2}" }
///   { "type": "guest_star_slot", "command": "remove", "user_id": "{args.1}", "reinvite": true }
/// </summary>
public sealed class GuestStarSlotAction(
    ITwitchGuestStarApi guestStar,
    IPipelinePersonService people
) : ICommandAction
{
    private const string Assign = "assign";
    private const string Move = "move";
    private const string Remove = "remove";
    private const string Failed = "The slot did not change";

    public string ActionType => "guest_star_slot";

    public IReadOnlyList<string> OutputVariables => GuestStarStep.SlotVariables;

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.guest_star_slot.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "command",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Assign, Move, Remove],
                Description: new("pipeline.guest_star_slot.command.help")
            ),
            GuestStarStep.GuestField(new("pipeline.guest_star_slot.user_id.help")),
            new(
                "slot",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.guest_star_slot.slot.help")
            ),
            new(
                "reinvite",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.guest_star_slot.reinvite.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? command = ModerationStep.ReadChoice(action, "command");
        if (command is not (Assign or Move or Remove))
            return ModerationStep.Invalid(ActionType, "choose to assign, move or remove the guest");

        string slot = ReadSlot(action.GetString("slot"));
        if (command != Remove && slot.Length == 0)
            return ModerationStep.Invalid(ActionType, "fill in the slot as a number, 1 or higher");

        Result<GuestStarTarget> target = await GuestStarStep.FindTargetAsync(
            guestStar,
            people,
            ctx,
            action.GetString("user_id")
        );
        if (target.IsFailure)
            return TwitchStepFailure.From(target, Failed);

        Result<string> changed = command switch
        {
            Assign => await AssignAsync(ctx, target.Value, slot),
            Move => await MoveAsync(ctx, target.Value, slot),
            _ => await RemoveAsync(ctx, target.Value, action.GetBool("reinvite")),
        };
        if (changed.IsFailure)
            return TwitchStepFailure.From(changed, Failed);

        PipelinePerson guest = target.Value.Guest;
        GuestStarStep.RememberGuest(ctx, guest);
        ctx.Variables[GuestStarStep.SlotVariable] = changed.Value;
        return ActionResult.Success($"{command}: {guest.DisplayName}, slot {changed.Value}");
    }

    private async Task<Result<string>> AssignAsync(
        PipelineExecutionContext ctx,
        GuestStarTarget target,
        string slot
    )
    {
        TwitchGuestStarGuest? holder = target.Session.Guests.FirstOrDefault(guest =>
            guest.SlotId == slot
        );
        if (holder is not null)
            return Result.Failure<string>(
                $"slot {slot} is taken by {holder.UserDisplayName}. Choose a free slot.",
                TwitchErrorCodes.Conflict
            );

        Result assigned = await guestStar.AssignSlotAsync(
            ctx.BroadcasterId,
            target.Session.Id,
            target.Guest.UserId,
            slot,
            ctx.CancellationToken
        );
        return assigned.WithValue(slot);
    }

    private async Task<Result<string>> MoveAsync(
        PipelineExecutionContext ctx,
        GuestStarTarget target,
        string slot
    )
    {
        Result<TwitchGuestStarGuest> held = GuestStarStep.FindInSlot(target);
        if (held.IsFailure)
            return held.WithValue(slot);

        Result moved = await guestStar.UpdateSlotAsync(
            ctx.BroadcasterId,
            target.Session.Id,
            held.Value.SlotId,
            slot,
            ctx.CancellationToken
        );
        return moved.WithValue(slot);
    }

    private async Task<Result<string>> RemoveAsync(
        PipelineExecutionContext ctx,
        GuestStarTarget target,
        bool reinvite
    )
    {
        Result<TwitchGuestStarGuest> held = GuestStarStep.FindInSlot(target);
        if (held.IsFailure)
            return held.WithValue(string.Empty);

        string slot = held.Value.SlotId;
        Result removed = await guestStar.DeleteSlotAsync(
            ctx.BroadcasterId,
            target.Session.Id,
            target.Guest.UserId,
            slot,
            reinvite,
            ctx.CancellationToken
        );
        return removed.WithValue(slot);
    }

    /// <summary>The slot as Twitch names it, or empty. Slot 0 is the streamer, so it is never a guest slot.</summary>
    private static string ReadSlot(string? typed)
    {
        bool isWhole = int.TryParse(
            typed?.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int slot
        );
        return isWhole && slot > 0 ? slot.ToString(CultureInfo.InvariantCulture) : string.Empty;
    }
}
