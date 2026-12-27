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

using System.Text.RegularExpressions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Community.Services;

namespace NomNomzBot.Infrastructure.Community.PipelineActions;

/// <summary>
/// Pipeline action <c>start_chat_poll</c>: opens a poll that viewers answer with a number in the chat where the
/// run started. It works on every platform. A later <c>end_chat_poll</c> in the same run ends this poll.
/// </summary>
public sealed partial class StartChatPollAction(IChatPollService polls) : ICommandAction
{
    private const int MaxDurationSeconds = 86_400;

    public string ActionType => "start_chat_poll";

    public IReadOnlyList<string> OutputVariables => [ChatPollRunVariables.Id];

    public LocalizedText Category => new("pipeline.category.chat");

    public LocalizedText Description => new("pipeline.start_chat_poll.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "question",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_chat_poll.question.help")
            ),
            new(
                "options",
                PipelineActionFieldKind.TextList,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_chat_poll.options.help")
            ),
            new(
                "duration_seconds",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_chat_poll.duration_seconds.help")
            ),
            new(
                "skip_announcement",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.start_chat_poll.skip_announcement.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        // "{args.4}" stays as written when the viewer typed three words; it is not an answer to vote for.
        List<string> options =
        [
            .. action.GetStringList("options").Where(option => !BarePlaceholder().IsMatch(option)),
        ];
        double seconds = Math.Clamp(
            action.GetDouble("duration_seconds") ?? 0,
            0,
            MaxDurationSeconds
        );

        Result<ChatPollDto> opened = await polls.OpenAsync(
            ctx.BroadcasterId.ToString(),
            new()
            {
                Question = action.GetString("question") ?? string.Empty,
                Options = options,
                DurationSeconds = seconds >= 1 ? (int)seconds : null,
                Announce = !action.GetBool("skip_announcement"),
            },
            ctx.CancellationToken
        );
        if (opened.IsFailure)
            return ActionResult.Failure(
                $"The chat poll did not start: {opened.ErrorMessage}",
                opened.ErrorCode
            );

        ChatPollRunVariables.Started(ctx, opened.Value);
        return ActionResult.Success($"chat poll started: {opened.Value.Question}");
    }

    [GeneratedRegex(@"^\s*\{[\w.]+\}\s*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BarePlaceholder();
}
