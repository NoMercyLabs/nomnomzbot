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
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Discord.Gateway;

/// <summary>
/// The real Discord REST adapter (discord.md §3.5) — the ONLY thing that talks to Discord. A hand-rolled client
/// over the named <c>discord</c> <see cref="HttpClient"/> (resilience + 429 <c>Retry-After</c> honoring layered
/// in DI), calling <c>https://discord.com/api/v10</c>:
/// <list type="bullet">
///   <item><c>POST /channels/{id}/messages</c> for a message + optional embed + role ping;</item>
///   <item><c>PUT/DELETE /guilds/{g}/members/{u}/roles/{r}</c> for opt-in/out role enforcement.</item>
/// </list>
/// <para>
/// <b>S-PL4:</b> every call authenticates with the PLATFORM's static Discord Application bot token
/// (<see cref="ISystemCredentialsProvider"/>, key <c>discord.bot_token</c> — DB-vaulted first, then
/// <c>Discord:BotToken</c> / <c>DISCORD_BOT_TOKEN</c>), sent as <c>Authorization: Bot {token}</c>. It is NEVER
/// the per-channel token vaulted from the Discord OAuth "bot guilds" authorization-code exchange: that exchange
/// returns an <c>access_token</c> scoped to the authorizing USER (Discord's own default 7-day expiry), which
/// Discord's guild REST endpoints reject outright when sent as a Bot token — no amount of reauthorizing that
/// per-channel connection can ever fix it, because it is structurally the wrong credential. A Discord bot has
/// exactly one token, issued once in the Developer Portal, shared across every guild it is installed in. The
/// gateway still confirms a live <c>IntegrationConnection</c> row exists per channel (the guild-link guard) before
/// spending a platform-token call; a missing platform token fails closed distinctly from a missing connection.
/// </para>
/// Nothing here is stubbed — this is a live HTTP client against the Discord REST API.
/// </summary>
public sealed class DiscordRestBotGateway : IDiscordBotGateway
{
    internal const string DiscordApiBase = "https://discord.com/api/v10";
    private const string Provider = "discord";

    // Discord message component types and the link button style.
    private const int ActionRowType = 1;
    private const int ButtonType = 2;
    private const int LinkButtonStyle = 5;
    private const int MaxButtonLabelLength = 80;

    private static readonly JsonSerializerOptions WireJson = ProviderJson.Tolerant(
        new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        }
    );

    private readonly HttpClient _http;
    private readonly IApplicationDbContext _db;
    private readonly ISystemCredentialsProvider _credentials;
    private readonly ILogger<DiscordRestBotGateway> _logger;

    public DiscordRestBotGateway(
        IHttpClientFactory httpClientFactory,
        IApplicationDbContext db,
        ISystemCredentialsProvider credentials,
        ILogger<DiscordRestBotGateway> logger
    )
    {
        _http = httpClientFactory.CreateClient("discord");
        _db = db;
        _credentials = credentials;
        _logger = logger;
    }

    public async Task<Result<string>> PostMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOutboundMessage message,
        CancellationToken ct = default
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        DiscordMessagePayload payload = new(
            BuildContent(message.Content, message.PingRoleId),
            message.Embed is null ? null : [ToWireEmbed(message.Embed, message.SentAt)],
            BuildAllowedMentions(message.PingRoleId),
            LinkButtonRow(message.Embed)
        );

        return await PostRepairingAccessAsync(
            broadcasterId,
            token.Value,
            targetChannelId,
            payload,
            ct
        );
    }

    public async Task<Result> EditMessageAsync(
        Guid broadcasterId,
        string channelId,
        string messageId,
        string content,
        string? pingRoleId,
        CancellationToken ct = default
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        // Only the text is sent: Discord keeps every part a change leaves out.
        DiscordMessagePayload payload = new(
            BuildContent(content, pingRoleId),
            null,
            BuildAllowedMentions(pingRoleId),
            null
        );
        using HttpRequestMessage request = new(
            HttpMethod.Patch,
            $"{DiscordApiBase}/channels/{Uri.EscapeDataString(channelId)}"
                + $"/messages/{Uri.EscapeDataString(messageId)}"
        )
        {
            Content = JsonContent.Create(payload, options: WireJson),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, ct);
            return response.IsSuccessStatusCode switch
            {
                true => Result.Success(),
                false => await MapPostErrorAsync(response, ct),
            };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord message change failed (transport).");
            return Result.Failure("Discord request failed.", "DISCORD_TRANSPORT");
        }
    }

    /// <summary>
    /// Posts, and when Discord refuses with 403 because a channel overwrite hides or mutes the channel for the
    /// bot, the bot raises its own access there and posts once more, so the streamer never edits channel
    /// permissions.
    /// </summary>
    private async Task<Result<string>> PostRepairingAccessAsync(
        Guid broadcasterId,
        string botToken,
        string targetChannelId,
        DiscordMessagePayload payload,
        CancellationToken ct
    )
    {
        Result<string> posted = await PostMessagePayloadAsync(
            botToken,
            targetChannelId,
            payload,
            ct
        );
        if (posted.IsSuccess || posted.ErrorCode != "DISCORD_UNAUTHORIZED")
            return posted;

        Result raised = await EnsureChannelAccessAsync(broadcasterId, targetChannelId, ct);
        if (raised.IsSuccess)
            return await PostMessagePayloadAsync(botToken, targetChannelId, payload, ct);

        return (raised.ErrorCode == "DISCORD_CANNOT_RAISE_PERMISSIONS") switch
        {
            true => Result.Failure<string>(raised.ErrorMessage, raised.ErrorCode),
            false => posted,
        };
    }

    /// <summary>
    /// Gives the bot what it needs to post in <paramref name="channelId"/>: when the bot's effective View Channel
    /// or Send Messages is denied there, it adds an allow overwrite for itself (keeping every other bit of any
    /// overwrite it already has) — the only thing a channel can hide from a bot. A channel the bot can already post
    /// in is left alone and answers <c>DISCORD_UNAUTHORIZED</c>, so the caller keeps the original failure.
    /// Discord lets the bot grant only what its Manage Roles permission allows; a refusal answers
    /// <c>DISCORD_CANNOT_RAISE_PERMISSIONS</c> with the one thing to allow.
    /// </summary>
    private async Task<Result> EnsureChannelAccessAsync(
        Guid broadcasterId,
        string channelId,
        CancellationToken ct
    )
    {
        List<string?> guildIds = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.BroadcasterId == broadcasterId && c.Provider == Provider && c.DeletedAt == null
            )
            .Select(c => c.ProviderAccountId)
            .ToListAsync(ct);

        foreach (string guildId in guildIds.OfType<string>())
        {
            Result<BotRoleContext> context = await ResolveBotRoleContextAsync(
                broadcasterId,
                guildId,
                ct
            );
            if (context.IsFailure)
                return Result.Failure(context.ErrorMessage, context.ErrorCode);

            Result<List<DiscordGuildChannelWire>> channels = await GetAsync<
                List<DiscordGuildChannelWire>
            >(broadcasterId, $"guilds/{Uri.EscapeDataString(guildId)}/channels", ct);
            if (channels.IsFailure)
                return Result.Failure(channels.ErrorMessage, channels.ErrorCode);

            DiscordGuildChannelWire? channel = channels.Value.FirstOrDefault(c =>
                c.Id == channelId
            );
            if (channel is null)
                continue;

            (bool canView, bool canSend) = EvaluateChannelPermissions(
                context.Value,
                guildId,
                channel.PermissionOverwrites
            );
            if (canView && canSend)
                return Result.Failure("The bot already has access.", "DISCORD_UNAUTHORIZED");

            return await GrantBotChannelAccessAsync(broadcasterId, context.Value, channel, ct);
        }

        return Result.Failure("The channel is not in a linked server.", "DISCORD_UNAUTHORIZED");
    }

    private async Task<Result> GrantBotChannelAccessAsync(
        Guid broadcasterId,
        BotRoleContext context,
        DiscordGuildChannelWire channel,
        CancellationToken ct
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return Result.Failure(token.ErrorMessage, token.ErrorCode);

        DiscordPermissionOverwriteWire? own = channel.PermissionOverwrites?.FirstOrDefault(o =>
            o.Type == 1 && o.Id == context.BotUserId
        );
        ulong allow = (own is null ? 0 : ParsePermissionBits(own.Allow)) | BotChannelNeeds;
        ulong deny = (own is null ? 0 : ParsePermissionBits(own.Deny)) & ~BotChannelNeeds;

        using HttpRequestMessage request = new(
            HttpMethod.Put,
            $"{DiscordApiBase}/channels/{Uri.EscapeDataString(channel.Id)}"
                + $"/permissions/{Uri.EscapeDataString(context.BotUserId)}"
        )
        {
            Content = JsonContent.Create(
                new
                {
                    allow = allow.ToString(),
                    deny = deny.ToString(),
                    type = 1,
                },
                options: WireJson
            ),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation(
                    "The Discord bot raised its own access in channel {ChannelId}",
                    channel.Id
                );
                return Result.Success();
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord channel permission grant failed (transport).");
            return Result.Failure("Discord request failed.", "DISCORD_TRANSPORT");
        }

        return Result.Failure(
            $"The bot could not give itself access to #{channel.Name ?? channel.Id}. Give the bot's role the "
                + "Manage Roles permission in Server Settings > Roles, then try again.",
            "DISCORD_CANNOT_RAISE_PERMISSIONS"
        );
    }

    public async Task<Result<string>> OpenDmChannelAsync(
        Guid broadcasterId,
        string discordMemberId,
        CancellationToken ct = default
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"{DiscordApiBase}/users/@me/channels"
        )
        {
            Content = JsonContent.Create(new { recipient_id = discordMemberId }, options: WireJson),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord DM-channel open failed (transport).");
            return Result.Failure<string>("Discord request failed.", "DISCORD_TRANSPORT");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return await MapPostErrorAsync(response, ct);

            try
            {
                DiscordMessageResponse? body =
                    await response.Content.ReadFromJsonAsync<DiscordMessageResponse>(WireJson, ct);
                return (body is null || string.IsNullOrEmpty(body.Id)) switch
                {
                    true => Result.Failure<string>(
                        "Discord returned no DM channel id.",
                        "DISCORD_ERROR"
                    ),
                    false => Result.Success(body.Id),
                };
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Malformed Discord DM-channel response.");
                return Result.Failure<string>("Discord returned malformed data.", "DISCORD_ERROR");
            }
        }
    }

    public async Task<Result<string>> PostButtonMessageAsync(
        Guid broadcasterId,
        string targetChannelId,
        DiscordOptInButton button,
        CancellationToken ct = default
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        // A Discord message action row (type 1) carrying a single primary button (type 2). The custom_id
        // carries the notify-role id so the interaction handler knows which role to toggle.
        DiscordMessagePayload payload = new(
            button.MessageContent,
            Embeds: null,
            AllowedMentions: null,
            Components:
            [
                new(
                    Type: 1,
                    Components:
                    [
                        new(
                            Type: 2,
                            Style: 1,
                            Label: button.ButtonLabel,
                            CustomId: $"notify_optin:{button.NotificationRoleId:N}"
                        ),
                    ]
                ),
            ]
        );

        return await PostRepairingAccessAsync(
            broadcasterId,
            token.Value,
            targetChannelId,
            payload,
            ct
        );
    }

    public async Task<Result> AddMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    ) =>
        await ModifyMemberRoleAsync(
            broadcasterId,
            HttpMethod.Put,
            guildId,
            discordMemberId,
            discordRoleId,
            ct
        );

    public async Task<Result> RemoveMemberRoleAsync(
        Guid broadcasterId,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct = default
    ) =>
        await ModifyMemberRoleAsync(
            broadcasterId,
            HttpMethod.Delete,
            guildId,
            discordMemberId,
            discordRoleId,
            ct
        );

    public async Task<Result<DiscordGuildInfoDto>> GetGuildAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        Result<DiscordGuildWire> guild = await GetAsync<DiscordGuildWire>(
            broadcasterId,
            $"guilds/{Uri.EscapeDataString(guildId)}",
            ct
        );
        if (guild.IsFailure)
            return Result.Failure<DiscordGuildInfoDto>(
                guild.ErrorMessage,
                guild.ErrorCode,
                guild.ErrorDetail
            );
        return Result.Success(
            new DiscordGuildInfoDto(
                guild.Value.Id,
                guild.Value.Name,
                guild.Value.Icon,
                guild.Value.Description
            )
        );
    }

    public async Task<Result<IReadOnlyList<DiscordGuildRoleDto>>> GetGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        Result<List<DiscordGuildRoleWire>> roles = await GetAsync<List<DiscordGuildRoleWire>>(
            broadcasterId,
            $"guilds/{Uri.EscapeDataString(guildId)}/roles",
            ct
        );
        if (roles.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordGuildRoleDto>>(
                roles.ErrorMessage,
                roles.ErrorCode,
                roles.ErrorDetail
            );
        IReadOnlyList<DiscordGuildRoleDto> dtos =
        [
            .. roles.Value.Select(r => new DiscordGuildRoleDto(
                r.Id,
                r.Name,
                r.Color,
                r.Position,
                r.Managed,
                r.Mentionable,
                r.Permissions
            )),
        ];
        return Result.Success(dtos);
    }

    public async Task<Result<IReadOnlyList<DiscordGuildMemberDto>>> SearchGuildMembersAsync(
        Guid broadcasterId,
        string guildId,
        string? query,
        int limit,
        CancellationToken ct = default
    )
    {
        int bounded = Math.Clamp(limit, 1, 1000);
        string guildPath = $"guilds/{Uri.EscapeDataString(guildId)}/members";
        string path = string.IsNullOrWhiteSpace(query) switch
        {
            true => $"{guildPath}?limit={bounded}",
            false =>
                $"{guildPath}/search?query={Uri.EscapeDataString(query.Trim())}&limit={bounded}",
        };

        Result<List<DiscordMemberProfileWire>> members = await GetAsync<
            List<DiscordMemberProfileWire>
        >(broadcasterId, path, ct);
        if (members.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordGuildMemberDto>>(
                members.ErrorMessage,
                members.ErrorCode,
                members.ErrorDetail
            );

        IReadOnlyList<DiscordGuildMemberDto> dtos =
        [
            .. members.Value.Where(m => m.User is not null).Select(ToMemberDto),
        ];
        return Result.Success(dtos);
    }

    public async Task<Result<DiscordGuildMemberDto>> GetGuildMemberAsync(
        Guid broadcasterId,
        string guildId,
        string memberId,
        CancellationToken ct = default
    )
    {
        Result<DiscordMemberProfileWire> member = await GetAsync<DiscordMemberProfileWire>(
            broadcasterId,
            $"guilds/{Uri.EscapeDataString(guildId)}/members/{Uri.EscapeDataString(memberId)}",
            ct
        );
        if (member.IsFailure)
            return Result.Failure<DiscordGuildMemberDto>(
                member.ErrorMessage,
                member.ErrorCode,
                member.ErrorDetail
            );
        if (member.Value.User is null)
            return Result.Failure<DiscordGuildMemberDto>(
                "Discord returned a member without a user.",
                "DISCORD_ERROR"
            );

        return Result.Success(ToMemberDto(member.Value));
    }

    private static DiscordGuildMemberDto ToMemberDto(DiscordMemberProfileWire member)
    {
        DiscordMemberUserWire user = member.User!;
        string displayName = member.Nick ?? user.GlobalName ?? user.Username;
        string? avatarUrl = (user.Avatar is null) switch
        {
            true => null,
            false => $"https://cdn.discordapp.com/avatars/{user.Id}/{user.Avatar}.png",
        };

        return new DiscordGuildMemberDto(user.Id, user.Username, displayName, avatarUrl);
    }

    public async Task<Result<IReadOnlyList<DiscordGuildChannelDto>>> GetGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        Result<List<DiscordGuildChannelWire>> channels = await GetAsync<
            List<DiscordGuildChannelWire>
        >(broadcasterId, $"guilds/{Uri.EscapeDataString(guildId)}/channels", ct);
        if (channels.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordGuildChannelDto>>(
                channels.ErrorMessage,
                channels.ErrorCode,
                channels.ErrorDetail
            );
        IReadOnlyList<DiscordGuildChannelDto> dtos =
        [
            .. channels.Value.Select(c => new DiscordGuildChannelDto(
                c.Id,
                c.Name,
                c.Type,
                c.ParentId,
                c.Position
            )),
        ];
        return Result.Success(dtos);
    }

    public async Task<Result<string>> CreateChannelInviteAsync(
        Guid broadcasterId,
        string channelId,
        CancellationToken ct = default
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"{DiscordApiBase}/channels/{Uri.EscapeDataString(channelId)}/invites"
        )
        {
            // Permanent (max_age 0), unlimited-use (max_uses 0), not forced-unique — Discord returns an
            // existing matching invite rather than minting a fresh code every time !discord runs.
            Content = JsonContent.Create(
                new DiscordCreateInvitePayload(0, 0, false, false),
                options: WireJson
            ),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord invite creation failed (transport).");
            return Result.Failure<string>("Discord request failed.", "DISCORD_TRANSPORT");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return await MapPostErrorAsync(response, ct);

            try
            {
                DiscordInviteWire? body =
                    await response.Content.ReadFromJsonAsync<DiscordInviteWire>(WireJson, ct);
                return (body is null || string.IsNullOrEmpty(body.Code)) switch
                {
                    true => Result.Failure<string>(
                        "Discord returned no invite code.",
                        "DISCORD_ERROR"
                    ),
                    false => Result.Success(body.Code),
                };
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Malformed Discord invite response.");
                return Result.Failure<string>("Malformed Discord response.", "DISCORD_TRANSPORT");
            }
        }
    }

    /// <summary>Discord's Manage Roles permission bit (1 &lt;&lt; 28).</summary>
    private const ulong ManageRolesPermission = 0x10000000;

    /// <summary>Discord's Administrator permission bit (1 &lt;&lt; 3) — bypasses every channel overwrite.</summary>
    private const ulong AdministratorPermission = 0x8;

    /// <summary>Discord's View Channel permission bit (1 &lt;&lt; 10).</summary>
    private const ulong ViewChannelPermission = 0x400;

    /// <summary>Discord's Send Messages permission bit (1 &lt;&lt; 11).</summary>
    private const ulong SendMessagesPermission = 0x800;

    /// <summary>What the bot needs in a channel to post a notification: View Channel, Send Messages, Embed Links
    /// (0x4000) and Read Message History (0x10000).</summary>
    private const ulong BotChannelNeeds = 0x400 | 0x800 | 0x4000 | 0x10000;

    public async Task<Result> ValidateRoleAssignableAsync(
        Guid broadcasterId,
        string guildId,
        string roleId,
        CancellationToken ct = default
    )
    {
        Result<BotRoleContext> context = await ResolveBotRoleContextAsync(
            broadcasterId,
            guildId,
            ct
        );
        if (context.IsFailure)
            return Result.Failure(context.ErrorMessage, context.ErrorCode, context.ErrorDetail);

        DiscordGuildRoleDto? targetRole = context.Value.GuildRoles.FirstOrDefault(r =>
            r.Id == roleId
        );
        if (targetRole is null)
            return Result.Failure(
                "The configured live role no longer exists in this Discord server.",
                "DISCORD_NOT_FOUND"
            );

        return EvaluateRoleAssignability(context.Value, targetRole);
    }

    public async Task<Result<IReadOnlyList<DiscordAssignableRoleDto>>> GetAssignableGuildRolesAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        Result<BotRoleContext> context = await ResolveBotRoleContextAsync(
            broadcasterId,
            guildId,
            ct
        );
        if (context.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordAssignableRoleDto>>(
                context.ErrorMessage,
                context.ErrorCode,
                context.ErrorDetail
            );

        List<DiscordAssignableRoleDto> dtos = [];
        foreach (DiscordGuildRoleDto role in context.Value.GuildRoles)
        {
            Result assignable = EvaluateRoleAssignability(context.Value, role);
            dtos.Add(
                new(
                    role.Id,
                    role.Name,
                    role.Color,
                    role.Position,
                    role.Managed,
                    role.Mentionable,
                    role.Permissions,
                    assignable.IsSuccess,
                    assignable.IsFailure ? assignable.ErrorCode : null,
                    assignable.IsFailure ? assignable.ErrorMessage : null
                )
            );
        }
        return Result.Success<IReadOnlyList<DiscordAssignableRoleDto>>(dtos);
    }

    public async Task<
        Result<IReadOnlyList<DiscordPostableChannelDto>>
    > GetPostableGuildChannelsAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct = default
    )
    {
        Result<BotRoleContext> context = await ResolveBotRoleContextAsync(
            broadcasterId,
            guildId,
            ct
        );
        if (context.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordPostableChannelDto>>(
                context.ErrorMessage,
                context.ErrorCode,
                context.ErrorDetail
            );

        Result<List<DiscordGuildChannelWire>> channels = await GetAsync<
            List<DiscordGuildChannelWire>
        >(broadcasterId, $"guilds/{Uri.EscapeDataString(guildId)}/channels", ct);
        if (channels.IsFailure)
            return Result.Failure<IReadOnlyList<DiscordPostableChannelDto>>(
                channels.ErrorMessage,
                channels.ErrorCode,
                channels.ErrorDetail
            );

        List<DiscordPostableChannelDto> dtos = [];
        foreach (DiscordGuildChannelWire channel in channels.Value)
        {
            (bool canView, bool canSend) = EvaluateChannelPermissions(
                context.Value,
                guildId,
                channel.PermissionOverwrites
            );
            bool canPost = canView && canSend;
            (string? code, string? reason) = canPost switch
            {
                true => (null, null),
                false => BuildChannelUnavailableReason(
                    canView,
                    canSend,
                    channel.Name ?? channel.Id
                ),
            };
            dtos.Add(
                new(
                    channel.Id,
                    channel.Name,
                    channel.Type,
                    channel.ParentId,
                    channel.Position,
                    canPost,
                    code,
                    reason
                )
            );
        }
        return Result.Success<IReadOnlyList<DiscordPostableChannelDto>>(dtos);
    }

    /// <summary>
    /// Resolves the bot's own guild-member state once — its user id, the roles it holds (plus @everyone, whose
    /// permissions apply to every member including the bot), their combined permission bitfield, and its
    /// highest role position — so a role/channel listing spends 3 Discord round-trips total instead of 3 per
    /// item.
    /// </summary>
    private async Task<Result<BotRoleContext>> ResolveBotRoleContextAsync(
        Guid broadcasterId,
        string guildId,
        CancellationToken ct
    )
    {
        Result<DiscordCurrentUserWire> currentUser = await GetAsync<DiscordCurrentUserWire>(
            broadcasterId,
            "users/@me",
            ct
        );
        if (currentUser.IsFailure)
            return Result.Failure<BotRoleContext>(
                currentUser.ErrorMessage,
                currentUser.ErrorCode,
                currentUser.ErrorDetail
            );

        Result<DiscordGuildMemberWire> botMember = await GetAsync<DiscordGuildMemberWire>(
            broadcasterId,
            $"guilds/{Uri.EscapeDataString(guildId)}/members/{Uri.EscapeDataString(currentUser.Value.Id)}",
            ct
        );
        if (botMember.IsFailure)
            return Result.Failure<BotRoleContext>(
                botMember.ErrorMessage,
                botMember.ErrorCode,
                botMember.ErrorDetail
            );

        Result<IReadOnlyList<DiscordGuildRoleDto>> guildRoles = await GetGuildRolesAsync(
            broadcasterId,
            guildId,
            ct
        );
        if (guildRoles.IsFailure)
            return Result.Failure<BotRoleContext>(
                guildRoles.ErrorMessage,
                guildRoles.ErrorCode,
                guildRoles.ErrorDetail
            );

        // The @everyone role's permissions (id == guildId) apply to every member, including the bot.
        HashSet<string> botRoleIds = [.. botMember.Value.Roles, guildId];
        List<DiscordGuildRoleDto> botRoles =
        [
            .. guildRoles.Value.Where(r => botRoleIds.Contains(r.Id)),
        ];

        ulong permissionBits = 0;
        foreach (DiscordGuildRoleDto role in botRoles)
            if (ulong.TryParse(role.Permissions, out ulong bits))
                permissionBits |= bits;

        int botHighestPosition = botRoles.Count == 0 ? 0 : botRoles.Max(r => r.Position);

        return Result.Success(
            new BotRoleContext(
                currentUser.Value.Id,
                botRoleIds,
                permissionBits,
                botHighestPosition,
                [.. guildRoles.Value]
            )
        );
    }

    /// <summary>The hierarchy/permission check shared by <see cref="ValidateRoleAssignableAsync"/> and
    /// <see cref="GetAssignableGuildRolesAsync"/> — never reimplemented a second time.</summary>
    private static Result EvaluateRoleAssignability(
        BotRoleContext context,
        DiscordGuildRoleDto targetRole
    )
    {
        if ((context.PermissionBits & ManageRolesPermission) == 0)
            return Result.Failure(
                "The bot needs the Manage Roles permission in this Discord server to manage the "
                    + "live role. Grant Manage Roles to the bot's role in Server Settings > Roles.",
                "DISCORD_MISSING_MANAGE_ROLES"
            );

        if (context.BotHighestPosition <= targetRole.Position)
            return Result.Failure(
                $"The bot's role must be above '{targetRole.Name}' in Server Settings > Roles for "
                    + "the bot to apply or remove the live role.",
                "DISCORD_ROLE_HIERARCHY"
            );

        return Result.Success();
    }

    /// <summary>
    /// The bot's effective View Channel / Send Messages permissions in one channel: starts from the bot's
    /// combined role permissions, then applies Discord's own overwrite precedence — @everyone overwrite, then
    /// the bot's role overwrites (OR'd together), then a bot-specific member overwrite — exactly as Discord
    /// itself resolves it, so a channel-level deny wins over a guild-level allow.
    /// </summary>
    private static (bool CanView, bool CanSend) EvaluateChannelPermissions(
        BotRoleContext context,
        string guildId,
        IReadOnlyList<DiscordPermissionOverwriteWire>? overwrites
    )
    {
        if ((context.PermissionBits & AdministratorPermission) != 0)
            return (true, true);

        ulong permissions = context.PermissionBits;
        if (overwrites is { Count: > 0 })
        {
            DiscordPermissionOverwriteWire? everyoneOverwrite = overwrites.FirstOrDefault(o =>
                o.Type == 0 && o.Id == guildId
            );
            if (everyoneOverwrite is not null)
            {
                permissions &= ~ParsePermissionBits(everyoneOverwrite.Deny);
                permissions |= ParsePermissionBits(everyoneOverwrite.Allow);
            }

            ulong roleAllow = 0;
            ulong roleDeny = 0;
            foreach (
                DiscordPermissionOverwriteWire overwrite in overwrites.Where(o =>
                    o.Type == 0 && o.Id != guildId && context.BotRoleIds.Contains(o.Id)
                )
            )
            {
                roleAllow |= ParsePermissionBits(overwrite.Allow);
                roleDeny |= ParsePermissionBits(overwrite.Deny);
            }
            permissions &= ~roleDeny;
            permissions |= roleAllow;

            DiscordPermissionOverwriteWire? memberOverwrite = overwrites.FirstOrDefault(o =>
                o.Type == 1 && o.Id == context.BotUserId
            );
            if (memberOverwrite is not null)
            {
                permissions &= ~ParsePermissionBits(memberOverwrite.Deny);
                permissions |= ParsePermissionBits(memberOverwrite.Allow);
            }
        }

        return (
            (permissions & ViewChannelPermission) != 0,
            (permissions & SendMessagesPermission) != 0
        );
    }

    private static ulong ParsePermissionBits(string value) =>
        ulong.TryParse(value, out ulong bits) ? bits : 0;

    private static (string Code, string Reason) BuildChannelUnavailableReason(
        bool canView,
        bool canSend,
        string channelLabel
    )
    {
        string missing = (canView, canSend) switch
        {
            (false, false) => "View Channel and Send Messages",
            (false, true) => "View Channel",
            _ => "Send Messages",
        };
        return (
            "DISCORD_CHANNEL_PERMISSION_DENIED",
            $"The bot is missing {missing} permission in #{channelLabel} — a permission overwrite on "
                + "that channel blocks it even though the bot's server-wide role would otherwise allow "
                + "it. Check the channel's Permissions tab in Discord and allow it for the bot's role."
        );
    }

    /// <summary>The bot's own resolved guild-member state, computed once per directory read (S055c).</summary>
    private sealed record BotRoleContext(
        string BotUserId,
        HashSet<string> BotRoleIds,
        ulong PermissionBits,
        int BotHighestPosition,
        List<DiscordGuildRoleDto> GuildRoles
    );

    // ─── Core HTTP ───────────────────────────────────────────────────────────

    /// <summary>Authenticated GET against the Discord REST API, deserialized to the wire shape.</summary>
    private async Task<Result<T>> GetAsync<T>(Guid broadcasterId, string path, CancellationToken ct)
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return Result.Failure<T>(token.ErrorMessage, token.ErrorCode);

        using HttpRequestMessage request = new(HttpMethod.Get, $"{DiscordApiBase}/{path}");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord read failed (transport).");
            return Result.Failure<T>("Discord request failed.", "DISCORD_TRANSPORT");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                Result<string> error = await MapPostErrorAsync(response, ct);
                return Result.Failure<T>(error.ErrorMessage, error.ErrorCode, error.ErrorDetail);
            }

            try
            {
                T? body = await response.Content.ReadFromJsonAsync<T>(WireJson, ct);
                return (body is null) switch
                {
                    true => Result.Failure<T>("Discord returned an empty body.", "DISCORD_ERROR"),
                    false => Result.Success(body),
                };
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Malformed Discord read response.");
                return Result.Failure<T>("Malformed Discord response.", "DISCORD_TRANSPORT");
            }
        }
    }

    private async Task<Result<string>> PostMessagePayloadAsync(
        string botToken,
        string targetChannelId,
        DiscordMessagePayload payload,
        CancellationToken ct
    )
    {
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"{DiscordApiBase}/channels/{Uri.EscapeDataString(targetChannelId)}/messages"
        )
        {
            Content = JsonContent.Create(payload, options: WireJson),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {botToken}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord post to channel failed (transport).");
            return Result.Failure<string>("Discord request failed.", "DISCORD_TRANSPORT");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return await MapPostErrorAsync(response, ct);

            try
            {
                DiscordMessageResponse? body =
                    await response.Content.ReadFromJsonAsync<DiscordMessageResponse>(WireJson, ct);
                return (body is null || string.IsNullOrEmpty(body.Id)) switch
                {
                    true => Result.Failure<string>(
                        "Discord returned no message id.",
                        "DISCORD_ERROR"
                    ),
                    false => Result.Success(body.Id),
                };
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Malformed Discord message response.");
                return Result.Failure<string>("Malformed Discord response.", "DISCORD_TRANSPORT");
            }
        }
    }

    private async Task<Result> ModifyMemberRoleAsync(
        Guid broadcasterId,
        HttpMethod method,
        string guildId,
        string discordMemberId,
        string discordRoleId,
        CancellationToken ct
    )
    {
        Result<string> token = await ResolveBotTokenAsync(broadcasterId, ct);
        if (token.IsFailure)
            return token;

        string url =
            $"{DiscordApiBase}/guilds/{Uri.EscapeDataString(guildId)}"
            + $"/members/{Uri.EscapeDataString(discordMemberId)}"
            + $"/roles/{Uri.EscapeDataString(discordRoleId)}";

        using HttpRequestMessage request = new(method, url);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bot {token.Value}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Discord member-role change failed (transport).");
            return Result.Failure("Discord request failed.", "DISCORD_TRANSPORT");
        }

        using (response)
        {
            return response.IsSuccessStatusCode switch
            {
                true => Result.Success(),
                false => await MapPostErrorAsync(response, ct),
            };
        }
    }

    private async Task<Result<string>> MapPostErrorAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        (string code, string message) = response.StatusCode switch
        {
            // A 401/403 from Discord means the stored bot token is invalid/expired or the bot lost access —
            // a reconnect-the-bot state, not a transient failure. Surface a message the dashboard can show as
            // a reconnect prompt (the controller maps DISCORD_UNAUTHORIZED to a 409, not a raw 500).
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (
                "DISCORD_UNAUTHORIZED",
                "Discord authorization is invalid or expired. Reconnect the Discord bot to continue."
            ),
            HttpStatusCode.NotFound => (
                "DISCORD_NOT_FOUND",
                $"Discord request failed ({(int)response.StatusCode})."
            ),
            HttpStatusCode.TooManyRequests => (
                "DISCORD_RATE_LIMITED",
                $"Discord request failed ({(int)response.StatusCode})."
            ),
            _ => ("DISCORD_ERROR", $"Discord request failed ({(int)response.StatusCode})."),
        };
        string? detail = await SafeReadBodyAsync(response, ct);
        _logger.LogWarning(
            "Discord request failed: {Status} ({Code})",
            (int)response.StatusCode,
            code
        );
        return Result.Failure<string>(message, code, detail);
    }

    private static async Task<string?> SafeReadBodyAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        try
        {
            string body = await response.Content.ReadAsStringAsync(ct);
            // Discord error bodies are small JSON; cap the captured detail to avoid log bloat.
            return body.Length > 500 ? body[..500] : body;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves the PLATFORM's static Discord Application bot token — never a per-channel OAuth artifact (see
    /// the class remarks: S-PL4). First confirms a live <c>(BroadcasterId, Provider="discord")</c> guild-link
    /// connection exists (fails closed as <c>DISCORD_NOT_CONNECTED</c> otherwise), then resolves
    /// <c>discord.bot_token</c> (DB-vaulted first, then <c>Discord:BotToken</c> / <c>DISCORD_BOT_TOKEN</c>). A
    /// connected channel with no platform token configured fails closed as a DISTINCT, actionable error — never
    /// by sending a credential that is not the bot's own to Discord.
    /// </summary>
    private async Task<Result<string>> ResolveBotTokenAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        bool connected = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .AnyAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && c.Provider == Provider
                    && c.DeletedAt == null,
                ct
            );
        if (!connected)
            return Result.Failure<string>(
                "No connected Discord bot for this channel.",
                "DISCORD_NOT_CONNECTED"
            );

        string? botToken = await _credentials.GetValueAsync(Provider, "bot_token", ct);
        if (string.IsNullOrWhiteSpace(botToken))
            return Result.Failure<string>(
                "The Discord bot token is not configured on this server. Set Discord:BotToken "
                    + "(or DISCORD_BOT_TOKEN) to the bot's token from the Discord Developer Portal.",
                "DISCORD_BOT_TOKEN_NOT_CONFIGURED"
            );

        return Result.Success(botToken);
    }

    // ─── Payload shaping ─────────────────────────────────────────────────────

    /// <summary>Prefixes the content with the role mention so the ping actually renders in the message body.</summary>
    private static string BuildContent(string content, string? pingRoleId) =>
        string.IsNullOrEmpty(pingRoleId) ? content : $"<@&{pingRoleId}> {content}";

    /// <summary>Restricts mentions to only the one ping role (never @everyone / @here / arbitrary users).</summary>
    private static DiscordAllowedMentions? BuildAllowedMentions(string? pingRoleId) =>
        string.IsNullOrEmpty(pingRoleId) switch
        {
            true => new([], []),
            false => new DiscordAllowedMentions([], [pingRoleId]),
        };

    private static DiscordEmbedPayload ToWireEmbed(DiscordEmbedDto embed, DateTimeOffset? sentAt) =>
        new(
            embed.Title,
            embed.Description,
            ParseColor(embed.Color),
            embed.ThumbnailUrl is null ? null : new DiscordEmbedMedia(embed.ThumbnailUrl),
            embed.ImageUrl is null ? null : new DiscordEmbedMedia(embed.ImageUrl),
            (embed.FooterText is null) switch
            {
                true => null,
                false => new DiscordEmbedFooter(embed.FooterText, embed.FooterIconUrl),
            },
            (embed.Fields is null) switch
            {
                true => null,
                false =>
                [
                    .. embed.Fields.Select(f => new DiscordEmbedFieldPayload(
                        f.Name,
                        f.Value,
                        f.Inline
                    )),
                ],
            },
            embed.TitleUrl,
            string.IsNullOrWhiteSpace(embed.AuthorName) switch
            {
                true => null,
                false => new DiscordEmbedAuthor(
                    embed.AuthorName,
                    embed.AuthorUrl,
                    embed.AuthorIconUrl
                ),
            },
            embed.ShowTimestamp ? TimestampOf(sentAt) : null
        );

    /// <summary>Discord reads the embed time as ISO 8601.</summary>
    private static string TimestampOf(DateTimeOffset? sentAt) =>
        (sentAt ?? DateTimeOffset.UtcNow).UtcDateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            System.Globalization.CultureInfo.InvariantCulture
        );

    /// <summary>
    /// The embed's link button: one action row holding one link button (type 2, style 5, which opens the
    /// address and has no custom id). Discord refuses a button with no label or no address, so a half-set
    /// button sends no row, and a label over 80 characters is cut to the limit.
    /// </summary>
    private static IReadOnlyList<DiscordComponent>? LinkButtonRow(DiscordEmbedDto? embed)
    {
        if (
            embed is null
            || string.IsNullOrWhiteSpace(embed.ButtonLabel)
            || string.IsNullOrWhiteSpace(embed.ButtonUrl)
        )
            return null;

        string label = (embed.ButtonLabel.Length > MaxButtonLabelLength) switch
        {
            true => embed.ButtonLabel[..MaxButtonLabelLength],
            false => embed.ButtonLabel,
        };

        return
        [
            new(
                ActionRowType,
                Components:
                [
                    new(ButtonType, Style: LinkButtonStyle, Label: label, Url: embed.ButtonUrl),
                ]
            ),
        ];
    }

    /// <summary>Parses a <c>#rrggbb</c> / <c>rrggbb</c> hex color into Discord's integer color, else null.</summary>
    private static int? ParseColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return null;
        string hex = color.TrimStart('#');
        return int.TryParse(
            hex,
            System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture,
            out int value
        ) switch
        {
            true => value,
            false => null,
        };
    }

    // ─── Discord wire DTOs (System.Text.Json — Discord's own snake/camel wire) ─

    private sealed record DiscordMessagePayload(
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("embeds")] IReadOnlyList<DiscordEmbedPayload>? Embeds,
        [property: JsonPropertyName("allowed_mentions")] DiscordAllowedMentions? AllowedMentions,
        [property: JsonPropertyName("components")]
            IReadOnlyList<DiscordComponent>? Components = null
    );

    private sealed record DiscordAllowedMentions(
        [property: JsonPropertyName("parse")] IReadOnlyList<string> Parse,
        [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles
    );

    private sealed record DiscordComponent(
        [property: JsonPropertyName("type")] int Type,
        [property: JsonPropertyName("components")]
            IReadOnlyList<DiscordComponent>? Components = null,
        [property: JsonPropertyName("style")] int? Style = null,
        [property: JsonPropertyName("label")] string? Label = null,
        [property: JsonPropertyName("custom_id")] string? CustomId = null,
        [property: JsonPropertyName("url")] string? Url = null
    );

    private sealed record DiscordEmbedPayload(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("color")] int? Color,
        [property: JsonPropertyName("thumbnail")] DiscordEmbedMedia? Thumbnail,
        [property: JsonPropertyName("image")] DiscordEmbedMedia? Image,
        [property: JsonPropertyName("footer")] DiscordEmbedFooter? Footer,
        [property: JsonPropertyName("fields")] IReadOnlyList<DiscordEmbedFieldPayload>? Fields,
        [property: JsonPropertyName("url")] string? Url = null,
        [property: JsonPropertyName("author")] DiscordEmbedAuthor? Author = null,
        [property: JsonPropertyName("timestamp")] string? Timestamp = null
    );

    private sealed record DiscordEmbedMedia([property: JsonPropertyName("url")] string Url);

    private sealed record DiscordEmbedFooter(
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("icon_url")] string? IconUrl = null
    );

    private sealed record DiscordEmbedAuthor(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("icon_url")] string? IconUrl
    );

    private sealed record DiscordEmbedFieldPayload(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("value")] string Value,
        [property: JsonPropertyName("inline")] bool Inline
    );

    private sealed record DiscordMessageResponse([property: JsonPropertyName("id")] string Id);

    private sealed record DiscordGuildWire(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("icon")] string? Icon = null,
        [property: JsonPropertyName("description")] string? Description = null
    );

    private sealed record DiscordGuildRoleWire(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("color")] int Color,
        [property: JsonPropertyName("position")] int Position,
        [property: JsonPropertyName("managed")] bool Managed,
        [property: JsonPropertyName("mentionable")] bool Mentionable = false,
        [property: JsonPropertyName("permissions")] string Permissions = "0"
    );

    private sealed record DiscordGuildChannelWire(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("type")] int Type,
        [property: JsonPropertyName("parent_id")] string? ParentId = null,
        [property: JsonPropertyName("position")] int Position = 0,
        [property: JsonPropertyName("permission_overwrites")]
            IReadOnlyList<DiscordPermissionOverwriteWire>? PermissionOverwrites = null
    );

    /// <summary>A channel's permission overwrite (<c>type</c> 0 = role, 1 = member); <c>allow</c>/<c>deny</c>
    /// are Discord's decimal permission bitfields as strings (53-bit-safe wire format).</summary>
    private sealed record DiscordPermissionOverwriteWire(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("type")] int Type,
        [property: JsonPropertyName("allow")] string Allow = "0",
        [property: JsonPropertyName("deny")] string Deny = "0"
    );

    private sealed record DiscordCurrentUserWire([property: JsonPropertyName("id")] string Id);

    private sealed record DiscordGuildMemberWire(
        [property: JsonPropertyName("roles")] List<string> Roles
    );

    /// <summary>A guild member as the member list, search and single-member reads return it.</summary>
    private sealed record DiscordMemberProfileWire(
        [property: JsonPropertyName("user")] DiscordMemberUserWire? User,
        [property: JsonPropertyName("nick")] string? Nick = null
    );

    private sealed record DiscordMemberUserWire(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("username")] string Username,
        [property: JsonPropertyName("global_name")] string? GlobalName = null,
        [property: JsonPropertyName("avatar")] string? Avatar = null
    );

    /// <summary><c>POST /channels/{id}/invites</c> request body.</summary>
    private sealed record DiscordCreateInvitePayload(
        [property: JsonPropertyName("max_age")] int MaxAge,
        [property: JsonPropertyName("max_uses")] int MaxUses,
        [property: JsonPropertyName("temporary")] bool Temporary,
        [property: JsonPropertyName("unique")] bool Unique
    );

    private sealed record DiscordInviteWire([property: JsonPropertyName("code")] string Code);
}
