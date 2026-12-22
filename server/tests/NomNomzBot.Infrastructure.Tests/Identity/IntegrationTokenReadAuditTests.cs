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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves every read of a stored token is recorded (WP-COR-30): who asked, which connection and token, and when,
/// with no token text in the row, and that a hot path collapses to one row per actor per minute.
/// </summary>
public sealed class IntegrationTokenReadAuditTests : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000d5");
    private static readonly Guid Person = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");

    private readonly SqliteConnection _audit = new("DataSource=:memory:");
    private readonly ServiceProvider _services;
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 22, 10, 0, 5, TimeSpan.Zero));
    private JournalActor _actor = JournalActor.System;

    public IntegrationTokenReadAuditTests()
    {
        _audit.Open();
        ServiceCollection services = new();
        services.AddScoped(_ =>
        {
            ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
            return new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_audit).Options,
                tenant
            );
        });
        _services = services.BuildServiceProvider();
        using IServiceScope scope = _services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _services.Dispose();
        _audit.Dispose();
    }

    private IntegrationTokenReadAudit NewAudit()
    {
        IJournalActorAccessor accessor = Substitute.For<IJournalActorAccessor>();
        accessor.Current.Returns(_ => _actor);
        return new(
            _services.GetRequiredService<IServiceScopeFactory>(),
            accessor,
            _clock,
            NullLogger<IntegrationTokenReadAudit>.Instance
        );
    }

    private async Task<(IntegrationTokenVault Vault, Guid ConnectionId)> VaultWithTokenAsync(
        IntegrationTokenReadAudit audit
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            db,
            out ISubjectKeyService keys
        );
        IntegrationTokenVault vault = new(
            db,
            protector,
            keys,
            Substitute.For<IScopeGrantService>(),
            new RecordingEventBus(),
            _clock,
            NullLogger<IntegrationTokenVault>.Instance,
            audit
        );
        Guid connectionId = (
            await vault.UpsertConnectionAsync(
                new(
                    Tenant,
                    AuthEnums.IntegrationProvider.Twitch,
                    "twitch-account-9",
                    "streamer",
                    ["channel:read:subscriptions"],
                    ClientId: "client-abc",
                    IsByok: false,
                    ConnectedByUserId: null,
                    SettingsJson: null
                )
            )
        )
            .Value
            .Id;
        await vault.StoreTokensAsync(
            connectionId,
            new(
                "access-SECRET-VALUE",
                "refresh-SECRET-VALUE",
                null,
                _clock.GetUtcNow().UtcDateTime.AddHours(1)
            )
        );
        return (vault, connectionId);
    }

    private async Task<List<IntegrationTokenReadLog>> RowsAsync()
    {
        using IServiceScope scope = _services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.IntegrationTokenReadLogs.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    [Fact]
    public async Task ReadingAnAccessToken_WritesWhoWhatAndWhen_AndNoTokenText()
    {
        _actor = JournalActor.Person(Person);
        (IntegrationTokenVault vault, Guid connectionId) = await VaultWithTokenAsync(NewAudit());

        Result<DecryptedTokenDto> read = await vault.GetAccessTokenAsync(connectionId);

        read.IsSuccess.Should().BeTrue();
        IntegrationTokenReadLog row = (await RowsAsync()).Should().ContainSingle().Subject;
        row.ConnectionId.Should().Be(connectionId);
        row.BroadcasterId.Should().Be(Tenant);
        row.Provider.Should().Be(AuthEnums.IntegrationProvider.Twitch);
        row.TokenType.Should().Be(AuthEnums.TokenType.Access);
        row.ActorKind.Should().Be(JournalActorKind.Person);
        row.ActorUserId.Should().Be(Person);
        row.OccurredAt.Should().Be(_clock.GetUtcNow().UtcDateTime);
        string.Join('|', row.Provider, row.TokenType, row.ActorKind, row.ActorTokenId)
            .Should()
            .NotContain("SECRET");
    }

    [Fact]
    public async Task ABackgroundRead_IsRecordedAsTheSystem_AndAnApiKeyByItsTokenId()
    {
        IntegrationTokenReadAudit audit = NewAudit();
        (IntegrationTokenVault vault, Guid connectionId) = await VaultWithTokenAsync(audit);

        _actor = JournalActor.System;
        await vault.GetRefreshTokenAsync(connectionId);
        _actor = JournalActor.ApiKey("key-17");
        await vault.GetRefreshTokenAsync(connectionId);

        List<IntegrationTokenReadLog> rows = await RowsAsync();
        rows.Should().HaveCount(2);
        rows[0].TokenType.Should().Be(AuthEnums.TokenType.Refresh);
        rows[0].ActorKind.Should().Be(JournalActorKind.System);
        rows[0].ActorUserId.Should().BeNull();
        rows[1].ActorKind.Should().Be(JournalActorKind.ApiKey);
        rows[1].ActorTokenId.Should().Be("key-17");
    }

    [Fact]
    public async Task RepeatReadsByOneActorInOneMinute_CollapseToOneRow_AndANewMinuteWritesAgain()
    {
        _actor = JournalActor.Person(Person);
        (IntegrationTokenVault vault, Guid connectionId) = await VaultWithTokenAsync(NewAudit());

        await vault.GetAccessTokenAsync(connectionId);
        _clock.Advance(TimeSpan.FromSeconds(20));
        await vault.GetAccessTokenAsync(connectionId);
        (await RowsAsync()).Should().HaveCount(1);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await vault.GetAccessTokenAsync(connectionId);
        (await RowsAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task AReadThatFindsNoToken_WritesNoRow()
    {
        (IntegrationTokenVault vault, _) = await VaultWithTokenAsync(NewAudit());

        Result<DecryptedTokenDto> read = await vault.GetAccessTokenAsync(Guid.NewGuid());

        read.IsFailure.Should().BeTrue();
        (await RowsAsync()).Should().BeEmpty();
    }
}
