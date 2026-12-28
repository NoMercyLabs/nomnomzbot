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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tts.PipelineActions;

/// <summary>
/// Pipeline action <c>tts_review</c>: approves or rejects a speech line that waits for a moderator, like the
/// buttons on the dashboard. The line is the one with the given id, else the oldest one of the named viewer, else
/// the only one that waits. Rejecting a paid line gives the points back.
///
/// Usage examples:
///   { "type": "tts_review", "decision": "approve" }
///   { "type": "tts_review", "decision": "reject", "viewer": "{args.1}" }
/// </summary>
public sealed class TtsReviewAction(
    ITtsDispatchService speech,
    IPipelinePersonService people,
    IUserService users,
    IOverlayPresenceRegistry presence,
    IChannelRegistry channels
) : ICommandAction
{
    private const string DecisionField = "decision";
    private const string ViewerField = "viewer";
    private const string LineIdField = "line_id";
    private const string Approve = "approve";
    private const string Reject = "reject";

    private static readonly IReadOnlyList<string> Decisions = [Approve, Reject];

    public string ActionType => "tts_review";

    public LocalizedText Category => new("pipeline.category.tts");

    public LocalizedText Description => new("pipeline.tts_review.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                DecisionField,
                PipelineActionFieldKind.Enum,
                Required: true,
                Description: new("pipeline.tts_review.decision.help"),
                Options: Decisions
            ),
            new(
                ViewerField,
                PipelineActionFieldKind.TwitchUser,
                Templated: true,
                Description: new("pipeline.tts_review.viewer.help")
            ),
            new(
                LineIdField,
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.tts_review.line_id.help"),
                Group: PipelineFieldGroups.More
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string decision = action.GetText(DecisionField);
        if (!Decisions.Contains(decision))
            return ActionResult.Failure(
                $"Choose what to do with the speech line: {string.Join(", ", Decisions)}."
            );

        // An approved line is spoken once; with no page to hear it, a paid line would be gone for nothing.
        if (
            decision == Approve
            && !presence.IsTtsSourceConnected(PipelineConfigChannel.Of(channels, ctx))
        )
            return ActionResult.Failure(
                "No TTS Caption page is open, so nobody would hear the line. It still waits. Add the TTS Caption page as a browser source in OBS, then try again."
            );

        Result<TtsHeldLineQuery> wanted = await ReadQueryAsync(ctx, action);
        if (wanted.IsFailure)
            return Failed(wanted);

        Result<TtsHeldLine> line = await speech.FindHeldLineAsync(
            ctx.BroadcasterId,
            wanted.Value,
            ctx.CancellationToken
        );
        if (line.IsFailure)
            return Failed(line);

        Result<Guid> reviewer = await ReviewerAsync(ctx);
        if (reviewer.IsFailure)
            return Failed(reviewer);

        Result reviewed = await ReviewAsync(ctx, decision, line.Value.Id, reviewer.Value);
        return reviewed.IsSuccess switch
        {
            true => ActionResult.Success($"{decision}: speech line of {line.Value.RequestedBy}"),
            false => Failed(reviewed),
        };
    }

    private Task<Result> ReviewAsync(
        PipelineExecutionContext ctx,
        string decision,
        Guid lineId,
        Guid reviewerId
    ) =>
        decision switch
        {
            Approve => speech.ApproveAsync(
                ctx.BroadcasterId,
                lineId,
                reviewerId,
                ctx.CancellationToken
            ),
            _ => speech.RejectAsync(ctx.BroadcasterId, lineId, reviewerId, ctx.CancellationToken),
        };

    private async Task<Result<TtsHeldLineQuery>> ReadQueryAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string typedId = action.GetText(LineIdField);
        if (typedId.Length > 0)
            return Guid.TryParse(typedId, out Guid lineId) switch
            {
                true => Result.Success(new TtsHeldLineQuery(LineId: lineId)),
                false => Result.Failure<TtsHeldLineQuery>(
                    $"this is not the id of a speech line: {typedId}. Check the value in the step",
                    "VALIDATION_FAILED"
                ),
            };

        string viewer = action.GetText(ViewerField);
        if (viewer.Length == 0)
            return Result.Success(new TtsHeldLineQuery());

        Result<PipelinePerson> person = await people.FindAsync(ctx, viewer, ctx.CancellationToken);
        return person.IsSuccess switch
        {
            true => Result.Success(
                new TtsHeldLineQuery(
                    RequesterId: person.Value.UserId,
                    RequesterPlatform: person.Value.Provider
                )
            ),
            false => Result.Failure<TtsHeldLineQuery>(person.ErrorMessage, person.ErrorCode),
        };
    }

    /// <summary>The person who started the run, or the system when a timer or another event without a person did.</summary>
    private async Task<Result<Guid>> ReviewerAsync(PipelineExecutionContext ctx) =>
        string.IsNullOrWhiteSpace(ctx.TriggeredByUserId) switch
        {
            true => Result.Success(SystemModerator.Id),
            false => await users.ResolveTriggeringUserIdAsync(ctx, ActionType),
        };

    private ActionResult Failed(Result failure) =>
        ActionResult.Failure($"{ActionType}: {failure.ErrorMessage}", failure.ErrorCode);
}
