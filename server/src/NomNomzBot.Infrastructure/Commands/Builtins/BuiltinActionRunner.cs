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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Chat.EventHandlers;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// Runs one pipeline action as the viewer who typed a built-in command. The one place that finds the action,
/// builds the caller's pipeline context and maps the action result.
/// </summary>
internal static class BuiltinActionRunner
{
    public static async Task<Result<string>> RunAsync(
        IEnumerable<ICommandAction> actions,
        ActionDefinition definition,
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        ICommandAction? action = actions.FirstOrDefault(a => a.ActionType == definition.Type);
        if (action is null)
            return Result.Failure<string>(
                $"The {definition.Type} action is not registered.",
                "NOT_FOUND"
            );

        ActionResult result = await action.ExecuteAsync(CallerContext(context, ct), definition);
        return result.Succeeded switch
        {
            true => Result.Success(string.Empty),
            false => Result.Failure<string>(
                result.ErrorMessage ?? $"{definition.Type} failed.",
                "ACTION_FAILED"
            ),
        };
    }

    // The pipeline context an action reads: who typed it and what came after the command.
    private static PipelineExecutionContext CallerContext(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        PipelineExecutionContext pipeline = new()
        {
            BroadcasterId = context.BroadcasterId,
            TriggeredByUserId = context.TriggeringUserId,
            TriggeredByPlatform = context.TriggeringPlatform,
            TriggeredByDisplayName = context.TriggeringUserDisplayName,
            MessageId = context.MessageId,
            RawMessage = context.Args,
            CancellationToken = ct,
        };
        pipeline.Variables["user"] = context.TriggeringUserDisplayName;
        pipeline.Variables["user.name"] = context.TriggeringUserLogin;
        foreach (
            KeyValuePair<string, string> pair in ChatMessageHandler.BuildArgumentVariables(
                context.Args
            )
        )
            pipeline.Variables[pair.Key] = pair.Value;

        return pipeline;
    }
}
