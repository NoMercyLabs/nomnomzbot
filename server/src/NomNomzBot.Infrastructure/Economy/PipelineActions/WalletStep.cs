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
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>The shared part of the steps that move points of a named viewer: who, how much, and once per trigger.</summary>
internal static class WalletStep
{
    public const string AmountField = "amount";

    // Never change this value: it names the one payment of a step per trigger in the ledger.
    private static readonly Guid TriggerNamespace = Guid.Parse(
        "5d0c7a52-3f5e-4c0e-9a5b-7f3f1f6f2b18"
    );

    public static PipelineActionFieldDescriptor Viewer(string name, LocalizedText help) =>
        new(
            name,
            PipelineActionFieldKind.TwitchUser,
            Required: true,
            Templated: true,
            Description: help
        );

    public static PipelineActionFieldDescriptor Amount(LocalizedText help) =>
        new(
            AmountField,
            PipelineActionFieldKind.Number,
            Required: true,
            Templated: true,
            Description: help
        );

    public static PipelineActionFieldDescriptor Reason(LocalizedText help) =>
        new("reason", PipelineActionFieldKind.Text, Templated: true, Description: help);

    /// <summary>A whole number above zero, from the step or from a variable such as {args.2}; else null.</summary>
    public static long? PositiveNumber(ActionDefinition action, string field)
    {
        if (action.Parameters?.TryGetValue(field, out JsonElement _) is not true)
            return null;
        bool isWhole = int.TryParse(
            action.GetString(field)?.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number
        );
        return isWhole && number > 0 ? number : null;
    }

    public static ActionResult NoAmount(string step) =>
        ActionResult.Failure(
            $"{step}: the amount must be a whole number above zero",
            "VALIDATION_FAILED"
        );

    /// <summary>Our user behind the viewer the step names; never the person who started the run by default.</summary>
    public static async Task<Result<WalletHolder>> FindHolderAsync(
        IPipelinePersonService people,
        IUserService users,
        PipelineExecutionContext run,
        string? typed
    )
    {
        Result<PipelinePerson> found = await people.FindAsync(run, typed, run.CancellationToken);
        if (found.IsFailure)
            return Result.Failure<WalletHolder>(found.ErrorMessage, found.ErrorCode);

        PipelinePerson person = found.Value;
        Result<UserDto> user = await users.GetOrCreateByPlatformIdAsync(
            person.UserId,
            person.Provider,
            run.CancellationToken
        );
        Result<Guid> userId = TriggeringUserLookup.ToUserId(user, person.DisplayName);
        return userId.IsSuccess switch
        {
            true => Result.Success(new WalletHolder(userId.Value, person.DisplayName)),
            false => Result.Failure<WalletHolder>(userId.ErrorMessage, userId.ErrorCode),
        };
    }

    /// <summary>
    /// The channel that holds the wallets, the store, the games and the jars of a run: the streamer's main
    /// channel, also when the run comes from Kick or YouTube chat.
    /// </summary>
    public static Task<Guid> ChannelAsync(IApplicationDbContext db, PipelineExecutionContext run) =>
        ConfigOwner.ResolveAsync(db, run.BroadcasterId, run.CancellationToken);

    /// <summary>The channel owner, whom the ledger names as the one who moved the points.</summary>
    public static Task<Guid> OwnerAsync(IApplicationDbContext db, PipelineExecutionContext run) =>
        db
            .Channels.Where(channel => channel.Id == run.BroadcasterId)
            .Select(channel => channel.OwnerUserId)
            .FirstOrDefaultAsync(run.CancellationToken);

    /// <summary>
    /// The same id each time this step pays <paramref name="receiver"/> for the same trigger, so the ledger takes
    /// it once. Without a saved step or a trigger id, the run itself is the trigger.
    /// </summary>
    public static Guid PaymentId(PipelineExecutionContext run, Guid receiver)
    {
        string step = run.CurrentStepId switch
        {
            { } stepId => $"{run.TriggerId}:{stepId:N}",
            null => $"{run.ExecutionId}:{run.CallDepth}:{run.CurrentStepIndex}",
        };
        return NameBasedGuid.Version5(
            TriggerNamespace,
            $"{run.BroadcasterId:N}:{step}:{receiver:N}"
        );
    }

    /// <summary>The refusal in words that say what to do.</summary>
    public static ActionResult Refused(string step, Result refused)
    {
        string? reason = refused.ErrorCode switch
        {
            "ACCOUNT_FROZEN" => "the points of this viewer are frozen. Unfreeze them first",
            "CURRENCY_DISABLED" => "the currency is off. Turn it on under Economy",
            "INSUFFICIENT_FUNDS" => "the viewer does not have enough points",
            "MAX_BALANCE_EXCEEDED" => "the viewer would go over the maximum balance",
            "ALREADY_RECORDED" => "this step already moved these points for this trigger",
            "JAR_MEMBERSHIP_REQUIRED" => "this channel has no access to the jar. Pick another jar",
            _ => refused.ErrorMessage,
        };
        return ActionResult.Failure($"{step}: {reason}", refused.ErrorCode);
    }
}
