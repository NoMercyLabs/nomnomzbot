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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <inheritdoc cref="IAutomationStepOptionService"/>
public sealed class AutomationStepOptionService(
    IApplicationDbContext db,
    IAutomationCommandService commands,
    IServiceScopeFactory scopes
) : IAutomationStepOptionService
{
    public async Task<Result<PipelineOptionListResult>> ListAsync(
        AutomationPrincipal principal,
        string kindName,
        PipelineOptionQuery query,
        CancellationToken ct = default
    )
    {
        if (
            !PipelineActionFieldKindExtensions.TryFromWireName(
                kindName,
                out PipelineActionFieldKind kind
            ) || !kind.IsResourcePicker()
        )
            return Errors
                .ValidationFailed($"'{kindName}' is not a kind of field with choices.")
                .ToTyped<PipelineOptionListResult>();

        // This also checks the scope, the rate limit and the steps of the key itself.
        Result<IReadOnlyList<PipelineActionDescriptorDto>> steps = await commands.ListStepsAsync(
            principal,
            ct
        );
        if (steps.IsFailure)
            return Result.Failure<PipelineOptionListResult>(
                steps.ErrorMessage!,
                steps.ErrorCode!,
                steps.ErrorDetail
            );

        string optionsFrom = kind.ToWireName();
        List<string> users =
        [
            .. steps
                .Value.Where(step => step.Fields.Any(field => field.OptionsFrom == optionsFrom))
                .Select(step => step.Type),
        ];
        Guid mainChannel = await ConfigOwner.ResolveAsync(db, principal.BroadcasterId, ct);
        Guid? maker = await AutomationKeyMaker.FindAsync(db, principal, ct);

        // The key's own request sees only its own channel, so the main channel is read in a scope of its own.
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IServiceProvider services = scope.ServiceProvider;
        services.GetRequiredService<ICurrentTenantService>().SetTenant(mainChannel);
        IReadOnlySet<string> runnable = await services
            .GetRequiredService<AutomationStepAccess>()
            .RunnableAsync(mainChannel, maker, users, ct);
        if (runnable.Count == 0)
            return Result.Failure<PipelineOptionListResult>(
                $"No step this key may run has a '{optionsFrom}' field.",
                "FORBIDDEN"
            );

        return await services
            .GetRequiredService<IPipelineOptionRegistry>()
            .GetOptionsAsync(kind, mainChannel, query, ct);
    }
}
