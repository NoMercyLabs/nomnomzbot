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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Infrastructure.Discord;
using NomNomzBot.Infrastructure.Discord.PipelineActions;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// Proves the <c>send_discord_message</c> step: it posts the rendered text to the channel the streamer picked on
/// the server they picked, and it refuses (posting nothing, with a reason the streamer reads in the run) a
/// server the channel never linked, a server whose admin revoked the approval, a link the streamer switched
/// off, a channel that is not on that server, and a channel the bot cannot post in.
/// </summary>
public sealed class SendDiscordMessageActionTests
{
    private const string Guild = "guild-1";

    [Fact]
    public async Task Posts_the_rendered_message_to_the_picked_channel()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionResult result = await Run(
            database,
            gateway,
            channel,
            Step(Guild, "chan-1", "Hi {user.name}, we are live!")
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        result.Output.Should().Be("posted-msg-id");
        (string ChannelId, DiscordOutboundMessage Message) post = gateway
            .Posts.Should()
            .ContainSingle()
            .Subject;
        post.ChannelId.Should().Be("chan-1");
        post.Message.Content.Should().Be("Hi Viewer, we are live!");
        post.Message.Embed.Should().BeNull();
    }

    [Fact]
    public async Task Sends_the_optional_embed_with_its_rendered_title_and_text()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionDefinition step = Step(
            Guild,
            "chan-1",
            "New clip!",
            new Dictionary<string, string>
            {
                ["embed_title"] = "By {user.name}",
                ["embed_description"] = "Watch it now",
                ["embed_color"] = "#9146FF",
            }
        );

        ActionResult result = await Run(database, gateway, channel, step);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        DiscordEmbedDto? embed = gateway.Posts.Should().ContainSingle().Subject.Message.Embed;
        embed.Should().NotBeNull();
        embed!.Title.Should().Be("By Viewer");
        embed.Description.Should().Be("Watch it now");
        embed.Color.Should().Be("#9146FF");
    }

    [Fact]
    public async Task Refuses_a_server_the_channel_never_linked()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionResult result = await Run(
            database,
            gateway,
            channel,
            Step("guild-9", "chan-1", "hi")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("DISCORD_SERVER_NOT_LINKED");
        result.ErrorMessage.Should().NotBeNullOrWhiteSpace();
        gateway.Posts.Should().BeEmpty();
    }

    [Fact]
    public async Task Refuses_a_server_whose_admin_revoked_the_approval()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedConnectionAsync(database, channel, "revoked", true);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionResult result = await Run(database, gateway, channel, Step(Guild, "chan-1", "hi"));

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("DISCORD_LINK_INACTIVE");
        result.ErrorMessage.Should().Contain("approv");
        gateway.Posts.Should().BeEmpty();
    }

    [Fact]
    public async Task Refuses_a_link_the_streamer_switched_off()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedConnectionAsync(database, channel, "approved", false);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionResult result = await Run(database, gateway, channel, Step(Guild, "chan-1", "hi"));

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("DISCORD_LINK_INACTIVE");
        result.ErrorMessage.Should().Contain("switched off");
        gateway.Posts.Should().BeEmpty();
    }

    [Fact]
    public async Task Refuses_a_channel_the_bot_cannot_post_in_with_discords_reason()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: false));

        ActionResult result = await Run(database, gateway, channel, Step(Guild, "chan-1", "hi"));

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("DISCORD_CHANNEL_NOT_POSTABLE");
        result.ErrorMessage.Should().Contain("missing Send Messages");
        gateway.Posts.Should().BeEmpty();
    }

    [Fact]
    public async Task Refuses_a_channel_that_is_not_on_the_picked_server()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        RecordingGateway gateway = GatewayWith(Postable("chan-1", canPost: true));

        ActionResult result = await Run(database, gateway, channel, Step(Guild, "chan-9", "hi"));

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("DISCORD_CHANNEL_NOT_POSTABLE");
        gateway.Posts.Should().BeEmpty();
    }

    private static async Task<ActionResult> Run(
        DiscordSqliteTestDatabase database,
        RecordingGateway gateway,
        Guid channel,
        ActionDefinition step
    )
    {
        await using DiscordTestDbContext db = database.NewContext();
        SendDiscordMessageAction action = new(
            db,
            new DiscordGuildDirectoryService(db, gateway),
            gateway,
            TestTemplateResolver.Create()
        );
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = channel,
            TriggeredByUserId = "u1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "msg-1",
            RawMessage = "!live",
        };
        ctx.Variables["user.name"] = "Viewer";
        return await action.ExecuteAsync(ctx, step);
    }

    private static RecordingGateway GatewayWith(DiscordPostableChannelDto channel) =>
        new()
        {
            NextPostableChannelsResult = Result.Success<IReadOnlyList<DiscordPostableChannelDto>>([
                channel,
            ]),
        };

    private static DiscordPostableChannelDto Postable(string id, bool canPost) =>
        canPost switch
        {
            true => new(id, "go-live", 0, null, 0, true, null, null),
            false => new(
                id,
                "go-live",
                0,
                null,
                0,
                false,
                "DISCORD_CHANNEL_PERMISSION_DENIED",
                "The bot is missing Send Messages permission in #go-live."
            ),
        };

    private static ActionDefinition Step(
        string server,
        string channelId,
        string message,
        IReadOnlyDictionary<string, string>? extra = null
    )
    {
        Dictionary<string, JsonElement> parameters = new()
        {
            ["server"] = JsonSerializer.SerializeToElement(server),
            ["channel"] = JsonSerializer.SerializeToElement(channelId),
            ["message"] = JsonSerializer.SerializeToElement(message),
        };
        foreach (KeyValuePair<string, string> pair in extra ?? new Dictionary<string, string>())
            parameters[pair.Key] = JsonSerializer.SerializeToElement(pair.Value);
        return new() { Type = "send_discord_message", Parameters = parameters };
    }
}
