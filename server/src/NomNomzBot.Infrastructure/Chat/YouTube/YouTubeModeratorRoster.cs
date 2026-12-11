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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// The YouTube moderator list (<c>liveChatModerators</c>). YouTube keys moderators by live chat, so every
/// call needs the ACTIVE chat from <see cref="IYouTubeLiveChatSessionRegistry"/> and the primary channel's
/// token; offline is an honest failure. The dashboard names a moderator by their YouTube channel id
/// (<see cref="ModeratorDto.UserId"/>). Removal needs YouTube's own moderator resource id, so it is looked
/// up from the list first.
/// </summary>
public sealed class YouTubeModeratorRoster : IPlatformModeratorRoster
{
    private const int PageGuard = 100;

    private readonly IYouTubeLiveChatSessionRegistry _sessions;
    private readonly IYouTubeAccessTokenProvider _tokens;
    private readonly IYouTubeLiveChatClient _client;

    public YouTubeModeratorRoster(
        IYouTubeLiveChatSessionRegistry sessions,
        IYouTubeAccessTokenProvider tokens,
        IYouTubeLiveChatClient client
    )
    {
        _sessions = sessions;
        _tokens = tokens;
        _client = client;
    }

    public string Provider => AuthEnums.Platform.YouTube;

    public async Task<Result<List<ModeratorDto>>> GetAsync(Guid broadcasterId, CancellationToken ct)
    {
        Result<ChatAccess> access = await ResolveAccessAsync(broadcasterId, ct);
        if (access.IsFailure)
            return access.WithValue<List<ModeratorDto>>(default!);

        Result<List<YouTubeLiveChatModerator>> all = await ListAllAsync(access.Value, ct);
        if (all.IsFailure)
            return all.WithValue<List<ModeratorDto>>(default!);

        List<ModeratorDto> moderators =
        [
            .. all
                .Value.Select(m => new ModeratorDto(m.ChannelId, m.DisplayName))
                .OrderBy(m => m.Username),
        ];
        return Result.Success(moderators);
    }

    public async Task<Result> AddAsync(Guid broadcasterId, string userId, CancellationToken ct)
    {
        Result<ChatAccess> access = await ResolveAccessAsync(broadcasterId, ct);
        if (access.IsFailure)
            return access;

        Result<string> added = await _client.AddModeratorAsync(
            access.Value.Token,
            access.Value.LiveChatId,
            userId,
            ct
        );
        return added.IsFailure ? added : Result.Success();
    }

    public async Task<Result> RemoveAsync(Guid broadcasterId, string userId, CancellationToken ct)
    {
        Result<ChatAccess> access = await ResolveAccessAsync(broadcasterId, ct);
        if (access.IsFailure)
            return access;

        Result<List<YouTubeLiveChatModerator>> all = await ListAllAsync(access.Value, ct);
        if (all.IsFailure)
            return all;

        YouTubeLiveChatModerator? moderator = all.Value.FirstOrDefault(m =>
            string.Equals(m.ChannelId, userId, StringComparison.Ordinal)
        );
        if (moderator is null)
            return Result.Failure(
                "That viewer is not a moderator of this YouTube live chat.",
                "NOT_FOUND"
            );

        return await _client.RemoveModeratorAsync(access.Value.Token, moderator.Id, ct);
    }

    private async Task<Result<List<YouTubeLiveChatModerator>>> ListAllAsync(
        ChatAccess access,
        CancellationToken ct
    )
    {
        List<YouTubeLiveChatModerator> moderators = [];
        string? pageToken = null;
        int pages = 0;
        do
        {
            Result<YouTubeLiveChatModeratorPage> page = await _client.ListModeratorsAsync(
                access.Token,
                access.LiveChatId,
                pageToken,
                ct
            );
            if (page.IsFailure)
                return page.WithValue<List<YouTubeLiveChatModerator>>(default!);

            moderators.AddRange(page.Value.Moderators);
            pageToken = page.Value.NextPageToken;
        } while (!string.IsNullOrEmpty(pageToken) && ++pages < PageGuard);

        return Result.Success(moderators);
    }

    private async Task<Result<ChatAccess>> ResolveAccessAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        YouTubeLiveChatSession? session = _sessions.Get(broadcasterId);
        if (session is null)
            return Result.Failure<ChatAccess>(
                "The YouTube channel is not live. YouTube only lets the bot read and change "
                    + "moderators during a live stream.",
                "PROVIDER_UNAVAILABLE"
            );

        string? token = await _tokens.GetAccessTokenAsync(session.PrimaryBroadcasterId, ct);
        if (token is null)
            return Result.Failure<ChatAccess>(
                "The YouTube connection has no usable token. Reconnect YouTube.",
                "PROVIDER_NOT_CONNECTED"
            );

        return Result.Success(new ChatAccess(token, session.LiveChatId));
    }

    private sealed record ChatAccess(string Token, string LiveChatId);
}
