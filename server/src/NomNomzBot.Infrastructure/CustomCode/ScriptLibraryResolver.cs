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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.CustomCode.ValueObjects;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>What <see cref="ScriptLibraryResolver"/> hands the bundler: the files to build and the errors to show.</summary>
public sealed record ScriptLibraryResolution(
    IReadOnlyDictionary<string, string> Files,
    IReadOnlyList<ScriptValidationError> Errors
);

/// <summary>
/// Resolves <c>import ... from '@lib/&lt;name&gt;'</c> for one script build. A library is a script of the same
/// channel with kind <see cref="CodeScriptKinds.Library"/>. Its published version's files are copied into the build
/// under <c>@lib/&lt;slug&gt;/</c>, and a shim file <c>@lib/&lt;slug&gt;/__entry.ts</c> re-exports the library's
/// entry file. The bundler maps the import name to that shim. Another channel's library is never visible.
/// </summary>
public static partial class ScriptLibraryResolver
{
    public const string LibraryPrefix = "@lib/";
    public const string EntryShimFile = "__entry.ts";

    // A comment or a quoted text. As the last choice of a pattern it is matched whole, so nothing inside it counts.
    private const string NotCode =
        @"|//[^\n]*|/\*[\s\S]*?\*/|<!--[\s\S]*?-->|'(?:\\.|[^'\\\n])*'|""(?:\\.|[^""\\\n])*""";

    // `from '@lib/x'`, `import '@lib/x'` and `import('@lib/x')`; the name is whatever follows the prefix.
    [GeneratedRegex(@"(?:\bfrom\s*|\bimport\s*\(?\s*)['""]@lib/(?<name>[^'""]*)['""]" + NotCode)]
    private static partial Regex LibraryImport();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugRun();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex ValidSlug();

    [GeneratedRegex(@"(?<name>\bexport\s+default\b)" + NotCode)]
    private static partial Regex DefaultExport();

    private static IEnumerable<Match> InCode(Regex pattern, string source) =>
        pattern.Matches(source).Where(match => match.Groups["name"].Success);

    /// <summary>
    /// The import name of a script: lower case, every run of characters outside a-z and 0-9 becomes one dash,
    /// and no dash starts or ends the name. "My Greetings!" becomes "my-greetings".
    /// </summary>
    public static string Slug(string name) =>
        NonSlugRun().Replace(name.ToLowerInvariant(), "-").Trim('-');

    /// <summary>Why a new library cannot have this name, or null when it can: every library needs its own import name.</summary>
    public static async Task<Result?> RefuseNameAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string name,
        CancellationToken ct
    )
    {
        string slug = Slug(name);
        if (slug.Length == 0)
            return Result.Failure(
                "A library name needs at least one letter (a-z) or digit, because code imports it by name.",
                "VALIDATION_FAILED"
            );
        Dictionary<string, CodeScript> libraries = await LoadLibrariesAsync(db, broadcasterId, ct);
        return libraries.TryGetValue(slug, out CodeScript? taken) switch
        {
            true => Result.Failure(
                $"The library \"{taken.Name}\" already uses the import name '{LibraryPrefix}{slug}'. Pick another name.",
                "ALREADY_EXISTS"
            ),
            false => null,
        };
    }

    /// <param name="ownLibraryName">The name of the library being built, so importing itself is a cycle; null for a
    /// script, which may share a slug with a library it imports.</param>
    public static async Task<ScriptLibraryResolution> ResolveAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string? ownLibraryName,
        IReadOnlyDictionary<string, string> files,
        CancellationToken ct
    )
    {
        Dictionary<string, string> merged = new(files);
        List<ScriptValidationError> errors = [];
        if (!files.Values.Any(source => source.Contains(LibraryPrefix, StringComparison.Ordinal)))
            return new(merged, errors);

        Dictionary<string, CodeScript> libraries = await LoadLibrariesAsync(db, broadcasterId, ct);
        List<string> chain = ownLibraryName is null ? [] : [Slug(ownLibraryName)];
        await VisitAsync(db, libraries, files, chain, merged, errors, ct);
        return new(merged, errors);
    }

    /// <summary>True when any file imports <c>@lib/&lt;name&gt;</c>.</summary>
    public static bool ImportsALibrary(IReadOnlyDictionary<string, string> files) =>
        files.Values.Any(source => InCode(LibraryImport(), source).Any());

    /// <summary>
    /// One esbuild <c>--alias</c> per library the resolver added: <c>@lib/&lt;slug&gt;</c> points at the shim that
    /// re-exports the library's entry. The library's own relative imports resolve inside its folder as usual.
    /// </summary>
    public static IEnumerable<string> EsbuildAliases(IEnumerable<string> paths) =>
        paths
            .Select(path => path.Replace('\\', '/').TrimStart('/'))
            .Where(p =>
                p.StartsWith(LibraryPrefix, StringComparison.Ordinal)
                && p.EndsWith("/" + EntryShimFile, StringComparison.Ordinal)
            )
            .Select(shim => $"--alias:{shim[..^(EntryShimFile.Length + 1)]}=./{shim}");

    /// <summary>The channel's libraries that have a published version, by slug, with their entry and files.</summary>
    public static async Task<IReadOnlyList<ScriptLibraryDto>> ListPublishedAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Dictionary<string, CodeScript> libraries = await LoadLibrariesAsync(db, broadcasterId, ct);
        List<ScriptLibraryDto> published = [];
        foreach ((string slug, CodeScript library) in libraries.OrderBy(l => l.Key))
        {
            PublishedFiles? files = await ReadPublishedAsync(db, library, ct);
            if (files is not null)
                published.Add(new(slug, library.Name, files.Entry, files.Files));
        }
        return published;
    }

    private static async Task<Dictionary<string, CodeScript>> LoadLibrariesAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<CodeScript> rows = await db
            .CodeScripts.Where(s =>
                s.BroadcasterId == broadcasterId
                && s.Kind == CodeScriptKinds.Library
                && s.DeletedAt == null
            )
            .OrderBy(s => s.CreatedAt)
            .ToListAsync(ct);
        Dictionary<string, CodeScript> bySlug = [];
        foreach (CodeScript row in rows)
            bySlug.TryAdd(Slug(row.Name), row);
        return bySlug;
    }

    // Walks the @lib imports of one file set. `chain` holds the libraries being resolved above this set, so an
    // import of one of them is a cycle.
    private static async Task VisitAsync(
        IApplicationDbContext db,
        Dictionary<string, CodeScript> libraries,
        IReadOnlyDictionary<string, string> fileSet,
        List<string> chain,
        Dictionary<string, string> merged,
        List<ScriptValidationError> errors,
        CancellationToken ct
    )
    {
        foreach ((string path, string source) in fileSet)
        foreach (Match import in InCode(LibraryImport(), source))
        {
            string name = import.Groups["name"].Value;
            (int line, int column) = Position(
                source,
                import.Groups["name"].Index - LibraryPrefix.Length
            );
            if (!ValidSlug().IsMatch(name))
            {
                errors.Add(
                    Error(
                        path,
                        line,
                        column,
                        $"'@lib/{name}' is not a library name. Use the library's name in lower case with dashes, for example '@lib/my-greetings'."
                    )
                );
                continue;
            }
            if (chain.Contains(name))
            {
                errors.Add(
                    Error(
                        path,
                        line,
                        column,
                        $"Import cycle: '@lib/{name}' is already being built ({string.Join(" -> ", chain.Append(name))})."
                    )
                );
                continue;
            }
            if (merged.ContainsKey(LibraryPrefix + name + "/" + EntryShimFile))
                continue;
            if (!libraries.TryGetValue(name, out CodeScript? library))
            {
                errors.Add(
                    Error(path, line, column, $"Unknown library '@lib/{name}' in this channel.")
                );
                continue;
            }
            Dictionary<string, string>? libraryFiles = await AddLibraryAsync(
                db,
                library,
                name,
                merged,
                ct
            );
            if (libraryFiles is null)
            {
                errors.Add(
                    Error(
                        path,
                        line,
                        column,
                        $"Library '@lib/{name}' has no published version yet."
                    )
                );
                continue;
            }
            await VisitAsync(db, libraries, libraryFiles, [.. chain, name], merged, errors, ct);
        }
    }

    // Copies the library's published files into the build and writes the shim; null when nothing is published.
    private static async Task<Dictionary<string, string>?> AddLibraryAsync(
        IApplicationDbContext db,
        CodeScript library,
        string slug,
        Dictionary<string, string> merged,
        CancellationToken ct
    )
    {
        PublishedFiles? published = await ReadPublishedAsync(db, library, ct);
        if (published is null)
            return null;
        Dictionary<string, string> files = published.Files;

        string root = LibraryPrefix + slug + "/";
        foreach ((string path, string source) in files)
            merged[root + path.Replace('\\', '/').TrimStart('/')] = source;

        string module = "./" + StripExtension(published.Entry.Replace('\\', '/').TrimStart('/'));
        string shim = $"export * from '{module}';\n";
        if (InCode(DefaultExport(), files[published.Entry]).Any())
            shim += $"export {{ default }} from '{module}';\n";
        merged[root + EntryShimFile] = shim;
        return files.ToDictionary(
            f => root + f.Key.Replace('\\', '/').TrimStart('/'),
            f => f.Value
        );
    }

    private sealed record PublishedFiles(string Entry, Dictionary<string, string> Files);

    // The files and entry of a library's published version; null when nothing usable is published.
    private static async Task<PublishedFiles?> ReadPublishedAsync(
        IApplicationDbContext db,
        CodeScript library,
        CancellationToken ct
    )
    {
        if (library.CurrentVersionId is not { } versionId)
            return null;
        CodeScriptVersion? version = await db.CodeScriptVersions.FirstOrDefaultAsync(
            v => v.Id == versionId && v.BroadcasterId == library.BroadcasterId,
            ct
        );
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(version?.FilesJson);
        ProjectManifest? manifest = ProjectJson.DeserializeManifest(version?.ManifestJson);
        return (files is null || manifest is null || !files.ContainsKey(manifest.Entry)) switch
        {
            true => null,
            false => new(manifest.Entry, files),
        };
    }

    private static string StripExtension(string path) => path[..^Path.GetExtension(path).Length];

    private static (int Line, int Column) Position(string source, int index)
    {
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < index; i++)
        {
            if (source[i] != '\n')
                continue;
            line++;
            lineStart = i + 1;
        }
        return (line, index - lineStart + 1);
    }

    private static ScriptValidationError Error(string file, int line, int column, string message) =>
        new("build", $"{file}:{line}:{column}: {message}", line, column, file);
}
