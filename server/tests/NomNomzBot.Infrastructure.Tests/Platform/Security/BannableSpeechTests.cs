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
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Domain.Moderation.ChatSafety;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Infrastructure.Tests.Platform.Security;

/// <summary>No text that can get the bot account banned leaves for a platform, however it is spelled.</summary>
public sealed class BannableSpeechTests
{
    private const string TwitchChat = "https://api.twitch.tv/helix/chat/messages";

    [Theory]
    [InlineData("nigger")]
    [InlineData("hello NIGGERS")]
    [InlineData("n1gg3r")]
    [InlineData("nlgger")]
    [InlineData("n!99er")]
    [InlineData("n*gger")]
    [InlineData("n i g g e r")]
    [InlineData("n.i.g.g.e.r")]
    [InlineData("nig ger")]
    [InlineData("niiiiiiigggggger")]
    [InlineData("xXniggaXx")]
    [InlineData("ｎｉｇｇｅｒ")]
    [InlineData("nіggеr")]
    [InlineData("ni​gger")]
    [InlineData("f@ggot")]
    [InlineData("you fag!")]
    [InlineData("k y s")]
    [InlineData("kill yourself")]
    public void A_slur_is_found_however_it_is_spelled(string text) =>
        BannableSpeech.IsIn(text).Should().BeTrue();

    [Theory]
    [InlineData("Toni gg a lot of fun")]
    [InlineData("Gemini gg, era of wins")]
    [InlineData("Greetings from Nigeria and Niger")]
    [InlineData("he sniggered")]
    [InlineData("my Maine Coon is asleep")]
    [InlineData("a raccoon in a cocoon")]
    [InlineData("Hispanic food is suspiciously good")]
    [InlineData("go ok")]
    [InlineData("my hair is wet back there")]
    [InlineData("je suis en retard")]
    [InlineData("Fagott und Oboe")]
    [InlineData("the BMW F46 and #fa9")]
    [InlineData("kkkkkk")]
    [InlineData("shit, that was a damn good run")]
    [InlineData("!sr https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("")]
    public void Ordinary_chat_passes(string text) => BannableSpeech.IsIn(text).Should().BeFalse();

    [Theory]
    [InlineData(TwitchChat)]
    [InlineData("https://api.twitch.tv/helix/chat/announcements")]
    [InlineData("https://api.twitch.tv/helix/whispers")]
    [InlineData("https://api.kick.com/public/v1/chat")]
    [InlineData("https://www.googleapis.com/youtube/v3/liveChatMessages")]
    [InlineData("https://discord.com/api/v10/channels/1/messages")]
    public async Task A_slur_never_reaches_the_platform(string url)
    {
        (HttpClient client, RecordingHandler wire) = Build();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            url,
            new { embeds = new[] { new { title = "hi n1gger" } } }
        );

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().Contain("account banned");
        wire.Bodies.Should().BeEmpty();
    }

    [Fact]
    public async Task A_slur_in_pieces_is_stopped_at_the_piece_that_completes_it()
    {
        (HttpClient client, RecordingHandler wire) = Build();

        await SayAsync(client, "room-1", "nig");
        await SayAsync(client, "room-2", "ger");
        HttpResponseMessage last = await SayAsync(client, "room-1", "ger");

        last.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        wire.Bodies.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_ban_goes_through_with_a_neutral_reason()
    {
        (HttpClient client, RecordingHandler wire) = Build();

        await client.PostAsJsonAsync(
            "https://api.twitch.tv/helix/moderation/bans",
            new { data = new { user_id = "42", reason = "said nigger" } }
        );

        wire.Bodies.Should()
            .ContainSingle()
            .Which.Should()
            .Be("{\"data\":{\"user_id\":\"42\",\"reason\":\"Removed by a moderator\"}}");
    }

    [Fact]
    public async Task A_streamer_can_still_add_a_slur_to_the_blocked_words()
    {
        (HttpClient client, RecordingHandler wire) = Build();

        await client.PostAsJsonAsync(
            "https://api.twitch.tv/helix/moderation/blocked_terms",
            new { text = "nigger" }
        );

        wire.Bodies.Should().ContainSingle().Which.Should().Contain("nigger");
    }

    [Fact]
    public async Task An_ordinary_line_arrives_unchanged()
    {
        (HttpClient client, RecordingHandler wire) = Build();

        HttpResponseMessage response = await SayAsync(client, "room-1", "gg everyone!");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        wire.Bodies.Should()
            .ContainSingle()
            .Which.Should()
            .Be("{\"broadcaster_id\":\"room-1\",\"message\":\"gg everyone!\"}");
    }

    [Theory]
    [InlineData("twitch-helix")]
    [InlineData("kick")]
    [InlineData("youtube")]
    [InlineData("discord")]
    public void Every_platform_client_carries_the_check(string clientName)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "test-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=speech_gate_test;Username=test;Password=test",
                }
            )
            .Build();
        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddLogging();
        services.AddInfrastructure(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        HttpMessageHandler? handler = provider
            .GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(clientName);
        List<Type> chain = [];
        while (handler is DelegatingHandler link)
        {
            chain.Add(link.GetType());
            handler = link.InnerHandler;
        }

        chain.Should().Contain(typeof(BannableSpeechHandler));
    }

    private static Task<HttpResponseMessage> SayAsync(
        HttpClient client,
        string room,
        string message
    ) => client.PostAsJsonAsync(TwitchChat, new { broadcaster_id = room, message });

    private static (HttpClient Client, RecordingHandler Wire) Build()
    {
        RecordingHandler wire = new();
        BannableSpeechHandler gate = new(
            new SplitSpeechMemory(TimeProvider.System),
            NullLogger<BannableSpeechHandler>.Instance
        )
        {
            InnerHandler = wire,
        };
        return (new(gate), wire);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new(HttpStatusCode.OK);
        }
    }
}
