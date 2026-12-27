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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Domain.Community.Entities;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!poll open question | option | option</c> and <c>!poll close</c> — a moderator runs the channel's chat
/// poll. <see cref="IChatPollService"/> announces the poll and its result, so success has no reply here.
/// </summary>
public sealed class PollBuiltin(IChatPollService polls, IBuiltinResponseComposer composer)
    : IBuiltinCommand
{
    private const string OpenWord = "open";
    private const string CloseWord = "close";
    private const char Separator = '|';

    public string BuiltinKey => BuiltinResponseSlots.Poll.Key;
    public int DefaultCooldownSeconds => 0;

    // Moderators and up, the level of the chatpolls:write right.
    public int DefaultMinPermissionLevel => 10;
    public IReadOnlyList<CommandArgument> Arguments =>
        [
            CommandArgument.Choice(
                "action",
                required: true,
                CommandArgumentOption.Of(
                    OpenWord,
                    CommandArgument.Text("question", required: true)
                ),
                CommandArgumentOption.Of(CloseWord)
            ),
        ];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string[] words = context.Args.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        return words[0].ToLowerInvariant() switch
        {
            OpenWord when words.Length == 2 => await OpenAsync(context, words[1], ct),
            CloseWord => await CloseAsync(context, ct),
            _ => await UsageAsync(context, ct),
        };
    }

    private async Task<Result<string>> OpenAsync(
        BuiltinCommandContext context,
        string text,
        CancellationToken ct
    )
    {
        string[] parts = text.Split(Separator, StringSplitOptions.TrimEntries);
        Result<ChatPollDto> opened = await polls.OpenAsync(
            context.BroadcasterId.ToString(),
            new() { Question = parts[0], Options = [.. parts.Skip(1)] },
            ct
        );
        if (opened.IsSuccess)
            return Result.Success(string.Empty);

        return opened.ErrorCode switch
        {
            "VALIDATION_FAILED" => await UsageAsync(context, ct),
            "CONFLICT" => await ReplyAsync(
                context,
                BuiltinResponseSlots.Poll.AlreadyOpen,
                "A poll is already open. Close it first with {prefix}poll close.",
                ct
            ),
            _ => Result.Failure<string>(opened.ErrorMessage!, opened.ErrorCode!),
        };
    }

    private async Task<Result<string>> CloseAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        string channelId = context.BroadcasterId.ToString();
        Result<IReadOnlyList<ChatPollDto>> listed = await polls.ListAsync(channelId, ct);
        if (listed.IsFailure)
            return Result.Failure<string>(listed.ErrorMessage!, listed.ErrorCode!);

        ChatPollDto? open = listed.Value.FirstOrDefault(poll => poll.Status == ChatPollStatus.Open);
        if (open is null)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.Poll.NoneOpen,
                "There is no open poll to close.",
                ct
            );

        Result<ChatPollDto> closed = await polls.CloseAsync(channelId, open.Id, ct);
        return closed.IsSuccess switch
        {
            true => Result.Success(string.Empty),
            false => Result.Failure<string>(closed.ErrorMessage!, closed.ErrorCode!),
        };
    }

    private Task<Result<string>> UsageAsync(BuiltinCommandContext context, CancellationToken ct) =>
        ReplyAsync(
            context,
            BuiltinResponseSlots.Poll.Usage,
            "Use {prefix}poll open Question | Option 1 | Option 2 (2 to 10 options), or {prefix}poll close.",
            ct
        );

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string fallback,
        CancellationToken ct
    ) =>
        Result.Success(
            await composer.ComposeAsync(
                context,
                BuiltinKey,
                slot,
                fallback,
                new Dictionary<string, string> { ["prefix"] = context.CommandPrefix },
                ct
            )
        );
}
