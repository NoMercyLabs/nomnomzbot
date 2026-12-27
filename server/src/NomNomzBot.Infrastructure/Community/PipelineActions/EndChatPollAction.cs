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
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Domain.Community.Entities;

namespace NomNomzBot.Infrastructure.Community.PipelineActions;

/// <summary>
/// Pipeline action <c>end_chat_poll</c>: ends the chat poll this run started, or the open one when the run
/// started none, and hands the result to the next step. A poll whose time ran out is closed already; that is a
/// success with the same result.
/// </summary>
public sealed class EndChatPollAction(IChatPollService polls) : ICommandAction
{
    public string ActionType => "end_chat_poll";

    public IReadOnlyList<string> OutputVariables =>
        [
            ChatPollRunVariables.Id,
            ChatPollRunVariables.Winner,
            ChatPollRunVariables.Outcome,
            ChatPollRunVariables.Results,
        ];

    public LocalizedText Category => new("pipeline.category.chat");

    public LocalizedText Description => new("pipeline.end_chat_poll.description");

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<ChatPollDto> ended = await EndAsync(ctx);
        if (ended.IsFailure)
            return ActionResult.Failure(
                $"The chat poll was not ended: {ended.ErrorMessage}",
                ended.ErrorCode
            );

        ChatPollRunVariables.Ended(ctx, ended.Value);
        return ActionResult.Success(ctx.Variables[ChatPollRunVariables.Results]);
    }

    private async Task<Result<ChatPollDto>> EndAsync(PipelineExecutionContext ctx)
    {
        Result<ChatPollDto> found = await FindAsync(ctx);
        if (found.IsFailure || found.Value.Status == ChatPollStatus.Closed)
            return found;

        return await polls.CloseAsync(
            ctx.BroadcasterId.ToString(),
            found.Value.Id,
            ctx.CancellationToken
        );
    }

    private async Task<Result<ChatPollDto>> FindAsync(PipelineExecutionContext ctx)
    {
        string channelId = ctx.BroadcasterId.ToString();
        if (Guid.TryParse(ctx.Variables.GetValueOrDefault(ChatPollRunVariables.Id), out Guid own))
            return await polls.GetAsync(channelId, own, ctx.CancellationToken);

        Result<IReadOnlyList<ChatPollDto>> listed = await polls.ListAsync(
            channelId,
            ctx.CancellationToken
        );
        if (listed.IsFailure)
            return listed.WithValue<ChatPollDto>(default!);

        ChatPollDto? open = listed.Value.FirstOrDefault(poll => poll.Status == ChatPollStatus.Open);
        return open switch
        {
            null => Result.Failure<ChatPollDto>("there is no open chat poll.", "NOT_FOUND"),
            _ => Result.Success(open),
        };
    }
}
