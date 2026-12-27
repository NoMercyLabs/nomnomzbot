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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// The real <see cref="BotSelfEchoGuard"/> over the real <see cref="AppDbContext"/> on SQLite, for the guard's
/// own tests and for the ingest suites, whose <c>AuthDbContext</c> does not model bot accounts.
/// </summary>
internal sealed class SelfEchoGuardDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;

    public SelfEchoGuardDatabase()
    {
        _connection.Open();
        ServiceCollection services = new();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        _provider = services.BuildServiceProvider();
        Guard = NewGuard();

        using AppDbContext db = NewContext();
        db.Database.EnsureCreated();
        // Partial graphs only: skip the User row a Channel normally requires.
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    public BotSelfEchoGuard Guard { get; }

    /// <summary>A guard that remembers nothing yet, as after a restart of the bot.</summary>
    public BotSelfEchoGuard NewGuard() => new(_provider.GetRequiredService<IServiceScopeFactory>());

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    /// <summary>A tenant channel; <paramref name="accountId"/> is the channel's own account on that platform.</summary>
    public void AddChannel(
        Guid tenantId,
        string provider,
        string accountId,
        Guid? ownerId = null
    ) =>
        Save(db =>
            db.Channels.Add(
                new()
                {
                    Id = tenantId,
                    OwnerUserId = ownerId ?? Guid.NewGuid(),
                    Provider = provider,
                    ExternalChannelId = accountId,
                    Name = accountId,
                    NameNormalized = accountId,
                }
            )
        );

    public void AddSharedBot(string provider, string accountId) =>
        Save(db =>
            db.BotAccounts.Add(NewBot(AuthEnums.BotIdentityType.Shared, provider, accountId))
        );

    public void AddCustomBot(Guid tenantId, string provider, string accountId) =>
        Save(db =>
        {
            BotAccount bot = NewBot(AuthEnums.BotIdentityType.Custom, provider, accountId);
            db.BotAccounts.Add(bot);
            db.ChannelBotAuthorizations.Add(
                new()
                {
                    BroadcasterId = tenantId,
                    BotAccountId = bot.Id,
                    AuthorizedAt = DateTime.UtcNow,
                    IsActive = true,
                }
            );
        });

    /// <summary>The channel's own Kick bot, which is only an integration connection, never a bot account row.</summary>
    public void AddKickBotConnection(Guid tenantId, string accountId) =>
        Save(db =>
            db.IntegrationConnections.Add(
                new()
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.IntegrationProvider.KickBot,
                    ProviderAccountId = accountId,
                    Status = AuthEnums.IntegrationStatus.Connected,
                }
            )
        );

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private void Save(Action<AppDbContext> change)
    {
        using AppDbContext db = NewContext();
        change(db);
        db.SaveChanges();
    }

    private static BotAccount NewBot(string identityType, string provider, string accountId) =>
        new()
        {
            IdentityType = identityType,
            Platform = provider,
            BotUserId = accountId,
            BotUsername = accountId,
            IsActive = true,
            ConnectionId = Guid.NewGuid(),
        };
}
