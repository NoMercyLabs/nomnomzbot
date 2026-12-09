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

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Domain.CustomCode.Entities;

namespace NomNomzBot.Infrastructure.Content.CustomCode;

/// <summary>
/// Moves every saved script from the <c>nnz</c> global to <c>NomNomz</c>, the one SDK name scripts and overlays share.
/// The whole history is moved, deleted versions included, so a restored version runs. The compiled code is renamed in
/// place: a rebuild could fail on a library that changed since. Idempotent: a renamed script no longer matches.
/// </summary>
public sealed partial class ScriptGlobalRenameSeeder(IApplicationDbContext db) : ISeeder
{
    private const string Marker = "nnz";
    private const string NewName = "NomNomz";

    public int Order => 14;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        List<CodeScriptVersion> versions = await db
            .CodeScriptVersions.IgnoreQueryFilters()
            .Where(v =>
                v.SourceCode.Contains(Marker)
                || (v.FilesJson != null && v.FilesJson.Contains(Marker))
                || (v.CompiledJs != null && v.CompiledJs.Contains(Marker))
            )
            .ToListAsync(ct);

        foreach (CodeScriptVersion version in versions)
            Move(version);

        await db.SaveChangesAsync(ct);
    }

    private static void Move(CodeScriptVersion version)
    {
        version.SourceCode = Rename(version.SourceCode);

        // Inside the JSON text a line break is an escape that ends in the letter n, so the files are read first.
        Dictionary<string, string>? files = ProjectJson.DeserializeFiles(version.FilesJson);
        if (files is not null && files.Values.Any(code => OldGlobal().IsMatch(code)))
            version.FilesJson = ProjectJson.SerializeFiles(
                files.ToDictionary(file => file.Key, file => Rename(file.Value))
            );

        if (version.CompiledJs is null || !OldGlobal().IsMatch(version.CompiledJs))
            return;

        version.CompiledJs = Rename(version.CompiledJs);
        version.CompiledHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(version.CompiledJs))
        );
    }

    private static string Rename(string code) => OldGlobal().Replace(code, NewName);

    // The global itself: not a member (x.nnz, though a spread ...nnz counts), not a part of a longer name, and not the
    // start of a quoted text.
    [GeneratedRegex("""(?<![\w$'"`])(?<!(?<!\.\.)\.)nnz(?=\s*\??\.)""", RegexOptions.None, 1000)]
    private static partial Regex OldGlobal();
}
