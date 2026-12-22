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

using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Api.Hubs.Dtos;

/// <summary>
/// What a command run did, drawn on the line of the chat message that asked for it. The same shape goes out live
/// (<see cref="CommandExecutedDto"/>) and with the stored chat history, so a reload shows the same line.
/// </summary>
public record CommandOutcomeDto(
    string CommandName,
    string Arguments,
    bool Succeeded,
    IReadOnlyList<string> Effects,
    string? Failure,
    string? PipelineName,
    SongRequestOutcomeDto? SongRequest
)
{
    public static CommandOutcomeDto From(
        string commandName,
        string arguments,
        bool succeeded,
        CommandOutcome outcome
    ) =>
        new(
            commandName,
            arguments,
            succeeded,
            outcome.Effects,
            outcome.Failure,
            outcome.PipelineName,
            outcome.SongRequest is { } song ? SongRequestOutcomeDto.From(song) : null
        );

    /// <summary>The same outcome without the setup details: why it failed and which pipeline ran.</summary>
    public CommandOutcomeDto ForViewer() => this with { Failure = null, PipelineName = null };

    /// <summary>The run kept on a chat message row; null when the row holds none.</summary>
    public static CommandOutcomeDto? FromStored(string? json) =>
        StoredCommandRun.FromJson(json) switch
        {
            { } run => From(run.CommandName, run.Arguments, run.Succeeded, run.Outcome),
            null => null,
        };
}
