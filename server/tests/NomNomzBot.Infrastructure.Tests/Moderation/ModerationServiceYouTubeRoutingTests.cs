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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves dashboard moderation on a YouTube channel reaches YouTube, not Twitch: ban, timeout and unban go
/// through the channel's own chat platform with the viewer's YouTube channel id, and are recorded only once
/// the platform applied them. The moderator list, add and remove reach the YouTube live chat client with the
/// primary channel's token and the active live chat id. Clear chat has no YouTube API, so it fails honestly.
/// No case may touch the Twitch moderation or moderators API.
/// </summary>
public sealed class ModerationServiceYouTubeRoutingTests
{
    private const string Viewer = "UCviewer000000000000000";
    private const string LiveChatId = "chat-1";
    private const string Token = "yt-token";
    private const string ActionRecordType = "moderation_action";

    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e620001");
    private static readonly Guid Primary = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e620002");
    private static readonly Guid Operator = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e620003");
    private static string BroadcasterId => Tenant.ToString();

    private sealed class Rig
    {
        public ModerationServiceTestDbContext Db { get; } = ModerationServiceTestDbContext.New();
        public ITwitchModerationApi Twitch { get; } = Substitute.For<ITwitchModerationApi>();
        public ITwitchModeratorsApi TwitchModerators { get; } =
            Substitute.For<ITwitchModeratorsApi>();
        public IChatProvider Chat { get; } = Substitute.For<IChatProvider>();
        public YouTubeLiveChatSessionRegistry Sessions { get; } = new();
        public IYouTubeAccessTokenProvider Tokens { get; } =
            Substitute.For<IYouTubeAccessTokenProvider>();
        public IYouTubeLiveChatClient Client { get; } = Substitute.For<IYouTubeLiveChatClient>();

        public Rig()
        {
            Tokens.GetAccessTokenAsync(Primary, Arg.Any<CancellationToken>()).Returns(Token);
        }

        public ModerationService Service() =>
            new(
                Db,
                Twitch,
                TwitchModerators,
                Substitute.For<IChannelRegistry>(),
                TimeProvider.System,
                NullLogger<ModerationService>.Instance,
                Substitute.For<IEventBus>(),
                new ChannelPlatformModerator(
                    Chat,
                    [new YouTubeModeratorRoster(Sessions, Tokens, Client)],
                    new()
                ),
                Substitute.For<ILowTrustStatusService>()
            );

        public async Task SeedYouTubeChannelAsync()
        {
            Db.Channels.Add(
                new()
                {
                    Id = Tenant,
                    Provider = "youtube",
                    TwitchChannelId = null,
                    ExternalChannelId = "UCstreamer0000000000000",
                    OwnerUserId = Guid.NewGuid(),
                    Name = "yt",
                    NameNormalized = "yt",
                }
            );
            await Db.SaveChangesAsync();
        }

        public Task<List<RecordEntity>> ActionRecordsAsync() =>
            Db.Records.Where(r => r.RecordType == ActionRecordType).ToListAsync();

        public void AssertNoTwitchCall()
        {
            Twitch.ReceivedCalls().Should().BeEmpty();
            TwitchModerators.ReceivedCalls().Should().BeEmpty();
        }
    }

    [Fact]
    public async Task BanAsync_OnYouTubeChannel_BansThroughTheChannelPlatform_AndRecordsIt()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Chat.BanUserAsync(Tenant, Viewer, "spam", Arg.Any<CancellationToken>()).Returns(true);

        Result<ModerationActionResult> result = await rig.Service()
            .BanAsync(BroadcasterId, Operator, Viewer, "spam");

        result.IsSuccess.Should().BeTrue();
        await rig
            .Chat.Received(1)
            .BanUserAsync(Tenant, Viewer, "spam", Arg.Any<CancellationToken>());
        List<RecordEntity> records = await rig.ActionRecordsAsync();
        records.Should().ContainSingle();
        records[0].Data.Should().Contain("\"ban\"").And.Contain(Viewer);
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task BanAsync_WhenYouTubeRefuses_FailsAndRecordsNothing()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Chat.BanUserAsync(Tenant, Viewer, null, Arg.Any<CancellationToken>()).Returns(false);

        Result<ModerationActionResult> result = await rig.Service()
            .BanAsync(BroadcasterId, Operator, Viewer);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PROVIDER_UNAVAILABLE");
        result.ErrorMessage.Should().Contain("YouTube");
        (await rig.ActionRecordsAsync()).Should().BeEmpty();
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task TimeoutAsync_OnYouTubeChannel_TimesOutThroughTheChannelPlatform_WithTheDuration()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Chat.TimeoutUserAsync(Tenant, Viewer, 300, "calm down", Arg.Any<CancellationToken>())
            .Returns(true);

        Result<ModerationActionResult> result = await rig.Service()
            .TimeoutAsync(BroadcasterId, Operator, Viewer, 300, "calm down");

        result.IsSuccess.Should().BeTrue();
        await rig
            .Chat.Received(1)
            .TimeoutUserAsync(Tenant, Viewer, 300, "calm down", Arg.Any<CancellationToken>());
        List<RecordEntity> records = await rig.ActionRecordsAsync();
        records.Should().ContainSingle();
        records[0].Data.Should().Contain("\"timeout\"").And.Contain("300");
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task UnbanAsync_OnYouTubeChannel_LiftsTheBanThroughTheChannelPlatform_AndRecordsIt()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Chat.UnbanUserAsync(Tenant, Viewer, Arg.Any<CancellationToken>())
            .Returns(ChatUnbanOutcome.Success);

        Result<ModerationActionResult> result = await rig.Service()
            .UnbanAsync(BroadcasterId, Operator, Viewer);

        result.IsSuccess.Should().BeTrue();
        await rig.Chat.Received(1).UnbanUserAsync(Tenant, Viewer, Arg.Any<CancellationToken>());
        List<RecordEntity> records = await rig.ActionRecordsAsync();
        records.Should().ContainSingle();
        records[0].Data.Should().Contain("\"unban\"");
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task UnbanAsync_WhenTheBotHasNoBanToLift_FailsWithNotFound_AndRecordsNothing()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Chat.UnbanUserAsync(Tenant, Viewer, Arg.Any<CancellationToken>())
            .Returns(ChatUnbanOutcome.NotFound);

        Result<ModerationActionResult> result = await rig.Service()
            .UnbanAsync(BroadcasterId, Operator, Viewer);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        (await rig.ActionRecordsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task GetModeratorsAsync_OnYouTubeChannel_ListsEveryPageOfTheActiveLiveChat()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Sessions.SetLive(Tenant, Primary, LiveChatId);
        rig.Client.ListModeratorsAsync(Token, LiveChatId, null, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new YouTubeLiveChatModeratorPage([new("res-b", "UCb", "Bravo")], "page-2")
                )
            );
        rig.Client.ListModeratorsAsync(Token, LiveChatId, "page-2", Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new YouTubeLiveChatModeratorPage([new("res-a", "UCa", "Alpha")], null)
                )
            );

        Result<List<ModeratorDto>> result = await rig.Service().GetModeratorsAsync(BroadcasterId);

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Select(m => (m.UserId, m.Username))
            .Should()
            .Equal(("UCa", "Alpha"), ("UCb", "Bravo"));
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task AddModeratorAsync_OnYouTubeChannel_InsertsTheChannelIdIntoTheActiveLiveChat()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Sessions.SetLive(Tenant, Primary, LiveChatId);
        rig.Client.AddModeratorAsync(Token, LiveChatId, Viewer, Arg.Any<CancellationToken>())
            .Returns(Result.Success("res-new"));

        Result result = await rig.Service().AddModeratorAsync(BroadcasterId, Viewer);

        result.IsSuccess.Should().BeTrue();
        await rig
            .Client.Received(1)
            .AddModeratorAsync(Token, LiveChatId, Viewer, Arg.Any<CancellationToken>());
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task RemoveModeratorAsync_OnYouTubeChannel_DeletesByTheModeratorResourceId()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();
        rig.Sessions.SetLive(Tenant, Primary, LiveChatId);
        rig.Client.ListModeratorsAsync(Token, LiveChatId, null, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new YouTubeLiveChatModeratorPage(
                        [new("res-other", "UCother", "Other"), new("res-viewer", Viewer, "Viewer")],
                        null
                    )
                )
            );
        rig.Client.RemoveModeratorAsync(Token, "res-viewer", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        Result result = await rig.Service().RemoveModeratorAsync(BroadcasterId, Viewer);

        result.IsSuccess.Should().BeTrue();
        await rig
            .Client.Received(1)
            .RemoveModeratorAsync(Token, "res-viewer", Arg.Any<CancellationToken>());
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task AddModeratorAsync_WhenTheYouTubeChannelIsOffline_FailsWithoutCallingYouTube()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();

        Result result = await rig.Service().AddModeratorAsync(BroadcasterId, Viewer);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PROVIDER_UNAVAILABLE");
        rig.Client.ReceivedCalls().Should().BeEmpty();
        rig.AssertNoTwitchCall();
    }

    [Fact]
    public async Task ClearChatAsync_OnYouTubeChannel_IsNotSupported_AndNeverCallsTwitch()
    {
        Rig rig = new();
        await rig.SeedYouTubeChannelAsync();

        Result result = await rig.Service().ClearChatAsync(BroadcasterId);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_SUPPORTED");
        rig.AssertNoTwitchCall();
    }
}
