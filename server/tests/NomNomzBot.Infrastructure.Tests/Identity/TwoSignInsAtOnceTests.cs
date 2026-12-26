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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>Two sign-ins of one new account, each on its own connection, where the second one wins the race.</summary>
public sealed class TwoSignInsAtOnceTests : IClassFixture<MigratedStore>, IDisposable
{
    private const string Account = "new-account";

    private readonly string _database;

    public TwoSignInsAtOnceTests(MigratedStore migrated) => _database = migrated.NewCopy();

    public void Dispose() => MigratedStore.Drop(_database);

    private async Task<Result<Guid>> SignInAsync(
        string platform,
        params IInterceptor[] interceptors
    )
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        await using ServiceProvider services = new ServiceCollection()
            .AddScoped<IApplicationDbContext>(_ => MigratedStore.NewDb(_database, interceptors))
            .BuildServiceProvider();
        return await new UserIdentityService(
            db,
            services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            new RecordingEventBus()
        ).ResolveUserAsync(platform, Account, getOrCreate: true);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick)]
    [InlineData(AuthEnums.Platform.Twitch)]
    public async Task Give_one_user(string platform)
    {
        Guid winner = Guid.Empty;
        BeforeFirstSave race = new(async () => winner = (await SignInAsync(platform)).Value);

        Result<Guid> late = await SignInAsync(platform, race);

        await using AppDbContext db = MigratedStore.NewDb(_database);
        late.Value.Should().Be(winner);
        (await db.Users.SingleAsync()).Id.Should().Be(winner);
        (await db.UserIdentities.SingleAsync()).UserId.Should().Be(winner);
    }

    [Fact]
    public async Task Give_a_blocked_person_who_comes_back_one_user_with_one_block()
    {
        await SeedErasedAndBlockedAsync();
        Guid winner = Guid.Empty;
        BeforeFirstSave race = new(async () =>
            winner = (await SignInAsync(AuthEnums.Platform.Kick)).Value
        );

        Result<Guid> late = await SignInAsync(AuthEnums.Platform.Kick, race);

        await using AppDbContext db = MigratedStore.NewDb(_database);
        late.Value.Should().Be(winner);
        (await db.Users.CountAsync()).Should().Be(2, "the erased user and the new one");
        (await db.NetworkBlocks.SingleAsync()).TargetUserId.Should().Be(winner);
    }

    private async Task SeedErasedAndBlockedAsync()
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        User erased = new()
        {
            Platform = AuthEnums.Platform.Kick,
            Username = "deleted",
            UsernameNormalized = "deleted",
            DisplayName = PersonTableEraser.ErasedDisplayName,
            IsAnonymized = true,
        };
        db.AddRange(
            erased,
            new UserIdentity
            {
                UserId = erased.Id,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = Account,
                ProviderUsername = PersonTableEraser.ErasedId,
                LinkedAt = DateTime.UtcNow,
                DeletedAt = DateTime.UtcNow,
            },
            new NetworkBlock
            {
                TargetUserId = erased.Id,
                TargetTwitchUserId = Account,
                TargetDisplayName = PersonTableEraser.ErasedDisplayName,
                Reason = "",
                Justification = "",
                AppliedByPrincipalId = Guid.CreateVersion7(),
                AppliedAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();
    }

    /// <summary>Lets the other sign-in finish right before this one writes its first row.</summary>
    private sealed class BeforeFirstSave(Func<Task> other) : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_done)
            {
                _done = true;
                await other();
            }
            return result;
        }
    }
}
