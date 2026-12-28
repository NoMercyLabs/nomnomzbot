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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Two people who share one external id on two platforms: <see cref="TwitchPerson"/> is already known, and a
/// Kick chatter arrives with the same number. Runs the real user service and identity resolver on the real model.
/// </summary>
internal sealed class SharedPlatformIdFixture : IDisposable
{
    public const string SharedId = "4242";
    public const string TwitchLogin = "twitch_person";
    public const string KickLogin = "kick_person";

    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000f1");

    /// <summary>
    /// Later than every row the real clock stamps, in whole seconds: Postgres drops what is below a microsecond.
    /// </summary>
    public static readonly DateTime Tomorrow = DateTime.UnixEpoch.AddSeconds(
        DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
    );

    private readonly OneTestDatabase _database = new(checksForeignKeys: false);
    private readonly ServiceProvider _provider;

    private SharedPlatformIdFixture()
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns((Guid?)null);
        Db = new(
            _database.OptionsFor<AppDbContext>(new AuditableEntityInterceptor(TimeProvider.System)),
            tenant
        );
        Db.Database.EnsureCreated();

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(Db);
        _provider = services.BuildServiceProvider();
        Users = AuthTestBuilder.UserService(
            Db,
            Substitute.For<ICurrentUserService>(),
            _provider.GetRequiredService<IServiceScopeFactory>()
        );
        Wallets = new(
            Db,
            new TenantSequenceAllocator(Db),
            new UnitOfWork(Db),
            Bus,
            TimeProvider.System
        );

        Composer = Substitute.For<IBuiltinResponseComposer>();
        Composer
            .ComposeAsync(Arg.Any<BuiltinResponseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Fill(call.Arg<BuiltinResponseRequest>()));
    }

    public AppDbContext Db { get; }

    public IUserService Users { get; }

    public CurrencyAccountService Wallets { get; }

    public IBuiltinResponseComposer Composer { get; }

    public RecordingEventBus Bus { get; } = new();

    /// <summary>Who may run a projection; its own one, because tests run side by side.</summary>
    public IRunOnceGuard RunOnceGuard { get; set; } = new SharedFakeRunOnceGuard();

    public Guid TwitchPerson { get; private set; }

    public static async Task<SharedPlatformIdFixture> CreateAsync()
    {
        SharedPlatformIdFixture fixture = new();
        Result<UserDto> twitchPerson = await fixture.Users.GetOrCreateAsync(
            SharedId,
            TwitchLogin,
            "Twitch Person"
        );
        fixture.TwitchPerson = Guid.Parse(twitchPerson.Value.Id);
        return fixture;
    }

    /// <summary>The real erasure service on this database.</summary>
    public ErasureService Erasure(TimeProvider clock, params IPersonLiveWork[] liveWork)
    {
        AuthTestBuilder.RealTokenProtector(Db, out ISubjectKeyService keys);
        return new(
            Db,
            new UnitOfWork(Db),
            Substitute.For<IIntegrationTokenVault>(),
            keys,
            new ConsentService(Db, Bus, clock, NullLogger<ConsentService>.Instance),
            Substitute.For<ISessionRevocationService>(),
            Bus,
            liveWork,
            RunOnceGuard,
            clock,
            NullLogger<ErasureService>.Instance
        );
    }

    /// <summary>A chat command the Kick chatter with the shared id typed.</summary>
    public static BuiltinCommandContext KickCommand(string args = "") =>
        new()
        {
            BroadcasterId = Channel,
            TriggeringUserId = SharedId,
            TriggeringPlatform = AuthEnums.Platform.Kick,
            TriggeringUserLogin = KickLogin,
            TriggeringUserDisplayName = "Kick Person",
            Args = args,
        };

    /// <summary>A pipeline run the Kick chatter with the shared id started from chat.</summary>
    public static PipelineExecutionContext KickRun(params (string Key, string Value)[] variables)
    {
        PipelineExecutionContext run = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = SharedId,
            TriggeredByPlatform = AuthEnums.Platform.Kick,
            TriggeredByDisplayName = "Kick Person",
            MessageId = "message-1",
            RawMessage = "!run",
        };
        run.Variables["user.id"] = SharedId;
        run.Variables["user.name"] = KickLogin;
        foreach ((string key, string value) in variables)
            run.Variables[key] = value;
        return run;
    }

    /// <summary>A role resolver where only <paramref name="person"/> holds authority on the channel.</summary>
    public static IRoleResolver OnlyAuthorityIs(Guid person)
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .HasCapabilityAsync(
                Arg.Any<Guid>(),
                Channel,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Result.Success(call.ArgAt<Guid>(0) == person));
        roles
            .ResolveEffectiveLevelAsync(Arg.Any<Guid>(), Channel, Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(call.ArgAt<Guid>(0) == person ? 40 : 0));
        return roles;
    }

    /// <summary>The user behind the Kick identity with the shared id; the lookup itself must have made it.</summary>
    public async Task<Guid> KickPersonAsync()
    {
        UserIdentity? identity = await Db
            .UserIdentities.AsNoTracking()
            .SingleOrDefaultAsync(row =>
                row.Provider == AuthEnums.Platform.Kick && row.ProviderUserId == SharedId
            );
        identity.Should().NotBeNull("the Kick chatter must be looked up as a Kick person");
        return identity.UserId;
    }

    /// <summary>Makes the Kick chatter known before the action under test runs.</summary>
    public async Task<Guid> SeedKickPersonAsync()
    {
        Result<UserDto> kickPerson = await Users.GetOrCreateAsync(
            SharedId,
            KickLogin,
            "Kick Person",
            AuthEnums.Platform.Kick
        );
        return Guid.Parse(kickPerson.Value.Id);
    }

    /// <summary>One more person from Kick, under their own number.</summary>
    public async Task<Guid> SeedKickViewerAsync(string kickId, string login, string displayName)
    {
        Result<UserDto> viewer = await Users.GetOrCreateAsync(
            kickId,
            login,
            displayName,
            AuthEnums.Platform.Kick
        );
        return Guid.Parse(viewer.Value.Id);
    }

    /// <summary>This person also connected a Twitch account: the only Twitch account that is theirs.</summary>
    public async Task LinkTwitchAccountAsync(Guid person, string twitchId, string twitchLogin)
    {
        User user = await Db.Users.SingleAsync(row => row.Id == person);
        user.TwitchUserId = twitchId;
        Db.UserIdentities.Add(
            new()
            {
                UserId = person,
                Provider = AuthEnums.Platform.Twitch,
                ProviderUserId = twitchId,
                ProviderUsername = twitchLogin,
            }
        );
        await Db.SaveChangesAsync();
    }

    public async Task AssertTwitchPersonUnchangedAsync()
    {
        User person = await Db.Users.AsNoTracking().SingleAsync(row => row.Id == TwitchPerson);
        person.TwitchUserId.Should().Be(SharedId);
        person.Username.Should().Be(TwitchLogin);
        person.DisplayName.Should().Be("Twitch Person");
        person.IsAnonymized.Should().BeFalse();
    }

    public void Dispose()
    {
        _provider.Dispose();
        Db.Dispose();
        _database.Dispose();
    }

    private static string Fill(BuiltinResponseRequest request)
    {
        string text = request.NeutralFallback;
        foreach (
            (string key, string value) in request.Variables ?? new Dictionary<string, string>()
        )
            text = text.Replace($"{{{key}}}", value);
        return text;
    }
}
