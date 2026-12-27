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
using System.Text.Json;
using System.Text.RegularExpressions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// The size a widget is drawn for, from <c>NomNomz.defineCanvas({ width: 800, height: 300 })</c> in its own code,
/// and with <c>audio: true</c> the fact that it plays sound, so OBS controls its audio.
/// The overlay list reads it for every widget, so the call is found in the text, without a compiler: comments and
/// strings are skipped, and the values must stand in the call itself.
/// </summary>
internal static partial class WidgetCanvasDeclaration
{
    public const string CallName = "defineCanvas";

    public const string InvalidCode = "WIDGET_CANVAS_INVALID";

    // OBS takes a browser source of 1 to 16384 pixels.
    private const int MaxSide = 16384;

    // A comment or a string is matched first, so a call inside one is never found.
    [GeneratedRegex(
        """//[^\n]*|/\*.*?\*/|'(?:[^'\\\n]|\\.)*'|"(?:[^"\\\n]|\\.)*"|`(?:[^`\\]|\\.)*`|(?<!function\s+)\bdefineCanvas\s*\((?<size>[^)]*)\)""",
        RegexOptions.Singleline
    )]
    private static partial Regex CallOrSkipped();

    [GeneratedRegex("""//[^\n]*|/\*.*?\*/""", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(
        """^\s*\{\s*(?:(?:width\s*:\s*(?<width>\d{1,5})|height\s*:\s*(?<height>\d{1,5})|audio\s*:\s*(?<audio>true|false))\s*(?:,\s*|(?=\}))){2,3}\}\s*,?\s*$"""
    )]
    private static partial Regex Size();

    /// <summary>The declared size, null when the code declares none, or a failure that names the file and line.</summary>
    public static Result<ObsBrowserSource?> Read(IReadOnlyDictionary<string, string> files)
    {
        foreach ((string path, string content) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (!content.Contains(CallName, StringComparison.Ordinal))
                continue;

            string? script = ProjectScriptSource.Extract(path, content)?.Text;
            Match? call = script is null
                ? null
                : CallOrSkipped().Matches(script).FirstOrDefault(m => m.Groups["size"].Success);
            if (call is null)
                continue;

            return SizeOf(call.Groups["size"].Value) is { } size
                ? Result.Success<ObsBrowserSource?>(size)
                : Fail(path, script!, call.Index);
        }

        return Result.Success<ObsBrowserSource?>(null);
    }

    /// <summary>The size a stored version declares; files that cannot be read declare none.</summary>
    public static ObsBrowserSource? FromStored(string? filesJson)
    {
        if (filesJson?.Contains(CallName, StringComparison.Ordinal) != true)
            return null;

        try
        {
            Result<ObsBrowserSource?> canvas = Read(ProjectJson.DeserializeFiles(filesJson) ?? []);
            return canvas.IsSuccess ? canvas.Value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ObsBrowserSource? SizeOf(string argument)
    {
        Match size = Size().Match(Comment().Replace(argument, " "));
        if (!size.Groups["width"].Success || !size.Groups["height"].Success)
            return null;

        int width = int.Parse(size.Groups["width"].Value, CultureInfo.InvariantCulture);
        int height = int.Parse(size.Groups["height"].Value, CultureInfo.InvariantCulture);
        if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
            return null;

        return new(width, height, size.Groups["audio"].Value == "true", false);
    }

    private static Result<ObsBrowserSource?> Fail(string path, string script, int index)
    {
        int line = script.AsSpan(0, index).Count('\n') + 1;
        int column = index - script.LastIndexOf('\n', Math.Max(index - 1, 0));
        string message =
            $"defineCanvas needs a width and a height from 1 to {MaxSide}, written as numbers: defineCanvas({{ width: 800, height: 300 }}).";
        return Result.Failure<ObsBrowserSource?>(
            $"{path}:{line}: {message}",
            InvalidCode,
            errorData: new ProjectBuildFailure([new(InvalidCode, message, path, line, column)])
        );
    }
}
