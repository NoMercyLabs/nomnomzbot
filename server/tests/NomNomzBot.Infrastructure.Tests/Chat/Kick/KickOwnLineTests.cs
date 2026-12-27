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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing.Translators;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// The bot never answers its own line on Kick, and a person who types the same text still gets an answer. Every
/// test sends through the real platform and brings the line back through the real webhook ingest, on the real
/// database. The text comes back without the invisible mark unless a test says otherwise.
/// </summary>
public sealed class KickOwnLineTests : IDisposable
{
    private const string Streamer = "12345";
    private const string OwnBot = "777";
    private const string AppBot = "999";
    private const string Viewer = "678";
    private const string Text = "!hug";
    private static readonly Guid Kick = Guid.CreateVersion7();

    private readonly SelfEchoGuardDatabase _database = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly IKickApiClient _client = Substitute.For<IKickApiClient>();
    private readonly RecordingEventBus _bus = new();
    private readonly AppDbContext _db;
    private KickSentLines _sentLines;
    private BotSelfEchoGuard _guard;

    public KickOwnLineTests()
    {
        _database.AddChannel(Kick, AuthEnums.Platform.Kick, Streamer);
        _db = _database.NewContext();
        _sentLines = new(_clock);
        _guard = _database.Guard;
        Choose(AuthEnums.BotChoice.Shared);
        KickAnswers(Task.FromResult(Result.Success("bot-line")));
    }

    private void Choose(string voice)
    {
        if (voice == AuthEnums.BotChoice.Own)
            _database.AddKickBotConnection(Kick, OwnBot);
        Channel channel = _db.Channels.IgnoreQueryFilters().Single(row => row.Id == Kick);
        channel.BotChoice = voice;
        _db.SaveChanges();
    }

    private void KickAnswers(Task<Result<string>> answer) =>
        _client
            .SendMessageAsync(
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<KickChatSender>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(answer);

    private Task<bool> BotSaysAsync(string text = Text)
    {
        KickAccess access = new("token", 12345);
        IKickAccessTokenProvider tokens = Substitute.For<IKickAccessTokenProvider>();
        tokens.GetAsync(Kick, Arg.Any<CancellationToken>()).Returns(access);
        tokens.GetOwnBotAsync(Kick, Arg.Any<CancellationToken>()).Returns(access);
        KickChatPlatform platform = new(
            tokens,
            _client,
            _db,
            Substitute.For<IBotChatSendRefusalReporter>(),
            _sentLines,
            new BotModerationMarks(TimeProvider.System),
            Substitute.For<ICurrentUserService>(),
            NullLogger<KickChatPlatform>.Instance
        );
        return platform.SendMessageAsync(Kick, BotEmittedLine.Stamp(text));
    }

    private Task WebhookAsync(string messageId, string senderId, string text = Text)
    {
        KickWebhookIngest ingest = new(
            _db,
            _bus,
            Substitute.For<IChannelRegistry>(),
            _clock,
            NullLogger<KickWebhookIngest>.Instance,
            new(_sentLines, _guard, _guard, _db),
            PassThroughChatColors.Create()
        );
        JObject body = new()
        {
            ["message_id"] = messageId,
            ["broadcaster"] = new JObject { ["user_id"] = 12345, ["username"] = "Streamer" },
            ["sender"] = new JObject { ["user_id"] = long.Parse(senderId), ["username"] = "Name" },
            ["content"] = text,
            ["created_at"] = "2026-12-27T12:00:00Z",
        };
        return ingest.HandleAsync("chat.message.sent", body.ToString());
    }

    private void RestartTheBot()
    {
        _sentLines = new(_clock);
        _guard = _database.NewGuard();
    }

    private void ShouldBeTheBots(string messageId)
    {
        _bus.Published.OfType<ChatMessageReceivedEvent>().Should().BeEmpty();
        _bus.Published.OfType<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.Line.MessageId.Should()
            .Be(messageId);
    }

    private void ShouldBeAPersons(string messageId) =>
        _bus
            .Published.OfType<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.MessageId.Should()
            .Be(messageId);

    [Theory]
    [InlineData(AuthEnums.BotChoice.Shared, AppBot)]
    [InlineData(AuthEnums.BotChoice.Own, OwnBot)]
    [InlineData(AuthEnums.BotChoice.Streamer, Streamer)]
    public async Task A_line_the_bot_sent_is_never_a_command(string voice, string account)
    {
        Choose(voice);
        (await BotSaysAsync()).Should().BeTrue();

        await WebhookAsync("bot-line", account);

        ShouldBeTheBots("bot-line");
    }

    [Theory]
    [InlineData(AuthEnums.BotChoice.Shared)]
    [InlineData(AuthEnums.BotChoice.Own)]
    [InlineData(AuthEnums.BotChoice.Streamer)]
    public async Task The_same_text_typed_by_the_streamer_is_a_command(string voice)
    {
        Choose(voice);
        await BotSaysAsync();

        await WebhookAsync("typed-line", Streamer);

        ShouldBeAPersons("typed-line");
    }

    [Fact]
    public async Task A_webhook_faster_than_the_answer_to_the_send_waits_for_it()
    {
        TaskCompletionSource<Result<string>> answer = new();
        KickAnswers(answer.Task);
        Task<bool> sending = BotSaysAsync();

        Task webhook = WebhookAsync("bot-line", AppBot);
        webhook.IsCompleted.Should().BeFalse();
        answer.SetResult(Result.Success("bot-line"));
        await sending;
        await webhook;

        ShouldBeTheBots("bot-line");
    }

    [Fact]
    public async Task A_line_in_a_channel_the_bot_left_is_not_read()
    {
        Channel channel = _db.Channels.IgnoreQueryFilters().Single(row => row.Id == Kick);
        channel.Enabled = false;
        await _db.SaveChangesAsync();

        await WebhookAsync("typed-line", Streamer);

        _bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task The_same_text_typed_while_the_bot_sends_is_a_command_once_the_answer_is_there()
    {
        TaskCompletionSource<Result<string>> answer = new();
        KickAnswers(answer.Task);
        Task<bool> sending = BotSaysAsync();

        Task webhook = WebhookAsync("typed-line", Streamer);
        answer.SetResult(Result.Success("bot-line"));
        await sending;
        await webhook;

        ShouldBeAPersons("typed-line");
    }

    [Fact]
    public async Task A_send_that_stays_without_an_answer_makes_the_line_the_bots()
    {
        TaskCompletionSource<Result<string>> answer = new();
        KickAnswers(answer.Task);
        Task<bool> sending = BotSaysAsync();

        Task webhook = WebhookAsync("bot-line", AppBot);
        _clock.Advance(KickSentLines.AnswerWait);
        await webhook;

        ShouldBeTheBots("bot-line");
        answer.SetResult(Result.Success("bot-line"));
        await sending;
    }

    [Fact]
    public async Task A_send_whose_answer_got_lost_still_owns_its_text_for_a_minute()
    {
        KickAnswers(
            Task.FromResult(Result.Failure<string>("No connection.", "SERVICE_UNAVAILABLE"))
        );
        await BotSaysAsync();

        await WebhookAsync("bot-line", AppBot);
        ShouldBeTheBots("bot-line");

        _clock.Advance(KickSentLines.LostTextLifetime + TimeSpan.FromSeconds(1));
        await WebhookAsync("typed-line", Streamer);
        ShouldBeAPersons("typed-line");
    }

    [Fact]
    public async Task A_line_kick_refused_is_not_in_chat_so_the_same_text_is_a_command()
    {
        KickAnswers(Task.FromResult(Result.Failure<string>("Refused.", "MISSING_SCOPE")));
        await BotSaysAsync();

        await WebhookAsync("typed-line", Streamer);

        ShouldBeAPersons("typed-line");
    }

    [Theory]
    [InlineData(BotEmittedLine.Marker + Text, AppBot, true)]
    [InlineData(Text, AppBot, false)]
    [InlineData(BotEmittedLine.Marker + Text, Viewer, false)]
    public async Task After_a_restart_the_mark_on_the_known_account_of_the_app_bot_decides(
        string text,
        string senderId,
        bool isBotLine
    )
    {
        await WebhookAsync("before", Viewer, "hello");
        await BotSaysAsync();
        await WebhookAsync("bot-line", AppBot);
        RestartTheBot();
        _bus.Published.Clear();

        await WebhookAsync("later-line", senderId, text);

        if (isBotLine)
            ShouldBeTheBots("later-line");
        else
            ShouldBeAPersons("later-line");
    }

    [Fact]
    public async Task The_account_of_the_app_bot_counts_at_once_without_a_restart()
    {
        await WebhookAsync("before", Viewer, "hello");
        await BotSaysAsync();
        await WebhookAsync("bot-line", AppBot);
        _bus.Published.Clear();

        await WebhookAsync("sent-by-another-process", AppBot, BotEmittedLine.Stamp("other text"));

        ShouldBeTheBots("sent-by-another-process");
    }

    [Fact]
    public async Task A_match_on_text_alone_never_makes_an_account_the_app_bot()
    {
        KickAnswers(
            Task.FromResult(Result.Failure<string>("No connection.", "SERVICE_UNAVAILABLE"))
        );
        await BotSaysAsync();
        await WebhookAsync("pasted-line", Viewer, BotEmittedLine.Stamp(Text));
        RestartTheBot();
        _bus.Published.Clear();

        await WebhookAsync("later-line", Viewer, BotEmittedLine.Stamp("!cmd"));

        ShouldBeAPersons("later-line");
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }
}
