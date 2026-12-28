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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>What the Guest Star steps share: the running session, the guest a step names, and their values.</summary>
internal static class GuestStarStep
{
    public const string On = "on";
    public const string Off = "off";
    public const string SessionIdVariable = "guest_star.session_id";
    public const string GuestIdVariable = "guest_star.guest_id";
    public const string GuestNameVariable = "guest_star.guest_name";
    public const string SlotVariable = "guest_star.slot";

    // Twitch gives the streamer slot 0, and a shared screen a slot with a name.
    private const string HostSlot = "0";

    /// <summary>What a step that acts on a slot gives to the next steps.</summary>
    public static IReadOnlyList<string> SlotVariables =>
        [GuestIdVariable, GuestNameVariable, SlotVariable];

    public static PipelineActionFieldDescriptor GuestField(LocalizedText help) =>
        new(
            "user_id",
            PipelineActionFieldKind.TwitchUser,
            Required: true,
            Templated: true,
            Description: help
        );

    /// <summary>A setting that is turned on or off; left empty it stays as it is.</summary>
    public static PipelineActionFieldDescriptor SwitchField(string name, LocalizedText help) =>
        new(name, PipelineActionFieldKind.Enum, Options: [On, Off], Description: help);

    /// <summary>The session that runs now. No session is a failure that says to start one.</summary>
    public static async Task<Result<TwitchGuestStarSession>> FindSessionAsync(
        ITwitchGuestStarApi guestStar,
        PipelineExecutionContext ctx
    )
    {
        Result<TwitchGuestStarSession> session = await guestStar.GetSessionAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        return session.ErrorCode switch
        {
            TwitchErrorCodes.NotFound => Result.Failure<TwitchGuestStarSession>(
                "no Guest Star session is running. Start a session first.",
                TwitchErrorCodes.NotFound
            ),
            _ => session,
        };
    }

    /// <summary>The person a step names, together with the session that runs now.</summary>
    public static async Task<Result<GuestStarTarget>> FindTargetAsync(
        ITwitchGuestStarApi guestStar,
        IPipelinePersonService people,
        PipelineExecutionContext ctx,
        string? typed
    )
    {
        Result<PipelinePerson> guest = await FindGuestAsync(people, ctx, typed);
        if (guest.IsFailure)
            return Result.Failure<GuestStarTarget>(guest.ErrorMessage, guest.ErrorCode);

        Result<TwitchGuestStarSession> session = await FindSessionAsync(guestStar, ctx);
        return session.IsSuccess switch
        {
            true => Result.Success(new GuestStarTarget(session.Value, guest.Value)),
            false => Result.Failure<GuestStarTarget>(
                session.ErrorMessage,
                session.ErrorCode,
                session.ErrorDetail
            ),
        };
    }

    // Guest Star knows Twitch people only.
    private static async Task<Result<PipelinePerson>> FindGuestAsync(
        IPipelinePersonService people,
        PipelineExecutionContext ctx,
        string? typed
    )
    {
        Result<PipelinePerson> found = await people.FindAsync(ctx, typed, ctx.CancellationToken);
        if (found.IsFailure || found.Value.Provider == AuthEnums.Platform.Twitch)
            return found;

        return Result.Failure<PipelinePerson>(
            "Guest Star works on a Twitch channel only.",
            "NOT_SUPPORTED"
        );
    }

    /// <summary>The slot the guest holds. The slot of the streamer and a shared screen do not count.</summary>
    public static Result<TwitchGuestStarGuest> FindInSlot(GuestStarTarget target)
    {
        TwitchGuestStarGuest? held = target.Session.Guests.FirstOrDefault(candidate =>
            candidate.UserId == target.Guest.UserId
            && candidate.SlotId != HostSlot
            && candidate.SlotId.All(char.IsAsciiDigit)
        );
        return held switch
        {
            null => Result.Failure<TwitchGuestStarGuest>(
                $"{target.Guest.DisplayName} has no slot in the session. Give them a slot first.",
                TwitchErrorCodes.NotFound
            ),
            _ => Result.Success(held),
        };
    }

    /// <summary>On, off, or null when the field is empty. Anything else is a failure, so a typo changes nothing.</summary>
    public static Result<bool?> ReadSwitch(string? choice, string field) =>
        choice switch
        {
            null => Result.Success<bool?>(null),
            On => Result.Success<bool?>(true),
            Off => Result.Success<bool?>(false),
            _ => Result.Failure<bool?>($"choose on or off for {field}.", "VALIDATION_FAILED"),
        };

    /// <summary>
    /// A whole number kept between <paramref name="min"/> and <paramref name="max"/>, or null when the field is
    /// empty. A word, or a variable nobody filled in, is a failure.
    /// </summary>
    public static Result<int?> ReadNumber(string? typed, string field, int min, int max)
    {
        string text = (typed ?? string.Empty).Trim();
        if (text.Length == 0)
            return Result.Success<int?>(null);

        bool isWhole = int.TryParse(
            text,
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out int number
        );
        return isWhole switch
        {
            true => Result.Success<int?>(Math.Clamp(number, min, max)),
            false => Result.Failure<int?>(
                $"the {field} must be a whole number from {min} to {max}.",
                "VALIDATION_FAILED"
            ),
        };
    }

    public static void RememberGuest(PipelineExecutionContext ctx, PipelinePerson guest)
    {
        ctx.Variables[GuestIdVariable] = guest.UserId;
        ctx.Variables[GuestNameVariable] = guest.DisplayName;
    }
}
