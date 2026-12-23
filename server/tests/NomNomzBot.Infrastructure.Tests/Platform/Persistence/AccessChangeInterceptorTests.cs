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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.EventStore;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>A first-time chatter must not start an access sweep; a changed standing must.</summary>
public sealed class AccessChangeInterceptorTests : IDisposable
{
    private readonly SqliteTestDatabase _database = SqliteTestDatabase.Open();
    private readonly AccessChangeSignal _signal = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Only_a_change_that_can_end_access_raises_the_signal()
    {
        await using EventStoreTestDbContext db = _database.NewContext([
            new AccessChangeInterceptor(_signal),
        ]);
        ChannelCommunityStanding standing = new()
        {
            BroadcasterId = Guid.CreateVersion7(),
            UserId = Guid.CreateVersion7(),
            LevelValue = 4,
        };

        Task raised = _signal.WaitAsync(CancellationToken.None);

        db.ChannelCommunityStandings.Add(standing);
        await db.SaveChangesAsync();
        Func<Task> afterNewRow = () => raised.WaitAsync(TimeSpan.FromMilliseconds(200));
        await afterNewRow.Should().ThrowAsync<TimeoutException>();

        standing.LevelValue = 0;
        await db.SaveChangesAsync();
        Func<Task> afterChange = () => raised.WaitAsync(TimeSpan.FromSeconds(10));
        await afterChange.Should().NotThrowAsync();
    }
}
