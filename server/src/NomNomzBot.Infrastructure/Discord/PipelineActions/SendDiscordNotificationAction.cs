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
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Discord;

namespace NomNomzBot.Infrastructure.Discord.PipelineActions;

/// <summary>
/// Posts a notification to a linked Discord channel from a command/event pipeline (discord.md §6) through the
/// same dispatch path (with dedupe). Config <c>{ trigger_type, dedupe_key? }</c> — the matching enabled
/// notification rule for <c>trigger_type</c> supplies the channel + template; the pipeline's variables become
/// the template data. The dedupe key defaults to <c>pipeline:{MessageId}</c> so re-running the same trigger
/// posts once. Returns the posted message id on <c>sent</c>/<c>skipped_dupe</c>, fails on <c>failed</c>; never
/// stops the pipeline.
/// </summary>
public sealed class SendDiscordNotificationAction : ICommandAction
{
    private readonly IDiscordNotificationDispatcher _dispatcher;

    public string ActionType => "send_discord_notification";

    public LocalizedText Category => new("pipeline.category.discord");

    public LocalizedText Description => new("pipeline.send_discord_notification.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "trigger_type",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: DiscordConfigDefaults.NotificationTriggers,
                Description: new("pipeline.send_discord_notification.trigger_type.help")
            ),
            new(
                "dedupe_key",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.send_discord_notification.dedupe_key.help")
            ),
        ];

    public SendDiscordNotificationAction(IDiscordNotificationDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? triggerType = action.GetString("trigger_type");
        if (string.IsNullOrWhiteSpace(triggerType))
            return ActionResult.Failure("send_discord_notification requires a trigger_type.");

        string dedupeKey =
            action.GetString("dedupe_key")
            ?? $"pipeline:{(string.IsNullOrEmpty(ctx.MessageId) ? ctx.ExecutionId : ctx.MessageId)}";

        // The pipeline's resolved variables become the dispatch template data (the dispatcher renders the
        // configured rule's template against them via ITemplateResolver).
        Dictionary<string, string> templateData = new(
            ctx.Variables,
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["raw.message"] = ctx.RawMessage,
        };

        Result<DiscordDispatchOutcomeDto> result = await _dispatcher.DispatchAsync(
            new(ctx.BroadcasterId, triggerType, dedupeKey, StreamId: null, templateData),
            ctx.CancellationToken
        );

        if (result.IsFailure)
            return ActionResult.Failure(
                result.ErrorMessage ?? "send_discord_notification failed to dispatch."
            );

        DiscordDispatchOutcomeDto outcome = result.Value;
        return (outcome.Status == "failed") switch
        {
            true => ActionResult.Failure(outcome.Error ?? "Discord post failed."),
            false => ActionResult.Success(outcome.PostedMessageId),
        };
    }
}
