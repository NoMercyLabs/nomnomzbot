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
using FluentAssertions;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Infrastructure.Content.CustomCode;

namespace NomNomzBot.Infrastructure.Tests.Content;

/// <summary>Saved scripts are moved to the one SDK global, <c>NomNomz</c>, in every place their code is stored.</summary>
public sealed class ScriptGlobalRenameSeederTests
{
    private const string Old =
        "const n = -nnz.random.int(1, 6);\nnnz.api.chat.send(`${nnz.str.trim('a')}`, ...nnz.settings.all);";
    private const string New =
        "const n = -NomNomz.random.int(1, 6);\nNomNomz.api.chat.send(`${NomNomz.str.trim('a')}`, ...NomNomz.settings.all);";

    [Fact]
    public async Task A_saved_script_is_renamed_in_its_source_its_files_and_its_compiled_code()
    {
        await using SeedTestDbContext db = SeedTestDbContext.New(Guid.NewGuid().ToString());
        db.CodeScriptVersions.Add(Version(Old));
        await db.SaveChangesAsync();

        await new ScriptGlobalRenameSeeder(db).SeedAsync();
        db.ChangeTracker.Clear();

        CodeScriptVersion stored = db.CodeScriptVersions.Single();
        stored.SourceCode.Should().Be(New);
        ProjectJson.DeserializeFiles(stored.FilesJson)!["index.ts"].Should().Be(New);
        stored.CompiledJs.Should().Be(New);
        stored.CompiledHash.Should().Be(Hash(New));
    }

    [Fact]
    public async Task A_deleted_version_is_renamed_too()
    {
        await using SeedTestDbContext db = SeedTestDbContext.New(Guid.NewGuid().ToString());
        CodeScriptVersion deleted = Version(Old);
        deleted.DeletedAt = DateTime.UtcNow;
        db.CodeScriptVersions.Add(deleted);
        await db.SaveChangesAsync();

        await new ScriptGlobalRenameSeeder(db).SeedAsync();

        deleted.SourceCode.Should().Be(New);
    }

    [Theory]
    [InlineData("NomNomz.api.storage.get('nnz.counter');")]
    [InlineData("const my = { nnz: 1 }; my.nnz.toFixed();")]
    [InlineData("const x_nnz = []; x_nnz.push('--nnz-ml');")]
    public async Task Text_that_is_not_the_global_stays_as_it_was_written(string source)
    {
        await using SeedTestDbContext db = SeedTestDbContext.New(Guid.NewGuid().ToString());
        db.CodeScriptVersions.Add(Version(source));
        await db.SaveChangesAsync();

        await new ScriptGlobalRenameSeeder(db).SeedAsync();

        db.CodeScriptVersions.Single().SourceCode.Should().Be(source);
    }

    private static CodeScriptVersion Version(string source) =>
        new()
        {
            CodeScriptId = Guid.CreateVersion7(),
            BroadcasterId = Guid.CreateVersion7(),
            Version = 1,
            SourceCode = source,
            FilesJson = ProjectJson.SerializeFiles(
                new Dictionary<string, string> { ["index.ts"] = source }
            ),
            CompiledJs = source,
            CompiledHash = Hash(source),
            ValidationStatus = "valid",
        };

    private static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
