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

using Microsoft.AspNetCore.Http;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;

/// <summary>
/// The Helix "Moderation" sub-client (twitch-helix.md §3.2). Pure Helix I/O: it resolves the tenant
/// <see cref="Guid"/> to a Twitch channel id, pre-checks the required scope, builds a
/// <see cref="TwitchHelixRequest"/>, and maps the response through <see cref="ITwitchHelixTransport"/>.
/// It deliberately holds no database or event-bus dependency — mirroring Twitch state into local tables
/// and raising domain events is a separate responsibility owned by the consuming services, which keeps
/// every sub-client thin, uniform, and testable purely at the HTTP seam.
///
/// Many moderation endpoints require both <c>broadcaster_id</c> and <c>moderator_id</c>. The tenant moderates
/// their own channel with their own token, so the single resolved Twitch id is sent for both. Acting as the
/// bot identity (a separate moderator id and token) is a future enhancement.
/// </summary>
public sealed class TwitchModerationApi(
    ITwitchHelixTransport transport,
    ITwitchIdentityResolver identity,
    ITwitchTokenResolver tokens,
    IHttpContextAccessor http,
    IBotModerationMarks marks
) : ITwitchModerationApi
{
    // No request in flight means no person pressed a button: the bot acted on its own, so its notice may speak.
    private void MarkWhenBotMade(bool succeeded, string targetTwitchUserId, string action)
    {
        if (succeeded && http.HttpContext is null)
            marks.Mark(targetTwitchUserId, action);
    }

    private static string BanKind(int? durationSeconds) =>
        durationSeconds.HasValue ? BotModerationActions.Timeout : BotModerationActions.Ban;

    public Task<Result<TwitchBanResult>> BanUserAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        string? reason,
        CancellationToken ct = default
    ) => BanInternalAsync(broadcasterId, targetTwitchUserId, null, reason, ct);

    public Task<Result<TwitchBanResult>> TimeoutUserAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        int durationSeconds,
        string? reason,
        CancellationToken ct = default
    ) => BanInternalAsync(broadcasterId, targetTwitchUserId, durationSeconds, reason, ct);

    [RequiresTwitchScope(TwitchScopes.ModeratorManageBannedUsers)]
    private async Task<Result<TwitchBanResult>> BanInternalAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        int? durationSeconds,
        string? reason,
        CancellationToken ct
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageBannedUsers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchBanResult>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchBanResult>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/bans",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new BanUserBody(new(targetTwitchUserId, durationSeconds, reason)),
            Priority: TwitchCallPriority.UserInteractive
        );

        Result<TwitchBanResult> sent = await transport.SendWithResultAsync<TwitchBanResult>(
            request,
            ct
        );
        MarkWhenBotMade(sent.IsSuccess, targetTwitchUserId, BanKind(durationSeconds));
        return sent;
    }

    public async Task<Result<TwitchBanResult>> BanAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        string? reason,
        CancellationToken ct = default
    )
    {
        // The operator's OWN Twitch id is the moderator_id, and the operator's OWN token signs the call
        // (Auth.Operator resolves it from OperatorUserId). broadcasterTwitchId is the raw Twitch id of the channel
        // being moderated — which may not be a tenant — so it is NEVER resolved from a Guid. Twitch enforces that
        // the operator actually moderates that channel, so there is no privilege escalation.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchBanResult>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/bans",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new BanUserBody(new(targetTwitchUserId, null, reason)),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        Result<TwitchBanResult> sent = await transport.SendWithResultAsync<TwitchBanResult>(
            request,
            ct
        );
        MarkWhenBotMade(sent.IsSuccess, targetTwitchUserId, BotModerationActions.Ban);
        return sent;
    }

    public async Task<Result<TwitchBanResult>> TimeoutAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        int durationSeconds,
        string? reason,
        CancellationToken ct = default
    )
    {
        // Same shape as BanAsOperatorAsync but with a duration — the operator's OWN token signs the timeout and
        // their Twitch id is the moderator_id. broadcasterTwitchId is a raw Twitch id, never a tenant Guid; Twitch
        // enforces the operator actually moderates the channel, so there is no privilege escalation.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchBanResult>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/bans",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new BanUserBody(new(targetTwitchUserId, durationSeconds, reason)),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        Result<TwitchBanResult> sent = await transport.SendWithResultAsync<TwitchBanResult>(
            request,
            ct
        );
        MarkWhenBotMade(sent.IsSuccess, targetTwitchUserId, BotModerationActions.Timeout);
        return sent;
    }

    public async Task<Result> UnbanAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        // Symmetric to BanAsOperatorAsync: the operator's OWN token signs the DELETE and their Twitch id is the
        // moderator_id, so it lifts the ban in any channel Twitch has made them a moderator of. broadcasterTwitchId
        // is a raw Twitch id, never a tenant Guid; Twitch enforces the operator actually moderates the channel.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/bans",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
                new("user_id", targetTwitchUserId),
            ],
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        Result cleared = AsCleared(await transport.SendAsync(request, ct));
        MarkWhenBotMade(cleared.IsSuccess, targetTwitchUserId, BotModerationActions.Unban);
        return cleared;
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageBannedUsers)]
    public async Task<Result> UnbanUserAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageBannedUsers,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/bans",
            TwitchHelixAuth.User,
            broadcasterId,
            Query:
            [
                new("broadcaster_id", channel.Value),
                new("moderator_id", channel.Value),
                new("user_id", targetTwitchUserId),
            ],
            Priority: TwitchCallPriority.UserInteractive
        );

        Result cleared = AsCleared(await transport.SendAsync(request, ct));
        MarkWhenBotMade(cleared.IsSuccess, targetTwitchUserId, BotModerationActions.Unban);
        return cleared;
    }

    /// <summary>
    /// Twitch answers an unban of a user who is not banned with 400 "…is not banned". The caller wanted
    /// the ban gone and it is gone, so that answer is success — a lift that keeps retrying it never
    /// finishes, and a review that reports it as a refused reversal reverses nothing.
    /// </summary>
    private static Result AsCleared(Result unban) =>
        unban
            is { IsFailure: true, ErrorCode: TwitchErrorCodes.TwitchError, ErrorDetail: { } detail }
        && detail.Contains("not banned", StringComparison.OrdinalIgnoreCase)
            ? Result.Success()
            : unban;

    [RequiresTwitchScope(TwitchScopes.ModerationRead)]
    public async Task<Result<TwitchPage<TwitchBannedUser>>> GetBannedUsersAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ModerationRead, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchBannedUser>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchBannedUser>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/banned",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchBannedUser>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadUnbanRequests)]
    public async Task<Result<TwitchPage<TwitchUnbanRequest>>> GetUnbanRequestsAsync(
        Guid broadcasterId,
        string status,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadUnbanRequests,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchUnbanRequest>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchUnbanRequest>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("moderator_id", channel.Value),
            new("status", status),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/unban_requests",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchUnbanRequest>(request, ct);
    }

    public async Task<Result<TwitchPage<TwitchUnbanRequest>>> GetUnbanRequestsAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string status,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token reads the unban-request queue and their Twitch id is the moderator_id. No local
        // scope pre-check is possible (that inspects the tenant token, not the operator's) — Twitch is the authority
        // that the operator moderates the channel and holds moderator:read:unban_requests. broadcasterTwitchId is a
        // raw Twitch id, never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchPage<TwitchUnbanRequest>>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", broadcasterTwitchId),
            new("moderator_id", operatorTwitchId),
            new("status", status),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/unban_requests",
            TwitchHelixAuth.Operator,
            Query: query,
            OperatorUserId: operatorUserId
        );

        return await transport.GetPageAsync<TwitchUnbanRequest>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageUnbanRequests)]
    public async Task<Result<TwitchUnbanRequest>> ResolveUnbanRequestAsync(
        Guid broadcasterId,
        string unbanRequestId,
        string status,
        string? resolutionText,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageUnbanRequests,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchUnbanRequest>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchUnbanRequest>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("moderator_id", channel.Value),
            new("unban_request_id", unbanRequestId),
            new("status", status),
        ];
        if (resolutionText is not null)
            query.Add(new("resolution_text", resolutionText));

        TwitchHelixRequest request = new(
            HttpMethod.Patch,
            "moderation/unban_requests",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchUnbanRequest>(request, ct);
    }

    public async Task<Result<TwitchUnbanRequest>> ResolveUnbanRequestAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string unbanRequestId,
        string status,
        string? resolutionText,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token resolves the request and their Twitch id is the moderator_id, so Twitch records
        // the operator as the resolver. No local scope pre-check is possible (that inspects the tenant token) —
        // Twitch is the authority that the operator moderates the channel and holds moderator:manage:unban_requests.
        // broadcasterTwitchId is a raw Twitch id, never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchUnbanRequest>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", broadcasterTwitchId),
            new("moderator_id", operatorTwitchId),
            new("unban_request_id", unbanRequestId),
            new("status", status),
        ];
        if (resolutionText is not null)
            query.Add(new("resolution_text", resolutionText));

        TwitchHelixRequest request = new(
            HttpMethod.Patch,
            "moderation/unban_requests",
            TwitchHelixAuth.Operator,
            Query: query,
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchUnbanRequest>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadBlockedTerms)]
    public async Task<Result<TwitchPage<TwitchBlockedTerm>>> GetBlockedTermsAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadBlockedTerms,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchBlockedTerm>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchBlockedTerm>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("moderator_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/blocked_terms",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchBlockedTerm>(request, ct);
    }

    public async Task<Result<TwitchPage<TwitchBlockedTerm>>> GetBlockedTermsAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token reads the block list and their Twitch id is the moderator_id. No local scope
        // pre-check is possible (that inspects the tenant token) — Twitch is the authority that the operator
        // moderates the channel and holds moderator:read:blocked_terms. broadcasterTwitchId is a raw Twitch id,
        // never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchPage<TwitchBlockedTerm>>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", broadcasterTwitchId),
            new("moderator_id", operatorTwitchId),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/blocked_terms",
            TwitchHelixAuth.Operator,
            Query: query,
            OperatorUserId: operatorUserId
        );

        return await transport.GetPageAsync<TwitchBlockedTerm>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageBlockedTerms)]
    public async Task<Result<TwitchBlockedTerm>> AddBlockedTermAsync(
        Guid broadcasterId,
        string text,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageBlockedTerms,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchBlockedTerm>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchBlockedTerm>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/blocked_terms",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new AddBlockedTermBody(text),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchBlockedTerm>(request, ct);
    }

    public async Task<Result<TwitchBlockedTerm>> AddBlockedTermAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string text,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token adds the term and their Twitch id is the moderator_id. No local scope pre-check
        // is possible (that inspects the tenant token) — Twitch is the authority that the operator moderates the
        // channel and holds moderator:manage:blocked_terms. broadcasterTwitchId is a raw Twitch id, never a tenant
        // Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchBlockedTerm>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/blocked_terms",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new AddBlockedTermBody(text),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchBlockedTerm>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageBlockedTerms)]
    public async Task<Result> RemoveBlockedTermAsync(
        Guid broadcasterId,
        string blockedTermId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageBlockedTerms,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/blocked_terms",
            TwitchHelixAuth.User,
            broadcasterId,
            Query:
            [
                new("broadcaster_id", channel.Value),
                new("moderator_id", channel.Value),
                new("id", blockedTermId),
            ],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    public async Task<Result> RemoveBlockedTermAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string blockedTermId,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token removes the term and their Twitch id is the moderator_id. No local scope
        // pre-check is possible (that inspects the tenant token) — Twitch is the authority that the operator
        // moderates the channel and holds moderator:manage:blocked_terms. broadcasterTwitchId is a raw Twitch id,
        // never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/blocked_terms",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
                new("id", blockedTermId),
            ],
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendAsync(request, ct);
    }

    public Task<Result> DeleteChatMessageAsync(
        Guid broadcasterId,
        string messageId,
        CancellationToken ct = default
    ) => DeleteChatInternalAsync(broadcasterId, messageId, ct);

    public Task<Result> DeleteAllChatMessagesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => DeleteChatInternalAsync(broadcasterId, null, ct);

    [RequiresTwitchScope(TwitchScopes.ModeratorManageChatMessages)]
    private async Task<Result> DeleteChatInternalAsync(
        Guid broadcasterId,
        string? messageId,
        CancellationToken ct
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageChatMessages,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("moderator_id", channel.Value),
        ];
        if (messageId is not null)
            query.Add(new("message_id", messageId));

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/chat",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    public async Task<Result> DeleteChatMessageAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string messageId,
        CancellationToken ct = default
    )
    {
        // The operator's OWN Twitch id is the moderator_id, and the operator's OWN token signs the call
        // (Auth.Operator resolves it from OperatorUserId). broadcasterTwitchId is the raw Twitch id of the channel
        // being moderated — which may not be a tenant — so it is NEVER resolved from a Guid. No local scope
        // pre-check is possible here: HasScopeAsync inspects the tenant broadcaster's token, but this call rides the
        // operator's token — so Twitch is the authority that the operator moderates the channel and that their token
        // carries moderator:manage:chat_messages, which means there is no privilege escalation.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/chat",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
                new("message_id", messageId),
            ],
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadShieldMode)]
    public async Task<Result<TwitchShieldModeStatus>> GetShieldModeStatusAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadShieldMode,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchShieldModeStatus>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchShieldModeStatus>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/shield_mode",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)]
        );

        return await transport.GetSingleAsync<TwitchShieldModeStatus>(request, ct);
    }

    public async Task<Result<TwitchShieldModeStatus>> GetShieldModeStatusAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token reads Shield Mode and their Twitch id is the moderator_id. No local scope
        // pre-check is possible (that inspects the tenant token) — Twitch is the authority that the operator
        // moderates the channel and holds moderator:read:shield_mode. broadcasterTwitchId is a raw Twitch id, never
        // a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchShieldModeStatus>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/shield_mode",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            OperatorUserId: operatorUserId
        );

        return await transport.GetSingleAsync<TwitchShieldModeStatus>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageShieldMode)]
    public async Task<Result<TwitchShieldModeStatus>> UpdateShieldModeStatusAsync(
        Guid broadcasterId,
        bool isActive,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageShieldMode,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchShieldModeStatus>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchShieldModeStatus>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Put,
            "moderation/shield_mode",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new UpdateShieldModeBody(isActive),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchShieldModeStatus>(request, ct);
    }

    public async Task<Result<TwitchShieldModeStatus>> UpdateShieldModeStatusAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        bool isActive,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token toggles Shield Mode and their Twitch id is the moderator_id, so Twitch records
        // the operator as who armed it. No local scope pre-check is possible (that inspects the tenant token) —
        // Twitch is the authority that the operator moderates the channel and holds moderator:manage:shield_mode.
        // broadcasterTwitchId is a raw Twitch id, never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchShieldModeStatus>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Put,
            "moderation/shield_mode",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new UpdateShieldModeBody(isActive),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchShieldModeStatus>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageWarnings)]
    public async Task<Result<TwitchWarningResult>> WarnChatUserAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        string reason,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageWarnings,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchWarningResult>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchWarningResult>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/warnings",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new WarnUserBody(new(targetTwitchUserId, reason)),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchWarningResult>(request, ct);
    }

    public async Task<Result<TwitchWarningResult>> WarnChatUserAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        string reason,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token issues the warning and their Twitch id is the moderator_id, so Twitch attributes
        // it to the operator. No local scope pre-check is possible (that inspects the tenant token) — Twitch is the
        // authority that the operator moderates the channel and holds moderator:manage:warnings. broadcasterTwitchId
        // is a raw Twitch id, never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchWarningResult>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/warnings",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new WarnUserBody(new(targetTwitchUserId, reason)),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchWarningResult>(request, ct);
    }

    public Task<Result<TwitchSuspiciousUserStatus>> AddSuspiciousStatusAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        string status,
        CancellationToken ct = default
    ) => SuspiciousAddInternalAsync(broadcasterId, targetTwitchUserId, status, ct);

    [RequiresTwitchScope(TwitchScopes.ModeratorManageSuspiciousUsers)]
    private async Task<Result<TwitchSuspiciousUserStatus>> SuspiciousAddInternalAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        string status,
        CancellationToken ct
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageSuspiciousUsers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchSuspiciousUserStatus>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchSuspiciousUserStatus>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/suspicious_users",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new SuspiciousUserStatusRequest(targetTwitchUserId, status),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchSuspiciousUserStatus>(request, ct);
    }

    public async Task<Result<TwitchSuspiciousUserStatus>> AddSuspiciousStatusAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        string status,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token flags the user and their Twitch id is the moderator_id. No local scope pre-check
        // is possible (that inspects the tenant token) — Twitch is the authority that the operator moderates the
        // channel and holds moderator:manage:suspicious_users. broadcasterTwitchId is a raw Twitch id, never a
        // tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchSuspiciousUserStatus>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/suspicious_users",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
            ],
            Body: new SuspiciousUserStatusRequest(targetTwitchUserId, status),
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchSuspiciousUserStatus>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageSuspiciousUsers)]
    public async Task<Result<TwitchSuspiciousUserStatus>> RemoveSuspiciousStatusAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageSuspiciousUsers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchSuspiciousUserStatus>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchSuspiciousUserStatus>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/suspicious_users",
            TwitchHelixAuth.User,
            broadcasterId,
            Query:
            [
                new("broadcaster_id", channel.Value),
                new("moderator_id", channel.Value),
                new("user_id", targetTwitchUserId),
            ],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchSuspiciousUserStatus>(request, ct);
    }

    public async Task<Result<TwitchSuspiciousUserStatus>> RemoveSuspiciousStatusAsOperatorAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        // The operator's OWN token clears the flag and their Twitch id is the moderator_id. No local scope
        // pre-check is possible (that inspects the tenant token) — Twitch is the authority that the operator
        // moderates the channel and holds moderator:manage:suspicious_users. broadcasterTwitchId is a raw Twitch id,
        // never a tenant Guid.
        string? operatorTwitchId = await identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(operatorTwitchId))
            return Result.Failure<TwitchSuspiciousUserStatus>(
                "You have no linked Twitch identity to moderate as.",
                TwitchErrorCodes.NoToken
            );

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/suspicious_users",
            TwitchHelixAuth.Operator,
            Query:
            [
                new("broadcaster_id", broadcasterTwitchId),
                new("moderator_id", operatorTwitchId),
                new("user_id", targetTwitchUserId),
            ],
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId
        );

        return await transport.SendWithResultAsync<TwitchSuspiciousUserStatus>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModerationRead)]
    public async Task<Result<IReadOnlyList<TwitchAutoModStatus>>> CheckAutoModStatusAsync(
        Guid broadcasterId,
        IReadOnlyList<(string MsgId, string MsgText)> messages,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ModerationRead, ct);
        if (scope.IsFailure)
            return scope.WithValue<IReadOnlyList<TwitchAutoModStatus>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<IReadOnlyList<TwitchAutoModStatus>>(default!);

        List<CheckAutoModData> data = [];
        foreach ((string msgId, string msgText) in messages)
            data.Add(new(msgId, msgText));

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/enforcements/status",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)],
            Body: new CheckAutoModBody(data),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.GetListAsync<TwitchAutoModStatus>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageAutoMod)]
    public async Task<Result> ManageHeldAutoModMessageAsync(
        Guid broadcasterId,
        string messageId,
        bool approve,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageAutoMod,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/automod/message",
            TwitchHelixAuth.User,
            broadcasterId,
            Body: new ManageHeldAutoModBody(channel.Value, messageId, approve ? "ALLOW" : "DENY"),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadAutoModSettings)]
    public async Task<Result<TwitchAutoModSettings>> GetAutoModSettingsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadAutoModSettings,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchAutoModSettings>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchAutoModSettings>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/automod/settings",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)]
        );

        return await transport.GetSingleAsync<TwitchAutoModSettings>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageAutoModSettings)]
    public async Task<Result<TwitchAutoModSettings>> UpdateAutoModSettingsAsync(
        Guid broadcasterId,
        UpdateAutoModSettingsRequest settings,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageAutoModSettings,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchAutoModSettings>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchAutoModSettings>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Put,
            "moderation/automod/settings",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: settings,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchAutoModSettings>(request, ct);
    }

    /// <summary>Resolves the tenant Guid to its Twitch channel id, or <c>not_found</c> when unknown locally.</summary>
    private async Task<Result<string>> ResolveAsync(Guid broadcasterId, CancellationToken ct)
    {
        string? channelId = await identity.GetTwitchChannelIdAsync(broadcasterId, ct);
        return (channelId is null) switch
        {
            true => Result.Failure<string>(
                "Channel is not known locally.",
                TwitchErrorCodes.NotFound
            ),
            false => Result.Success(channelId),
        };
    }

    /// <summary>Pre-checks a required user-token scope, short-circuiting with <c>missing_scope</c> when absent.</summary>
    private async Task<Result> RequireScopeAsync(
        Guid broadcasterId,
        string scope,
        CancellationToken ct
    )
    {
        bool granted = await tokens.HasScopeAsync(broadcasterId, scope, ct);
        return granted switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Missing required scope '{scope}'.",
                TwitchErrorCodes.MissingScope
            ),
        };
    }

    // ── Request body envelopes ──
    // These mirror the exact JSON the Helix moderation endpoints expect; the transport's naming policy emits
    // them as snake_case, so the property names below are the camelCase originals of the wire fields. They are
    // private because they are pure transport shapes — never part of the public contract surface.

    /// <summary>Ban User / Timeout User body — a single object under <c>data</c> (<c>duration</c> omitted ⇒ permanent ban).</summary>
    private sealed record BanUserBody(BanUserData Data);

    private sealed record BanUserData(string UserId, int? Duration, string? Reason);

    /// <summary>Add Blocked Term body — the single term text.</summary>
    private sealed record AddBlockedTermBody(string Text);

    /// <summary>Update Shield Mode Status body — the desired active state.</summary>
    private sealed record UpdateShieldModeBody(bool IsActive);

    /// <summary>Warn Chat User body — a single object under <c>data</c> (the target user and the reason).</summary>
    private sealed record WarnUserBody(WarnUserData Data);

    private sealed record WarnUserData(string UserId, string Reason);

    /// <summary>Manage Held AutoMod Message body — the moderator id, the held message id, and the ALLOW/DENY action.</summary>
    private sealed record ManageHeldAutoModBody(string UserId, string MsgId, string Action);

    /// <summary>Check AutoMod Status body — the messages to test, each carrying its own id and text under <c>data</c>.</summary>
    private sealed record CheckAutoModBody(IReadOnlyList<CheckAutoModData> Data);

    private sealed record CheckAutoModData(string MsgId, string MsgText);
}
