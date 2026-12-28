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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// <c>Users.IsLurking</c> and <c>ChannelMissingScopes.ChatNotifiedAt</c> are out of the model but stay in the
/// database for one release, because the previous version names them while both versions run. Runs the real
/// SQLite migration chain.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class RetiredColumnsUpgradeTests : IDisposable
{
    private const string PreviousMigrationId = "20261228140000_AddFederationKeyAcceptance";

    private static readonly Guid OldScopeId = Guid.Parse("0192b300-0000-7000-8000-0000000000e1");

    private readonly PersonPlatformMigrationStore _store = new();

    public void Dispose() => _store.Dispose();

    private Task UpgradeWithOldValuesAsync() =>
        _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await old.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Users" SET "IsLurking" = 1 WHERE "Id" = {PersonPlatformMigrationStore.TwitchOnly}"""
                );
                await old.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "ChannelMissingScopes"
                        ("Id", "BroadcasterId", "Scope", "DetectedAt", "ChatNotifiedAt", "CreatedAt", "UpdatedAt")
                    VALUES ({OldScopeId}, {PersonPlatformMigrationStore.Broadcaster}, 'bits:read',
                            {PersonPlatformMigrationStore.Stamp}, {PersonPlatformMigrationStore.Stamp},
                            {PersonPlatformMigrationStore.Stamp}, {PersonPlatformMigrationStore.Stamp})
                    """
                );
            }
        );

    private Task<Dictionary<string, string?>> OldLurkColumnAsync() =>
        _store.ReadAsync("""SELECT "Username", "IsLurking" FROM "Users" """);

    private Task<Dictionary<string, string?>> OldNoticeColumnAsync() =>
        _store.ReadAsync("""SELECT "Scope", "ChatNotifiedAt" FROM "ChannelMissingScopes" """);

    [Fact]
    public async Task An_upgrade_empties_the_old_lurk_mark_of_every_person_and_keeps_both_columns()
    {
        await UpgradeWithOldValuesAsync();

        Dictionary<string, string?> lurk = await OldLurkColumnAsync();
        lurk.Should().HaveCount(4).And.OnlyContain(row => row.Value == "0");
        (await OldNoticeColumnAsync())["bits:read"].Should().StartWith("2026-12-01");
    }

    [Fact]
    public async Task This_version_adds_a_person_and_a_missing_scope_without_naming_the_old_columns()
    {
        await UpgradeWithOldValuesAsync();

        await using (AppDbContext db = _store.NewContext())
        {
            db.Users.Add(
                new()
                {
                    Username = "newcomer",
                    UsernameNormalized = "newcomer",
                    DisplayName = "Newcomer",
                }
            );
            db.Channels.Add(
                new()
                {
                    Id = PersonPlatformMigrationStore.Broadcaster,
                    OwnerUserId = PersonPlatformMigrationStore.TwitchOnly,
                    Name = "streamer",
                    NameNormalized = "streamer",
                    OverlayToken = "overlay-token",
                    ExternalChannelId = "444",
                }
            );
            db.ChannelMissingScopes.Add(
                new()
                {
                    BroadcasterId = PersonPlatformMigrationStore.Broadcaster,
                    Scope = "channel:read:polls",
                    DetectedAt = PersonPlatformMigrationStore.Stamp,
                }
            );
            await db.SaveChangesAsync();

            db.Users.ToQueryString().Should().NotContain("IsLurking");
            db.ChannelMissingScopes.ToQueryString().Should().NotContain("ChatNotifiedAt");
        }

        (await OldLurkColumnAsync())["newcomer"].Should().Be("0");
        (await OldNoticeColumnAsync())["channel:read:polls"].Should().BeNull();
    }
}
