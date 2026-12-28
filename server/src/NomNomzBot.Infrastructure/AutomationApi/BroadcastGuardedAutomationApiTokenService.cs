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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// Every token that starts pipelines from outside passes here: see <see cref="BroadcastPipelineGuard"/>. A token
/// without a list of targets stays free to make, because each call checks the right of the person who made it.
/// </summary>
public sealed class BroadcastGuardedAutomationApiTokenService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IAutomationApiTokenService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IAutomationApiTokenService
{
    public Task<Result<IssuedAutomationTokenDto>> CreateAsync(
        Guid broadcasterId,
        Guid createdByUserId,
        CreateAutomationTokenRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckTargetsAsync(broadcasterId, TargetsOf(request), ct)
            .ThenAsync(() => inner.CreateAsync(broadcasterId, createdByUserId, request, ct));

    // The new secret goes to the person who rotates, so this hands over what the token can start.
    public Task<Result<IssuedAutomationTokenDto>> RotateAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        CancellationToken ct = default
    ) =>
        CheckRotationAsync(broadcasterId, tokenId, actorUserId, ct)
            .ThenAsync(() => inner.RotateAsync(broadcasterId, tokenId, actorUserId, ct));

    // No search here: the service asks the broadcast right itself for each added step that always needs it.
    public Task<Result<AutomationTokenDto>> SetStepsAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        IReadOnlyList<string> steps,
        CancellationToken ct = default
    ) => inner.SetStepsAsync(broadcasterId, tokenId, actorUserId, steps, ct);

    public Task<Result<PagedList<AutomationTokenDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListAsync(broadcasterId, pagination, ct);

    public Task<Result<bool>> RevokeAsync(
        Guid broadcasterId,
        Guid tokenId,
        Guid actorUserId,
        CancellationToken ct = default
    ) => inner.RevokeAsync(broadcasterId, tokenId, actorUserId, ct);

    public Task<Result<IReadOnlyList<AutomationEventCatalogItem>>> GetEventCatalogAsync(
        CancellationToken ct = default
    ) => inner.GetEventCatalogAsync(ct);

    public Task<Result<IssuedAutomationTokenDto>> RefreshSelfAsync(
        Guid broadcasterId,
        Guid tokenId,
        CancellationToken ct = default
    ) => inner.RefreshSelfAsync(broadcasterId, tokenId, ct);

    // A target that cannot be read is left to the service, which refuses it.
    private static List<BindingTarget?> TargetsOf(CreateAutomationTokenRequest request) =>
        [
            .. (request.AllowedTargets ?? [])
                .Select(target => target.ToTarget())
                .Where(target => target.IsSuccess)
                .Select(target => target.Value),
            .. (request.AllowedPipelineIds ?? []).Select(id => new BindingTarget(
                BindingTargetKind.Pipeline,
                id.ToString()
            )),
        ];

    /// <summary>The picked steps of a key, which it can run next to its pinned targets.</summary>
    private static IEnumerable<BindingTarget> StepTargets(AutomationApiToken token) =>
        (token.GetAllowedSteps() ?? []).Select(step => new BindingTarget(
            BindingTargetKind.Action,
            ActionType: step
        ));

    private async Task<Result> CheckRotationAsync(
        Guid channel,
        Guid tokenId,
        Guid actorUserId,
        CancellationToken ct
    )
    {
        AutomationApiToken? token = await db
            .AutomationApiTokens.AsNoTracking()
            .FirstOrDefaultAsync(row => row.BroadcasterId == channel && row.Id == tokenId, ct);
        if (token is null)
            return Result.Success(); // the service answers that it does not exist
        if (!AutomationApiTokenService.DeserializeScopes(token.ScopesJson).Contains("invoke"))
            return Result.Success();
        if (token.GetAllowedTargets() is { } pinned)
            return await guard.CheckTargetsAsync(channel, [.. pinned, .. StepTargets(token)], ct);
        return (token.CreatedByUserId == actorUserId) switch
        {
            true => Result.Success(),
            false => await guard.CheckEverythingAsync(channel, ct),
        };
    }
}
