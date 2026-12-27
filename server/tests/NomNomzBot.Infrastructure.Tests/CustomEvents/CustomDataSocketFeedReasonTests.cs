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
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Infrastructure.CustomEvents;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// A socket feed that does not work stores why, once, and drops the reason when it works again. The assertion
/// points are the runner's own waits: when it waits to reconnect, everything about the last attempt is stored.
/// </summary>
public sealed class CustomDataSocketFeedReasonTests
{
    private const string HeartRateFrame = """
        { "data": { "heart_rate": 128 } }
        """;

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SecondRetry = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ThirdRetry = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan OpenDeadline = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);

    private static async Task<SocketFeedRig> BuildWithFeedAsync()
    {
        SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source());
        await rig.Db.SaveChangesAsync();
        return rig;
    }

    [Fact]
    public async Task ARefusedConnection_StoresItsReasonOnce_AndNeverTheAddressOrToken()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.Refuse(3);
        int writes = 0;
        rig.Db.SavedChanges += (_, saved) => writes += saved.EntitiesSavedCount;

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await rig.Clock.ElapseAsync(FirstRetry);
        await rig.Clock.ElapseAsync(SecondRetry);
        await rig.Clock.PendingAsync(ThirdRetry);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        string? stored = await StoredAsync(rig);
        KindOf(stored).Should().Be("refused");
        stored.Should().NotContain("tok").And.NotContain("wss:");
        writes.Should().Be(1);
        UpdatesPublished(rig).Should().Be(1);
    }

    [Fact]
    public async Task TwoInstancesOfTheRig_EachConnectTheirOwnFeed()
    {
        await using SocketFeedRig first = await BuildWithFeedAsync();
        await using SocketFeedRig second = await BuildWithFeedAsync();

        await first.Service.ReconcileOnceAsync(CancellationToken.None);
        await second.Service.ReconcileOnceAsync(CancellationToken.None);

        (await first.Sockets.ConnectedAsync(TimeSpan.FromSeconds(30))).Should().BeTrue();
        (await second.Sockets.ConnectedAsync(TimeSpan.FromSeconds(30))).Should().BeTrue();
    }

    [Fact]
    public async Task AServerThatNeverAnswers_IsGivenUp_AndTheFeedConnectsAtTheNextTry()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.LeaveUnanswered(1);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        await rig.Clock.ElapseAsync(OpenDeadline);
        await rig.Clock.PendingAsync(FirstRetry);
        KindOf(await StoredAsync(rig)).Should().Be("refused");
        await rig.Clock.ElapseAsync(FirstRetry);

        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task AReasonThatCannotBeStored_DoesNotEndTheFeed_AndIsStoredAtTheNextRefusal()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.Refuse(2);
        int failures = 1;
        rig.Db.SavingChanges += (_, _) =>
        {
            if (rig.Db.ChangeTracker.HasChanges() && failures-- > 0)
                throw new InvalidOperationException("The database stopped.");
        };
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        await rig.Clock.PendingAsync(FirstRetry);
        (await StoredAsync(rig)).Should().BeNull();
        rig.Db.ChangeTracker.Clear();
        await rig.Clock.ElapseAsync(FirstRetry);
        await rig.Clock.PendingAsync(SecondRetry);
        KindOf(await StoredAsync(rig)).Should().Be("refused");
        await rig.Clock.ElapseAsync(SecondRetry);

        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task AShortDrop_WithAGoodReconnect_ShowsNoError()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.Send(HeartRateFrame);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        rig.Sockets.Break();
        await rig.Clock.PendingAsync(FirstRetry);
        (await StoredAsync(rig)).Should().BeNull();

        await rig.Clock.ElapseAsync(FirstRetry);
        rig.Sockets.Send(HeartRateFrame);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        (await StoredAsync(rig)).Should().BeNull();
        UpdatesPublished(rig).Should().Be(0);
    }

    [Fact]
    public async Task ADrop_WhoseReconnectIsRefused_StoresThatItDropped_Once()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.Send(HeartRateFrame);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        rig.Sockets.Refuse(2);
        rig.Sockets.Break();
        await rig.Clock.ElapseAsync(FirstRetry);
        await rig.Clock.ElapseAsync(SecondRetry);
        await rig.Clock.PendingAsync(ThirdRetry);

        KindOf(await StoredAsync(rig)).Should().Be("dropped");
        UpdatesPublished(rig).Should().Be(1);
    }

    [Fact]
    public async Task AConnectionThatClosesAtOnce_EveryTime_StoresThatItDropped()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();

        rig.Sockets.Close();
        await rig.Clock.PendingAsync(FirstRetry);
        (await StoredAsync(rig)).Should().BeNull();

        await rig.Clock.ElapseAsync(FirstRetry);
        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();
        rig.Sockets.Close();
        await rig.Clock.PendingAsync(SecondRetry);

        KindOf(await StoredAsync(rig)).Should().Be("dropped");
    }

    [Theory]
    [InlineData("hello, not json")]
    [InlineData(null)] // the transport's word for a message over the size cap
    public async Task AMessageThatCannotBeRead_StoresItsReasonOnce_AndAReadableOneClearsIt(
        string? message
    )
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        rig.Sockets.Send(message);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();
        rig.Sockets.Send(message);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        KindOf(await StoredAsync(rig)).Should().Be("unreadable");
        UpdatesPublished(rig).Should().Be(1);

        rig.Sockets.Send(HeartRateFrame);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        (await StoredAsync(rig)).Should().BeNull();
        UpdatesPublished(rig).Should().Be(2);
    }

    [Fact]
    public async Task PlainText_OnAFeedThatMapsNoFields_IsNoFault()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source(fieldMap: "{}"));
        await rig.Db.SaveChangesAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        rig.Sockets.Send("128");
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        (await StoredAsync(rig)).Should().BeNull();
    }

    [Fact]
    public async Task AQuietConnectionThatStaysOpen_ClearsTheReason()
    {
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        rig.Sockets.Refuse(1);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await rig.Clock.ElapseAsync(FirstRetry);
        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();
        KindOf(await StoredAsync(rig)).Should().Be("refused");

        await rig.Clock.ElapseAsync(SettleTime);

        await UpdatesReachAsync(rig, 2);
        (await StoredAsync(rig)).Should().BeNull();
    }

    [Theory]
    [InlineData("https://dev.pulsoid.net/api?access_token=", "sealed:tok", "no_address")]
    [InlineData("wss://dev.pulsoid.net/api?access_token=", "garbled", "secret_unreadable")]
    public async Task AFeedThatCannotStart_StoresItsReasonOnce(
        string endpointUrl,
        string cipher,
        string kind
    )
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        CustomDataSource source = SocketFeedRig.Source(endpointUrl: endpointUrl);
        source.AuthSecretCipher = cipher;
        rig.Db.CustomDataSources.Add(source);
        await rig.Db.SaveChangesAsync();

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        KindOf(await StoredAsync(rig)).Should().Be(kind);
        UpdatesPublished(rig).Should().Be(1);
    }

    [Fact]
    public async Task AServerThatStaysOpenAndThenCloses_EveryTime_StoresThatItDropped()
    {
        TimeSpan steadyTime = TimeSpan.FromMinutes(2);
        await using SocketFeedRig rig = await BuildWithFeedAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        await rig.Clock.ElapseAsync(SettleTime);
        await rig.Clock.PendingAsync(steadyTime);
        rig.Sockets.Close();
        await rig.Clock.ElapseAsync(FirstRetry);
        await rig.Clock.ElapseAsync(SettleTime);
        await rig.Clock.PendingAsync(steadyTime);
        rig.Sockets.Close();
        await rig.Clock.ElapseAsync(SecondRetry);
        await rig.Clock.ElapseAsync(SettleTime);
        await rig.Clock.PendingAsync(steadyTime);

        KindOf(await StoredAsync(rig)).Should().Be("dropped");
        UpdatesPublished(rig).Should().Be(1);

        await rig.Clock.ElapseAsync(steadyTime);

        await UpdatesReachAsync(rig, 2);
        (await StoredAsync(rig)).Should().BeNull();
    }

    private static async Task<string?> StoredAsync(SocketFeedRig rig) =>
        (await rig.Db.CustomDataSources.AsNoTracking().SingleAsync()).LastError;

    private static string? KindOf(string? stored) => CustomDataFeedFailure.Describe(stored)?.Kind;

    private static int UpdatesPublished(SocketFeedRig rig) =>
        rig
            .Bus.Snapshot()
            .OfType<CustomDataSourceChangedEvent>()
            .Count(changed => changed.Change == "updated");

    private static async Task UpdatesReachAsync(SocketFeedRig rig, int count)
    {
        using CancellationTokenSource deadline = new(SocketFeedRig.HangGuard);
        while (UpdatesPublished(rig) < count)
            await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
    }
}
