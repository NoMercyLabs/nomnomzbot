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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Authorization;

/// <summary>
/// Answers a failed <see cref="RequireActionAttribute"/> with RFC-7807 problem details that say why:
/// <c>code: FORBIDDEN_ACTION</c>, the <c>action</c> key, the <c>requiredRole</c> the channel set for it and the
/// <c>heldRole</c> the caller resolves to. Roles are <see cref="PermissionLevel"/> names, never ladder numbers.
/// Every other authorization outcome (challenge, other forbids, success) goes to the framework default.
/// </summary>
public sealed class ForbiddenActionResultHandler : IAuthorizationMiddlewareResultHandler
{
    public const string Code = "FORBIDDEN_ACTION";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        ActionAuthorizationRequirement? failed = authorizeResult.Forbidden switch
        {
            true => authorizeResult
                .AuthorizationFailure?.FailedRequirements.OfType<ActionAuthorizationRequirement>()
                .FirstOrDefault(),
            false => null,
        };

        ForbiddenActionDetail? detail = (failed is null) switch
        {
            true => null,
            false => await ResolveAsync(context, failed.ActionKey),
        };

        if (detail is null)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        ProblemDetails problem = new()
        {
            Type = "https://nomnomz.bot/problems/forbidden-action",
            Title = "Forbidden",
            Status = StatusCodes.Status403Forbidden,
            Detail = await DescribeAsync(context, detail),
            Extensions =
            {
                ["code"] = Code,
                ["action"] = detail.Action,
                ["requiredRole"] = detail.RequiredRole,
                ["heldRole"] = detail.HeldRole,
            },
        };
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problem),
            context.RequestAborted
        );
    }

    private static async Task<string> DescribeAsync(
        HttpContext context,
        ForbiddenActionDetail detail
    )
    {
        if (context.Items[TenantResolutionMiddleware.MainChannelItem] is not Guid mainChannel)
            return $"'{detail.Action}' needs the {detail.RequiredRole} role in this channel; you hold {detail.HeldRole}.";

        string? mainName = await context
            .RequestServices.GetRequiredService<IApplicationDbContext>()
            .Channels.Where(channel => channel.Id == mainChannel)
            .Select(channel => channel.Name)
            .FirstOrDefaultAsync(context.RequestAborted);
        return $"These settings belong to the streamer's main channel, {mainName}. "
            + $"'{detail.Action}' needs the {detail.RequiredRole} role there; you hold {detail.HeldRole}.";
    }

    private static async Task<ForbiddenActionDetail?> ResolveAsync(
        HttpContext context,
        string actionKey
    )
    {
        IServiceProvider services = context.RequestServices;
        ICurrentUserService user = services.GetRequiredService<ICurrentUserService>();
        ICurrentTenantService tenant = services.GetRequiredService<ICurrentTenantService>();
        if (!Guid.TryParse(user.UserId, out Guid userId) || tenant.BroadcasterId is not { } channel)
            return null;
        if (channel == Guid.Empty)
            return null;

        Result<int> required = await services
            .GetRequiredService<IActionAuthorizationService>()
            .GetEffectiveLevelAsync(channel, actionKey, context.RequestAborted);
        Result<int> held = await services
            .GetRequiredService<IRoleResolver>()
            .ResolveEffectiveLevelAsync(userId, channel, context.RequestAborted);
        if (!required.IsSuccess)
            return null;

        return new(
            actionKey,
            AuthorizationLadder.FromLevelValue(required.Value).ToString(),
            AuthorizationLadder.FromLevelValue(held.IsSuccess ? held.Value : 0).ToString()
        );
    }

    private sealed record ForbiddenActionDetail(
        string Action,
        string RequiredRole,
        string HeldRole
    );
}
