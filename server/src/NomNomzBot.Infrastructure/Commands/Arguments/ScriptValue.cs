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

using Acornima.Ast;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// What a script expression is, as far as the typed words go. An expression that has nothing to do with them has
/// no value (null). Positions count from 1.
/// </summary>
internal abstract record ScriptValue
{
    /// <summary>The <c>bot</c> object, which holds the typed words in <c>args</c>.</summary>
    public sealed record Bot : ScriptValue;

    /// <summary>A list of the typed words from one position on. <c>shift()</c> moves the list itself.</summary>
    public sealed record WordList(int Start) : ScriptValue
    {
        public int From { get; private set; } = Start;

        public int Shift() => From++;
    }

    /// <summary>A text made of typed words: one word, or everything from that position on.</summary>
    public sealed record Typed(int Position) : ScriptValue;

    /// <summary>The first letter of a typed text; comparing it with "@" asks for a person.</summary>
    public sealed record FirstLetter(int Position) : ScriptValue;

    /// <summary>A text or a regular expression written in the script.</summary>
    public sealed record Written(string Text, bool IsPattern) : ScriptValue
    {
        /// <summary>True when it matches the "@" in front of a name.</summary>
        public bool IsMention =>
            IsPattern switch
            {
                true => Text.Replace(@"\s*", "").TrimStart('^', '(').StartsWith('@'),
                false => Text == "@",
            };
    }

    public sealed record Number(double Amount) : ScriptValue;

    /// <summary>A function written in the script, with the names it can see.</summary>
    public sealed record Function(IFunction Code, ScriptScope Scope) : ScriptValue;
}
