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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;
using NSubstitute.ReturnsExtensions;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A <c>send_message</c> step with no sender set goes out from the streamer's account when its text holds one of
/// the channel's own Twitch emotes the bot account cannot use (subscriber, follower, Bits tier), so the emote
/// shows as an emote instead of plain text. Everything else keeps the bot's voice.
/// </summary>
public sealed class SendMessageActionSenderTests
{
    private static readonly Guid Channel = Guid.Parse("019f2b00-4444-7000-8000-000000000001");
    private const string TwitchChannelId = "tw-stoney";
    private const string RaidLine = "Big bird raid stoney90Hmmm Big bird raid stoney90Hmmm";

    private sealed class PassThroughResolver : ITemplateResolver
    {
        public string Resolve(string template, IDictionary<string, string> variables) => template;

        public Task<string> ResolveAsync(
            string template,
            IDictionary<string, string> seedVariables,
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(template);
    }

    private sealed class Rig
    {
        public List<(string Account, string Text)> Sent { get; } = [];
        public bool StreamerAccountRefuses { get; set; }
        public ListLogger<ReplyDispatcher> Log { get; } = new();
        public MemoryCacheService Cache { get; } =
            new(new MemoryCache(new MemoryCacheOptions()), NullLogger<MemoryCacheService>.Instance);
        public PipelineEngine Engine { get; }

        public Rig()
        {
            IChatProvider chat = Substitute.For<IChatProvider>();
            chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    Sent.Add(("bot", call.ArgAt<string>(1)));
                    return true;
                });
            chat.SendMessageAsBroadcasterAsync(
                    Arg.Any<Guid>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(call =>
                {
                    if (StreamerAccountRefuses)
                        return false;
                    Sent.Add(("streamer", call.ArgAt<string>(1)));
                    return true;
                });

            ITwitchIdentityResolver identity = Substitute.For<ITwitchIdentityResolver>();
            identity
                .GetTwitchChannelIdAsync(Channel, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<string?>(TwitchChannelId));
            IChannelTwitchBotResolver bots = Substitute.For<IChannelTwitchBotResolver>();
            bots.ResolveAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<ChannelTwitchBot?>(null));

            ReplyDispatcher replies = new(
                Substitute.For<IInboundOriginChatSender>(),
                chat,
                new RecordingChatOverlayLineSender(),
                bots,
                Substitute.For<IObsBrowserSourceRecoveryScheduler>(),
                new ChannelGatedEmoteDetector(Cache, identity),
                new BotMessageTagLedger(TimeProvider.System),
                Log
            );
            IChannelRegistry registry = Substitute.For<IChannelRegistry>();
            registry.Get(Arg.Any<Guid>()).ReturnsNull();
            PassThroughResolver resolver = new();
            Engine = new(
                Substitute.For<IApplicationDbContext>(),
                registry,
                [
                    new SendMessageAction(chat, resolver, replies),
                    new SendRandomMessageAction(chat, resolver, replies),
                ],
                [],
                resolver,
                NullLogger<PipelineEngine>.Instance,
                TimeProvider.System
            );
        }

        /// <summary>Caches the channel's Twitch emotes the way the emote warmer does, from Helix's own shape.</summary>
        public async Task CacheChannelEmoteAsync(string code, string emoteType, string tier = "")
        {
            List<ChatEmote> emotes =
            [
                .. await Cache.GetAsync<IReadOnlyList<ChatEmote>>(ChannelKey) ?? [],
                TwitchEmoteMapper.FromChannel(
                    new TwitchChannelEmote(
                        $"id-{code}",
                        code,
                        new TwitchEmoteImages("", "", ""),
                        tier,
                        emoteType,
                        "set-1",
                        ["static"],
                        ["1.0"],
                        ["dark"]
                    ),
                    TwitchChannelId,
                    owner: null
                ),
            ];
            await Cache.SetAsync<IReadOnlyList<ChatEmote>>(ChannelKey, emotes);
        }

        public Task<PipelineExecutionResult> RunAsync(string actionJson) =>
            Engine.ExecuteAsync(
                new PipelineRequest
                {
                    BroadcasterId = Channel,
                    TriggeredByUserId = "u1",
                    TriggeredByDisplayName = "Raider",
                    PipelineJson = $$"""{"steps":[{"action":{{actionJson}}}]}""",
                    MessageId = "m1",
                    RawMessage = "",
                }
            );

        private static string ChannelKey =>
            ChatEmoteCacheKeys.Channel(EmoteProvider.Twitch, TwitchChannelId);
    }

    [Theory]
    [InlineData("subscriptions", "1000")]
    [InlineData("follower", "")]
    [InlineData("bitstier", "")]
    public async Task A_line_with_a_channel_emote_the_bot_cannot_use_goes_out_from_the_streamer(
        string emoteType,
        string tier
    )
    {
        Rig rig = new();
        await rig.CacheChannelEmoteAsync("stoney90Hmmm", emoteType, tier);

        PipelineExecutionResult result = await rig.RunAsync(
            $$"""{"type":"send_message","message":"{{RaidLine}}"}"""
        );

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        rig.Sent.Should().Equal(("streamer", RaidLine));
    }

    [Fact]
    public async Task A_random_line_with_a_subscriber_emote_goes_out_from_the_streamer_too()
    {
        Rig rig = new();
        await rig.CacheChannelEmoteAsync("stoney90Hmmm", "subscriptions", "1000");

        await rig.RunAsync($$"""{"type":"send_random_message","messages":["{{RaidLine}}"]}""");

        rig.Sent.Should().Equal(("streamer", RaidLine));
    }

    [Fact]
    public async Task A_line_without_a_channel_emote_stays_with_the_bot()
    {
        Rig rig = new();
        await rig.CacheChannelEmoteAsync("stoney90Hmmm", "subscriptions", "1000");

        await rig.RunAsync(
            """{"type":"send_message","message":"Big bird raid Kappa stoney90hmmm"}"""
        );

        rig.Sent.Should().Equal(("bot", "Big bird raid Kappa stoney90hmmm"));
    }

    [Fact]
    public async Task An_empty_emote_cache_keeps_the_bot_voice()
    {
        Rig rig = new();

        await rig.RunAsync($$"""{"type":"send_message","message":"{{RaidLine}}"}""");

        rig.Sent.Should().Equal(("bot", RaidLine));
    }

    [Fact]
    public async Task A_hand_set_bot_sender_wins_over_the_emote_rule()
    {
        Rig rig = new();
        await rig.CacheChannelEmoteAsync("stoney90Hmmm", "subscriptions", "1000");

        await rig.RunAsync($$"""{"type":"send_message","message":"{{RaidLine}}","sender":"bot"}""");

        rig.Sent.Should().Equal(("bot", RaidLine));
    }

    [Fact]
    public async Task A_hand_set_broadcaster_sender_wins_even_without_an_emote()
    {
        Rig rig = new();

        await rig.RunAsync(
            """{"type":"send_message","message":"plain words","sender":"broadcaster"}"""
        );

        rig.Sent.Should().Equal(("streamer", "plain words"));
    }

    [Fact]
    public async Task A_refused_streamer_send_falls_back_to_the_bot_and_logs_one_info_line()
    {
        Rig rig = new() { StreamerAccountRefuses = true };
        await rig.CacheChannelEmoteAsync("stoney90Hmmm", "subscriptions", "1000");

        PipelineExecutionResult result = await rig.RunAsync(
            $$"""{"type":"send_message","message":"{{RaidLine}}"}"""
        );

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        result.RepliedToChat.Should().BeTrue();
        rig.Sent.Should().Equal(("bot", RaidLine));
        rig.Log.Entries.Should()
            .ContainSingle(entry => entry.Level == LogLevel.Information)
            .Which.Message.Should()
            .Contain("could not send it, so the bot sent it");
    }
}
