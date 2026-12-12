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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord.PipelineActions;

/// <summary>
/// Posts a message the streamer writes in the pipeline editor to a Discord channel they pick: a server from
/// the channel's active links, a channel the bot can post in, a templated text and an optional embed. At run
/// time the link must still be approved and switched on, and the bot must still be allowed to post in the
/// channel; otherwise nothing is posted and the step fails with the reason.
/// </summary>
public sealed class SendDiscordMessageAction : ICommandAction
{
    private const string Approved = "approved";
    private const string NotPostableCode = "DISCORD_CHANNEL_NOT_POSTABLE";
    private const string LinkInactiveCode = "DISCORD_LINK_INACTIVE";

    private readonly IApplicationDbContext _db;
    private readonly IDiscordGuildDirectoryService _directory;
    private readonly IDiscordBotGateway _gateway;
    private readonly ITemplateResolver _resolver;

    public SendDiscordMessageAction(
        IApplicationDbContext db,
        IDiscordGuildDirectoryService directory,
        IDiscordBotGateway gateway,
        ITemplateResolver resolver
    )
    {
        _db = db;
        _directory = directory;
        _gateway = gateway;
        _resolver = resolver;
    }

    public string ActionType => "send_discord_message";

    public LocalizedText Category => new("pipeline.category.discord");

    public LocalizedText Description => new("pipeline.send_discord_message.description");

    public bool ResolvesOwnTemplates => true;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "server",
                PipelineActionFieldKind.DiscordServer,
                Required: true,
                Description: new("pipeline.send_discord_message.server.help")
            ),
            new(
                "channel",
                PipelineActionFieldKind.DiscordChannel,
                Required: true,
                Description: new("pipeline.send_discord_message.channel.help")
            ),
            new(
                "message",
                PipelineActionFieldKind.Text,
                Required: true,
                Description: new("pipeline.send_discord_message.message.help"),
                Templated: true
            ),
            new(
                "embed_title",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.send_discord_message.embed_title.help"),
                Templated: true
            ),
            new(
                "embed_description",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.send_discord_message.embed_description.help"),
                Templated: true
            ),
            new(
                "embed_color",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.send_discord_message.embed_color.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? guildId = action.GetString("server");
        string? channelId = action.GetString("channel");
        string? template = action.GetString("message");
        if (
            string.IsNullOrWhiteSpace(guildId)
            || string.IsNullOrWhiteSpace(channelId)
            || string.IsNullOrWhiteSpace(template)
        )
            return ActionResult.Failure(
                "send_discord_message needs a server, a channel and a message."
            );

        Result<DiscordPostableChannelDto> target = await ResolveTargetAsync(
            ctx.BroadcasterId,
            guildId,
            channelId,
            ctx.CancellationToken
        );
        if (target.IsFailure)
            return ActionResult.Failure(target.ErrorMessage!, target.ErrorCode);

        string content = await RenderAsync(template, ctx);
        DiscordEmbedDto? embed = await BuildEmbedAsync(action, ctx);

        Result<string> posted = await _gateway.PostMessageAsync(
            ctx.BroadcasterId,
            channelId,
            new DiscordOutboundMessage(content, embed, PingRoleId: null),
            ctx.CancellationToken
        );

        return posted.IsSuccess switch
        {
            true => ActionResult.Success(posted.Value),
            false => ActionResult.Failure(
                posted.ErrorMessage ?? "Discord did not accept the message.",
                posted.ErrorCode
            ),
        };
    }

    private async Task<Result<DiscordPostableChannelDto>> ResolveTargetAsync(
        Guid broadcasterId,
        string guildId,
        string channelId,
        CancellationToken ct
    )
    {
        DiscordGuildConnection? link = await _db
            .DiscordGuildConnections.Where(c =>
                c.BroadcasterId == broadcasterId && c.GuildId == guildId
            )
            .FirstOrDefaultAsync(ct);

        Result? linkProblem = LinkProblem(link);
        if (linkProblem is not null)
            return Result.Failure<DiscordPostableChannelDto>(
                linkProblem.ErrorMessage!,
                linkProblem.ErrorCode
            );

        Result<IReadOnlyList<DiscordPostableChannelDto>> channels =
            await _directory.GetPostableGuildChannelsAsync(broadcasterId, link!.Id, ct);
        if (channels.IsFailure)
            return Result.Failure<DiscordPostableChannelDto>(
                channels.ErrorMessage ?? "Could not read the server's channels from Discord.",
                channels.ErrorCode
            );

        DiscordPostableChannelDto? channel = channels.Value.FirstOrDefault(c =>
            string.Equals(c.Id, channelId, StringComparison.Ordinal)
        );

        return channel switch
        {
            null => Result.Failure<DiscordPostableChannelDto>(
                "The picked Discord channel no longer exists in this server.",
                NotPostableCode
            ),
            { CanPost: false } => Result.Failure<DiscordPostableChannelDto>(
                channel.UnavailableReason ?? "The bot cannot post in the picked Discord channel.",
                NotPostableCode
            ),
            _ => Result.Success(channel),
        };
    }

    private static Result? LinkProblem(DiscordGuildConnection? link) =>
        link switch
        {
            null => Result.Failure(
                "This Discord server is not linked to the channel.",
                "DISCORD_SERVER_NOT_LINKED"
            ),
            { ServerConsentStatus: not Approved } => Result.Failure(
                "The Discord server admin has not approved this link, or revoked it.",
                LinkInactiveCode
            ),
            { StreamerEnabled: false } => Result.Failure(
                "This Discord server link is switched off in the Discord integration settings.",
                LinkInactiveCode
            ),
            _ => null,
        };

    private async Task<DiscordEmbedDto?> BuildEmbedAsync(
        ActionDefinition action,
        PipelineExecutionContext ctx
    )
    {
        string? title = await RenderOptionalAsync(action.GetString("embed_title"), ctx);
        string? description = await RenderOptionalAsync(action.GetString("embed_description"), ctx);
        if (title is null && description is null)
            return null;

        string? color = action.GetString("embed_color");
        return new DiscordEmbedDto(
            title,
            description,
            string.IsNullOrWhiteSpace(color) ? null : color,
            ThumbnailUrl: null,
            ImageUrl: null,
            FooterText: null,
            Fields: null
        );
    }

    private async Task<string?> RenderOptionalAsync(string? template, PipelineExecutionContext ctx)
    {
        if (string.IsNullOrWhiteSpace(template))
            return null;
        string rendered = await RenderAsync(template, ctx);
        return string.IsNullOrWhiteSpace(rendered) ? null : rendered;
    }

    private Task<string> RenderAsync(string template, PipelineExecutionContext ctx) =>
        _resolver.ResolveAsync(template, ctx.Variables, ctx.BroadcasterId, ctx.CancellationToken);
}
