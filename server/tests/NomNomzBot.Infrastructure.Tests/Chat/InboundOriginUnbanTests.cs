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

using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Chat.YouTube;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Unban and moderator-add on the shared moderation seam: each reaches the platform of the origin only, and
/// a YouTube ban the bot did not issue is a plain failure.
/// </summary>
public sealed class InboundOriginUnbanTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly Guid Primary = Guid.Parse("0192a000-0000-7000-8000-0000000000e2");

    private sealed record Rig(
        IInboundOriginModerator Moderator,
        IChatPlatform Twitch,
        IChatPlatform Kick,
        YouTubeLiveChatBanLedger Ledger,
        IYouTubeLiveChatClient YouTube,
        ITwitchModeratorsApi TwitchModerators
    );

    private static Rig Build()
    {
        IChatPlatform twitch = Substitute.For<IChatPlatform>();
        twitch.Provider.Returns(AuthEnums.Platform.Twitch);
        IChatPlatform kick = Substitute.For<IChatPlatform>();
        kick.Provider.Returns(AuthEnums.Platform.Kick);

        YouTubeLiveChatSessionRegistry sessions = new();
        sessions.SetLive(Tenant, Primary, "chat-1");
        IYouTubeAccessTokenProvider tokens = Substitute.For<IYouTubeAccessTokenProvider>();
        tokens.GetAccessTokenAsync(Primary, Arg.Any<CancellationToken>()).Returns("bearer-1");
        IYouTubeLiveChatClient client = Substitute.For<IYouTubeLiveChatClient>();
        YouTubeLiveChatBanLedger ledger = new(BanLedgerTestDbContext.New(), TimeProvider.System);
        YouTubeChatPlatform youtube = new(
            sessions,
            tokens,
            client,
            ledger,
            Substitute.For<IYouTubeOfflineSendNotifier>(),
            Substitute.For<IYouTubeModerationPauseNotifier>(),
            NullLogger<YouTubeChatPlatform>.Instance
        );

        ITwitchModeratorsApi twitchModerators = Substitute.For<ITwitchModeratorsApi>();
        ChatPlatformRouter router = new(
            [twitch, kick, youtube],
            AuthTestBuilder.NewContext(),
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [
                new TwitchModeratorAdder(twitchModerators),
                new YouTubeModeratorRoster(sessions, tokens, client),
            ],
            NullLogger<ChatPlatformRouter>.Instance
        );
        return new(router, twitch, kick, ledger, client, twitchModerators);
    }

    [Fact]
    public async Task A_twitch_unban_calls_twitch_only()
    {
        Rig rig = Build();
        rig.Twitch.UnbanUserAsync(Tenant, "u-1", Arg.Any<CancellationToken>())
            .Returns(ChatUnbanOutcome.Success);

        InboundModerationOutcome outcome = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.Twitch,
            "u-1"
        );

        Assert.Equal(InboundModerationStatus.Done, outcome.Status);
        await rig.Twitch.Received(1).UnbanUserAsync(Tenant, "u-1", Arg.Any<CancellationToken>());
        await rig
            .Kick.DidNotReceiveWithAnyArgs()
            .UnbanUserAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_kick_unban_calls_kick_only()
    {
        Rig rig = Build();
        rig.Kick.UnbanUserAsync(Tenant, "42", Arg.Any<CancellationToken>())
            .Returns(ChatUnbanOutcome.Success);

        InboundModerationOutcome outcome = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.Kick,
            "42"
        );

        Assert.Equal(InboundModerationStatus.Done, outcome.Status);
        await rig.Kick.Received(1).UnbanUserAsync(Tenant, "42", Arg.Any<CancellationToken>());
        await rig
            .Twitch.DidNotReceiveWithAnyArgs()
            .UnbanUserAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_youtube_unban_deletes_the_ban_the_bot_recorded()
    {
        Rig rig = Build();
        await rig.Ledger.RecordAsync(Tenant, Primary, "chat-1", "UCbad", "ban-7", null);
        rig.YouTube.UnbanUserAsync("bearer-1", "ban-7", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        InboundModerationOutcome outcome = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.YouTube,
            "UCbad"
        );

        Assert.Equal(InboundModerationStatus.Done, outcome.Status);
        await rig
            .YouTube.Received(1)
            .UnbanUserAsync("bearer-1", "ban-7", Arg.Any<CancellationToken>());
        await rig
            .Twitch.DidNotReceiveWithAnyArgs()
            .UnbanUserAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_youtube_unban_of_a_ban_made_outside_the_bot_is_a_plain_error()
    {
        Rig rig = Build();

        InboundModerationOutcome outcome = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.YouTube,
            "UCelsewhere"
        );

        Assert.Equal(InboundModerationStatus.Failed, outcome.Status);
        Assert.Equal(
            "The bot found no ban of its own for this viewer on YouTube. "
                + "Lift a ban made elsewhere in YouTube's own tools.",
            outcome.Reason
        );
        await rig
            .YouTube.DidNotReceiveWithAnyArgs()
            .UnbanUserAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_youtube_unban_that_youtube_refuses_keeps_the_ban_for_the_next_try()
    {
        Rig rig = Build();
        await rig.Ledger.RecordAsync(Tenant, Primary, "chat-1", "UCbad", "ban-7", null);
        rig.YouTube.UnbanUserAsync("bearer-1", "ban-7", Arg.Any<CancellationToken>())
            .Returns(Result.Failure("quota exceeded", "QUOTA_EXCEEDED"), Result.Success());

        InboundModerationOutcome refused = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.YouTube,
            "UCbad"
        );
        InboundModerationOutcome retried = await rig.Moderator.UnbanUserAsync(
            Tenant,
            AuthEnums.Platform.YouTube,
            "UCbad"
        );

        Assert.Equal(InboundModerationStatus.Failed, refused.Status);
        Assert.Equal(InboundModerationStatus.Done, retried.Status);
        await rig
            .YouTube.Received(2)
            .UnbanUserAsync("bearer-1", "ban-7", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_twitch_moderator_add_calls_the_twitch_moderators_api()
    {
        Rig rig = Build();
        rig.TwitchModerators.AddModeratorAsync(Tenant, "u-1", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        InboundModerationOutcome outcome = await rig.Moderator.AddModeratorAsync(
            Tenant,
            AuthEnums.Platform.Twitch,
            "u-1"
        );

        Assert.Equal(InboundModerationStatus.Done, outcome.Status);
        await rig
            .TwitchModerators.Received(1)
            .AddModeratorAsync(Tenant, "u-1", Arg.Any<CancellationToken>());
        Assert.Empty(rig.YouTube.ReceivedCalls());
    }

    [Fact]
    public async Task A_youtube_moderator_add_inserts_into_the_live_chat()
    {
        Rig rig = Build();
        rig.YouTube.AddModeratorAsync("bearer-1", "chat-1", "UCmod", Arg.Any<CancellationToken>())
            .Returns(Result.Success("mod-1"));

        InboundModerationOutcome outcome = await rig.Moderator.AddModeratorAsync(
            Tenant,
            AuthEnums.Platform.YouTube,
            "UCmod"
        );

        Assert.Equal(InboundModerationStatus.Done, outcome.Status);
        await rig
            .YouTube.Received(1)
            .AddModeratorAsync("bearer-1", "chat-1", "UCmod", Arg.Any<CancellationToken>());
        Assert.Empty(rig.TwitchModerators.ReceivedCalls());
    }

    [Fact]
    public async Task A_moderator_add_the_platform_refuses_reports_its_reason()
    {
        Rig rig = Build();
        rig.TwitchModerators.AddModeratorAsync(Tenant, "u-1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure("That user is banned.", "PROVIDER_UNAVAILABLE"));

        InboundModerationOutcome outcome = await rig.Moderator.AddModeratorAsync(
            Tenant,
            AuthEnums.Platform.Twitch,
            "u-1"
        );

        Assert.Equal(InboundModerationStatus.Failed, outcome.Status);
        Assert.Equal("That user is banned.", outcome.Reason);
    }

    [Fact]
    public async Task A_kick_moderator_add_is_not_supported_and_calls_nothing()
    {
        Rig rig = Build();

        InboundModerationOutcome outcome = await rig.Moderator.AddModeratorAsync(
            Tenant,
            AuthEnums.Platform.Kick,
            "42"
        );

        Assert.Equal(InboundModerationStatus.NotSupported, outcome.Status);
        Assert.Contains("/mod", outcome.Reason);
        Assert.Empty(rig.TwitchModerators.ReceivedCalls());
        Assert.Empty(rig.YouTube.ReceivedCalls());
    }
}
