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

using System.Net;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Sandbox;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// Proves the per-execution host bridge (custom-code.md §3.1/§6.2): chat.send dispatches to the channel's Helix
/// chat provider with the tenant Guid (the guest only holds the Guid; the provider resolves the Twitch id);
/// economy.read reads the channel ledger for the trigger user; a granted-but-unwired capability resolves to a no-op.
/// </summary>
public sealed class ScriptHostBridgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000e001");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-00000000e0a2");

    private static ScriptHostBridge Build(
        IChatProvider? chat = null,
        ICurrencyAccountService? currency = null,
        IMusicService? music = null,
        IHttpClientFactory? http = null,
        IScriptStorageService? storage = null,
        ITtsDispatchService? tts = null,
        IWidgetService? widgets = null,
        IWidgetEventNotifier? overlay = null,
        IRewardService? rewards = null,
        IViewerAnalyticsService? analytics = null,
        ITtsConfigService? ttsConfig = null,
        IScheduledPipelineService? scheduler = null,
        IApplicationDbContext? db = null,
        ISevenTvUserPaintResolver? paintResolver = null,
        ScriptReplyTarget? replyTo = null,
        long? egressCap = null,
        ITwitchUsersApi? twitchUsers = null,
        IStreamStatsService? streamStats = null,
        IUserService? users = null,
        ITwitchBotIdentity? botIdentity = null,
        string? triggeringUserId = null,
        string triggeringPlatform = "twitch",
        int triggeringBits = 0
    ) =>
        BuildFor(
            Channel,
            chat,
            currency,
            music,
            http,
            storage,
            tts,
            widgets,
            overlay,
            rewards,
            analytics,
            ttsConfig,
            scheduler,
            db,
            paintResolver,
            replyTo,
            egressCap,
            twitchUsers,
            streamStats,
            users,
            botIdentity,
            triggeringUserId,
            triggeringPlatform,
            triggeringBits
        );

    // Same wiring, but bound to an arbitrary tenant — the tenant-isolation tests need a channel-B bridge.
    private static ScriptHostBridge BuildFor(
        Guid channel,
        IChatProvider? chat = null,
        ICurrencyAccountService? currency = null,
        IMusicService? music = null,
        IHttpClientFactory? http = null,
        IScriptStorageService? storage = null,
        ITtsDispatchService? tts = null,
        IWidgetService? widgets = null,
        IWidgetEventNotifier? overlay = null,
        IRewardService? rewards = null,
        IViewerAnalyticsService? analytics = null,
        ITtsConfigService? ttsConfig = null,
        IScheduledPipelineService? scheduler = null,
        IApplicationDbContext? db = null,
        ISevenTvUserPaintResolver? paintResolver = null,
        ScriptReplyTarget? replyTo = null,
        long? egressCap = null,
        ITwitchUsersApi? twitchUsers = null,
        IStreamStatsService? streamStats = null,
        IUserService? users = null,
        ITwitchBotIdentity? botIdentity = null,
        string? triggeringUserId = null,
        string triggeringPlatform = "twitch",
        int triggeringBits = 0
    )
    {
        IApplicationDbContext bridgeDb = db ?? ListingDb(channel, "example.com", "e.co");
        return new(
            channel,
            triggeringUserId ?? Viewer.ToString(),
            triggeringPlatform,
            replyTo,
            chat ?? Substitute.For<IChatProvider>(),
            currency ?? Substitute.For<ICurrencyAccountService>(),
            music ?? Substitute.For<IMusicService>(),
            http ?? Substitute.For<IHttpClientFactory>(),
            storage ?? Substitute.For<IScriptStorageService>(),
            tts ?? Substitute.For<ITtsDispatchService>(),
            widgets ?? Substitute.For<IWidgetService>(),
            overlay ?? Substitute.For<IWidgetEventNotifier>(),
            rewards ?? Substitute.For<IRewardService>(),
            analytics ?? Substitute.For<IViewerAnalyticsService>(),
            ttsConfig ?? Substitute.For<ITtsConfigService>(),
            scheduler ?? Substitute.For<IScheduledPipelineService>(),
            bridgeDb,
            paintResolver ?? Substitute.For<ISevenTvUserPaintResolver>(),
            Substitute.For<IOwnerActionService>(),
            twitchUsers ?? Substitute.For<ITwitchUsersApi>(),
            new MentionTargetResolver(bridgeDb),
            streamStats ?? Substitute.For<IStreamStatsService>(),
            egressCap,
            users: users,
            botIdentity: botIdentity,
            triggeringBits: triggeringBits
        );
    }

    // A database whose channel has these hosts on its enabled allowed-hosts list, so http.fetch may reach them.
    private static AuthDbContext ListingDb(Guid channel, params string[] hosts)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        foreach (string host in hosts)
            db.HttpEgressAllowlists.Add(
                new()
                {
                    BroadcasterId = channel,
                    Fqdn = host,
                    IsEnabled = true,
                }
            );
        db.SaveChanges();
        return db;
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
            );
    }

    [Fact]
    public async Task Chat_send_dispatches_to_the_chat_provider_with_the_tenant_guid()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        ScriptHostBridge bridge = Build(chat);

        string? result = bridge.Resolve("chat.send")(
            "chat.send",
            ["hello world"],
            CancellationToken.None
        );

        result.Should().BeNull();
        await chat.Received()
            .SendMessageAsync(Channel, "hello world", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Chat_reply_threads_under_the_chat_message_that_started_the_run()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(Channel, "msg-1", "thanks!", Arg.Any<CancellationToken>())
            .Returns(true);
        ScriptHostBridge bridge = Build(chat, replyTo: new ScriptReplyTarget("msg-1", "Bamo"));

        bridge.Resolve("chat.reply")("chat.reply", ["thanks!"], CancellationToken.None);

        await chat.Received(1)
            .SendReplyAsync(Channel, "msg-1", "thanks!", Arg.Any<CancellationToken>());
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task A_rejected_reply_still_reaches_the_viewer_with_a_mention()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(Channel, "msg-1", "thanks!", Arg.Any<CancellationToken>())
            .Returns(false);
        ScriptHostBridge bridge = Build(chat, replyTo: new ScriptReplyTarget("msg-1", "Bamo"));

        bridge.Resolve("chat.reply")("chat.reply", ["thanks!"], CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(Channel, "@Bamo thanks!", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Chat_reply_without_a_chat_message_sends_a_normal_line()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        ScriptHostBridge bridge = Build(chat);

        bridge.Resolve("chat.reply")("chat.reply", ["timer says hi"], CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(Channel, "timer says hi", Arg.Any<CancellationToken>());
        await chat.DidNotReceiveWithAnyArgs().SendReplyAsync(default, default!, default!);
    }

    [Fact]
    public async Task Chat_send_never_threads_even_when_a_chat_message_started_the_run()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        ScriptHostBridge bridge = Build(chat, replyTo: new ScriptReplyTarget("msg-1", "Bamo"));

        bridge.Resolve("chat.send")("chat.send", ["hello all"], CancellationToken.None);

        await chat.Received(1).SendMessageAsync(Channel, "hello all", Arg.Any<CancellationToken>());
        await chat.DidNotReceiveWithAnyArgs().SendReplyAsync(default, default!, default!);
    }

    [Fact]
    public void Economy_read_returns_the_trigger_users_balance()
    {
        ICurrencyAccountService currency = Substitute.For<ICurrencyAccountService>();
        currency
            .GetBalanceAsync(Channel, Viewer, Arg.Any<CancellationToken>())
            .Returns(Result.Success(500L));
        ScriptHostBridge bridge = Build(currency: currency);

        bridge
            .Resolve("economy.read")("economy.read", [], CancellationToken.None)
            .Should()
            .Be("500");
    }

    // A chat trigger hands the bridge the viewer's Twitch id, and scripts name targets by @login. Both must
    // reach the ledger as the viewer's internal id, or every chat-triggered balance read is 0.
    [Theory]
    [InlineData("bamo")]
    [InlineData("@bamo")]
    [InlineData("555001")]
    public async Task Economy_read_resolves_a_login_or_twitch_id_to_the_viewers_balance(
        string subject
    )
    {
        Guid bamo = Guid.Parse("0192a000-0000-7000-8000-00000000e0b1");
        AuthDbContext db = await SeedViewerAsync(bamo, "bamo", "555001");
        ICurrencyAccountService currency = Substitute.For<ICurrencyAccountService>();
        currency
            .GetBalanceAsync(Channel, bamo, Arg.Any<CancellationToken>())
            .Returns(Result.Success(1250L));

        Build(currency: currency, db: db)
            .Resolve("economy.read")("economy.read", [subject], CancellationToken.None)
            .Should()
            .Be("1250");
    }

    [Fact]
    public void Music_queue_enqueues_the_request_for_the_channel()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .RequestTrackAsync(
                Channel.ToString(),
                "lofi beats",
                Arg.Any<string?>(),
                0,
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(
                Result.Success(
                    new MusicTrack(
                        "spotify:track:abc",
                        "Lofi Beats",
                        "Artist",
                        null,
                        null,
                        0,
                        "spotify"
                    )
                )
            );
        ScriptHostBridge bridge = Build(music: music);

        // Matched only when the script asks as Everyone (level 0), so a role-limited service refuses it.
        bridge
            .Resolve("music.queue")("music.queue", ["lofi beats"], CancellationToken.None)
            .Should()
            .Be("true");
    }

    [Fact]
    public void Http_fetch_returns_the_capped_response_body()
    {
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory
            .CreateClient(EgressHttpClient.Name)
            .Returns(new HttpClient(new StubHandler("hello from the web")));
        ScriptHostBridge bridge = Build(http: factory);

        bridge
            .Resolve("http.fetch")(
                "http.fetch",
                ["https://example.com/data"],
                CancellationToken.None
            )
            .Should()
            .Be("hello from the web");
    }

    [Fact]
    public void Http_fetch_to_a_host_not_on_the_channels_list_is_refused_and_never_sent()
    {
        CountingHandler handler = new("secret");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        AuthDbContext db = ListingDb(Channel, "example.com");
        db.HttpEgressAllowlists.Add(
            new()
            {
                BroadcasterId = Channel,
                Fqdn = "off.example",
                IsEnabled = false,
            }
        );
        db.HttpEgressAllowlists.Add(
            new()
            {
                BroadcasterId = Guid.CreateVersion7(),
                Fqdn = "elsewhere.example",
                IsEnabled = true,
            }
        );
        db.SaveChanges();
        ScriptHostBridge bridge = Build(http: factory, db: db);
        HostImportDelegate fetch = bridge.Resolve("http.fetch");

        foreach (string url in RefusedUrls)
        {
            fetch("http.fetch", [url], CancellationToken.None).Should().BeNull();
            JObject error = JObject.Parse(
                bridge.Resolve(ScriptHostErrorCodes.LastErrorKey)(
                    "last.error",
                    [],
                    CancellationToken.None
                )!
            );
            error["code"]!.Value<string>().Should().Be(ScriptHostErrorCodes.Refused);
            error["message"]!.Value<string>().Should().Contain(new Uri(url).Host);
        }

        handler.Requests.Should().Be(0);
    }

    // Not listed at all; listed but switched off; listed on another channel.
    private static readonly string[] RefusedUrls =
    [
        "https://unlisted.example/a",
        "https://off.example/b",
        "https://elsewhere.example/c",
    ];

    [Fact]
    public void Http_fetch_to_a_listed_host_goes_out_whatever_the_case_of_the_saved_host()
    {
        CountingHandler handler = new("listed");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(
            http: factory,
            db: ListingDb(Channel, "API.Listed.example")
        );

        bridge
            .Resolve("http.fetch")(
                "http.fetch",
                ["https://api.listed.example/x"],
                CancellationToken.None
            )
            .Should()
            .Be("listed");
        handler.Requests.Should().Be(1);
    }

    [Fact]
    public void Http_fetch_over_the_egress_cap_is_refused_and_an_earlier_fetch_went_out()
    {
        CountingHandler handler = new("0123456789012345678901234567890123456789");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(http: factory, egressCap: 100);
        HostImportDelegate fetch = bridge.Resolve("http.fetch");

        string? first = fetch("http.fetch", ["https://e.co/a"], CancellationToken.None);
        string? second = fetch("http.fetch", ["https://e.co/b"], CancellationToken.None);

        first.Should().Be("0123456789012345678901234567890123456789");
        second.Should().BeNull();
        handler.Requests.Should().Be(2);
        JObject error = JObject.Parse(
            bridge.Resolve(ScriptHostErrorCodes.LastErrorKey)(
                "last.error",
                [],
                CancellationToken.None
            )!
        );
        error["code"]!.Value<string>().Should().Be(ScriptHostErrorCodes.LimitExceeded);
        error["message"]!.Value<string>().Should().Contain("100");
    }

    [Fact]
    public void Http_fetch_refuses_a_request_that_would_cross_the_cap_before_sending_it()
    {
        CountingHandler handler = new("0123456789");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(http: factory, egressCap: 10);

        string? body = bridge.Resolve("http.fetch")(
            "http.fetch",
            ["https://example.com/a-long-address-that-alone-is-over-the-cap"],
            CancellationToken.None
        );

        body.Should().BeNull();
        handler.Requests.Should().Be(0);
    }

    [Fact]
    public void Http_fetch_with_options_sends_the_method_headers_and_body_and_returns_any_status()
    {
        RecordingHandler handler = new(
            HttpStatusCode.NotFound,
            "{\"missing\":true}",
            ("x-trace", "abc")
        );
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(http: factory);
        string options = new JObject
        {
            ["method"] = "post",
            ["headers"] = new JArray(
                new JArray("content-type", "application/json"),
                new JArray("x-api-key", "k1")
            ),
            ["bodyBase64"] = Convert.ToBase64String("{\"a\":1}"u8.ToArray()),
        }.ToString();

        string? result = bridge.Resolve("http.fetch")(
            "http.fetch",
            ["https://example.com/items", options],
            CancellationToken.None
        );

        handler.Method.Should().Be("POST");
        handler
            .Headers.Should()
            .Contain("x-api-key: k1")
            .And.Contain("Content-Type: application/json");
        handler.Body.Should().Be("{\"a\":1}");
        JObject response = JObject.Parse(result!);
        response["status"]!.Value<int>().Should().Be(404);
        response["statusText"]!.Value<string>().Should().Be("Not Found");
        response["url"]!.Value<string>().Should().Be("https://example.com/items");
        response["headers"]!
            .Select(h => $"{h[0]}: {h[1]}")
            .Should()
            .Contain("x-trace: abc")
            .And.Contain("content-type: application/json; charset=utf-8");
        System
            .Text.Encoding.UTF8.GetString(
                Convert.FromBase64String(response["bodyBase64"]!.Value<string>()!)
            )
            .Should()
            .Be("{\"missing\":true}");
    }

    [Fact]
    public void Http_fetch_with_a_body_on_get_is_refused_before_sending()
    {
        RecordingHandler handler = new(HttpStatusCode.OK, "");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(http: factory);
        string options = new JObject
        {
            ["method"] = "GET",
            ["headers"] = new JArray(),
            ["bodyBase64"] = Convert.ToBase64String("x"u8.ToArray()),
        }.ToString();

        string? result = bridge.Resolve("http.fetch")(
            "http.fetch",
            ["https://example.com/", options],
            CancellationToken.None
        );

        result.Should().BeNull();
        handler.Method.Should().BeNull();
        JObject error = JObject.Parse(
            bridge.Resolve(ScriptHostErrorCodes.LastErrorKey)(
                "last.error",
                [],
                CancellationToken.None
            )!
        );
        error["code"]!.Value<string>().Should().Be(ScriptHostErrorCodes.InvalidArgument);
        error["message"]!.Value<string>().Should().Contain("GET");
    }

    [Fact]
    public void Http_fetch_counts_the_request_body_against_the_egress_cap()
    {
        RecordingHandler handler = new(HttpStatusCode.OK, "");
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(EgressHttpClient.Name).Returns(new HttpClient(handler));
        ScriptHostBridge bridge = Build(http: factory, egressCap: 100);
        string options = new JObject
        {
            ["method"] = "PUT",
            ["headers"] = new JArray(),
            ["bodyBase64"] = Convert.ToBase64String(new byte[200]),
        }.ToString();

        string? result = bridge.Resolve("http.fetch")(
            "http.fetch",
            ["https://e.co/", options],
            CancellationToken.None
        );

        result.Should().BeNull();
        handler.Method.Should().BeNull();
    }

    private sealed class RecordingHandler(
        HttpStatusCode status,
        string body,
        params (string Name, string Value)[] headers
    ) : HttpMessageHandler
    {
        public string? Method { get; private set; }
        public List<string> Headers { get; } = [];
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Method = request.Method.Method;
            foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
                Headers.Add($"{header.Key}: {string.Join(", ", header.Value)}");
            if (request.Content is not null)
            {
                foreach (
                    KeyValuePair<string, IEnumerable<string>> header in request.Content.Headers
                )
                    Headers.Add($"{header.Key}: {string.Join(", ", header.Value)}");
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            HttpResponseMessage response = new(status) { Content = new StringContent(body) };
            response.Content.Headers.ContentType = new("application/json") { CharSet = "utf-8" };
            foreach ((string name, string value) in headers)
                response.Headers.TryAddWithoutValidation(name, value);
            return response;
        }
    }

    private sealed class CountingHandler(string body) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
            );
        }
    }

    [Fact]
    public void Http_fetch_rejects_a_non_https_url()
    {
        Build()
            .Resolve("http.fetch")("http.fetch", ["http://example.com"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public void Music_now_playing_returns_the_current_track_snapshot()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    TrackName: "Money for Nothing",
                    Artist: "Dire Straits",
                    Album: "Brothers in Arms",
                    ImageUrl: null,
                    DurationMs: 502000,
                    ProgressMs: 61000,
                    IsPlaying: true,
                    Volume: 70,
                    RequestedBy: "viewer42",
                    Provider: "spotify"
                )
            );
        ScriptHostBridge bridge = Build(music: music);

        string? json = bridge.Resolve("music.nowPlaying")(
            "music.nowPlaying",
            [],
            CancellationToken.None
        );

        JObject track = JObject.Parse(json!);
        track["track"]!.Value<string>().Should().Be("Money for Nothing");
        track["artist"]!.Value<string>().Should().Be("Dire Straits");
        track["isPlaying"]!.Value<bool>().Should().BeTrue();
        track["provider"]!.Value<string>().Should().Be("spotify");
    }

    [Fact]
    public void Music_now_playing_returns_null_when_nothing_is_playing()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns((NowPlaying?)null);

        Build(music: music)
            .Resolve("music.nowPlaying")("music.nowPlaying", [], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task User_get_returns_the_trigger_users_public_profile_without_pii()
    {
        // user.get resolves the viewer row (login / twitch id / guid) — the same converger the other
        // caps use — so a seeded trigger user comes back as a PII-free public profile.
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Viewer,
                Username = "cooluser",
                UsernameNormalized = "COOLUSER",
                DisplayName = "CoolUser",
                TwitchUserId = "555900",
                ProfileImageUrl = "https://cdn.twitch.tv/cooluser.png",
            }
        );
        await db.SaveChangesAsync();

        string? json = Build(db: db).Resolve("user.get")("user.get", [], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile["displayName"]!.Value<string>().Should().Be("CoolUser");
        profile["username"]!.Value<string>().Should().Be("cooluser");
        profile["avatarUrl"]!.Value<string>().Should().Be("https://cdn.twitch.tv/cooluser.png");
        profile.Should().NotContainKey("email"); // PII is withheld from scripts
    }

    [Fact]
    public async Task User_get_resolves_a_display_name_target_to_the_user_with_that_login()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Guid.Parse("0192a000-0000-7000-8000-00000000e0ca"),
                Username = "keiraravt",
                UsernameNormalized = "KEIRARAVT",
                DisplayName = "케이라라",
                TwitchUserId = "555902",
            }
        );
        await db.SaveChangesAsync();

        string? json = Build(db: db)
            .Resolve("user.get")("user.get", ["@케이라라"], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile["username"]!.Value<string>().Should().Be("keiraravt");
        profile["displayName"]!.Value<string>().Should().Be("케이라라");
    }

    [Fact]
    public async Task User_get_resolves_an_at_mention_target_by_login()
    {
        // The common script shape: !stats @someone. A login arg (with or without @) must resolve —
        // this is the fix for the Guid-only lookup that made every targeting script miss its target.
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0c9"),
            "targetlogin",
            "555901"
        );

        string? json = Build(db: db)
            .Resolve("user.get")("user.get", ["@targetlogin"], CancellationToken.None);

        JObject.Parse(json!)["username"]!.Value<string>().Should().Be("targetlogin");
    }

    [Fact]
    public void User_get_returns_null_when_the_user_is_not_found()
    {
        Build()
            .Resolve("user.get")("user.get", ["@nobody"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task User_get_includes_the_flattened_7tv_paint_when_the_resolver_returns_one()
    {
        // SoraRiku312 / image paint 01JEY00EDNVW20AWX2NPG4HTNF — one of the real 7TV fixture subjects
        // (SevenTvUserPaintResolverParseTests carries the live shapes; this stubs the SAME flattened contract).
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0d1"),
            "sorariku312",
            "555910"
        );
        ChatPaint paint = new()
        {
            Id = "01JEY00EDNVW20AWX2NPG4HTNF",
            Name = "Sora's Image Paint",
            BackgroundImage = "url(https://cdn.7tv.app/paint/sora.png)",
            Color = "#ff66aa",
            TextShadow = "0 0 4px #ff66aa",
            IsImageOnly = true,
        };
        ISevenTvUserPaintResolver resolver = Substitute.For<ISevenTvUserPaintResolver>();
        resolver.ResolveAsync("555910", Arg.Any<CancellationToken>()).Returns(paint);

        string? json = Build(db: db, paintResolver: resolver)
            .Resolve("user.get")("user.get", ["@sorariku312"], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile.Should().ContainKey("paint");
        JObject paintJson = (JObject)profile["paint"]!;
        paintJson["backgroundImage"]!
            .Value<string>()
            .Should()
            .Be("url(https://cdn.7tv.app/paint/sora.png)");
        paintJson["color"]!.Value<string>().Should().Be("#ff66aa");
        paintJson["textShadow"]!.Value<string>().Should().Be("0 0 4px #ff66aa");
        paintJson["isImageOnly"]!.Value<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task User_get_omits_the_paint_field_entirely_when_the_viewer_wears_none()
    {
        // LunaPlink — real subject, no paint stubbed: the resolver returns null (its honest "wears none" /
        // "7TV doesn't know them" answer), and the profile JSON must carry NO `paint` key — not `"paint":null`.
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0d2"),
            "lunaplink",
            "555911"
        );
        ISevenTvUserPaintResolver resolver = Substitute.For<ISevenTvUserPaintResolver>();
        resolver.ResolveAsync("555911", Arg.Any<CancellationToken>()).Returns((ChatPaint?)null);

        string? json = Build(db: db, paintResolver: resolver)
            .Resolve("user.get")("user.get", ["@lunaplink"], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile.Should().NotContainKey("paint");
    }

    [Fact]
    public void A_granted_but_unwired_capability_is_a_noop()
    {
        Build()
            .Resolve("moderation.timeout")("moderation.timeout", ["user"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    // ── storage.* — real service over a shared in-memory store (persistence proven, not mocked) ──

    private static ScriptStorageService Storage(string dbName) =>
        new(AuthTestBuilder.NewContext(dbName));

    [Fact]
    public void Storage_set_then_get_round_trips_across_bridge_instances_on_the_same_db()
    {
        string dbName = Guid.NewGuid().ToString();

        ScriptHostBridge writer = Build(storage: Storage(dbName));
        writer
            .Resolve("storage.set")(
                "storage.set",
                ["feather.holder", "nomz_viewer"],
                CancellationToken.None
            )
            .Should()
            .Be("ok");

        // A fresh bridge over a fresh context on the SAME backing store — the analogue of the next run.
        ScriptHostBridge reader = Build(storage: Storage(dbName));
        reader
            .Resolve("storage.get")("storage.get", ["feather.holder"], CancellationToken.None)
            .Should()
            .Be("nomz_viewer");
    }

    [Fact]
    public void Storage_is_tenant_isolated_channel_b_cannot_read_channel_a()
    {
        string dbName = Guid.NewGuid().ToString();
        Guid channelB = Guid.Parse("0192a000-0000-7000-8000-00000000e0b1");

        Build(storage: Storage(dbName))
            .Resolve("storage.set")("storage.set", ["secret", "a-only"], CancellationToken.None)
            .Should()
            .Be("ok");

        BuildFor(channelB, storage: Storage(dbName))
            .Resolve("storage.get")("storage.get", ["secret"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public void Storage_set_rejects_a_value_over_the_64kb_cap_and_writes_nothing()
    {
        string dbName = Guid.NewGuid().ToString();
        string oversized = new('x', 64 * 1024 + 1);

        ScriptHostBridge bridge = Build(storage: Storage(dbName));
        bridge
            .Resolve("storage.set")("storage.set", ["big", oversized], CancellationToken.None)
            .Should()
            .BeNull();
        bridge
            .Resolve("storage.get")("storage.get", ["big"], CancellationToken.None)
            .Should()
            .BeNull("the over-cap write must not have persisted anything");
    }

    [Fact]
    public async Task Storage_set_rejects_the_201st_key_but_still_updates_an_existing_key()
    {
        string dbName = Guid.NewGuid().ToString();
        ScriptStorageService service = Storage(dbName);
        for (int i = 0; i < 200; i++)
            (await service.SetAsync(Channel, $"k{i}", "v")).IsSuccess.Should().BeTrue();

        ScriptHostBridge bridge = Build(storage: Storage(dbName));
        bridge
            .Resolve("storage.set")("storage.set", ["k-new", "v"], CancellationToken.None)
            .Should()
            .BeNull("the channel is at its 200-key cap");
        bridge
            .Resolve("storage.set")("storage.set", ["k5", "rewritten"], CancellationToken.None)
            .Should()
            .Be("ok", "rewriting an existing key never counts against the cap");
        bridge
            .Resolve("storage.get")("storage.get", ["k5"], CancellationToken.None)
            .Should()
            .Be("rewritten");
    }

    [Fact]
    public void Storage_list_filters_by_prefix_and_delete_removes_the_key()
    {
        string dbName = Guid.NewGuid().ToString();
        ScriptHostBridge bridge = Build(storage: Storage(dbName));
        bridge.Resolve("storage.set")("storage.set", ["todo.1", "a"], CancellationToken.None);
        bridge.Resolve("storage.set")("storage.set", ["todo.2", "b"], CancellationToken.None);
        bridge.Resolve("storage.set")("storage.set", ["voice.swap", "c"], CancellationToken.None);

        string? listed = bridge.Resolve("storage.list")(
            "storage.list",
            ["todo."],
            CancellationToken.None
        );
        JArray keys = JArray.Parse(listed!);
        keys.Select(k => k.Value<string>()).Should().BeEquivalentTo("todo.1", "todo.2");

        bridge
            .Resolve("storage.delete")("storage.delete", ["todo.1"], CancellationToken.None)
            .Should()
            .Be("ok");
        bridge
            .Resolve("storage.get")("storage.get", ["todo.1"], CancellationToken.None)
            .Should()
            .BeNull();
        // The other keys are untouched.
        bridge
            .Resolve("storage.get")("storage.get", ["todo.2"], CancellationToken.None)
            .Should()
            .Be("b");
    }

    // ── tts.speak ──

    [Fact]
    public void Tts_speak_dispatches_the_resolved_text_and_voice_and_returns_the_outcome_json()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        VoiceId: "en-US-Aria",
                        Provider: "azure",
                        CharacterCount: 12,
                        DurationMs: 900,
                        PlaybackUrl: null
                    )
                )
            );

        string? json = Build(tts: tts)
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello stream", "en-US-Aria"],
                CancellationToken.None
            );

        JObject outcome = JObject.Parse(json!);
        outcome["voiceId"]!.Value<string>().Should().Be("en-US-Aria");
        outcome["characterCount"]!.Value<int>().Should().Be(12);
        // A script pairing tts.speak with chat.send needs this to hold the message back until the line is
        // actually spoken (NomNomz.time.sleep(result.durationMs)) — previously dropped from the JSON entirely.
        outcome["durationMs"]!.Value<int>().Should().Be(900);

        // The dispatch request mirrors PlayTtsAction's shape: this tenant, pipeline-style requester.
        seen.Should().NotBeNull();
        seen!.BroadcasterId.Should().Be(Channel);
        seen.RequestedByUserId.Should().Be(Guid.Empty);
        seen.RequestedByTwitchUserId.Should().Be(Viewer.ToString());
        seen.Text.Should().Be("hello stream");
        seen.VoiceIdOverride.Should().Be("en-US-Aria");
        seen.BitsAmount.Should().Be(0);
        seen.CommunityStanding.Should().Be("viewer");
    }

    [Fact]
    public void Tts_speak_carries_the_bits_of_the_triggering_viewer_to_the_speech_gate()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TtsDispatchOutcome>("TTS is disabled.", "FORBIDDEN"));

        Build(tts: tts, triggeringBits: 500)
            .Resolve("tts.speak")("tts.speak", ["hello"], CancellationToken.None);

        seen!.BitsAmount.Should().Be(500);
    }

    [Theory]
    [InlineData("twitch", false)]
    [InlineData("youtube", true)]
    [InlineData("kick", true)]
    public void Tts_speak_marks_an_amount_from_another_platform_as_money(
        string platform,
        bool paidInMoney
    )
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TtsDispatchOutcome>("TTS is disabled.", "FORBIDDEN"));

        Build(tts: tts, triggeringPlatform: platform, triggeringBits: 550)
            .Resolve("tts.speak")("tts.speak", ["hello"], CancellationToken.None);

        seen.Should().NotBeNull();
        seen?.PaidInMoney.Should().Be(paidInMoney);
    }

    [Fact]
    public void Tts_speak_returns_null_when_the_gate_refuses()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TtsDispatchOutcome>("TTS is disabled.", "FORBIDDEN"));

        Build(tts: tts)
            .Resolve("tts.speak")("tts.speak", ["hello"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    // A script casting a joke curse (e.g. !curse -> an "evil wizard" voice) needs a per-utterance prosody
    // override that never touches the channel's persisted TTS config — proves the 3rd/4th args actually reach
    // TtsSpeakRequest.RatePercent/PitchPercent, not just that the call didn't throw.
    [Fact]
    public void Tts_speak_carries_a_rate_and_pitch_override_through_to_the_dispatch_request()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        VoiceId: "en-US-ChristopherNeural",
                        Provider: "edge",
                        CharacterCount: 20,
                        DurationMs: 1500,
                        PlaybackUrl: null
                    )
                )
            );

        Build(tts: tts)
            .Resolve("tts.speak")(
                "tts.speak",
                ["Beware, mortal!", "en-US-ChristopherNeural", "-20", "-15"],
                CancellationToken.None
            );

        seen.Should().NotBeNull();
        seen!.VoiceIdOverride.Should().Be("en-US-ChristopherNeural");
        seen.RatePercent.Should().Be(-20);
        seen.PitchPercent.Should().Be(-15);
    }

    // Absent/blank rate+pitch args (the pre-existing 1-arg/2-arg call shapes) must resolve to null, i.e. the
    // provider's own default — not zero, and not an exception.
    [Fact]
    public void Tts_speak_leaves_rate_and_pitch_null_when_the_args_are_absent()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        VoiceId: "en-US-Aria",
                        Provider: "edge",
                        CharacterCount: 5,
                        DurationMs: 400,
                        PlaybackUrl: null
                    )
                )
            );

        Build(tts: tts)
            .Resolve("tts.speak")("tts.speak", ["hello", "en-US-Aria"], CancellationToken.None);

        seen.Should().NotBeNull();
        seen!.RatePercent.Should().BeNull();
        seen.PitchPercent.Should().BeNull();
    }

    // JavaScript's String(NaN) and String(Infinity) parse as doubles; they must count as no override, the way
    // any other bad value does, so the provider never receives "NaN%".
    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    public void Tts_speak_treats_a_rate_or_pitch_that_is_not_a_finite_number_as_absent(
        string notFinite
    )
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        TtsSpeakRequest? seen = null;
        tts.RequestSpeakAsync(Arg.Do<TtsSpeakRequest>(r => seen = r), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        VoiceId: "en-US-Aria",
                        Provider: "edge",
                        CharacterCount: 5,
                        DurationMs: 400,
                        PlaybackUrl: null
                    )
                )
            );

        Build(tts: tts)
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello", "en-US-Aria", notFinite, notFinite],
                CancellationToken.None
            );

        seen.Should().NotBeNull();
        seen!.RatePercent.Should().BeNull();
        seen.PitchPercent.Should().BeNull();
    }

    // ── widget.emit ──

    private static readonly Guid WidgetId = Guid.Parse("0192a000-0000-7000-8000-00000000e0c1");

    private static WidgetDetail Widget(
        bool enabled = true,
        string name = "Alert Box",
        bool attached = true
    ) =>
        new(
            Id: WidgetId,
            Name: name,
            Description: null,
            Framework: "vue",
            Source: "custom",
            IsEnabled: enabled,
            OverlayUrl: null,
            ActiveVersionId: null,
            GalleryItemId: null,
            Settings: new(),
            EventSubscriptions: [],
            LastRuntimeError: null,
            LastRanAt: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow,
            GalleryUpdateAvailable: false,
            IsAttached: attached,
            IsCustomized: false
        );

    [Fact]
    public async Task Widget_emit_pushes_the_event_with_normalized_clr_data()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetAsync(Channel.ToString(), WidgetId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Widget()));
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();
        object? pushed = null;
        overlay
            .SendWidgetEventAsync(
                Channel,
                WidgetId,
                "confetti",
                Arg.Do<object?>(d => pushed = d),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.CompletedTask);

        string? result = Build(widgets: widgets, overlay: overlay)
            .Resolve("widget.emit")(
                "widget.emit",
                [WidgetId.ToString(), "confetti", "{\"count\":5,\"label\":\"gg\",\"big\":true}"],
                CancellationToken.None
            );

        result.Should().Be("ok");
        await overlay
            .Received(1)
            .SendWidgetEventAsync(
                Channel,
                WidgetId,
                "confetti",
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            );
        // JsonElement is normalized to a plain CLR graph (hub-transport-safe), values intact.
        Dictionary<string, object?> data = pushed
            .Should()
            .BeOfType<Dictionary<string, object?>>()
            .Subject;
        data["count"].Should().Be(5L);
        data["label"].Should().Be("gg");
        data["big"].Should().Be(true);
    }

    [Fact]
    public async Task Widget_emit_resolves_the_widget_by_case_insensitive_name()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .ListAsync(
                Channel.ToString(),
                Arg.Any<PaginationParams>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new PagedList<WidgetDetail>([Widget()], 1, 100, 1)));
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();

        string? result = Build(widgets: widgets, overlay: overlay)
            .Resolve("widget.emit")("widget.emit", ["alert box", "ping"], CancellationToken.None);

        result.Should().Be("ok");
        await overlay
            .Received(1)
            .SendWidgetEventAsync(
                Channel,
                WidgetId,
                "ping",
                Arg.Is<object?>(d => d == null),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Widget_emit_refuses_an_unknown_widget_without_pushing()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<WidgetDetail>("Widget not found.", "NOT_FOUND"));
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();

        Build(widgets: widgets, overlay: overlay)
            .Resolve("widget.emit")(
                "widget.emit",
                [WidgetId.ToString(), "confetti"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        await overlay
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Widget_emit_refuses_a_disabled_widget_without_pushing()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetAsync(Channel.ToString(), WidgetId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Widget(enabled: false)));
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();

        Build(widgets: widgets, overlay: overlay)
            .Resolve("widget.emit")(
                "widget.emit",
                [WidgetId.ToString(), "confetti"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        await overlay
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Widget_emit_refuses_a_widget_no_browser_source_has_open_without_pushing()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetAsync(Channel.ToString(), WidgetId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Widget(attached: false)));
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();
        ScriptHostBridge bridge = Build(widgets: widgets, overlay: overlay);

        bridge
            .Resolve("widget.emit")(
                "widget.emit",
                [WidgetId.ToString(), "confetti"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        bridge
            .Resolve("last.error")("last.error", [], CancellationToken.None)
            .Should()
            .Contain("refused")
            .And.Contain("Alert Box")
            .And.Contain("no browser source");
        await overlay
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);
    }

    // ── reward.get / reward.update ──

    private static readonly Guid RewardId = Guid.Parse("0192a000-0000-7000-8000-00000000e0d1");

    private static RewardDetail Reward(bool manageable = true, string title = "Lucky Feather") =>
        new(
            Id: RewardId.ToString(),
            Title: title,
            Prompt: "Steal the feather",
            Response: null,
            Cost: 500,
            IsEnabled: true,
            IsManageable: manageable,
            IsUserInputRequired: false,
            IsPaused: false,
            IsOnTwitch: true,
            IsMigrationPending: false,
            BackgroundColor: null,
            ImageUrl: null,
            MaxPerStream: null,
            MaxPerUserPerStream: null,
            GlobalCooldownSeconds: null,
            TimerDurationSeconds: null,
            PipelineId: null,
            Target: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow
        );

    [Fact]
    public void Reward_get_resolves_by_title_and_returns_the_public_projection()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .ListAsync(
                Channel.ToString(),
                Arg.Any<PaginationParams>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new PagedList<RewardDetail>([Reward()], 1, 100, 1)));

        string? json = Build(rewards: rewards)
            .Resolve("reward.get")("reward.get", ["lucky feather"], CancellationToken.None);

        JObject reward = JObject.Parse(json!);
        reward["id"]!.Value<string>().Should().Be(RewardId.ToString());
        reward["title"]!.Value<string>().Should().Be("Lucky Feather");
        reward["cost"]!.Value<int>().Should().Be(500);
        reward["prompt"]!.Value<string>().Should().Be("Steal the feather");
        reward["isEnabled"]!.Value<bool>().Should().BeTrue();
        reward["isPaused"]!.Value<bool>().Should().BeFalse();
    }

    [Fact]
    public void Reward_get_returns_null_for_an_unknown_reward()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<RewardDetail>("Reward not found.", "NOT_FOUND"));

        Build(rewards: rewards)
            .Resolve("reward.get")("reward.get", [RewardId.ToString()], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task Reward_update_patches_cost_and_title_through_the_rewards_service()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .GetAsync(Channel.ToString(), RewardId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Reward()));
        UpdateRewardRequest? seen = null;
        rewards
            .UpdateAsync(
                Channel.ToString(),
                RewardId.ToString(),
                Arg.Do<UpdateRewardRequest>(r => seen = r),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Reward()));

        string? result = Build(rewards: rewards)
            .Resolve("reward.update")(
                "reward.update",
                [RewardId.ToString(), "{\"cost\":750,\"title\":\"Luckier Feather\"}"],
                CancellationToken.None
            );

        result.Should().Be("ok");
        // The service (the Helix-synced dashboard path) received exactly the declared patch, nothing more.
        seen.Should().NotBeNull();
        seen!.Cost.Should().Be(750);
        seen.Title.Should().Be("Luckier Feather");
        seen.Prompt.Should().BeNull();
        seen.IsEnabled.Should().BeNull();
        seen.IsPaused.Should().BeNull();
        await rewards
            .Received(1)
            .UpdateAsync(
                Channel.ToString(),
                RewardId.ToString(),
                Arg.Any<UpdateRewardRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Reward_update_refuses_a_non_manageable_reward_without_calling_update()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .GetAsync(Channel.ToString(), RewardId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Reward(manageable: false)));

        Build(rewards: rewards)
            .Resolve("reward.update")(
                "reward.update",
                [RewardId.ToString(), "{\"cost\":750}"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        await rewards.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);
    }

    [Fact]
    public async Task Reward_update_returns_null_for_an_unknown_reward()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<RewardDetail>("Reward not found.", "NOT_FOUND"));

        Build(rewards: rewards)
            .Resolve("reward.update")(
                "reward.update",
                [RewardId.ToString(), "{\"cost\":750}"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        await rewards.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);
    }

    // ─── stats.stream ─────────────────────────────────────────────────────────

    [Fact]
    public void Stats_stream_asks_for_the_csv_keys_and_returns_the_stream_window_plus_only_those_metrics()
    {
        IStreamStatsService streamStats = Substitute.For<IStreamStatsService>();
        streamStats
            .GetAsync(
                Channel,
                "s1",
                Arg.Is<IReadOnlyCollection<string>>(k =>
                    k.SequenceEqual(new[] { "followers", "bits" })
                ),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new StreamStatsDto
                    {
                        Stream = new() { Id = "s1" },
                        Followers = 4,
                    }
                )
            );

        string? json = Build(streamStats: streamStats)
            .Resolve("stats.stream")(
                "stats.stream",
                ["followers, bits", "s1"],
                CancellationToken.None
            );

        JObject stats = JObject.Parse(json!);
        stats.Value<long>("followers").Should().Be(4);
        stats["stream"]!.Value<string>("id").Should().Be("s1");
        stats.Properties().Select(p => p.Name).Should().BeEquivalentTo("stream", "followers");
    }

    [Fact]
    public void Stats_stream_hands_a_failed_read_to_the_script_as_an_error_not_as_data()
    {
        IStreamStatsService streamStats = Substitute.For<IStreamStatsService>();
        streamStats
            .GetAsync(
                Channel,
                null,
                Arg.Any<IReadOnlyCollection<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<StreamStatsDto>("Unknown stream metric 'nope'.", "VALIDATION_FAILED")
            );

        ScriptHostBridge bridge = Build(streamStats: streamStats);
        string? json = bridge.Resolve("stats.stream")(
            "stats.stream",
            ["nope"],
            CancellationToken.None
        );

        json.Should().BeNull("a failed read is no data; the error is read through last.error");
        string? error = bridge.Resolve("last.error")("last.error", [], CancellationToken.None);
        error.Should().Contain("nope");
    }

    // ─── stats.viewer ─────────────────────────────────────────────────────────

    private static async Task<AuthDbContext> SeedViewerAsync(
        Guid userId,
        string login,
        string twitchId
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = userId,
                Username = login,
                UsernameNormalized = login.ToUpperInvariant(),
                DisplayName = login,
                TwitchUserId = twitchId,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Stats_viewer_resolves_a_login_and_returns_the_exact_profile_numbers()
    {
        Guid bamo = Guid.Parse("0192a000-0000-7000-8000-00000000e0b1");
        AuthDbContext db = await SeedViewerAsync(bamo, "bamo", "555001");
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        analytics
            .GetProfileAsync(Channel, bamo, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new ViewerProfileDto(
                        ViewerUserId: bamo,
                        ViewerTwitchUserId: "555001",
                        DisplayName: "bamo",
                        FirstSeenAt: new DateTime(2026, 1, 5),
                        LastSeenAt: new DateTime(2026, 7, 1),
                        TotalWatchSeconds: 7200,
                        TotalMessages: 420,
                        TotalCommandsUsed: 12,
                        TotalRedemptions: 3,
                        TotalSongRequests: 9,
                        IsFollower: true,
                        IsSubscriber: false,
                        SubTier: null,
                        IsAnalyticsOptedOut: false
                    )
                )
            );

        string? json = Build(analytics: analytics, db: db)
            .Resolve("stats.viewer")("stats.viewer", ["bamo"], CancellationToken.None);

        JObject stats = JObject.Parse(json!);
        stats.Value<long>("messages").Should().Be(420);
        stats.Value<long>("watchtimeSeconds").Should().Be(7200);
        stats.Value<string?>("firstSeen").Should().Be("2026-01-05");
        stats.Value<long>("redemptions").Should().Be(3);
        stats.Value<long>("songRequests").Should().Be(9);
    }

    [Fact]
    public async Task Stats_viewer_defaults_to_the_triggering_user()
    {
        AuthDbContext db = await SeedViewerAsync(Viewer, "trigger", "555002");
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        analytics
            .GetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ViewerProfileDto>("never seen", "NOT_FOUND"));

        Build(analytics: analytics, db: db)
            .Resolve("stats.viewer")("stats.viewer", [], CancellationToken.None);

        // The trigger user's Guid (host-supplied) is what reaches the analytics read — never a guest value.
        await analytics.Received(1).GetProfileAsync(Channel, Viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Stats_viewer_returns_honest_zeros_for_a_never_seen_viewer()
    {
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();

        string? json = Build(analytics: analytics)
            .Resolve("stats.viewer")("stats.viewer", ["ghost_viewer"], CancellationToken.None);

        JObject stats = JObject.Parse(json!);
        stats.Value<long>("messages").Should().Be(0);
        stats.Value<long>("watchtimeSeconds").Should().Be(0);
        stats["firstSeen"]!.Type.Should().Be(JTokenType.Null);
        stats.Value<long>("redemptions").Should().Be(0);
        stats.Value<long>("songRequests").Should().Be(0);
        // No resolvable viewer → the analytics service is never asked (nothing to ask about).
        await analytics.DidNotReceiveWithAnyArgs().GetProfileAsync(default, default);
    }

    // ─── tts.voice.get / tts.voice.set ────────────────────────────────────────

    private static TtsVoiceDto Voice(string id, string displayName) =>
        new(
            Id: id,
            Name: id,
            DisplayName: displayName,
            Locale: "en-GB",
            Gender: "Female",
            Provider: "azure",
            IsDefault: false,
            Accent: "british",
            Age: null,
            Styles: [],
            Tags: [],
            Description: null,
            PreviewUrl: null
        );

    [Fact]
    public async Task Tts_voice_get_returns_the_assignment_with_its_catalogue_display_name()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b2"),
            "bamo",
            "555003"
        );
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .GetUserVoiceAsync(Channel, "twitch", "555003", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new UserTtsVoiceDto("555003", "en-GB-Sonia")));
        ttsConfig
            .SearchVoicesAsync(Arg.Any<TtsVoiceQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new PagedList<TtsVoiceDto>([Voice("en-GB-Sonia", "Sonia (British)")], 1, 10, 1)
                )
            );

        string? json = Build(ttsConfig: ttsConfig, db: db)
            .Resolve("tts.voice.get")("tts.voice.get", ["bamo"], CancellationToken.None);

        JObject voice = JObject.Parse(json!);
        voice.Value<string>("voiceId").Should().Be("en-GB-Sonia");
        voice.Value<string>("displayName").Should().Be("Sonia (British)");
    }

    [Fact]
    public async Task Tts_voice_get_returns_null_when_the_viewer_uses_the_channel_default()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b3"),
            "bamo",
            "555004"
        );
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .GetUserVoiceAsync(Channel, "twitch", "555004", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<UserTtsVoiceDto>("No voice assigned.", "NOT_FOUND"));

        Build(ttsConfig: ttsConfig, db: db)
            .Resolve("tts.voice.get")("tts.voice.get", ["bamo"], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task Tts_voice_set_assigns_through_the_validating_service()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b4"),
            "bamo",
            "555005"
        );
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .SetUserVoiceAsync(
                Channel,
                "twitch",
                "555005",
                Arg.Any<SetUserVoiceDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new UserTtsVoiceDto("555005", "en-GB-Sonia")));

        Build(ttsConfig: ttsConfig, db: db)
            .Resolve("tts.voice.set")(
                "tts.voice.set",
                ["bamo", "en-GB-Sonia"],
                CancellationToken.None
            )
            .Should()
            .Be("ok");

        // The service is the ONE assignment path — it validates the voice against the catalogue.
        await ttsConfig
            .Received(1)
            .SetUserVoiceAsync(
                Channel,
                "twitch",
                "555005",
                Arg.Is<SetUserVoiceDto>(r => r.VoiceId == "en-GB-Sonia"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Tts_voice_set_with_an_empty_voice_clears_back_to_the_channel_default()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b5"),
            "bamo",
            "555006"
        );
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .ClearUserVoiceAsync(Channel, "twitch", "555006", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        Build(ttsConfig: ttsConfig, db: db)
            .Resolve("tts.voice.set")("tts.voice.set", ["bamo", ""], CancellationToken.None)
            .Should()
            .Be("ok");

        await ttsConfig
            .Received(1)
            .ClearUserVoiceAsync(Channel, "twitch", "555006", Arg.Any<CancellationToken>());
        await ttsConfig
            .DidNotReceiveWithAnyArgs()
            .SetUserVoiceAsync(default, default!, default!, default!);
    }

    [Fact]
    public async Task Tts_voice_set_fails_closed_when_the_catalogue_rejects_the_voice()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b6"),
            "bamo",
            "555007"
        );
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .SetUserVoiceAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<SetUserVoiceDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<UserTtsVoiceDto>("Voice not found.", "NOT_FOUND"));

        Build(ttsConfig: ttsConfig, db: db)
            .Resolve("tts.voice.set")(
                "tts.voice.set",
                ["bamo", "not-a-voice"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task Tts_voice_set_is_scoped_to_the_bridges_own_tenant()
    {
        // Channel-B bridge, numeric platform id (digit fallback — no persisted user needed): the write must
        // carry channel B, never another tenant's Guid, and never a guest-forged one.
        Guid channelB = Guid.Parse("0192a000-0000-7000-8000-00000000e0c9");
        ITtsConfigService ttsConfig = Substitute.For<ITtsConfigService>();
        ttsConfig
            .SetUserVoiceAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<SetUserVoiceDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new UserTtsVoiceDto("777", "en-GB-Sonia")));

        BuildFor(channelB, ttsConfig: ttsConfig)
            .Resolve("tts.voice.set")(
                "tts.voice.set",
                ["777", "en-GB-Sonia"],
                CancellationToken.None
            )
            .Should()
            .Be("ok");

        await ttsConfig
            .Received(1)
            .SetUserVoiceAsync(
                channelB,
                "twitch",
                "777",
                Arg.Any<SetUserVoiceDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    // ─── schedule.pipeline ────────────────────────────────────────────────────

    private static ScheduledPipelineTaskDto ScheduledDto() =>
        new(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0f1"),
            Guid.Parse("0192a000-0000-7000-8000-00000000e0f2"),
            "Voice Swap Revert",
            DateTimeOffset.UtcNow.AddSeconds(300),
            "pending",
            "voice-swap-revert:555",
            "viewer",
            DateTimeOffset.UtcNow
        );

    [Fact]
    public async Task Schedule_pipeline_enqueues_via_the_scheduler_for_the_bridges_tenant()
    {
        IScheduledPipelineService scheduler = Substitute.For<IScheduledPipelineService>();
        IReadOnlyDictionary<string, string>? seenVars = null;
        scheduler
            .ScheduleByNameAsync(
                Channel,
                "Voice Swap Revert",
                300,
                Arg.Do<IReadOnlyDictionary<string, string>>(v => seenVars = v),
                Viewer.ToString(),
                string.Empty,
                "voice-swap-revert:555",
                "twitch",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(ScheduledDto()));

        string? result = Build(scheduler: scheduler)
            .Resolve("schedule.pipeline")(
                "schedule.pipeline",
                [
                    "Voice Swap Revert",
                    "300",
                    "{\"revert.to\":\"en-US-Aria\"}",
                    "voice-swap-revert:555",
                ],
                CancellationToken.None
            );

        result.Should().Be("ok");
        // The bridge parsed the delay + variables JSON and routed them to the scheduler under THIS tenant.
        seenVars.Should().NotBeNull();
        seenVars!["revert.to"].Should().Be("en-US-Aria");
        await scheduler
            .Received(1)
            .ScheduleByNameAsync(
                Channel,
                "Voice Swap Revert",
                300,
                Arg.Any<IReadOnlyDictionary<string, string>>(),
                Viewer.ToString(),
                string.Empty,
                "voice-swap-revert:555",
                "twitch",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Schedule_pipeline_by_a_script_a_kick_person_started_names_the_kick_person()
    {
        IScheduledPipelineService scheduler = Substitute.For<IScheduledPipelineService>();
        (string Id, string? Platform)? scheduledFor = null;
        scheduler
            .ScheduleByNameAsync(default, default!, default, default!, default!, default!)
            .ReturnsForAnyArgs(call =>
            {
                scheduledFor = (call.ArgAt<string>(4), call.ArgAt<string?>(7));
                return Result.Success(ScheduledDto());
            });

        BuildFor(
                Channel,
                scheduler: scheduler,
                triggeringUserId: "4242",
                triggeringPlatform: "kick"
            )
            .Resolve("schedule.pipeline")(
                "schedule.pipeline",
                ["Voice Swap Revert", "300"],
                CancellationToken.None
            );

        scheduledFor.Should().Be(("4242", "kick"));
    }

    [Fact]
    public async Task Schedule_pipeline_refuses_a_malformed_variables_payload_without_scheduling()
    {
        IScheduledPipelineService scheduler = Substitute.For<IScheduledPipelineService>();

        Build(scheduler: scheduler)
            .Resolve("schedule.pipeline")(
                "schedule.pipeline",
                ["Voice Swap Revert", "300", "{not json"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
        await scheduler
            .DidNotReceiveWithAnyArgs()
            .ScheduleByNameAsync(default, default!, default, default!, default!, default!);
    }

    [Fact]
    public void Schedule_pipeline_returns_null_for_an_unknown_pipeline_name()
    {
        IScheduledPipelineService scheduler = Substitute.For<IScheduledPipelineService>();
        scheduler
            .ScheduleByNameAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<IReadOnlyDictionary<string, string>>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<ScheduledPipelineTaskDto>("Pipeline not found.", "NOT_FOUND"));

        Build(scheduler: scheduler)
            .Resolve("schedule.pipeline")(
                "schedule.pipeline",
                ["Ghost Pipeline", "60"],
                CancellationToken.None
            )
            .Should()
            .BeNull();
    }

    private static TwitchUser HelixUser(string id, string login, string displayName) =>
        new(id, login, displayName, "", "", "", "", "", 0, DateTimeOffset.UnixEpoch);

    private static string LastErrorCode(ScriptHostBridge bridge) =>
        JObject.Parse(
            bridge.Resolve(ScriptHostErrorCodes.LastErrorKey)(
                "last.error",
                [],
                CancellationToken.None
            )!
        )["code"]!.Value<string>()!;

    [Fact]
    public void User_lookup_returns_the_twitch_profile_for_a_login_the_local_db_has_never_seen()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "neverchatted"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<TwitchUser>>([
                    HelixUser("777", "neverchatted", "NeverChatted"),
                ])
            );

        string? json = Build(twitchUsers: users)
            .Resolve("user.lookup")("user.lookup", ["@NeverChatted"], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile["id"]!.Value<string>().Should().Be("777");
        profile["login"]!.Value<string>().Should().Be("neverchatted");
        profile["displayName"]!.Value<string>().Should().Be("NeverChatted");
        profile.Should().NotContainKey("email");
        users
            .Received(1)
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "neverchatted"),
                Arg.Any<CancellationToken>()
            );
    }

    // Owner 2026-12-06, live: "!hug @twitch" answered "Not a Twitch user" for a real account the bot had never
    // seen in chat. user.get now asks Twitch for an unknown login and saves the account, as the dashboard does.
    [Fact]
    public async Task User_get_finds_a_twitch_account_the_bot_never_saw_and_saves_it()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ITwitchUsersApi twitch = Substitute.For<ITwitchUsersApi>();
        twitch
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "twitch"),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<TwitchUser>>([HelixUser("12826", "twitch", "Twitch")])
            );
        IUserService users = Substitute.For<IUserService>();
        users
            .UpsertTwitchProfileAsync(
                "12826",
                "twitch",
                "Twitch",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(async _ =>
            {
                Guid id = Guid.NewGuid();
                db.Users.Add(
                    new()
                    {
                        Id = id,
                        Username = "twitch",
                        UsernameNormalized = "TWITCH",
                        DisplayName = "Twitch",
                        TwitchUserId = "12826",
                    }
                );
                await db.SaveChangesAsync();
                return Result.Success(
                    new UserDto(
                        id.ToString(),
                        "twitch",
                        "Twitch",
                        null,
                        null,
                        DateTime.UtcNow,
                        DateTime.UtcNow
                    )
                );
            });

        string? json = Build(db: db, twitchUsers: twitch, users: users)
            .Resolve("user.get")("user.get", ["@twitch"], CancellationToken.None);

        JObject profile = JObject.Parse(json!);
        profile["username"]!.Value<string>().Should().Be("twitch");
        profile["displayName"]!.Value<string>().Should().Be("Twitch");
        await users
            .Received(1)
            .UpsertTwitchProfileAsync(
                "12826",
                "twitch",
                "Twitch",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void User_get_stays_null_when_twitch_has_no_such_login_either()
    {
        ITwitchUsersApi twitch = Substitute.For<ITwitchUsersApi>();
        twitch
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));
        IUserService users = Substitute.For<IUserService>();

        Build(twitchUsers: twitch, users: users)
            .Resolve("user.get")("user.get", ["@nosuchlogin"], CancellationToken.None)
            .Should()
            .BeNull();
        users
            .DidNotReceiveWithAnyArgs()
            .UpsertTwitchProfileAsync(default!, default!, default!, default);
    }

    [Fact]
    public void User_lookup_returns_null_when_twitch_has_no_such_login()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));
        ScriptHostBridge bridge = Build(twitchUsers: users);

        bridge
            .Resolve("user.lookup")("user.lookup", ["nosuchlogin"], CancellationToken.None)
            .Should()
            .BeNull();

        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.NotFound);
    }

    [Fact]
    public void User_lookup_fails_closed_when_twitch_errors()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TwitchUser>>("Helix is down.", "twitch_error"));
        ScriptHostBridge bridge = Build(twitchUsers: users);

        bridge
            .Resolve("user.lookup")("user.lookup", ["someone"], CancellationToken.None)
            .Should()
            .BeNull();

        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.UpstreamFailed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("bad-name!")]
    [InlineData("averyveryveryverylongloginnamethatcannotexist")]
    public void User_lookup_refuses_a_value_that_cannot_be_a_twitch_login_without_calling_helix(
        string login
    )
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        ScriptHostBridge bridge = Build(twitchUsers: users);

        bridge
            .Resolve("user.lookup")("user.lookup", [login], CancellationToken.None)
            .Should()
            .BeNull();

        users.DidNotReceiveWithAnyArgs().GetUsersByLoginsAsync(default!);
        LastErrorCode(bridge)
            .Should()
            .BeOneOf(ScriptHostErrorCodes.NotFound, ScriptHostErrorCodes.InvalidArgument);
    }

    [Fact]
    public void User_lookup_stops_at_three_twitch_lookups_per_run()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([HelixUser("1", "a", "A")]));
        ScriptHostBridge bridge = Build(twitchUsers: users);
        HostImportDelegate lookup = bridge.Resolve("user.lookup");

        for (int i = 0; i < 3; i++)
            lookup("user.lookup", ["a"], CancellationToken.None).Should().NotBeNull();
        string? fourth = lookup("user.lookup", ["a"], CancellationToken.None);

        fourth.Should().BeNull();
        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.LimitExceeded);
        users.ReceivedWithAnyArgs(3).GetUsersByLoginsAsync(default!);
    }

    private static TtsVoiceDto VoiceIn(string id, string locale, string gender = "Female") =>
        new(id, id, id + " display", locale, gender, "Edge", false, null, null, [], [], null, null);

    private static ITtsConfigService VoiceCatalogue(params TtsVoiceDto[] voices)
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .SearchVoicesAsync(Arg.Any<TtsVoiceQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new PagedList<TtsVoiceDto>(voices, 1, 200, voices.Length)));
        return config;
    }

    [Fact]
    public void Tts_voice_list_returns_the_catalogue_voices_for_the_provider()
    {
        ITtsConfigService config = VoiceCatalogue(
            VoiceIn("en-US-JennyNeural", "en-US"),
            VoiceIn("en-GB-RyanNeural", "en-GB", "Male"),
            VoiceIn("nl-NL-ColetteNeural", "nl-NL")
        );

        string? json = Build(ttsConfig: config)
            .Resolve("tts.voice.list")("tts.voice.list", ["Edge"], CancellationToken.None);

        JArray voices = JArray.Parse(json!);
        voices.Should().HaveCount(3);
        voices[1]["voiceId"]!.Value<string>().Should().Be("en-GB-RyanNeural");
        voices[1]["displayName"]!.Value<string>().Should().Be("en-GB-RyanNeural display");
        voices[1]["locale"]!.Value<string>().Should().Be("en-GB");
        voices[1]["gender"]!.Value<string>().Should().Be("Male");
        config
            .Received(1)
            .SearchVoicesAsync(
                Arg.Is<TtsVoiceQuery>(q => q.Provider == "Edge" && q.Page == 1),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Tts_voice_list_with_a_full_locale_filters_in_the_query()
    {
        ITtsConfigService config = VoiceCatalogue(VoiceIn("en-US-JennyNeural", "en-US"));

        string? json = Build(ttsConfig: config)
            .Resolve("tts.voice.list")("tts.voice.list", ["Edge", "en-US"], CancellationToken.None);

        JArray.Parse(json!).Should().HaveCount(1);
        config
            .Received(1)
            .SearchVoicesAsync(
                Arg.Is<TtsVoiceQuery>(q => q.Provider == "Edge" && q.Locale == "en-US"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Tts_voice_list_with_a_bare_language_keeps_only_that_languages_voices()
    {
        ITtsConfigService config = VoiceCatalogue(
            VoiceIn("en-US-JennyNeural", "en-US"),
            VoiceIn("nl-NL-ColetteNeural", "nl-NL"),
            VoiceIn("en-GB-RyanNeural", "en-GB"),
            VoiceIn("eng-XX-NotEnglish", "eng-XX")
        );

        string? json = Build(ttsConfig: config)
            .Resolve("tts.voice.list")("tts.voice.list", ["Edge", "en"], CancellationToken.None);

        JArray
            .Parse(json!)
            .Select(v => v["voiceId"]!.Value<string>())
            .Should()
            .Equal("en-US-JennyNeural", "en-GB-RyanNeural");
        config
            .Received()
            .SearchVoicesAsync(
                Arg.Is<TtsVoiceQuery>(q => q.Provider == "Edge" && q.Locale == null),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void Tts_voice_list_never_returns_more_than_one_hundred_voices()
    {
        TtsVoiceDto[] many = Enumerable
            .Range(0, 150)
            .Select(i => VoiceIn($"en-US-Voice{i:000}", "en-US"))
            .ToArray();
        ITtsConfigService config = VoiceCatalogue(many);

        string? json = Build(ttsConfig: config)
            .Resolve("tts.voice.list")("tts.voice.list", [], CancellationToken.None);

        JArray.Parse(json!).Should().HaveCount(100);
    }

    [Fact]
    public void Tts_voice_list_fails_closed_to_an_empty_list_when_the_catalogue_errors()
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .SearchVoicesAsync(Arg.Any<TtsVoiceQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<PagedList<TtsVoiceDto>>("Catalogue down.", "INTERNAL_ERROR"));
        ScriptHostBridge bridge = Build(ttsConfig: config);

        string? json = bridge.Resolve("tts.voice.list")(
            "tts.voice.list",
            ["Edge"],
            CancellationToken.None
        );

        JArray.Parse(json!).Should().BeEmpty();
        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.UpstreamFailed);
    }

    // ── tts.speakSequence ──

    private static ITtsDispatchService SpeakingDispatch(Action<TtsSpeakRequest> capture)
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(
                Arg.Do<TtsSpeakRequest>(r => capture(r)),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(
                        TtsDispatchDisposition.Dispatched,
                        VoiceId: "en-US-Aria",
                        Provider: "azure",
                        CharacterCount: 20,
                        DurationMs: 2400,
                        PlaybackUrl: null
                    )
                )
            );
        return tts;
    }

    // A database where the triggering viewer (Viewer) is a moderator of this channel.
    private static AuthDbContext ModeratorDb()
    {
        AuthDbContext db = ListingDb(Channel);
        db.Users.Add(
            new()
            {
                Id = Viewer,
                TwitchUserId = Viewer.ToString(),
                Username = "mod",
                UsernameNormalized = "mod",
                DisplayName = "Mod",
            }
        );
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = Viewer,
                Standing = CommunityStanding.Moderator,
            }
        );
        db.SaveChanges();
        return db;
    }

    private const string BotTwitchId = "bot-twitch-1";

    private static ITtsConfigService SkipBotConfig(bool skipBotMessages)
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsConfigDto(
                        true,
                        "managed",
                        "edge",
                        null,
                        500,
                        "everyone",
                        skipBotMessages,
                        true,
                        false,
                        false,
                        null,
                        true,
                        false,
                        false,
                        null,
                        false,
                        0,
                        null,
                        null
                    )
                )
            );
        return config;
    }

    private static ITwitchBotIdentity BotIdentity()
    {
        ITwitchBotIdentity bot = Substitute.For<ITwitchBotIdentity>();
        bot.GetBotTwitchUserIdAsync(Arg.Any<CancellationToken>()).Returns(BotTwitchId);
        return bot;
    }

    [Theory]
    [InlineData("tts.speak", "hello")]
    [InlineData("tts.speakSequence", """[{"text":"Behold"}]""")]
    public void A_script_run_by_the_bot_account_is_not_spoken_when_skip_bot_messages_is_on(
        string capability,
        string arg
    )
    {
        ITtsDispatchService tts = SpeakingDispatch(_ => { });

        string? json = Build(
                tts: tts,
                ttsConfig: SkipBotConfig(true),
                botIdentity: BotIdentity(),
                triggeringUserId: BotTwitchId
            )
            .Resolve(capability)(capability, [arg], CancellationToken.None);

        json.Should().BeNull();
        _ = tts.DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("tts.speak", "hello", true, false)]
    [InlineData("tts.speak", "hello", false, true)]
    [InlineData("tts.speakSequence", """[{"text":"Behold"}]""", true, false)]
    [InlineData("tts.speakSequence", """[{"text":"Behold"}]""", false, true)]
    public void A_script_run_by_a_viewer_or_with_the_setting_off_is_spoken(
        string capability,
        string arg,
        bool skipBotMessages,
        bool runByBot
    )
    {
        ITtsDispatchService tts = SpeakingDispatch(_ => { });

        Build(
                tts: tts,
                ttsConfig: SkipBotConfig(skipBotMessages),
                botIdentity: BotIdentity(),
                triggeringUserId: runByBot ? BotTwitchId : null
            )
            .Resolve(capability)(capability, [arg], CancellationToken.None);

        _ = tts.Received(1)
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Tts_speak_carries_the_triggering_moderators_standing()
    {
        TtsSpeakRequest? seen = null;

        Build(tts: SpeakingDispatch(r => seen = r), db: ModeratorDb())
            .Resolve("tts.speak")("tts.speak", ["hello"], CancellationToken.None);

        seen.Should().NotBeNull();
        seen!.CommunityStanding.Should().Be("moderator");
    }

    [Fact]
    public void Tts_speakSequence_carries_the_triggering_moderators_standing()
    {
        TtsSpeakRequest? seen = null;

        Build(tts: SpeakingDispatch(r => seen = r), db: ModeratorDb())
            .Resolve("tts.speakSequence")(
                "tts.speakSequence",
                ["""[{"text":"Behold"}]"""],
                CancellationToken.None
            );

        seen.Should().NotBeNull();
        seen!.CommunityStanding.Should().Be("moderator");
    }

    [Fact]
    public void Tts_speakSequence_makes_one_dispatch_carrying_every_segment_in_order()
    {
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);
        const string segments =
            """[{"text":"Behold","voice":"en-US-Guy","rate":-20,"pitch":5,"breakAfterMs":600},{"text":"the stream"}]""";

        string? json = Build(tts: tts)
            .Resolve("tts.speakSequence")("tts.speakSequence", [segments], CancellationToken.None);

        JObject outcome = JObject.Parse(json!);
        outcome["durationMs"]!.Value<int>().Should().Be(2400);
        outcome["voiceId"]!.Value<string>().Should().Be("en-US-Aria");
        _ = tts.Received(1)
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
        seen.Should().NotBeNull();
        seen!.BroadcasterId.Should().Be(Channel);
        seen.RequestedByTwitchUserId.Should().Be(Viewer.ToString());
        seen.Segments.Should().NotBeNull();
        seen.Segments!.Should().HaveCount(2);
        seen.Segments[0].Should().Be(new TtsSpeakSegment("Behold", "en-US-Guy", -20, 5, 600));
        seen.Segments[1].Should().Be(new TtsSpeakSegment("the stream"));
    }

    [Fact]
    public void Tts_speakSequence_takes_blocks_with_volume_and_stress_and_a_pause_block_between_them()
    {
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);
        const string blocks =
            """[{"text":"That is","volume":20},{"text":"not a fix","stress":true},{"pause":400},{"text":"plain"}]""";

        Build(tts: tts)
            .Resolve("tts.speakSequence")("tts.speakSequence", [blocks], CancellationToken.None);

        seen!
            .Segments.Should()
            .Equal(
                new TtsSpeakSegment("That is", VolumePercent: 20),
                new TtsSpeakSegment("not a fix", BreakAfterMs: 400, Stressed: true),
                new TtsSpeakSegment("plain")
            );
    }

    [Theory]
    [InlineData("""[{"text":"hi"},{"pause":99999}]""")]
    [InlineData("""[{"text":"hi","breakAfterMs":99999}]""")]
    public void Tts_speakSequence_shortens_a_pause_over_the_limit(string blocks)
    {
        TtsSpeakRequest? seen = null;

        Build(tts: SpeakingDispatch(r => seen = r))
            .Resolve("tts.speakSequence")("tts.speakSequence", [blocks], CancellationToken.None)
            .Should()
            .NotBeNull();

        seen!.Segments.Should().Equal(new TtsSpeakSegment("hi", BreakAfterMs: 5000));
    }

    [Theory]
    [InlineData("""[{"text":"hi","stress":"yes"}]""")]
    [InlineData("""[{"pause":400}]""")]
    [InlineData("""[{"text":"hi"},{"pause":-1}]""")]
    public void Tts_speakSequence_refuses_a_malformed_block(string blocks)
    {
        ScriptHostBridge bridge = Build(tts: SpeakingDispatch(_ => { }));

        bridge
            .Resolve("tts.speakSequence")("tts.speakSequence", [blocks], CancellationToken.None)
            .Should()
            .BeNull();
    }

    [Fact]
    public void Tts_speakSequence_returns_null_and_sets_last_error_when_the_gate_refuses()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TtsDispatchOutcome>("TTS is disabled.", "FORBIDDEN"));
        ScriptHostBridge bridge = Build(tts: tts);

        bridge
            .Resolve("tts.speakSequence")(
                "tts.speakSequence",
                ["""[{"text":"hi"}]"""],
                CancellationToken.None
            )
            .Should()
            .BeNull();

        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.Refused);
    }

    [Theory]
    [InlineData("""[{"voice":"en-US-Guy"}]""")]
    [InlineData("""[{"text":"   "}]""")]
    [InlineData("""[{"text":"fine"},{"text":""}]""")]
    [InlineData("[]")]
    [InlineData("""{"text":"not an array"}""")]
    [InlineData("not json")]
    [InlineData("")]
    public void Tts_speakSequence_rejects_invalid_input_without_dispatching(string segments)
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        ScriptHostBridge bridge = Build(tts: tts);

        bridge
            .Resolve("tts.speakSequence")("tts.speakSequence", [segments], CancellationToken.None)
            .Should()
            .BeNull();

        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.InvalidArgument);
        _ = tts.DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Tts_speakSequence_rejects_more_than_twenty_segments_without_dispatching()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        ScriptHostBridge bridge = Build(tts: tts);
        string segments = "[" + string.Join(",", Enumerable.Repeat("""{"text":"x"}""", 21)) + "]";

        bridge
            .Resolve("tts.speakSequence")("tts.speakSequence", [segments], CancellationToken.None)
            .Should()
            .BeNull();

        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.InvalidArgument);
        _ = tts.DidNotReceive()
            .RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Tts_speakSequence_accepts_exactly_twenty_segments()
    {
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);
        string segments = "[" + string.Join(",", Enumerable.Repeat("""{"text":"x"}""", 20)) + "]";

        Build(tts: tts)
            .Resolve("tts.speakSequence")("tts.speakSequence", [segments], CancellationToken.None)
            .Should()
            .NotBeNull();

        seen!.Segments.Should().HaveCount(20);
    }

    // tts.speak's fifth argument names whose saved voice speaks the line (a bot-authored line in the
    // broadcaster's voice), instead of the triggering viewer's.
    [Fact]
    public async Task Tts_speak_can_name_the_speaker_whose_voice_is_used()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b2"),
            "streamer",
            "777001"
        );
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);

        Build(tts: tts, db: db)
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello chat", "", "", "", "streamer"],
                CancellationToken.None
            )
            .Should()
            .NotBeNull();

        seen.Should().NotBeNull();
        seen!.RequestedByTwitchUserId.Should().Be("777001");
        seen.RequestedByTwitchUserId.Should().NotBe(Viewer.ToString());
        seen.Text.Should().Be("hello chat");
    }

    [Fact]
    public void Tts_speak_without_asUser_is_the_bots_own_line()
    {
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);

        Build(tts: tts)
            .Resolve("tts.speak")("tts.speak", ["hello chat"], CancellationToken.None)
            .Should()
            .NotBeNull();

        seen!.Speaker.Should().Be(TtsSpeaker.Bot);
    }

    [Theory]
    [InlineData("bot", TtsSpeaker.Bot)]
    [InlineData("viewer", TtsSpeaker.Viewer)]
    [InlineData("user", TtsSpeaker.Viewer)]
    public void Tts_speak_asUser_keywords_pick_the_bot_or_the_triggering_viewer(
        string asUser,
        TtsSpeaker expected
    )
    {
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);

        Build(tts: tts)
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello", "", "", "", asUser],
                CancellationToken.None
            )
            .Should()
            .NotBeNull();

        seen!.Speaker.Should().Be(expected);
        seen.RequestedByTwitchUserId.Should().Be(Viewer.ToString());
    }

    [Fact]
    public async Task Tts_speak_naming_a_user_reads_the_line_in_that_users_voice()
    {
        AuthDbContext db = await SeedViewerAsync(
            Guid.Parse("0192a000-0000-7000-8000-00000000e0b2"),
            "streamer",
            "777001"
        );
        TtsSpeakRequest? seen = null;
        ITtsDispatchService tts = SpeakingDispatch(r => seen = r);

        Build(tts: tts, db: db)
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello", "", "", "", "streamer"],
                CancellationToken.None
            )
            .Should()
            .NotBeNull();

        seen!.Speaker.Should().Be(TtsSpeaker.Viewer);
    }

    [Fact]
    public async Task Tts_speak_with_an_unknown_speaker_fails_without_dispatching()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        ScriptHostBridge bridge = Build(tts: tts);

        bridge
            .Resolve("tts.speak")(
                "tts.speak",
                ["hello", "", "", "", "ghost_speaker"],
                CancellationToken.None
            )
            .Should()
            .BeNull();

        await tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
        LastErrorCode(bridge).Should().Be(ScriptHostErrorCodes.NotFound);
    }

    [Fact]
    public async Task Stats_viewer_returns_commands_used_from_the_profile()
    {
        Guid bamo = Guid.Parse("0192a000-0000-7000-8000-00000000e0b3");
        AuthDbContext db = await SeedViewerAsync(bamo, "bamo", "555003");
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        analytics
            .GetProfileAsync(Channel, bamo, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new ViewerProfileDto(
                        ViewerUserId: bamo,
                        ViewerTwitchUserId: "555003",
                        DisplayName: "bamo",
                        FirstSeenAt: new DateTime(2026, 1, 5),
                        LastSeenAt: new DateTime(2026, 7, 1),
                        TotalWatchSeconds: 7200,
                        TotalMessages: 420,
                        TotalCommandsUsed: 37,
                        TotalRedemptions: 3,
                        TotalSongRequests: 9,
                        IsFollower: true,
                        IsSubscriber: false,
                        SubTier: null,
                        IsAnalyticsOptedOut: false
                    )
                )
            );

        string? json = Build(analytics: analytics, db: db)
            .Resolve("stats.viewer")("stats.viewer", ["bamo"], CancellationToken.None);

        JObject.Parse(json!).Value<long>("commands").Should().Be(37);
    }
}
