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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.CustomEvents;
using NomNomzBot.Infrastructure.CustomEvents.Presets;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;
using NomNomzBot.Infrastructure.Tests.Egress;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// The socket runner on a REAL ingest path, with a scripted transport and a clock the test moves by hand.
/// </summary>
internal sealed class SocketFeedRig : IAsyncDisposable
{
    public const string PulsoidHost = "dev.pulsoid.net";
    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000f01");

    /// <summary>Ends a test that hangs. Never a limit on speed: a busy machine took more than 10 s.</summary>
    public static readonly TimeSpan HangGuard = TimeSpan.FromMinutes(3);

    public required CustomDataSocketHostedService Service { get; init; }
    public required AuthDbContext Db { get; init; }
    public required RecordingEventBus Bus { get; init; }
    public required ScriptedSocketSource Sockets { get; init; }
    public required ManualClock Clock { get; init; }
    public required ListLogger<CustomDataSocketHostedService> Log { get; init; }

    public static async Task<SocketFeedRig> BuildAsync(
        ICustomDataSocketFrameSource? transport = null
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.HttpEgressAllowlists.Add(ApprovedHosts.Row(Channel, PulsoidHost));
        await db.SaveChangesAsync();

        RecordingEventBus bus = new();
        CustomDataIngestService ingest = new(db, bus, Substitute.For<ICacheService>());

        ServiceCollection services = new();
        // NoOpRunOnceGuard holds one lock for the whole process, so a rig of another class would get no runner.
        services.AddSingleton<IRunOnceGuard>(new SharedFakeRunOnceGuard());
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<ITokenProtector>(new PrefixProtector());
        services.AddSingleton<ICustomDataIngestService>(ingest);
        services.AddSingleton<IEventBus>(bus);
        ServiceProvider provider = services.BuildServiceProvider();

        ListLogger<CustomDataSocketHostedService> log = new();
        Func<string> runnerLog = () =>
            string.Join(" / ", log.Entries.Select(entry => entry.Message));
        ScriptedSocketSource sockets = new() { RunnerLog = runnerLog };
        ManualClock clock = new() { RunnerLog = runnerLog };
        CustomDataSocketHostedService service = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            transport ?? sockets,
            [new HypeRatePreset(), new PulsoidPreset()],
            clock,
            log
        );
        return new()
        {
            Service = service,
            Log = log,
            Db = db,
            Bus = bus,
            Sockets = sockets,
            Clock = clock,
        };
    }

    public static CustomDataSource Source(
        string name = "heartrate",
        string sourceKind = "socket",
        bool enabled = true,
        string endpointUrl = "wss://dev.pulsoid.net/api/v1/data/real_time?access_token=",
        string? secret = "tok",
        string fieldMap = "{\"bpm\":\"$.data.heart_rate\"}"
    ) =>
        new()
        {
            BroadcasterId = Channel,
            Name = name,
            DisplayName = name,
            SourceKind = sourceKind,
            EndpointUrl = endpointUrl,
            AuthSecretCipher = secret is null ? null : $"sealed:{secret}",
            FieldMapJson = fieldMap,
            IsEnabled = enabled,
        };

    public ValueTask DisposeAsync() => Service.DisposeAsync();

    /// <summary>Transparent AEAD stand-in (<c>sealed:&lt;plaintext&gt;</c>) — the crypto is proven elsewhere.</summary>
    private sealed class PrefixProtector : ITokenProtector
    {
        public Task<string> ProtectAsync(
            string plaintext,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult($"sealed:{plaintext}");

        public Task<string?> TryUnprotectAsync(
            string? sealedEnvelope,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                (sealedEnvelope is not null && sealedEnvelope.StartsWith("sealed:")) switch
                {
                    true => sealedEnvelope["sealed:".Length..],
                    false => null,
                }
            );
    }
}
