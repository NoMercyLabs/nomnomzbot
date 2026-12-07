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

namespace NomNomzBot.Application.Widgets;

/// <summary>Puts markup into a plain HTML widget's page so it runs before every script of the widget.</summary>
public static partial class WidgetHtml
{
    /// <summary>Right after the opening head tag, else after the opening body tag, else after the doctype.</summary>
    public static string InsertFirst(string html, string markup)
    {
        Regex[] openings = [HeadOpening(), BodyOpening(), Doctype()];
        foreach (Regex opening in openings)
        {
            Match tag = opening.Match(html);
            if (tag.Success)
                return html.Insert(tag.Index + tag.Length, markup);
        }

        return markup + html;
    }

    [GeneratedRegex(@"<head(?:\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex HeadOpening();

    [GeneratedRegex(@"<body(?:\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex BodyOpening();

    [GeneratedRegex(@"^\s*<!DOCTYPE[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Doctype();
}
