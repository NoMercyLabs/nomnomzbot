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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Community;
using NomNomzBot.Infrastructure.Tests.Gdpr;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// Lurking belongs to one channel: what a viewer types in one chat never shows on their profile in another.
/// Runs the real commands and the real profile page on the production schema of every store.
/// </summary>
public sealed class LurkPerChannelTests
{
    private const string ViewerTwitchId = "42";
    private const string ViewerLogin = "quiet_viewer";

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Lurking_in_one_channel_leaves_the_other_channel_not_lurking(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        await using ServiceProvider services = Services(store.Db);
        Guid channelA = await SeedChannelAsync(store.Db, "channel_a");
        Guid channelB = await SeedChannelAsync(store.Db, "channel_b");

        await TypeAsync<LurkBuiltin>(services, channelA);

        (await IsLurkingAsync(store.Db, channelA)).Should().BeTrue();
        (await IsLurkingAsync(store.Db, channelB)).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Unlurking_in_one_channel_leaves_the_other_channel_lurking(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        await using ServiceProvider services = Services(store.Db);
        Guid channelA = await SeedChannelAsync(store.Db, "channel_a");
        Guid channelB = await SeedChannelAsync(store.Db, "channel_b");
        await TypeAsync<LurkBuiltin>(services, channelA);
        await TypeAsync<LurkBuiltin>(services, channelB);

        await TypeAsync<UnlurkBuiltin>(services, channelB);

        (await IsLurkingAsync(store.Db, channelA)).Should().BeTrue();
        (await IsLurkingAsync(store.Db, channelB)).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Erasing_the_viewer_clears_the_lurk_state_in_every_channel(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        await using ServiceProvider services = Services(store.Db);
        Guid channelA = await SeedChannelAsync(store.Db, "channel_a");
        Guid channelB = await SeedChannelAsync(store.Db, "channel_b");
        await TypeAsync<LurkBuiltin>(services, channelA);
        await TypeAsync<LurkBuiltin>(services, channelB);
        Guid viewerId = await ViewerIdAsync(store.Db);

        Result<ErasureRequestDto> erased = await Erasure(store.Db)
            .RequestErasureAsync(
                new(viewerId, BroadcasterId: null, "self_service", "deployment"),
                CancellationToken.None
            );

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        (await IsLurkingAsync(store.Db, channelA, viewerId)).Should().BeFalse();
        (await IsLurkingAsync(store.Db, channelB, viewerId)).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Deleting_the_channel_takes_only_its_own_lurk_state_with_it(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        await using ServiceProvider services = Services(store.Db);
        Guid channelA = await SeedChannelAsync(store.Db, "channel_a");
        Guid channelB = await SeedChannelAsync(store.Db, "channel_b");

        await TypeAsync<LurkBuiltin>(services, channelA);

        (await ViewerRowsDeletedWithAsync(store.Db, channelA)).Should().Be(1);
        (await ViewerRowsDeletedWithAsync(store.Db, channelB)).Should().Be(0);
    }

    private static ServiceProvider Services(AppDbContext db)
    {
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<IUserIdentityService>(provider => new UserIdentityService(
            db,
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            new RecordingEventBus()
        ));
        services.AddSingleton(provider =>
            AuthTestBuilder.UserService(
                db,
                new NullCurrentUserService(),
                provider.GetRequiredService<IServiceScopeFactory>()
            )
        );
        services.AddSingleton<ViewerResolver>();
        services.AddSingleton(TestBuiltinComposer.Create());
        services.AddSingleton<LurkBuiltin>();
        services.AddSingleton<UnlurkBuiltin>();
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> SeedChannelAsync(AppDbContext db, string login)
    {
        User owner = new()
        {
            TwitchUserId = $"tw-{login}",
            Username = login,
            UsernameNormalized = login,
            DisplayName = login,
        };
        Channel channel = new()
        {
            OwnerUserId = owner.Id,
            Provider = AuthEnums.Platform.Twitch,
            ExternalChannelId = $"tw-{login}",
            TwitchChannelId = $"tw-{login}",
            Name = login,
            NameNormalized = login,
            Enabled = true,
            IsOnboarded = true,
        };
        db.Users.Add(owner);
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        return channel.Id;
    }

    private static async Task TypeAsync<TBuiltin>(IServiceProvider services, Guid channelId)
        where TBuiltin : IBuiltinCommand
    {
        Result<string> reply = await services
            .GetRequiredService<TBuiltin>()
            .ExecuteAsync(
                new()
                {
                    BroadcasterId = channelId,
                    TriggeringUserId = ViewerTwitchId,
                    TriggeringUserDisplayName = ViewerLogin,
                    TriggeringUserLogin = ViewerLogin,
                    Personality = PersonalityTone.Informative,
                    TriggeringPlatform = AuthEnums.Platform.Twitch,
                }
            );
        reply.Value.Should().Contain("lurking");
    }

    private static Task<Guid> ViewerIdAsync(AppDbContext db) =>
        db
            .Users.Where(user => user.TwitchUserId == ViewerTwitchId)
            .Select(user => user.Id)
            .SingleAsync();

    private static async Task<bool> IsLurkingAsync(
        AppDbContext db,
        Guid channelId,
        Guid? viewerId = null
    )
    {
        Result<ViewerProfileSummaryDto> profile = await ViewerProfileServiceTestKit
            .Create(db)
            .Sut.GetProfileAsync(channelId, viewerId ?? await ViewerIdAsync(db));
        profile.IsSuccess.Should().BeTrue(profile.ErrorMessage);
        return profile.Value.Identity.IsLurking;
    }

    private static async Task<int> ViewerRowsDeletedWithAsync(AppDbContext db, Guid channelId)
    {
        Result<ChannelDeletePreviewDto> preview = await new ChannelDeletePreviewService(
            db,
            TimeProvider.System
        ).PreviewAsync(channelId.ToString());
        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        return preview
            .Value.BlastRadius.Categories.Where(category =>
                category.CategoryKey == BlastRadiusCategoryKeys.ChannelViewers
            )
            .Sum(category => category.Count);
    }

    private static ErasureService Erasure(AppDbContext db)
    {
        RecordingEventBus bus = new();
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            db,
            out ISubjectKeyService subjectKeys
        );
        IntegrationTokenVault vault = new(
            db,
            protector,
            subjectKeys,
            new NoopScopeGrantService(),
            bus,
            TimeProvider.System,
            NullLogger<IntegrationTokenVault>.Instance
        );
        ConsentService consents = new(
            db,
            bus,
            TimeProvider.System,
            NullLogger<ConsentService>.Instance
        );
        return new(
            db,
            new UnitOfWork(db),
            vault,
            subjectKeys,
            consents,
            bus,
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }
}
