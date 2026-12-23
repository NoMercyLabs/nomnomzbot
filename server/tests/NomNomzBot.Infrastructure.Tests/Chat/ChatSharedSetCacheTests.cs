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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Adapters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// The distributed cache parses the whole stored value on every read, so a page of chat must read each shared set
/// once and not once per line.
/// </summary>
public sealed class ChatSharedSetCacheTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0197b2c0-0000-7000-8000-0000000000c3");
    private const string TwitchId = "123";

    [Fact]
    public async Task A_200_line_page_reads_each_shared_set_once()
    {
        CountingCache cache = new();
        await cache.SetAsync<IReadOnlyList<ChatEmote>>(
            ChatEmoteCacheKeys.Global(EmoteProvider.SevenTv),
            [
                new(
                    EmoteProvider.SevenTv,
                    "7tv-1",
                    "PepeLaugh",
                    new Dictionary<string, string> { ["1"] = "https://cdn.7tv/1x" },
                    Animated: true,
                    ZeroWidth: false
                ),
            ]
        );
        await cache.SetAsync<IReadOnlyList<TwitchChatBadgeSet>>(ChatBadgeCacheKeys.Global, []);
        await cache.SetAsync<IReadOnlyList<TwitchChatBadgeSet>>(
            ChatBadgeCacheKeys.Channel(Broadcaster),
            []
        );
        ChatMessageDecorator decorator = Decorator(ChatTestSets.Over(cache));

        List<DecoratedChatMessage> page = [];
        for (int line = 0; line < 200; line++)
            page.Add(await decorator.DecorateAsync(Line(line)));

        // Rules 1, badges 2, cheermotes 1, third-party 3 x 2, Twitch emotes 2, one emote owner 1.
        cache.Reads.Should().HaveCount(13);
        cache.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
        // Every line was still decorated from the held sets.
        page.Should()
            .AllSatisfy(message =>
                message
                    .Fragments.Where(fragment => fragment.Emote is not null)
                    .Select(fragment => fragment.Emote!.Code)
                    .Should()
                    .Equal("PepeLaugh", "Kappa")
            );
    }

    [Fact]
    public async Task A_new_value_shows_after_the_window_and_not_before()
    {
        EmoteTestCache cache = new();
        FakeTimeProvider clock = new();
        ChatSharedSetCache sets = ChatTestSets.Over(cache, clock);
        await cache.SetAsync("set", "old");
        (await sets.GetAsync<string>("set")).Should().Be("old");

        await cache.SetAsync("set", "new");
        clock.Advance(ChatSharedSetCache.Window - TimeSpan.FromSeconds(1));
        (await sets.GetAsync<string>("set")).Should().Be("old");

        clock.Advance(TimeSpan.FromSeconds(1));
        (await sets.GetAsync<string>("set")).Should().Be("new");
    }

    private static ChatMessageDecorator Decorator(ChatSharedSetCache sets)
    {
        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .GetFeaturesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success(new List<FeatureStatusDto>())));
        ChatBadgeResolver badges = new(sets, Substitute.For<IServiceScopeFactory>());

        return new(
            [
                new ExplodeTextAdapter(),
                new BadgeAdapter(badges),
                new ThirdPartyEmoteAdapter(sets),
                new TwitchEmoteUrlAdapter(sets),
                new CheermoteAdapter(new ChatCheermoteResolver(sets)),
                new ImplodeTextAdapter(),
            ],
            features,
            sets,
            Substitute.For<IUserService>(),
            Substitute.For<IRoleResolver>(),
            Substitute.For<IChatLinkAllowlist>(),
            NullLogger<ChatMessageDecorator>.Instance
        );
    }

    private static ChatMessageReceivedEvent Line(int number) =>
        new()
        {
            BroadcasterId = Broadcaster,
            MessageId = $"m{number}",
            TwitchBroadcasterId = TwitchId,
            UserId = "u1",
            UserDisplayName = "Stoney",
            UserLogin = "stoney_eagle",
            Message = "PepeLaugh Kappa Cheer100",
            Fragments =
            [
                new() { Type = "text", Text = "PepeLaugh " },
                new()
                {
                    Type = "emote",
                    Text = "Kappa",
                    EmoteId = "25",
                    EmoteOwnerId = "999",
                },
                new()
                {
                    Type = "cheermote",
                    Text = "Cheer100",
                    CheermotePrefix = "Cheer",
                    CheermoteBits = 100,
                    CheermoteTier = 100,
                },
            ],
            Badges = [new("subscriber", "0")],
            IsSubscriber = true,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    private sealed class CountingCache : ICacheService
    {
        private readonly EmoteTestCache _inner = new();

        public Dictionary<string, int> Reads { get; } = [];

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
        {
            Count(key);
            return _inner.GetAsync<T>(key, ct);
        }

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default)
        {
            Count(key);
            return _inner.ExistsAsync(key, ct);
        }

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        ) => _inner.SetAsync(key, value, expiry, ct);

        public Task RemoveAsync(string key, CancellationToken ct = default) =>
            _inner.RemoveAsync(key, ct);

        private void Count(string key) => Reads[key] = Reads.GetValueOrDefault(key) + 1;
    }
}
