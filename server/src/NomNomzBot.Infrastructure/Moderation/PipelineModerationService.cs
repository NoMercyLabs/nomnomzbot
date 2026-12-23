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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Bans and timeouts issued by a pipeline (no signed-in moderator behind them). The channel's own platform
/// does the enforcing and the same <c>moderation_action</c> row a dashboard action writes follows it, so the
/// action log and the banned-viewers list show pipeline actions too.
/// <list type="bullet">
/// <item>Twitch tenant: <see cref="IModerationService"/> (Helix, signed by the
/// channel owner from <see cref="IActingModeratorResolverService.ResolveOwnerAsync"/>, never a moderator; a channel
/// that is not signed up gets nothing sent; then records the row).</item>
/// <item>Any other tenant (Kick, YouTube): <see cref="IChatProvider"/> routes to the tenant's own platform;
/// the row is written only when that platform accepted the call.</item>
/// </list>
/// </summary>
public sealed class PipelineModerationService(
    IApplicationDbContext db,
    IModerationService moderation,
    IChatProvider chat,
    IActingModeratorResolverService actingModerator
) : IPipelineModerationService
{
    private sealed record Tenant(string Provider);

    public async Task<Result<ModerationActionResult>> BanAsync(
        Guid broadcasterId,
        string targetUserId,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        Tenant? tenant = await FindTenantAsync(broadcasterId, cancellationToken);
        if (tenant is null)
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId.ToString());

        if (tenant.Provider != AuthEnums.Platform.Twitch)
        {
            bool banned = await chat.BanUserAsync(
                broadcasterId,
                targetUserId,
                reason,
                cancellationToken
            );
            return banned switch
            {
                true => await ModerationActionRecord.WriteAsync(
                    db,
                    broadcasterId,
                    "ban",
                    tenant.Provider,
                    targetUserId,
                    reason,
                    durationSeconds: null,
                    moderatorId: null,
                    cancellationToken
                ),
                false => PlatformRefused("ban", tenant.Provider),
            };
        }

        return await SignedByOwnerAsync(
            broadcasterId,
            operatorUserId =>
                moderation.BanAsync(
                    broadcasterId.ToString(),
                    operatorUserId,
                    targetUserId,
                    reason,
                    moderatorId: null,
                    cancellationToken
                ),
            cancellationToken
        );
    }

    public async Task<Result<ModerationActionResult>> TimeoutAsync(
        Guid broadcasterId,
        string targetUserId,
        int durationSeconds,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        Tenant? tenant = await FindTenantAsync(broadcasterId, cancellationToken);
        if (tenant is null)
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId.ToString());

        if (tenant.Provider != AuthEnums.Platform.Twitch)
        {
            bool timedOut = await chat.TimeoutUserAsync(
                broadcasterId,
                targetUserId,
                durationSeconds,
                reason,
                cancellationToken
            );
            return timedOut switch
            {
                true => await ModerationActionRecord.WriteAsync(
                    db,
                    broadcasterId,
                    "timeout",
                    tenant.Provider,
                    targetUserId,
                    reason,
                    durationSeconds,
                    moderatorId: null,
                    cancellationToken
                ),
                false => PlatformRefused("timeout", tenant.Provider),
            };
        }

        return await SignedByOwnerAsync(
            broadcasterId,
            operatorUserId =>
                moderation.TimeoutAsync(
                    broadcasterId.ToString(),
                    operatorUserId,
                    targetUserId,
                    durationSeconds,
                    reason,
                    moderatorId: null,
                    cancellationToken
                ),
            cancellationToken
        );
    }

    public async Task<Result<ModerationActionResult>> WarnAsync(
        Guid broadcasterId,
        string targetUserId,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        Tenant? tenant = await FindTenantAsync(broadcasterId, cancellationToken);
        if (tenant is null)
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId.ToString());

        if (tenant.Provider != AuthEnums.Platform.Twitch)
            return PlatformRefused("warning", tenant.Provider);

        return await SignedByOwnerAsync(
            broadcasterId,
            operatorUserId =>
                moderation.WarnUserAsync(
                    broadcasterId.ToString(),
                    operatorUserId,
                    targetUserId,
                    reason,
                    moderatorId: null,
                    cancellationToken
                ),
            cancellationToken
        );
    }

    // Only the owner of a signed-up channel signs. A pipeline action is not spam removal, so it never borrows a
    // moderator's opt-in: on a channel that is not signed up nothing is sent (CHANNEL_NOT_SIGNED_UP).
    private async Task<Result<ModerationActionResult>> SignedByOwnerAsync(
        Guid broadcasterId,
        Func<Guid, Task<Result<ModerationActionResult>>> send,
        CancellationToken cancellationToken
    )
    {
        Result<ActingModerator> owner = await actingModerator.ResolveOwnerAsync(
            broadcasterId,
            cancellationToken
        );
        if (owner.IsFailure)
            return owner.WithValue<ModerationActionResult>(default!);

        return await send(owner.Value.OperatorUserId);
    }

    private async Task<Tenant?> FindTenantAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    ) =>
        await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => new Tenant(c.Provider))
            .FirstOrDefaultAsync(cancellationToken);

    private static Result<ModerationActionResult> PlatformRefused(string action, string provider) =>
        Result.Failure<ModerationActionResult>(
            $"The {provider} platform did not apply the {action}.",
            "PLATFORM_REJECTED"
        );
}
