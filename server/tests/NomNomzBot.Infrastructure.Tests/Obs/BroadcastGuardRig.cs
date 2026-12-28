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

using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// The production container over a private SQLite database, for one channel and one helper. Services come from
/// it by their interface, so a test meets the same guard that a controller meets. Twitch and the bus are doubles.
/// </summary>
internal sealed class BroadcastGuardRig : IDisposable
{
    public const string EndStream = """{"type":"obs_streaming","action":"stop"}""";
    public const string Hello = """{"type":"send_message","message":"hello"}""";

    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d160");
    public static readonly Guid Helper = Guid.Parse("0192a000-0000-7000-8000-00000000d161");

    /// <summary>The Kick channel of the same streamer; <see cref="Channel"/> holds its settings.</summary>
    public static readonly Guid Kick = Guid.Parse("0192a000-0000-7000-8000-00000000d162");

    /// <summary>The Twitch channel of somebody else.</summary>
    public static readonly Guid Stranger = Guid.Parse("0192a000-0000-7000-8000-00000000d163");

    private static readonly Guid Streamer = Guid.Parse("0192a000-0000-7000-8000-00000000d164");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;

    public BroadcastGuardRig()
    {
        _connection.Open();
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=broadcast_guard_test;Username=test;Password=test",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);

        services.AddScoped(sp => new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options,
            sp.GetRequiredService<ICurrentTenantService>()
        ));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<IEventBus>(new RecordingEventBus());
        services.AddSingleton(Authorization());
        services.AddSingleton(Quota());
        services.AddSingleton(TokenProtector());
        services.AddSingleton(SubjectKeys());
        services.AddSingleton(Substitute.For<IChannelRegistry>());
        services.AddSingleton(NoTwitchRewards());
        services.AddSingleton(Substitute.For<ITwitchUsersApi>());
        services.AddSingleton(Substitute.For<ITwitchScopeGateService>());
        services.AddSingleton(Substitute.For<ICurrentUserService>());
        services.AddSingleton(Substitute.For<IHeldTextService>());
        services.AddSingleton(Substitute.For<ICommandInvoker>());
        IGiveawayFulfillment fulfillment = Substitute.For<IGiveawayFulfillment>();
        fulfillment
            .ReserveAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        services.AddSingleton(fulfillment);
        services.AddSingleton(Substitute.For<IAgeConsentService>());
        services.AddSingleton(Substitute.For<IScheduledPipelineDispatcher>());
        _provider = services.BuildServiceProvider();

        using IServiceScope scope = _provider.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        db.Channels.AddRange(
            NewChannel(Channel, Streamer, AuthEnums.Platform.Twitch, "streamer"),
            NewChannel(Kick, Streamer, AuthEnums.Platform.Kick, "streamer_on_kick"),
            NewChannel(Stranger, Guid.CreateVersion7(), AuthEnums.Platform.Twitch, "stranger")
        );
        db.SaveChanges();
    }

    private static Channel NewChannel(Guid id, Guid owner, string provider, string name) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Provider = provider,
            TwitchChannelId = provider switch
            {
                AuthEnums.Platform.Twitch => $"tw-{name}",
                _ => null,
            },
            ExternalChannelId = $"id-{name}",
            Name = name,
            NameNormalized = name,
            OverlayToken = id.ToString("N"),
        };

    /// <summary>Whether the helper holds <c>obs:control:broadcast</c>.</summary>
    public bool MayBroadcast { get; set; }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    /// <summary>One request of its own: a fresh scope, so nothing tracked leaks into the next one.</summary>
    public async Task<TResult> RunAsync<TResult>(Func<IServiceProvider, Task<TResult>> request)
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();
        return await request(scope.ServiceProvider);
    }

    /// <summary>The same request, sent by the helper.</summary>
    public async Task<TResult> RunAsHelperAsync<TResult>(
        Func<IServiceProvider, Task<TResult>> request
    )
    {
        using IDisposable acting = _provider
            .GetRequiredService<IOutboundSanctionAccessor>()
            .Begin(OutboundSanction.UserAction("pipelines:write", Helper));
        return await RunAsync(request);
    }

    /// <summary>The request of a page with the Kick channel open: it sees only the rows of that channel.</summary>
    public static Func<IServiceProvider, Task<TResult>> WithKickOpen<TResult>(
        Func<IServiceProvider, Task<TResult>> request
    ) =>
        services =>
        {
            services.GetRequiredService<ICurrentTenantService>().SetTenant(Kick);
            return request(services);
        };

    /// <summary>A pipeline the streamer saved earlier, with its steps as rows.</summary>
    public Guid AddPipeline(string name, params string[] steps) =>
        AddPipelineOn(Channel, name, steps);

    /// <summary>The same, on a channel of choice.</summary>
    public Guid AddPipelineOn(Guid channel, string name, params string[] steps)
    {
        Guid id = Guid.CreateVersion7();
        Seed(db =>
        {
            db.Pipelines.Add(
                new()
                {
                    Id = id,
                    BroadcasterId = channel,
                    Name = name,
                    IsEnabled = true,
                }
            );
            db.PipelineSteps.AddRange(
                steps.Select((step, index) => StepRow(channel, id, step, index))
            );
        });
        return id;
    }

    /// <summary>Removes a saved pipeline the way the dashboard does: the row stays, marked as deleted.</summary>
    public void DeletePipeline(Guid pipelineId) =>
        Seed(db => db.Pipelines.Single(row => row.Id == pipelineId).DeletedAt = DateTime.UtcNow);

    /// <summary>A command the streamer saved earlier, bound to <paramref name="pipelineId"/>.</summary>
    public Guid AddCommand(string name, Guid pipelineId) => AddCommandOn(Channel, name, pipelineId);

    /// <summary>The same, on a channel of choice.</summary>
    public Guid AddCommandOn(Guid channel, string name, Guid pipelineId)
    {
        Guid id = Guid.CreateVersion7();
        Seed(db =>
            db.Commands.Add(
                new()
                {
                    Id = id,
                    BroadcasterId = channel,
                    Name = name,
                    NameNormalized = name,
                    Tier = "pipeline",
                    PipelineId = pipelineId,
                    IsEnabled = true,
                }
            )
        );
        return id;
    }

    public static BindingTarget Pipeline(Guid id) => new(BindingTargetKind.Pipeline, id.ToString());

    /// <summary>Every column of every row of the table behind <paramref name="entity"/>.</summary>
    public List<string> Rows(Type entity) =>
        Read(
            $"SELECT * FROM \"{TableOf(entity)}\"",
            row =>
                string.Join(
                    " | ",
                    Enumerable
                        .Range(0, row.FieldCount)
                        .Select(column => $"{row.GetName(column)}={row.GetValue(column)}")
                )
        );

    /// <summary>One column of the only row of the table.</summary>
    public string Column(Type entity, string column) =>
        Only($"SELECT \"{column}\" FROM \"{TableOf(entity)}\"");

    /// <summary>One column of the row of <see cref="Channel"/>, next to the other channels of the rig.</summary>
    public string ChannelColumn(string column) =>
        Only(
            $"SELECT \"{column}\" FROM \"{TableOf(typeof(Channel))}\" WHERE \"Id\" = '{Channel}' COLLATE NOCASE"
        );

    private string Only(string query) =>
        Read(query, row => Convert.ToString(row.GetValue(0))!).Single();

    private void Seed(Action<AppDbContext> add)
    {
        using IServiceScope scope = _provider.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        add(db);
        db.SaveChanges();
    }

    private static PipelineStep StepRow(Guid channel, Guid pipelineId, string step, int order) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            PipelineId = pipelineId,
            BroadcasterId = channel,
            Order = order,
            ActionType = JsonSerializer
                .Deserialize<JsonElement>(step)
                .GetProperty("type")
                .GetString()!,
            ConfigJson = step,
        };

    private List<string> Read(string sql, Func<SqliteDataReader, string> read)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> rows = [];
        while (reader.Read())
            rows.Add(read(reader));
        return rows;
    }

    private string TableOf(Type entity)
    {
        using IServiceScope scope = _provider.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return db.Model.FindEntityType(entity)!.GetTableName()!;
    }

    private IActionAuthorizationService Authorization()
    {
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                Helper,
                Arg.Is<Guid>(channel => channel == Channel || channel == Kick),
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Result.Success(MayBroadcast));
        return authorization;
    }

    private static IResourceQuotaService Quota()
    {
        IResourceQuotaService quota = Substitute.For<IResourceQuotaService>();
        quota
            .CheckAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new QuotaCheckDto(true, "rows", 1, 100, 99)));
        quota
            .GetCurrentCountAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(0L));
        return quota;
    }

    private static ITwitchChannelPointsApi NoTwitchRewards()
    {
        ITwitchChannelPointsApi rewards = Substitute.For<ITwitchChannelPointsApi>();
        rewards
            .GetCustomRewardsAsync(
                Arg.Any<Guid>(),
                onlyManageableRewards: Arg.Any<bool>(),
                ct: Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchCustomReward>>([]));
        return rewards;
    }

    private static ITokenProtector TokenProtector()
    {
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .ProtectAsync(
                Arg.Any<string>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("sealed");
        return protector;
    }

    private static ISubjectKeyService SubjectKeys()
    {
        ISubjectKeyService keys = Substitute.For<ISubjectKeyService>();
        keys.GetOrCreateSubjectKeyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Guid.CreateVersion7()));
        return keys;
    }
}
