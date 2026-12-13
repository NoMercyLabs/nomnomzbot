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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban runs every purge. A timeout runs the content purges only when the channel turned it on.</summary>
public sealed class ViewerContentPurgeHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000a001");

    private sealed class RecordingPurge(string place, bool appliesToTimeout, bool fails = false)
        : IViewerContentPurge
    {
        public List<PurgedViewer> Seen { get; } = [];

        public string Place => place;

        public bool AppliesToTimeout => appliesToTimeout;

        public Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
        {
            Seen.Add(viewer);
            return fails ? throw new InvalidOperationException("boom") : Task.FromResult(1);
        }
    }

    private static UserTimedOutEvent Timeout() =>
        new()
        {
            BroadcasterId = Channel,
            TargetUserId = "troll-1",
            TargetDisplayName = "Troll",
            TargetLogin = "troll",
            ModeratorUserId = "mod-1",
            DurationSeconds = 600,
        };

    private static async Task<ViewerContentPurgeHandler> BuildAsync(
        bool optIn,
        params IViewerContentPurge[] purges
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        if (optIn)
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = Channel,
                    Key = ViewerContentPurgeSettings.PurgeOnTimeoutKey,
                    Value = "true",
                }
            );
        await db.SaveChangesAsync();
        return new(purges, new(db), NullLogger<ViewerContentPurgeHandler>.Instance);
    }

    [Fact]
    public async Task A_ban_runs_every_purge_even_when_one_of_them_fails()
    {
        RecordingPurge broken = new("broken", true, fails: true);
        RecordingPurge dashboard = new("dashboard", false);
        RecordingPurge songs = new("songs", true);
        ViewerContentPurgeHandler sut = await BuildAsync(false, broken, dashboard, songs);

        await sut.HandleAsync(
            new UserBannedEvent
            {
                BroadcasterId = Channel,
                TargetUserId = "troll-1",
                TargetDisplayName = "Troll",
                TargetLogin = "troll",
                ModeratorUserId = "mod-1",
            }
        );

        dashboard.Seen.Should().ContainSingle(v => v.UserId == "troll-1");
        songs.Seen.Should().ContainSingle(v => v.Names.SequenceEqual(new[] { "troll" }));
        broken.Seen.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_timeout_purges_nothing_by_default()
    {
        RecordingPurge songs = new("songs", true);
        ViewerContentPurgeHandler sut = await BuildAsync(false, songs);

        await sut.HandleAsync(Timeout());

        songs.Seen.Should().BeEmpty();
    }

    [Fact]
    public async Task A_timeout_purges_the_content_places_but_not_dashboard_access_when_the_channel_opted_in()
    {
        RecordingPurge songs = new("songs", true);
        RecordingPurge dashboard = new("dashboard", false);
        ViewerContentPurgeHandler sut = await BuildAsync(true, songs, dashboard);

        await sut.HandleAsync(Timeout());

        songs.Seen.Should().ContainSingle(v => v.UserId == "troll-1");
        dashboard.Seen.Should().BeEmpty();
    }
}
