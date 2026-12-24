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

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// What a value is read as. <c>Name</c> is the hint word, null for the kind's own. <c>IsReply</c> marks a plain
/// chat reply, where the first typed word standing alone names a person ("!slap @someone").
/// </summary>
internal sealed record ArgumentUse(string Kind, string? Name = null, bool IsReply = false)
{
    public static readonly ArgumentUse Text = new(CommandArgumentKinds.Text);
    public static readonly ArgumentUse User = new(CommandArgumentKinds.User);
    public static readonly ArgumentUse Channel = new(CommandArgumentKinds.Channel);
    public static readonly ArgumentUse Number = new(CommandArgumentKinds.Number);
    public static readonly ArgumentUse Reply = new(CommandArgumentKinds.Text, IsReply: true);

    public bool IsUser => Kind == CommandArgumentKinds.User;
    public bool IsChannel => Kind == CommandArgumentKinds.Channel;
}

/// <summary>Where a source reader notes each read of the typed words. Positions count from 1.</summary>
internal interface IArgumentReads
{
    void Word(int position, ArgumentUse use);

    /// <summary>Every word from this position on is read as one text.</summary>
    void Rest(int from);

    /// <summary>The target variable is read: the first word, as a person.</summary>
    void Target();

    /// <summary>Only the number of words is read, so a word is expected but its kind is not known.</summary>
    void Count();

    /// <summary>A variable that is not one of the typed words; it may stand for one inside a called pipeline.</summary>
    void Variable(string name, ArgumentUse use);
}

/// <summary>The reads of one command, and the ordered arguments they add up to.</summary>
internal sealed class ArgumentReads : IArgumentReads
{
    // A read of word 5000 must not list 5000 arguments.
    private const int LastPosition = 9;

    private readonly SortedDictionary<int, ArgumentUse> _words = [];
    private readonly SortedSet<int> _rests = [];
    private bool _counted;

    public void Word(int position, ArgumentUse use)
    {
        if (position is < 1 or > LastPosition)
            return;

        if (!_words.TryGetValue(position, out ArgumentUse? known) || Weight(use) > Weight(known))
            _words[position] = use;
    }

    public void Rest(int from)
    {
        if (from is >= 1 and <= LastPosition)
            _rests.Add(from);
    }

    public void Target() => Word(1, ArgumentUse.User);

    public void Count() => _counted = true;

    public void Variable(string name, ArgumentUse use) { }

    public void Add(ArgumentReads other)
    {
        foreach ((int position, ArgumentUse use) in other._words)
            Word(position, use);

        _rests.UnionWith(other._rests);
        _counted |= other._counted;
    }

    public IReadOnlyList<CommandArgument> ToArguments()
    {
        SortedDictionary<int, ArgumentUse> words = new(_words);

        // One text takes everything after it, so only the first open position gets it.
        int open = _rests.FirstOrDefault(from => !words.ContainsKey(from));
        if (open > 0)
            words[open] = ArgumentUse.Text;

        if (words.Count == 0)
            return _counted ? [ToArgument(ArgumentUse.Text)] : [];

        return
        [
            .. Enumerable
                .Range(1, words.Keys.Max())
                .Select(position =>
                    ToArgument(words.GetValueOrDefault(position, ArgumentUse.Text))
                ),
        ];
    }

    private static CommandArgument ToArgument(ArgumentUse use) =>
        new(use.Kind, use.Name ?? use.Kind, null, []);

    // A channel beats a person beats a number beats a text; a text with a name of its own beats a plain one.
    private static int Weight(ArgumentUse use) =>
        use.Kind switch
        {
            CommandArgumentKinds.Channel => 4,
            CommandArgumentKinds.User => 3,
            CommandArgumentKinds.Number => 2,
            _ => use.Name is null ? 0 : 1,
        };
}
