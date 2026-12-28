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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>Takes one named viewer off the shoutout suggestions for the rest of the stream.</summary>
public sealed class DismissShoutoutSuggestionAction(
    IPipelinePersonService people,
    IShoutoutSuggestionService suggestions,
    IEventBus eventBus
) : ICommandAction
{
    public string ActionType => "dismiss_shoutout_suggestion";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.dismiss_shoutout_suggestion.description");

    public IReadOnlyList<string> OutputVariables => PersonStep.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [PersonStep.UserField(new("pipeline.dismiss_shoutout_suggestion.user_id.help"))];

    public Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action) =>
        PersonStep.RunAsync(
            people,
            ctx,
            action,
            person => DismissAsync(ctx, person),
            "is off the shoutout suggestions for this stream"
        );

    private async Task<Result> DismissAsync(PipelineExecutionContext ctx, PipelinePerson person)
    {
        if (person.Provider != AuthEnums.Platform.Twitch)
            return Result.Failure("shoutout suggestions work on Twitch only", "NOT_SUPPORTED");

        Result dismissed = suggestions.Dismiss(ctx.BroadcasterId, person.UserId);
        if (dismissed.IsFailure)
            return dismissed;

        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = ctx.BroadcasterId,
                Domain = "shoutouts",
                EntityId = person.UserId,
                Action = "updated",
            },
            ctx.CancellationToken
        );
        return dismissed;
    }
}
