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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.AutoShoutout;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.AutoShoutout;

public sealed class YouTubeAutoShoutoutSchedulerTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-00000000c201");
    private static readonly DateTimeOffset StreamStart = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private const string StreamerId = "UCfakeStreamer0000000001";
    private const string StrangerId = "UCfakeStranger0000000002";

    private sealed class Rig
    {
        public required YouTubeAutoShoutoutScheduler Sut { get; set; }
        public required Func<YouTubeAutoShoutoutScheduler> NewScheduler { get; init; }
        public required AuthDbContext Db { get; init; }
        public required FakeTimeProvider Clock { get; init; }
        public required IInboundOriginChatSender Sender { get; init; }

        public Task ChatAsync(string id, string name) =>
            Sut.TryEnqueueAsync(Tenant, id, name, CancellationToken.None);

        public Task TickAtAsync(int minute)
        {
            Clock.SetUtcNow(StreamStart.AddMinutes(minute));
            return Sut.ProcessDueAsync(CancellationToken.None);
        }

        public IEnumerable<string> SentTexts =>
            Sender
                .ReceivedCalls()
                .Where(c => c.GetMethodInfo().Name == "SendMessageAsync")
                .Select(c => (string)c.GetArguments()[2]!);
    }

    private static async Task<Rig> BuildAsync(string? template = null)
    {
        FakeTimeProvider clock = new(StreamStart);
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                Name = "host",
                NameNormalized = "host",
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCfakeHost000000000000",
                AutoShoutoutEnabled = true,
                ShoutoutTemplate = template,
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Name = "streamer",
                NameNormalized = "streamer",
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = StreamerId,
                Enabled = true,
            }
        );
        await db.SaveChangesAsync();

        ChannelContext ctx = new()
        {
            BroadcasterId = Tenant,
            TwitchChannelId = "UCfakeHost000000000000",
            ChannelName = "host",
            IsLive = true,
            WentLiveAt = StreamStart,
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Tenant).Returns(ctx);

        IBotSelfEchoGuard guard = Substitute.For<IBotSelfEchoGuard>();
        guard
            .ShouldSuppressAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(false);

        IInboundOriginChatSender sender = Substitute.For<IInboundOriginChatSender>();
        sender
            .SendMessageAsync(
                Tenant,
                AuthEnums.Platform.YouTube,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(db)
            .AddSingleton(sender)
            .AddSingleton<IYouTubeShoutoutSender>(
                new YouTubeShoutoutSender(
                    db,
                    sender,
                    registry,
                    clock,
                    TestTemplateResolver.Create(clock)
                )
            )
            .BuildServiceProvider();

        YouTubeAutoShoutoutScheduler NewScheduler() =>
            new(
                provider.GetRequiredService<IServiceScopeFactory>(),
                registry,
                guard,
                clock,
                NullLogger<YouTubeAutoShoutoutScheduler>.Instance
            );

        return new()
        {
            Sut = NewScheduler(),
            NewScheduler = NewScheduler,
            Db = db,
            Clock = clock,
            Sender = sender,
        };
    }

    [Fact]
    public async Task Streamer_gets_a_youtube_chat_line_with_their_channel_link_after_the_delays()
    {
        Rig rig = await BuildAsync();
        await rig.ChatAsync(StreamerId, "Fake Streamer");

        await rig.TickAtAsync(9);
        rig.SentTexts.Should().BeEmpty("the stream is not 10 minutes old yet");

        await rig.TickAtAsync(11);
        rig.SentTexts.Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                "Go check out Fake Streamer! https://www.youtube.com/channel/"
                    + StreamerId
                    + " Follow the channel to catch the next stream."
            );
        rig.Db.ChannelEvents.Should()
            .ContainSingle(e => e.Type == "bot.shoutout.sent" && e.Data!.Contains(StreamerId));
    }

    [Fact]
    public async Task Streamers_own_template_is_used_with_name_and_link()
    {
        Rig rig = await BuildAsync("Say hi to {target.name} at {target.link} {nobody.knows}");
        await rig.ChatAsync(StreamerId, "Fake Streamer");
        await rig.TickAtAsync(11);

        rig.SentTexts.Should()
            .ContainSingle()
            .Which.Should()
            .Be("Say hi to Fake Streamer at https://www.youtube.com/channel/" + StreamerId);
    }

    [Fact]
    public async Task Viewer_who_is_not_a_known_streamer_gets_nothing()
    {
        Rig rig = await BuildAsync();
        await rig.ChatAsync(StrangerId, "Fake Stranger");
        await rig.TickAtAsync(30);

        rig.SentTexts.Should().BeEmpty();
    }

    [Fact]
    public async Task The_broadcasters_own_line_queues_nothing()
    {
        Rig rig = await BuildAsync();
        await rig.ChatAsync("UCfakeHost000000000000", "host");
        await rig.TickAtAsync(30);

        rig.SentTexts.Should().BeEmpty();
        rig.Db.ChannelEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task Streamer_already_shouted_out_by_hand_this_stream_is_skipped()
    {
        Rig rig = await BuildAsync();
        rig.Db.ChannelEvents.Add(
            new ChannelEvent
            {
                Id = "manual-1",
                ChannelId = Tenant,
                Type = "bot.shoutout.sent",
                Data = $"{{\"toUserId\":\"{StreamerId}\"}}",
                CreatedAt = StreamStart.AddMinutes(2).UtcDateTime,
            }
        );
        await rig.Db.SaveChangesAsync();

        await rig.ChatAsync(StreamerId, "Fake Streamer");
        await rig.TickAtAsync(11);

        rig.SentTexts.Should().BeEmpty();
    }

    [Fact]
    public async Task Pending_streamer_survives_a_restart_and_is_shouted_out_once()
    {
        Rig rig = await BuildAsync();
        await rig.ChatAsync(StreamerId, "Fake Streamer");

        rig.Sut = rig.NewScheduler();
        await rig.TickAtAsync(11);

        rig.SentTexts.Should().ContainSingle().Which.Should().Contain(StreamerId);

        rig.Sut = rig.NewScheduler();
        await rig.TickAtAsync(80);
        rig.SentTexts.Should().HaveCount(1, "a sent shoutout is not pending again after a restart");
    }

    [Fact]
    public async Task Streamer_is_shouted_out_once_per_stream()
    {
        Rig rig = await BuildAsync();
        await rig.ChatAsync(StreamerId, "Fake Streamer");
        await rig.TickAtAsync(11);
        await rig.ChatAsync(StreamerId, "Fake Streamer");
        await rig.TickAtAsync(40);

        rig.SentTexts.Should().HaveCount(1);
    }
}
