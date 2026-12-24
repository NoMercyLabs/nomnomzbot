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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A test of an event response runs inside a request for the YouTube channel, which sees only that channel's
/// rows. The response still shows on the streamer's overlays, kept on the Twitch channel.
/// </summary>
public sealed class LinkedChannelRequestOverlayTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task An_event_response_from_a_youtube_request_shows_on_the_twitch_widgets_only()
    {
        Guid shown = await SaveWidgetAsync(LinkedChannelsDatabase.Twitch);
        await SaveWidgetAsync(LinkedChannelsDatabase.Twitch, DateTime.UtcNow);
        await SaveWidgetAsync(LinkedChannelsDatabase.YouTube);
        await SaveWidgetAsync(LinkedChannelsDatabase.UnlinkedYouTube);
        List<(string Channel, string Widget)> pushes = [];
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();
        notifier
            .SendWidgetEventAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<WidgetEventDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.CompletedTask)
            .AndDoes(call => pushes.Add((call.ArgAt<string>(0), call.ArgAt<string>(1))));

        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        await new EventResponseOverlayNotifierAdapter(notifier, db).NotifyAsync(
            LinkedChannelsDatabase.YouTube,
            "cheer",
            "Thank you!",
            new Dictionary<string, string>()
        );

        pushes.Should().Equal((LinkedChannelsDatabase.Twitch.ToString(), shown.ToString()));
    }

    private async Task<Guid> SaveWidgetAsync(Guid channel, DateTime? deletedAt = null)
    {
        Guid id = Guid.CreateVersion7();
        await using AppDbContext db = _database.NewContext();
        db.Widgets.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Name = $"Overlay {id:N}",
                IsEnabled = true,
                EventSubscriptions = ["event_response"],
                DeletedAt = deletedAt,
            }
        );
        await db.SaveChangesAsync();
        return id;
    }
}
