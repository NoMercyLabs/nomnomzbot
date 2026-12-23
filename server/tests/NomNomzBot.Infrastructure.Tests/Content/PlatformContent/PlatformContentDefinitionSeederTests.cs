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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.PlatformContent.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.PlatformContent;

namespace NomNomzBot.Infrastructure.Tests.Content.PlatformContent;

/// <summary>
/// S-ADMIN-2a §7 exit condition: the migration adds nullable provenance columns (schema-safe on a
/// populated database — no NOT-NULL default to orphan existing rows), and THIS seeder is what actually
/// stamps existing tenant <see cref="ChannelBuiltinCommand"/> rows with correct provenance afterward — the
/// backfill pass that makes pre-existing tenants reachable by a future <c>update_in_place_where_untouched</c>
/// publish instead of silently excluded.
/// </summary>
public sealed class PlatformContentDefinitionSeederTests : IAsyncDisposable
{
    private readonly PlatformContentTestDbContext _db = PlatformContentTestDbContext.New();

    private async Task<Channel> AddChannelAsync(string name)
    {
        Channel channel = new()
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            NameNormalized = name.ToLowerInvariant(),
        };
        _db.Channels.Add(channel);
        await _db.SaveChangesAsync();
        return channel;
    }

    [Fact]
    public async Task SeedAsync_BackfillsPreExistingTenantRow_WithCorrectProvenance_NotAnOrphaningDefault()
    {
        Channel channel = await AddChannelAsync("pre-existing-tenant");
        // Simulates a row written by DefaultCommandsSeeder BEFORE this slice existed — a raw migration
        // upgrade leaves such a row's new provenance columns NULL; this seeder must be what fixes that.
        ChannelBuiltinCommand preExisting = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel.Id,
            BuiltinKey = "sr",
            IsEnabled = true,
            OverridesJson = null,
        };
        _db.ChannelBuiltinCommands.Add(preExisting);
        await _db.SaveChangesAsync();

        PlatformContentDefinitionSeeder seeder = new(_db, Catalog());
        await seeder.SeedAsync();

        PlatformContentDefinition definition = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .SingleAsync(d => d.Kind == PlatformContentKinds.Command && d.Key == "sr");
        PlatformContentVersion v1 = await _db
            .PlatformContentVersions.AsNoTracking()
            .SingleAsync(v => v.DefinitionId == definition.Id && v.Version == 1);

        ChannelBuiltinCommand after = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == preExisting.Id);

        Assert.Equal(definition.Id, after.PlatformSourceDefinitionId);
        Assert.Equal(1, after.PlatformSourceVersion);
        Assert.Equal(v1.ContentHash, after.PlatformSourceHash);
        Assert.NotNull(after.PlatformSourceSyncedAt);
    }

    [Fact]
    public async Task SeedAsync_CreatesADefinitionAndV1VersionForEveryDefaultKey()
    {
        PlatformContentDefinitionSeeder seeder = new(_db, Catalog());
        await seeder.SeedAsync();

        List<PlatformContentDefinition> definitions = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .Where(d => d.Kind == PlatformContentKinds.Command)
            .ToListAsync();

        Assert.Equal(
            new[] { "sr", "skip", "queue", "volume", "song", "banger", "pause", "resume" }.OrderBy(
                k => k
            ),
            definitions.Select(d => d.Key).OrderBy(k => k)
        );
        Assert.All(definitions, d => Assert.NotNull(d.CurrentVersionId));
    }

    [Fact]
    public async Task SeedAsync_IsIdempotent_AndNeverOverwritesAnAlreadyStampedRow()
    {
        PlatformContentDefinitionSeeder seeder = new(_db, Catalog());
        await seeder.SeedAsync();

        Channel channel = await AddChannelAsync("already-stamped-tenant");
        PlatformContentDefinition srDefinition = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .SingleAsync(d => d.Kind == PlatformContentKinds.Command && d.Key == "sr");

        // A row the PUBLISH engine already updated to v2 — provenance must survive a second seeder run.
        ChannelBuiltinCommand alreadyOnV2 = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel.Id,
            BuiltinKey = "sr",
            IsEnabled = true,
            OverridesJson = "{\"cooldownSeconds\":5}",
            PlatformSourceDefinitionId = srDefinition.Id,
            PlatformSourceVersion = 2,
            PlatformSourceHash = "some-v2-hash",
            PlatformSourceSyncedAt = DateTime.UtcNow,
        };
        _db.ChannelBuiltinCommands.Add(alreadyOnV2);
        await _db.SaveChangesAsync();

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        int definitionCount = await _db.PlatformContentDefinitions.CountAsync(d =>
            d.Kind == PlatformContentKinds.Command
        );
        Assert.Equal(8, definitionCount); // no duplicates created on re-run

        ChannelBuiltinCommand after = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == alreadyOnV2.Id);
        Assert.Equal(2, after.PlatformSourceVersion); // untouched, not reset back to v1
        Assert.Equal("some-v2-hash", after.PlatformSourceHash);
    }

    [Fact]
    public async Task SeedAsync_GivesEveryRegisteredBuiltinADefinition_AndStampsItsExistingRows()
    {
        Channel channel = await AddChannelAsync("quote-tenant");
        ChannelBuiltinCommand quoteRow = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel.Id,
            BuiltinKey = "quote",
            IsEnabled = true,
            OverridesJson = null,
        };
        _db.ChannelBuiltinCommands.Add(quoteRow);
        await _db.SaveChangesAsync();

        PlatformContentDefinitionSeeder seeder = new(_db, Catalog("quote", "help", "sr"));
        await seeder.SeedAsync();

        List<string> keys = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .Where(d => d.Kind == PlatformContentKinds.Command)
            .Select(d => d.Key)
            .ToListAsync();
        PlatformContentDefinition quote = await _db
            .PlatformContentDefinitions.AsNoTracking()
            .SingleAsync(d => d.Kind == PlatformContentKinds.Command && d.Key == "quote");
        ChannelBuiltinCommand after = await _db
            .ChannelBuiltinCommands.AsNoTracking()
            .SingleAsync(b => b.Id == quoteRow.Id);

        Assert.Equal(10, keys.Count); // the 8 defaults, plus quote and help; sr is not doubled
        Assert.Contains("help", keys);
        Assert.NotNull(quote.CurrentVersionId);
        Assert.Equal(quote.Id, after.PlatformSourceDefinitionId);
        Assert.Equal(1, after.PlatformSourceVersion);
    }

    private static BuiltinCommandCatalog Catalog(params string[] keys) =>
        new(keys.Select(key => new KeyOnlyBuiltin(key)));

    /// <summary>A builtin that only carries its key: the seeder reads nothing else from the catalog.</summary>
    private sealed class KeyOnlyBuiltin(string key) : IBuiltinCommand
    {
        public string BuiltinKey => key;
        public int DefaultCooldownSeconds => 0;
        public int DefaultMinPermissionLevel => 0;
        public IReadOnlyList<CommandArgument> Arguments => [];

        public Task<Result<string>> ExecuteAsync(
            BuiltinCommandContext context,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success(string.Empty));
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();
}
