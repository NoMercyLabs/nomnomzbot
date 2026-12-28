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

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.Middleware;

/// <summary>
/// Resolves the current tenant (channel) for the request.
///
/// Security: an authenticated caller may only resolve to a channel they are authorized for —
/// their own channel, one they moderate, or (for admins) any. An unauthorized attempt fails
/// closed with 403 and the request is not processed further. Anonymous requests may select a
/// channel by id for public endpoints only; private endpoints are gated by [Authorize] and are
/// never reached here with an unauthenticated principal.
/// </summary>
public class TenantResolutionMiddleware
{
    /// <summary>
    /// The <see cref="HttpContext.Items"/> key that holds the main channel's id when a request on a linked
    /// channel is served there, so a refusal can say which channel the right is needed on.
    /// </summary>
    public const string MainChannelItem = "NomNomzBot.MainChannel";

    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentTenantService tenantService,
        IChannelAccessService channelAccess,
        IApplicationDbContext db
    )
    {
        // A platform-plane endpoint names every channel it touches explicitly; resolving the operator's
        // active channel here would hand the tenant query filter a tenant and silently narrow every
        // cross-tenant read to it (see PlatformPlaneAttribute).
        if (context.GetEndpoint()?.Metadata.GetMetadata<PlatformPlaneAttribute>() is not null)
        {
            await _next(context);
            return;
        }

        string? requestedChannelId = ResolveRequestedChannelId(context);

        string? userId = (context.User.Identity?.IsAuthenticated == true) switch
        {
            true => context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
            false => null,
        };

        if (!string.IsNullOrEmpty(requestedChannelId))
        {
            // The requested channel id is the tenant Guid (route/header/query), accepted as either a ULID string
            // (the wire form owned ids are encoded in) or a raw Guid string (inbound tolerance).
            if (!GuidUlidCodec.TryDecode(requestedChannelId, out Guid requestedChannelGuid))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            // Canonicalize the route value to the raw-Guid form so MVC model binding of the `string channelId`
            // action parameter — and the many channel-scoped services that Guid.Parse it — see the id they already
            // expect, never a ULID. Only the route carries channelId into a string action parameter; the
            // header/query selectors feed tenant resolution alone.
            if (context.Request.RouteValues.ContainsKey("channelId"))
                context.Request.RouteValues["channelId"] = requestedChannelGuid.ToString();

            if (string.IsNullOrEmpty(userId))
            {
                // Anonymous request → public-endpoint channel selector (public data only). Anonymous callers
                // never go through CanResolveTenantAsync (which gates active-only for authenticated callers),
                // so a suspended tenant must be refused here explicitly — a public song-request page for a
                // banned channel must not keep serving.
                if (
                    await RefuseIfSuspendedAsync(
                        context,
                        db,
                        requestedChannelGuid,
                        context.RequestAborted
                    )
                )
                    return;

                Guid publicChannel = await ServedChannelAsync(context, db, requestedChannelGuid);
                if (publicChannel != requestedChannelGuid)
                {
                    if (
                        await RefuseIfSuspendedAsync(
                            context,
                            db,
                            publicChannel,
                            context.RequestAborted
                        )
                    )
                        return;

                    ServeMainChannel(context, publicChannel);
                }

                tenantService.SetTenant(publicChannel);
            }
            else
            {
                if (
                    !await EnterOrRefuseAsync(
                        context,
                        channelAccess,
                        db,
                        userId,
                        requestedChannelGuid
                    )
                )
                    return;

                Guid servedChannel = await ServedChannelAsync(context, db, requestedChannelGuid);
                if (servedChannel != requestedChannelGuid)
                {
                    if (
                        !await EnterOrRefuseAsync(context, channelAccess, db, userId, servedChannel)
                    )
                        return;

                    ServeMainChannel(context, servedChannel);
                }

                tenantService.SetTenant(servedChannel);
            }
        }
        else if (!string.IsNullOrEmpty(userId))
        {
            // No explicit channel → default to the authenticated caller's OWN channel (IDOR fix:
            // resolve Channels.Id where OwnerUserId == userId — NEVER set the tenant to the user id).
            Guid ownChannel = await channelAccess.ResolveOwnChannelAsync(
                userId,
                context.RequestAborted
            );
            if (ownChannel != Guid.Empty)
            {
                // ResolveOwnChannelAsync does not filter on Status (an owner must still be able to reach the
                // platform-admin surface and reinstatement flow for their own suspended channel via routes that
                // do not carry an explicit channelId) — but the channel-scoped API surface itself must go dark
                // for a suspended tenant exactly like the explicit-channel path above.
                if (await RefuseIfSuspendedAsync(context, db, ownChannel, context.RequestAborted))
                    return;

                tenantService.SetTenant(ownChannel);
            }
            // No owned channel (fresh / not-onboarded account): leave tenant unset.
        }

        await _next(context);
    }

    private static Task<bool> MayEnterAsync(
        HttpContext context,
        IChannelAccessService channelAccess,
        string userId,
        string channelId
    )
    {
        bool isRestore =
            context.GetEndpoint()?.Metadata.GetMetadata<OwnerOfDeletedTenantAttribute>()
            is not null;
        return isRestore switch
        {
            true => channelAccess.OwnsChannelEvenDeletedAsync(
                userId,
                channelId,
                context.RequestAborted
            ),
            false => channelAccess.CanResolveTenantAsync(userId, channelId, context.RequestAborted),
        };
    }

    /// <summary>
    /// The channel the request works on: the requested one, or the streamer's main channel for the settings a
    /// streamer has once (see <see cref="StreamerSettingsAttribute"/>). Authorization runs after this, so the
    /// right is checked on the channel returned here.
    /// </summary>
    private static async Task<Guid> ServedChannelAsync(
        HttpContext context,
        IApplicationDbContext db,
        Guid requestedChannel
    )
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<StreamerSettingsAttribute>() is null)
            return requestedChannel;

        return await ConfigOwner.ResolveAsync(db, requestedChannel, context.RequestAborted);
    }

    private static void ServeMainChannel(HttpContext context, Guid mainChannel)
    {
        context.Request.RouteValues["channelId"] = mainChannel.ToString();
        context.Items[MainChannelItem] = mainChannel;
    }

    /// <summary>
    /// Whether an authenticated caller may work on the channel. When not, the refusal is already written: the
    /// typed reason for a suspended channel (<c>CanResolveTenantAsync</c> requires Active), else a plain 403.
    /// </summary>
    private static async Task<bool> EnterOrRefuseAsync(
        HttpContext context,
        IChannelAccessService channelAccess,
        IApplicationDbContext db,
        string userId,
        Guid channel
    )
    {
        CancellationToken ct = context.RequestAborted;
        if (await MayEnterAsync(context, channelAccess, userId, channel.ToString()))
            return true;

        if (!await RefuseIfSuspendedAsync(context, db, channel, ct))
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return false;
    }

    /// <summary>
    /// Refuses the request with a typed RFC 7807 problem response when <paramref name="channelGuid"/> names a
    /// suspended or platform-banned tenant. Returns <c>true</c> when the request was refused (the caller must
    /// stop the pipeline without setting the tenant); <c>false</c> when the tenant is active/unknown and the
    /// caller should proceed with its own logic.
    /// </summary>
    private static async Task<bool> RefuseIfSuspendedAsync(
        HttpContext context,
        IApplicationDbContext db,
        Guid channelGuid,
        CancellationToken ct
    )
    {
        if (
            context.GetEndpoint()?.Metadata.GetMetadata<AllowSuspendedTenantAttribute>() is not null
        )
            return false;

        var suspension = await db
            .Channels.Where(c => c.Id == channelGuid)
            .Select(c => new
            {
                c.Status,
                c.SuspendedReason,
                c.SuspendedAt,
            })
            .FirstOrDefaultAsync(ct);

        if (
            suspension is null
            || (
                suspension.Status != AuthEnums.ChannelStatus.Suspended
                && suspension.Status != AuthEnums.ChannelStatus.PlatformBanned
            )
        )
            return false;

        ProblemDetails problem = new()
        {
            Type = "https://nomnomz.bot/problems/tenant-suspended",
            Title = "Tenant suspended",
            Status = StatusCodes.Status403Forbidden,
            Detail = "This channel's access has been suspended by the platform.",
            Extensions =
            {
                ["code"] = "CHANNEL_SUSPENDED",
                ["tenantStatus"] = suspension.Status,
                ["reason"] = suspension.SuspendedReason,
                ["suspendedAt"] = suspension.SuspendedAt,
            },
        };
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(problem), ct);
        return true;
    }

    private static string? ResolveRequestedChannelId(HttpContext context)
    {
        // 1. Route value: /channels/{channelId}/...
        if (
            context.Request.RouteValues.TryGetValue("channelId", out object? routeVal)
            && routeVal is string routeStr
            && !string.IsNullOrEmpty(routeStr)
        )
        {
            return routeStr;
        }

        // 2. Custom header
        if (
            context.Request.Headers.TryGetValue("X-Channel-Id", out StringValues headerVal)
            && !string.IsNullOrEmpty(headerVal)
        )
        {
            return headerVal!;
        }

        // 3. Query string
        if (
            context.Request.Query.TryGetValue("channelId", out StringValues queryVal)
            && !string.IsNullOrEmpty(queryVal)
        )
        {
            return queryVal!;
        }

        return null;
    }
}
