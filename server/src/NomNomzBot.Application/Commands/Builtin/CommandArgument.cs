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

namespace NomNomzBot.Application.Commands.Builtin;

/// <summary>The kinds of value a command argument can be.</summary>
public static class CommandArgumentKinds
{
    public const string User = "user";

    /// <summary>Another streamer's channel that is live now, such as the target of a raid.</summary>
    public const string Channel = "channel";
    public const string Text = "text";
    public const string Number = "number";
    public const string Choice = "choice";
}

/// <summary>
/// One thing a command takes after its name, in typing order. Viewers read this too, so it holds a kind, a
/// name and options only. <c>Name</c> is a fixed word the dashboard translates; <c>Required</c> is null when
/// it is not known; <c>Options</c> is empty unless the kind is a choice.
/// </summary>
public sealed record CommandArgument(
    string Kind,
    string Name,
    bool? Required,
    IReadOnlyList<CommandArgumentOption> Options
)
{
    public static CommandArgument User(bool required) =>
        new(CommandArgumentKinds.User, CommandArgumentKinds.User, required, []);

    public static CommandArgument Text(string name, bool required) =>
        new(CommandArgumentKinds.Text, name, required, []);

    public static CommandArgument Number(string name, bool required) =>
        new(CommandArgumentKinds.Number, name, required, []);

    public static CommandArgument Choice(
        string name,
        bool required,
        params CommandArgumentOption[] options
    ) => new(CommandArgumentKinds.Choice, name, required, options);
}

/// <summary>One word a choice takes, and what the command takes after that word.</summary>
public sealed record CommandArgumentOption(string Value, IReadOnlyList<CommandArgument> Arguments)
{
    public static CommandArgumentOption Of(string value, params CommandArgument[] arguments) =>
        new(value, arguments);
}
