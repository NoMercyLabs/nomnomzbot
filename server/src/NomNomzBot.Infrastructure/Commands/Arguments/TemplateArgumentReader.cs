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
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Arguments;
using NomNomzBot.Infrastructure.Platform.Templating.Parsing;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Reads which typed words a template uses, also inside nested helpers and the pick lists it draws from.
/// One reader serves one command: it reads each list once per use.
/// </summary>
internal sealed class TemplateArgumentReader(
    IReadOnlyDictionary<string, IReadOnlyList<string>> pickLists
)
{
    private const string PickListPrefix = "list.pick.";
    private const string WordPrefix = "args.";

    private readonly HashSet<(string List, ArgumentUse Use, IArgumentReads Reads)> _drawn = [];

    public void Read(string? template, ArgumentUse use, IArgumentReads reads)
    {
        if (!string.IsNullOrEmpty(template))
            ReadNodes(TemplateParser.Parse(template), use, reads);
    }

    /// <summary>A step that draws from a list by name reads what the drawn line reads.</summary>
    public void ReadPickList(string name, ArgumentUse use, IArgumentReads reads)
    {
        if (!pickLists.TryGetValue(name, out IReadOnlyList<string>? items))
            return;
        if (!_drawn.Add((name.ToLowerInvariant(), use, reads)))
            return;

        foreach (string item in items)
            Read(item, use, reads);
    }

    /// <summary>Notes the read of one variable name, such as <c>args.2</c> or <c>target.messages</c>.</summary>
    public void ReadVariable(string name, ArgumentUse use, IArgumentReads reads)
    {
        string key = name.Trim().ToLowerInvariant();
        if (key == "target" && use.IsChannel)
            reads.Word(1, use);
        else if (key == "target" || key.StartsWith("target.", StringComparison.Ordinal))
            reads.Target();
        else if (key == "args")
            ReadAll(use, reads);
        else if (key.StartsWith(WordPrefix, StringComparison.Ordinal))
            ReadWords(key, use, reads);
        else if (key.StartsWith(PickListPrefix, StringComparison.Ordinal))
            ReadPickList(key[PickListPrefix.Length..], use, reads);
        else
            reads.Variable(key, use);
    }

    private void ReadNodes(IReadOnlyList<TemplateNode> nodes, ArgumentUse use, IArgumentReads reads)
    {
        TemplateNode? before = null;
        foreach (TemplateNode node in nodes)
        {
            if (node is PlaceholderNode placeholder)
                ReadPlaceholder(placeholder, IsMention(before) ? ArgumentUse.User : use, reads);

            before = node;
        }
    }

    // "@{args.1}" writes the word as a mention.
    private static bool IsMention(TemplateNode? before) =>
        before is TextNode text && text.Text.EndsWith('@');

    private void ReadPlaceholder(PlaceholderNode node, ArgumentUse use, IArgumentReads reads)
    {
        // A value handed to another helper is that helper's input, not the name of a person.
        ReadNodes(node.Key, ArgumentUse.Text, reads);
        foreach (IReadOnlyList<TemplateNode> argument in node.Arguments ?? [])
            ReadNodes(argument, ArgumentUse.Text, reads);

        if (node.Key.All(part => part is TextNode))
            ReadVariable(PlaceholderNode.TextOf(node.Key), use, reads);
    }

    private static void ReadAll(ArgumentUse use, IArgumentReads reads)
    {
        if (use.IsReply || use.IsUser)
            reads.Word(1, ArgumentUse.User);
        else if (use.IsChannel)
            reads.Word(1, use);
        else
            reads.Rest(1);
    }

    private static void ReadWords(string key, ArgumentUse use, IArgumentReads reads)
    {
        switch (key)
        {
            case "args.count" or "args.isempty":
                reads.Count();
                break;
            case "args.first":
                ReadWord(1, use, reads);
                break;
            case "args.rest":
                reads.Rest(2);
                break;
            case "args.mentions" or "args.mentions.count":
                reads.Word(1, ArgumentUse.User);
                break;
            default:
                ReadPosition(key, use, reads);
                break;
        }
    }

    private static void ReadPosition(string key, ArgumentUse use, IArgumentReads reads)
    {
        string digits = string.Concat(key[WordPrefix.Length..].TakeWhile(char.IsAsciiDigit));
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int first))
        {
            reads.Rest(1);
            return;
        }

        string suffix = key[(WordPrefix.Length + digits.Length)..];
        if (suffix.Length == 0)
            ReadWord(first, use, reads);
        else if (suffix == "+" || ArgumentKeys.IsRange(key))
            reads.Rest(first);
        else
            reads.Word(first, SuffixUse(suffix));
    }

    private static void ReadWord(int position, ArgumentUse use, IArgumentReads reads)
    {
        bool isReplyTarget = use.IsReply && position == 1;
        reads.Word(position, isReplyTarget ? ArgumentUse.User : use);
    }

    // ".clean" takes the leading "@" off, and ".user." looks the word up as a viewer.
    private static ArgumentUse SuffixUse(string suffix) =>
        suffix switch
        {
            ".ismention" or ".clean" => ArgumentUse.User,
            _ when suffix.StartsWith(".user.", StringComparison.Ordinal) => ArgumentUse.User,
            ".number" or ".isnumber" => ArgumentUse.Number,
            _ => ArgumentUse.Text,
        };
}
