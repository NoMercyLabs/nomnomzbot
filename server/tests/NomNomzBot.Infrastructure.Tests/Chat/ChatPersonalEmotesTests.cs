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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// The operator's own emotes answer from the last known set and are refreshed behind the request. A new subscription
/// still shows, because a set older than half a minute is fetched again (Stoney, 2026-11-10: Twitch showed new emotes
/// at once and our chat did not).
/// </summary>
public sealed class ChatPersonalEmotesTests
{
    private static readonly Guid Operator = Guid.Parse("0197b2c0-1111-7000-8000-0000000000d4");
    private static readonly Guid OtherOperator = Guid.Parse("0197b2c0-2222-7000-8000-0000000000e5");
    private const string OperatorTwitchId = "777";
    private const string OtherTwitchId = "888";
    private const string Channel = "12345";

    private readonly EmoteTestCache _cache = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly ITwitchChatAssetsApi _assets = Substitute.For<ITwitchChatAssetsApi>();
    private readonly ServiceProvider _services;

    public ChatPersonalEmotesTests()
    {
        ServiceCollection services = new();
        services.AddSingleton<ICacheService>(_cache);
        services.AddSingleton(_assets);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<ILogger<ChatPersonalEmotes>>(NullLogger<ChatPersonalEmotes>.Instance);
        services.AddSingleton<ILogger<ChatPersonalEmoteRefresher>>(
            NullLogger<ChatPersonalEmoteRefresher>.Instance
        );
        services.AddSingleton(new DetachedWork(NullLogger<DetachedWork>.Instance));
        services.AddSingleton<ChatPersonalEmoteRefresher>();
        services.AddScoped<ChatPersonalEmotes>();
        _services = services.BuildServiceProvider();
    }

    private ChatPersonalEmoteRefresher Refresher =>
        _services.GetRequiredService<ChatPersonalEmoteRefresher>();

    private static string Key(string twitchUserId) =>
        ChatEmoteCacheKeys.TwitchUser(twitchUserId, Channel);

    private async Task<IReadOnlyList<string>> ReadAsync(
        Guid operatorUserId,
        string operatorTwitchId
    )
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        IReadOnlyList<ChatEmote> emotes = await scope
            .ServiceProvider.GetRequiredService<ChatPersonalEmotes>()
            .GetAsync(operatorUserId, operatorTwitchId, Channel);
        return [.. emotes.Select(emote => emote.Code)];
    }

    private void TwitchAnswers(
        Guid operatorUserId,
        params Task<Result<TwitchPage<TwitchUserEmote>>>[] pages
    ) =>
        _assets
            .GetUserEmotesAsOperatorAsync(
                operatorUserId,
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(pages[0], pages[1..]);

    private static Task<Result<TwitchPage<TwitchUserEmote>>> Page(string name) =>
        Task.FromResult(PageResult(name));

    private static Result<TwitchPage<TwitchUserEmote>> PageResult(string name) =>
        Result.Success(
            new TwitchPage<TwitchUserEmote>(
                [
                    new(
                        $"{name}-id",
                        name,
                        "subscriptions",
                        "1",
                        "999",
                        ["static"],
                        ["1.0"],
                        ["dark"]
                    ),
                ],
                NextCursor: null,
                Total: 1
            )
        );

    private static Task<Result<TwitchPage<TwitchUserEmote>>> Failure() =>
        Task.FromResult(Result.Failure<TwitchPage<TwitchUserEmote>>("helix down", "TWITCH_ERROR"));

    private int TwitchCalls => _assets.ReceivedCalls().Count();

    [Fact]
    public async Task An_old_set_answers_at_once_while_one_refresh_runs_for_every_reader()
    {
        TaskCompletionSource<Result<TwitchPage<TwitchUserEmote>>> slow = new();
        TwitchAnswers(Operator, Page("before"), slow.Task);
        await ReadAsync(Operator, OperatorTwitchId);
        _clock.Advance(TimeSpan.FromSeconds(31));

        List<IReadOnlyList<string>> answers = [];
        for (int reader = 0; reader < 5; reader++)
            answers.Add(await ReadAsync(Operator, OperatorTwitchId));

        // Every reader got the last known set while Twitch had not answered yet.
        answers.Should().AllSatisfy(codes => codes.Should().Equal("before"));
        Task refresh = Refresher.WhenDoneAsync(Key(OperatorTwitchId));
        refresh.IsCompleted.Should().BeFalse();

        slow.SetResult(PageResult("after"));
        await refresh;

        (await ReadAsync(Operator, OperatorTwitchId)).Should().Equal("after");
        TwitchCalls.Should().Be(2);
    }

    [Fact]
    public async Task A_set_younger_than_half_a_minute_is_not_fetched_again()
    {
        TwitchAnswers(Operator, Page("before"), Page("after"));
        await ReadAsync(Operator, OperatorTwitchId);
        _clock.Advance(TimeSpan.FromSeconds(30));

        (await ReadAsync(Operator, OperatorTwitchId)).Should().Equal("before");
        await Refresher.WhenDoneAsync(Key(OperatorTwitchId));

        TwitchCalls.Should().Be(1);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_last_known_set()
    {
        TwitchAnswers(Operator, Page("before"), Failure());
        await ReadAsync(Operator, OperatorTwitchId);
        _clock.Advance(TimeSpan.FromSeconds(31));

        await ReadAsync(Operator, OperatorTwitchId);
        await Refresher.WhenDoneAsync(Key(OperatorTwitchId));

        (await ReadAsync(Operator, OperatorTwitchId)).Should().Equal("before");
        await Refresher.WhenDoneAsync(Key(OperatorTwitchId));
    }

    [Fact]
    public async Task A_set_a_day_old_is_no_longer_served()
    {
        // The operator lost the permission or unlinked Twitch: the old set must not live on.
        TwitchAnswers(Operator, Page("before"), Failure());
        await ReadAsync(Operator, OperatorTwitchId);
        _clock.Advance(TimeSpan.FromDays(1));

        (await ReadAsync(Operator, OperatorTwitchId)).Should().BeEmpty();
    }

    [Fact]
    public async Task One_operator_never_gets_another_operators_set()
    {
        TwitchAnswers(Operator, Page("mine"));
        TwitchAnswers(OtherOperator, Page("theirs"));

        (await ReadAsync(Operator, OperatorTwitchId)).Should().Equal("mine");
        (await ReadAsync(OtherOperator, OtherTwitchId)).Should().Equal("theirs");

        // Stored under the Twitch id of the operator and the viewed channel.
        Key(OperatorTwitchId)
            .Should()
            .Be($"chat:emotes:{ChatEmoteCacheKeys.EmoteShape}:twitch:user:777:channel:12345");
        IReadOnlyList<ChatEmote>? stored = await _cache.GetAsync<IReadOnlyList<ChatEmote>>(
            Key(OtherTwitchId)
        );
        stored!.Select(emote => emote.Code).Should().Equal("theirs");
    }
}
