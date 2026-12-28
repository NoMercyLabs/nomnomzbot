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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Tests.Controllers;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Vts.Events;
using NSubstitute;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// A change of the shared settings reaches the open dashboard of every channel that runs them, each under
/// its own channel id, and no other channel.
/// </summary>
public sealed class LinkedChannelLiveUpdateTests
{
    [Fact]
    public async Task A_change_on_the_main_channel_reaches_the_dashboards_of_its_linked_channels()
    {
        Guid owner = Guid.CreateVersion7();
        Guid main = Guid.CreateVersion7();
        Guid kick = Guid.CreateVersion7();
        Guid stranger = Guid.CreateVersion7();
        await using ApiTestDbContext db = ApiTestDbContext.New();
        AddChannel(db, main, owner, AuthEnums.Platform.Twitch);
        AddChannel(db, kick, owner, AuthEnums.Platform.Kick);
        AddChannel(db, stranger, Guid.CreateVersion7(), AuthEnums.Platform.Twitch);
        await db.SaveChangesAsync();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton(notifier)
            .AddSingleton<IApplicationDbContext>(db)
            .BuildServiceProvider();

        await ActivatorUtilities
            .CreateInstance<ChannelConfigChangedBroadcastHandler>(services)
            .HandleAsync(
                new()
                {
                    BroadcasterId = main,
                    Domain = "moderation-rules",
                    EntityId = "7",
                    Action = "updated",
                }
            );

        List<(string Group, ConfigChangedDto Change)> sent =
        [
            .. notifier
                .ReceivedCalls()
                .Select(call => call.GetArguments())
                .Select(sentTo => ((string)sentTo[0]!, (ConfigChangedDto)sentTo[1]!)),
        ];
        sent.Should()
            .BeEquivalentTo([(main.ToString(), Change(main)), (kick.ToString(), Change(kick))]);
    }

    [Fact]
    public async Task An_obs_or_vts_change_on_the_main_channel_reaches_the_pages_of_its_linked_channels()
    {
        Guid owner = Guid.CreateVersion7();
        Guid main = Guid.CreateVersion7();
        Guid kick = Guid.CreateVersion7();
        Guid stranger = Guid.CreateVersion7();
        await using ApiTestDbContext db = ApiTestDbContext.New();
        AddChannel(db, main, owner, AuthEnums.Platform.Twitch);
        AddChannel(db, kick, owner, AuthEnums.Platform.Kick);
        AddChannel(db, stranger, Guid.CreateVersion7(), AuthEnums.Platform.Twitch);
        await db.SaveChangesAsync();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton(notifier)
            .AddSingleton<IApplicationDbContext>(db)
            .BuildServiceProvider();

        await ActivatorUtilities
            .CreateInstance<ObsBridgeStateBroadcastHandler>(services)
            .HandleAsync(
                new()
                {
                    BroadcasterId = main,
                    InstanceCount = 1,
                    HasLeader = true,
                }
            );
        await ActivatorUtilities
            .CreateInstance<ObsConnectionEstablishedBroadcastHandler>(services)
            .HandleAsync(
                new()
                {
                    BroadcasterId = main,
                    Streaming = true,
                    Recording = false,
                }
            );
        await ActivatorUtilities
            .CreateInstance<ObsConnectionLostBroadcastHandler>(services)
            .HandleAsync(new() { BroadcasterId = main });
        await ActivatorUtilities
            .CreateInstance<ObsStateBroadcastHandler>(services)
            .HandleAsync(
                new()
                {
                    BroadcasterId = main,
                    Kind = ObsStateKinds.ProgramScene,
                    SceneName = "Game",
                }
            );
        await ActivatorUtilities
            .CreateInstance<VtsModelLoadedBroadcastHandler>(services)
            .HandleAsync(
                new()
                {
                    BroadcasterId = main,
                    EventType = "ModelLoadedEvent",
                    PayloadJson = """{"modelLoaded":true,"modelName":"Fox"}""",
                }
            );
        await ActivatorUtilities
            .CreateInstance<VtsStatusBroadcastHandler>(services)
            .HandleAsync(new() { BroadcasterId = main, Status = "connected" });

        List<(string Push, string Group, string Channel)> sent =
        [
            .. notifier
                .ReceivedCalls()
                .Select(call =>
                    (
                        call.GetMethodInfo().Name,
                        (string)call.GetArguments()[0]!,
                        ChannelOf(call.GetArguments()[1]!)
                    )
                ),
        ];
        sent.Should()
            .BeEquivalentTo(
                new[] { main.ToString(), kick.ToString() }.SelectMany(channel =>
                    new (string, string, string)[]
                    {
                        (nameof(IDashboardNotifier.SendObsBridgeStateAsync), channel, channel),
                        (nameof(IDashboardNotifier.SendObsLiveStateAsync), channel, channel),
                        (nameof(IDashboardNotifier.SendObsLiveStateAsync), channel, channel),
                        (nameof(IDashboardNotifier.SendObsStateAsync), channel, channel),
                        (nameof(IDashboardNotifier.SendVtsStatusAsync), channel, channel),
                        (nameof(IDashboardNotifier.SendVtsStatusAsync), channel, channel),
                    }
                )
            );
    }

    // Every one of these pushes names its channel first; the dashboard drops a push for another channel.
    private static string ChannelOf(object dto) =>
        (string)dto.GetType().GetProperty("BroadcasterId")!.GetValue(dto)!;

    private static ConfigChangedDto Change(Guid channel) =>
        new(channel.ToString(), "moderation-rules", "7", "updated");

    private static void AddChannel(ApiTestDbContext db, Guid id, Guid owner, string provider) =>
        db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = owner,
                Name = provider,
                NameNormalized = provider,
                Provider = provider,
                ExternalChannelId = id.ToString("N")[^12..],
            }
        );
}
