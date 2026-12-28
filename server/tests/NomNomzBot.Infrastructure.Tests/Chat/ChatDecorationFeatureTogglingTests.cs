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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Adapters;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// End-to-end proof of the chat-decoration options fixes, wiring the REAL <see cref="FeatureService"/> (backed by
/// its own <see cref="ChannelFeature"/> table) and a REAL <see cref="EventBus"/> (with
/// <see cref="ChatDecorationRulesCacheInvalidator"/> registered as its only handler) into a REAL
/// <see cref="ChatMessageDecorator"/> — not a hand-rolled <c>IFeatureService</c> substitute, which would never have
/// caught the audited bug: <c>GetFeaturesAsync</c> used to only project the catalogue's single "custom_code" entry,
/// so a real "use_7tv" <see cref="ChannelFeature"/> row was silently invisible to the decorator regardless of its
/// state. This proves the catalogue registration, the default-aware fallback, the single-call toggle-flip, and the
/// cache-invalidation-on-toggle all work TOGETHER against the real service, not in isolation against a mock.
/// </summary>
public sealed class ChatDecorationFeatureTogglingTests
{
    [Fact]
    public async Task Third_party_emote_defaults_on_then_one_toggle_disables_it_and_the_cache_invalidates_immediately()
    {
        Guid channel = Guid.CreateVersion7();
        FakeCache cache = new();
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

        FeatureServiceTestDbContext db = FeatureServiceTestDbContext.New();
        // One shared block for the bus and the decorator, as in the running app: the eviction must reach the copy
        // the decorator holds.
        ChatSharedSetCache sets = ChatTestSets.Over(cache);
        EventBus eventBus = BuildEventBus(sets, db);
        FeatureService features = new(db, TimeProvider.System, eventBus, UngatedFlags());
        ChatMessageDecorator decorator = new(
            EmoteChain(cache),
            features,
            sets,
            Substitute.For<IUserService>(),
            Substitute.For<IRoleResolver>(),
            Substitute.For<IChatLinkAllowlist>(),
            NullLogger<ChatMessageDecorator>.Instance
        );

        // 1) No ChannelFeature row exists yet for this channel — use_7tv must default ON (the catalogue
        // registration + default-aware GetFeaturesAsync fallback), so the emote resolves.
        DecoratedChatMessage beforeToggle = await decorator.DecorateAsync(
            Event(channel, "PepeLaugh hello")
        );
        beforeToggle
            .Fragments.Should()
            .Contain(f => f.Type == "emote" && f.Emote!.Code == "PepeLaugh");

        // 2) ONE toggle call must land it DISABLED (not re-materialize an enabled row that needs a second click).
        // FeatureService saves the row, then publishes ChannelConfigChangedEvent{Domain="features"} through the
        // SAME EventBus that ChatDecorationRulesCacheInvalidator is registered on — evicting the decorator's
        // cached rules for this channel synchronously, before ToggleFeatureAsync returns.
        Result<FeatureStatusDto> toggled = await features.ToggleFeatureAsync(
            channel.ToString(),
            "use_7tv"
        );
        toggled.IsSuccess.Should().BeTrue();
        toggled.Value.IsEnabled.Should().BeFalse();

        // 3) The VERY NEXT decoration read reflects the disabled state — not the 60s-old cached "enabled" set
        // the first DecorateAsync call populated.
        DecoratedChatMessage afterToggle = await decorator.DecorateAsync(
            Event(channel, "PepeLaugh hello")
        );
        afterToggle
            .Fragments.Should()
            .ContainSingle()
            .Which.Should()
            .Match<ChatMessageFragment>(f => f.Type == "text" && f.Text == "PepeLaugh hello");
    }

    [Fact]
    public async Task Link_preview_stays_plain_text_when_use_link_preview_has_no_row_default_off()
    {
        Guid channel = Guid.CreateVersion7();
        FakeCache cache = new();
        FeatureServiceTestDbContext db = FeatureServiceTestDbContext.New();
        FeatureService features = new(
            db,
            TimeProvider.System,
            BuildEventBus(ChatTestSets.Over(cache), db),
            UngatedFlags()
        );
        ILinkPreviewService previews = Substitute.For<ILinkPreviewService>();
        ChatMessageDecorator decorator = new(
            [new ExplodeTextAdapter(), new LinkPreviewAdapter(previews), new ImplodeTextAdapter()],
            features,
            ChatTestSets.Over(cache),
            Substitute.For<IUserService>(),
            Substitute.For<IRoleResolver>(),
            Substitute.For<IChatLinkAllowlist>(),
            NullLogger<ChatMessageDecorator>.Instance
        );

        DecoratedChatMessage result = await decorator.DecorateAsync(
            Event(channel, "check https://example.com out", isSubscriber: true)
        );

        result
            .Fragments.Should()
            .ContainSingle()
            .Which.Should()
            .Match<ChatMessageFragment>(f =>
                f.Type == "text" && f.Text == "check https://example.com out"
            );
        await previews.DidNotReceive().FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Link_preview_resolves_once_the_channel_explicitly_enables_it()
    {
        Guid channel = Guid.CreateVersion7();
        FakeCache cache = new();
        FeatureServiceTestDbContext db = FeatureServiceTestDbContext.New();
        db.ChannelFeatures.Add(
            new()
            {
                BroadcasterId = channel,
                FeatureKey = "use_link_preview",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        FeatureService features = new(
            db,
            TimeProvider.System,
            BuildEventBus(ChatTestSets.Over(cache), db),
            UngatedFlags()
        );

        ILinkPreviewService previews = Substitute.For<ILinkPreviewService>();
        previews
            .FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<LinkPreview?>(new("example.com", "Example", null, null)));
        ChatMessageDecorator decorator = new(
            [new ExplodeTextAdapter(), new LinkPreviewAdapter(previews), new ImplodeTextAdapter()],
            features,
            ChatTestSets.Over(cache),
            Substitute.For<IUserService>(),
            Substitute.For<IRoleResolver>(),
            Substitute.For<IChatLinkAllowlist>(),
            NullLogger<ChatMessageDecorator>.Instance
        );

        DecoratedChatMessage result = await decorator.DecorateAsync(
            Event(channel, "check https://example.com out", isSubscriber: true)
        );

        ChatMessageFragment link = result
            .Fragments.Should()
            .ContainSingle(f => f.Type == "link")
            .Which;
        link.LinkUrl.Should().Be("https://example.com");
        link.LinkPreview!.Title.Should().Be("Example");
    }

    // A feature-flag service under which NO catalogue key is gated — every EvaluateAsync reports "no flag defined",
    // so the entitlement axis is always satisfied and these decoration tests exercise the opt-in path in isolation.
    private static IFeatureFlagService UngatedFlags()
    {
        IFeatureFlagService flags = Substitute.For<IFeatureFlagService>();
        flags
            .EvaluateAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new FeatureFlagEvaluation(false, false, null, null));
        return flags;
    }

    // The real EventBus (Infrastructure.Platform.Eventing), wired with ONLY ChatDecorationRulesCacheInvalidator as
    // its IEventHandler<ChannelConfigChangedEvent> — the exact production seam FeatureService.ToggleFeatureAsync
    // publishes through.
    private static EventBus BuildEventBus(ChatSharedSetCache sets, IApplicationDbContext db)
    {
        ServiceCollection services = new();
        services.AddSingleton(sets);
        services.AddSingleton(db);
        services.AddScoped<
            IEventHandler<ChannelConfigChangedEvent>,
            ChatDecorationRulesCacheInvalidator
        >();
        ServiceProvider provider = services.BuildServiceProvider();
        return new(
            provider,
            NullLogger<EventBus>.Instance,
            new(NullLogger<EventLogger>.Instance),
            Substitute.For<IChannelOnboardingGate>(),
            TimeProvider.System,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
        );
    }

    // The real emote-resolving chain (mirrors ChatMessageDecoratorTests.EmoteChain).
    private static IChatDecorationAdapter[] EmoteChain(ICacheService cache) =>
        [
            new ExplodeTextAdapter(),
            new ThirdPartyEmoteAdapter(ChatTestSets.Over(cache)),
            ChatTestSets.TwitchEmotes(ChatTestSets.Over(cache)),
            new ImplodeTextAdapter(),
        ];

    private static ChatMessageReceivedEvent Event(
        Guid channel,
        string text,
        bool isSubscriber = false
    ) =>
        new()
        {
            BroadcasterId = channel,
            MessageId = "m1",
            TwitchBroadcasterId = "123",
            UserId = "u1",
            UserDisplayName = "Stoney",
            UserLogin = "stoney_eagle",
            Message = text,
            Fragments = [new() { Type = "text", Text = text }],
            Badges = [],
            IsSubscriber = isSubscriber,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    private sealed class FakeCache : ICacheService
    {
        private readonly Dictionary<string, object?> _store = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.TryGetValue(key, out object? value) ? (T?)value : default);

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        )
        {
            _store[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.ContainsKey(key));
    }
}
