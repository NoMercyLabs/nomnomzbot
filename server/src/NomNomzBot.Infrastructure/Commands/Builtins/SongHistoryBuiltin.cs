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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary><c>!songhistory</c> — lists the last requested tracks, newest first.</summary>
public sealed class SongHistoryBuiltin(
    IMusicHistoryReader history,
    IBuiltinResponseComposer composer
) : IBuiltinCommand
{
    private const int TrackLimit = 5;

    public string BuiltinKey => "songhistory";
    public string? FeatureArea => BuiltinFeatureAreas.MusicPlayback;
    public int DefaultCooldownSeconds => 30;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        Result<List<SongHistoryItemDto>> recent = await history.GetRecentAsync(
            context.BroadcasterId,
            TrackLimit,
            ct
        );
        if (recent.IsFailure)
            return Result.Failure<string>(
                recent.ErrorMessage ?? "Song history could not be read.",
                recent.ErrorCode
            );

        if (recent.Value.Count == 0)
            return await ReplyAsync(
                context,
                BuiltinResponseSlots.SongHistory.Empty,
                "No songs were requested yet.",
                [],
                ct
            );

        Dictionary<string, string> variables = new()
        {
            ["history.list"] = string.Join(
                " | ",
                recent.Value.Select(t => $"{t.TrackName} - {t.Artist}")
            ),
            ["history.count"] = recent.Value.Count.ToString(CultureInfo.InvariantCulture),
        };
        return await ReplyAsync(
            context,
            BuiltinResponseSlots.SongHistory.List,
            "Last {history.count} requested: {history.list}",
            variables,
            ct
        );
    }

    private async Task<Result<string>> ReplyAsync(
        BuiltinCommandContext context,
        string slot,
        string fallback,
        Dictionary<string, string> variables,
        CancellationToken ct
    ) =>
        Result.Success(
            await composer.ComposeAsync(
                context,
                BuiltinResponseSlots.SongHistory.Key,
                slot,
                fallback,
                variables,
                ct
            )
        );
}
