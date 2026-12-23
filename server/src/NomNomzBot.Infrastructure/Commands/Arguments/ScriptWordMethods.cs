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

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// What a script reads when it calls a method on the typed words: <c>bot.args.join(' ')</c> reads all of them,
/// <c>word.replace(/^@/, '')</c> reads a person. <paramref name="run"/> follows a callback with its first input.
/// </summary>
internal sealed class ScriptWordMethods(
    ArgumentReads reads,
    Action<ScriptValue.Function, ScriptValue?> run
)
{
    public ScriptValue? Call(
        ScriptValue receiver,
        string method,
        IReadOnlyList<ScriptValue?> inputs
    ) =>
        receiver switch
        {
            ScriptValue.WordList list => CallOnList(list, method, inputs),
            ScriptValue.Typed typed => CallOnText(typed, method, inputs),
            ScriptValue.Written { IsMention: true } => MatchMention(inputs),
            _ => null,
        };

    /// <summary>One word of the list by its index from 0; an index that is not a plain number reads them all.</summary>
    public ScriptValue.Typed WordAt(ScriptValue.WordList list, ScriptValue? index)
    {
        if (index is not ScriptValue.Number { Amount: >= 0 and < 1000 } number)
            return All(list);

        int position = list.From + (int)number.Amount;
        reads.Word(position, ArgumentUse.Text);
        return new(position);
    }

    public ScriptValue.Typed All(ScriptValue.WordList list)
    {
        reads.Rest(list.From);
        return new(list.From);
    }

    private ScriptValue? CallOnList(
        ScriptValue.WordList list,
        string method,
        IReadOnlyList<ScriptValue?> inputs
    )
    {
        ScriptValue? first = inputs.ElementAtOrDefault(0);
        switch (method)
        {
            case "at":
                return WordAt(list, first);
            case "shift":
                int position = list.Shift();
                reads.Word(position, ArgumentUse.Text);
                return new ScriptValue.Typed(position);
            case "slice" or "splice" when inputs.Count == 0:
                return new ScriptValue.WordList(list.From);
            case "slice"
            or "splice" when first is ScriptValue.Number { Amount: >= 0 and < 1000 } skipped:
                return new ScriptValue.WordList(list.From + (int)skipped.Amount);
            case "filter" or "map" or "concat" or "toReversed" or "reverse":
                RunWithWord(list, first);
                return new ScriptValue.WordList(list.From);
            default:
                RunWithWord(list, first);
                return All(list);
        }
    }

    private void RunWithWord(ScriptValue.WordList list, ScriptValue? callback)
    {
        if (callback is ScriptValue.Function function)
            run(function, new ScriptValue.Typed(list.From));
    }

    private ScriptValue? CallOnText(
        ScriptValue.Typed typed,
        string method,
        IReadOnlyList<ScriptValue?> inputs
    )
    {
        ScriptValue? first = inputs.ElementAtOrDefault(0);
        switch (method)
        {
            case "charAt" or "at" when first is null or ScriptValue.Number { Amount: 0 }:
                return new ScriptValue.FirstLetter(typed.Position);
            case "slice" or "substring" when IsFirstLetter(inputs):
                return new ScriptValue.FirstLetter(typed.Position);
            case "startsWith" or "indexOf" or "includes" or "match" or "search":
                NoteMention(typed, first);
                return null;
            case "replace" or "replaceAll":
                NoteMention(typed, first);
                return typed;
            case "split":
                return new ScriptValue.WordList(typed.Position);
            case "trim"
            or "trimStart"
            or "trimEnd"
            or "toLowerCase"
            or "toUpperCase"
            or "toString"
            or "normalize"
            or "slice"
            or "substring":
                return typed;
            default:
                return null;
        }
    }

    // word.slice(0, 1)
    private static bool IsFirstLetter(IReadOnlyList<ScriptValue?> inputs) =>
        inputs is [ScriptValue.Number { Amount: 0 }, ScriptValue.Number { Amount: 1 }];

    private ScriptValue? MatchMention(IReadOnlyList<ScriptValue?> inputs)
    {
        if (inputs.ElementAtOrDefault(0) is ScriptValue.Typed typed)
            reads.Word(typed.Position, ArgumentUse.User);

        return null;
    }

    private void NoteMention(ScriptValue.Typed typed, ScriptValue? pattern)
    {
        if (pattern is ScriptValue.Written { IsMention: true })
            reads.Word(typed.Position, ArgumentUse.User);
    }
}
