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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// The production database model with the real journal, projections, ledger and earning service, for tests
/// that follow points from what a viewer did to what the wallet holds. Every scope has its own context on
/// one private SQLite database. Foreign keys are off, so a test seeds only the rows it reads.
/// </summary>
internal sealed class MoneyHistoryFixture : IDisposable
{
    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000f1");
    public static readonly Guid KickChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
    private static readonly Guid Streamer = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");
    public static readonly DateTime Now = new(2026, 6, 21, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;
    private long _position;

    public MoneyHistoryFixture(Action<IServiceCollection>? configure = null)
    {
        _connection.Open();
        ServiceCollection services = new();
        services.AddScoped(_ => new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options
        ));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITenantSequenceAllocator, TenantSequenceAllocator>();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IEventBus>(Bus);
        services.AddSingleton<IRunOnceGuard>(new SharedFakeRunOnceGuard());
        services.AddSingleton(Substitute.For<ICurrentUserService>());
        services.AddSingleton<IEventPayloadProtector, PassthroughEventPayloadProtector>();
        services.AddSingleton<IEventUpcasterRegistry>(new EventUpcasterRegistry([]));
        services.AddSingleton<DomainEventTypeRegistry>();
        services.AddScoped<JournaledDomainEventReader>();
        services.AddScoped<IUserIdentityService>(sp => new UserIdentityService(
            sp.GetRequiredService<IApplicationDbContext>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            Clock,
            Bus
        ));
        services.AddScoped(sp =>
            AuthTestBuilder.UserService(
                sp.GetRequiredService<IApplicationDbContext>(),
                sp.GetRequiredService<ICurrentUserService>(),
                sp.GetRequiredService<IServiceScopeFactory>()
            )
        );
        services.AddScoped<ViewerResolver>();
        services.AddScoped<ILiveWindowResolver, LiveWindowResolver>();
        services.AddScoped<IProjection, WatchSessionProjection>();
        services.AddScoped<IEventJournal>(sp => new EventJournalService(
            sp.GetRequiredService<IApplicationDbContext>(),
            sp.GetRequiredService<ITenantSequenceAllocator>(),
            sp.GetRequiredService<IUnitOfWork>(),
            Clock,
            sp.GetRequiredService<IEventPayloadProtector>(),
            sp.GetRequiredService<ICurrentUserService>()
        ));
        services.AddScoped<IProjectionRunner, ProjectionRunner>();
        services.AddScoped<ICurrencyAccountService, CurrencyAccountService>();
        services.AddScoped<ICurrencyEarningService, CurrencyEarningService>();
        services.AddSingleton<ILogger<EarningHistoryPayer>>(HistoryLog);
        services.AddScoped<EarningHistoryPayer>();
        configure?.Invoke(services);
        _provider = services.BuildServiceProvider();

        Db = _provider.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();
        Db.Database.EnsureCreated();
        Db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(Now));

    public RecordingEventBus Bus { get; } = new();

    /// <summary>What the one-time history run logged.</summary>
    public ListLogger<EarningHistoryPayer> HistoryLog { get; } = new();

    public AppDbContext Db { get; }

    public IServiceProvider Services => _provider;

    /// <summary>The channel row itself; the one-time history run looks for channels, the live path does not.</summary>
    public void AddChannel(Guid? channel = null)
    {
        Guid id = channel ?? Channel;
        Db.Channels.Add(
            new()
            {
                Id = id,
                TwitchChannelId = id.ToString(),
                ExternalChannelId = id.ToString(),
                Name = id.ToString(),
                NameNormalized = id.ToString(),
            }
        );
        Db.SaveChanges();
    }

    /// <summary>The main Twitch channel and a Kick channel of the same streamer.</summary>
    public void AddLinkedKickChannel()
    {
        AddOwnedChannel(Channel, AuthEnums.Platform.Twitch, Streamer);
        AddOwnedChannel(KickChannel, AuthEnums.Platform.Kick, Streamer);
    }

    public void AddOwnedChannel(Guid id, string provider, Guid owner)
    {
        Db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = owner,
                Provider = provider,
                ExternalChannelId = id.ToString(),
                Name = id.ToString(),
                NameNormalized = id.ToString(),
            }
        );
        Db.SaveChanges();
    }

    /// <summary>One start of the one-time history run. True when no channel is left to pay.</summary>
    public async Task<bool> RunHistoryAsync() =>
        await new EarningHistoryBackfillService(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            _provider.GetRequiredService<IRunOnceGuard>(),
            Clock,
            NullLogger<EarningHistoryBackfillService>.Instance
        ).RunOnceAsync(CancellationToken.None);

    public void EnableCurrency(
        Guid? channel = null,
        long startingBalance = 0,
        long? maxBalance = null
    )
    {
        Db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = channel ?? Channel,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = startingBalance,
                MaxBalance = maxBalance,
            }
        );
        Db.SaveChanges();
    }

    public EarningRule AddRule(
        EarningSource source,
        long rate,
        int? windowSeconds = null,
        long? perWindowCap = null,
        long? perStreamCap = null,
        int? minRoleLevel = null,
        Guid? channel = null
    )
    {
        EarningRule rule = new()
        {
            BroadcasterId = channel ?? Channel,
            Source = source,
            IsEnabled = true,
            Rate = rate,
            UnitWindowSeconds = windowSeconds,
            PerWindowCap = perWindowCap,
            PerStreamCap = perStreamCap,
            MinRoleLevel = minRoleLevel,
        };
        Db.EarningRules.Add(rule);
        Db.SaveChanges();
        return rule;
    }

    public void AddStream(string id, DateTime start, DateTime? end, Guid? channel = null)
    {
        Db.Streams.Add(
            new()
            {
                Id = id,
                ChannelId = channel ?? Channel,
                StartedAt = new DateTimeOffset(start),
                EndedAt = end switch
                {
                    { } at => new DateTimeOffset(at),
                    _ => null,
                },
                CreatedAt = start,
            }
        );
        Db.SaveChanges();
    }

    /// <summary>A known viewer on Twitch; returns the user id the wallet hangs on.</summary>
    public Guid AddViewer(string platformUserId, string? displayName = null)
    {
        string name = displayName ?? $"viewer{platformUserId}";
        User user = new()
        {
            TwitchUserId = platformUserId,
            Username = name.ToLowerInvariant(),
            UsernameNormalized = name.ToLowerInvariant(),
            DisplayName = name,
        };
        Db.Users.Add(user);
        Db.SaveChanges();
        return user.Id;
    }

    /// <summary>Makes a Twitch account the one the bot itself speaks with.</summary>
    public async Task AddBotAccountAsync(string platformUserId)
    {
        Db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = platformUserId,
                BotUsername = $"bot{platformUserId}",
            }
        );
        await Db.SaveChangesAsync();
    }

    /// <summary>Writes a typed event to the journal, the way the live path or the import stored it.</summary>
    public EventJournal Journal(DomainEventBase @event, string source = "domain") =>
        AppendRow(
            @event.GetType().Name,
            source,
            JsonConvert.SerializeObject(@event),
            @event.EventId,
            @event.BroadcasterId,
            @event.OccurredAt.UtcDateTime
        );

    /// <summary>
    /// Writes one chat message to the journal. The projection stores the name in the message as the name of
    /// the user, so a test that depends on a name passes it here too; without one it is an old name.
    /// </summary>
    public EventJournal JournalChat(
        string platformUserId,
        DateTime at,
        Guid? channel = null,
        string? displayName = null
    ) =>
        AppendRow(
            "ChatMessageReceivedEvent",
            "domain",
            JsonConvert.SerializeObject(
                new
                {
                    Provider = "twitch",
                    UserId = platformUserId,
                    UserLogin = displayName?.ToLowerInvariant() ?? $"old{platformUserId}",
                    UserDisplayName = displayName ?? $"Old{platformUserId}",
                }
            ),
            Guid.CreateVersion7(),
            channel ?? Channel,
            at
        );

    /// <summary>Folds the whole journal of the channel into watch sessions, as the projection driver does.</summary>
    public async Task FoldWatchSessionsAsync()
    {
        using IServiceScope scope = _provider.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<IProjectionRunner>()
            .RunOnceAsync("watch-session", Channel);
    }

    public async Task RunWatchWorkerAsync() =>
        await new WatchTimeEarningWorker(
            _provider,
            NullLogger<WatchTimeEarningWorker>.Instance
        ).RunIterationAsync(CancellationToken.None);

    /// <summary>The points paid to the viewer by an earning rule, oldest first.</summary>
    public List<CurrencyLedgerEntry> EarningsOf(Guid viewer, CurrencyEntryType? type = null) =>
        [
            .. Db
                .CurrencyLedgerEntries.AsNoTracking()
                .Where(entry =>
                    entry.ViewerUserId == viewer
                    && entry.SourceType == CurrencyLedgerSourceType.EarningRule
                )
                .ToList()
                .Where(entry => type is null || entry.EntryType == type)
                .OrderBy(entry => entry.CreatedAt),
        ];

    public CurrencyAccount? WalletOf(Guid viewer) =>
        Db
            .CurrencyAccounts.AsNoTracking()
            .SingleOrDefault(account =>
                account.BroadcasterId == Channel && account.ViewerUserId == viewer
            );

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private EventJournal AppendRow(
        string eventType,
        string source,
        string payload,
        Guid eventId,
        Guid channel,
        DateTime at
    )
    {
        EventJournal row = new()
        {
            EventId = eventId,
            BroadcasterId = channel,
            StreamPosition = ++_position,
            EventType = eventType,
            EventVersion = 1,
            Source = source,
            Payload = payload,
            Metadata = "{}",
            OccurredAt = at,
            RecordedAt = at,
        };
        Db.EventJournals.Add(row);
        Db.SaveChanges();
        return row;
    }
}
