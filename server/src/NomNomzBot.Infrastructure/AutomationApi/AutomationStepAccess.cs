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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>Which steps exist for an automation key, and which of them a person may run now.</summary>
public sealed class AutomationStepAccess(
    IServiceScopeFactory scopes,
    IActionAuthorizationService authorization
)
{
    public IReadOnlyList<ICommandAction> All()
    {
        using IServiceScope scope = scopes.CreateScope();
        return [.. scope.ServiceProvider.GetServices<ICommandAction>()];
    }

    /// <summary>The steps by their own spelling, each once. Refuses a name that is no step.</summary>
    public Result<List<string>> Known(IReadOnlyList<string> names)
    {
        List<string> registered = [.. All().Select(action => action.ActionType)];
        List<string> known = [];
        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string? step = registered.Find(type =>
                string.Equals(type, name, StringComparison.OrdinalIgnoreCase)
            );
            if (step is null)
                return Errors
                    .ValidationFailed($"There is no step '{name}'.")
                    .ToTyped<List<string>>();
            known.Add(step);
        }
        return Result.Success(known);
    }

    /// <summary>
    /// The steps a person picks for a key, by their own spelling. Refuses a name that is no step and a step this
    /// person may not run now.
    /// </summary>
    public async Task<Result<List<string>>> PickAsync(
        Guid channel,
        Guid person,
        IReadOnlyList<string> names,
        CancellationToken ct
    )
    {
        Result<List<string>> known = Known(names);
        if (known.IsFailure)
            return known;

        return await FirstRefusedAsync(channel, person, known.Value, ct) switch
        {
            null => known,
            { } step => Result.Failure<List<string>>(
                $"You may not run the step '{step}' yourself, so you cannot give it to a key.",
                "FORBIDDEN"
            ),
        };
    }

    /// <summary>The same refusals for a request that may carry no list; without one there is nothing to refuse.</summary>
    public async Task<Result> CheckPicksAsync(
        Guid channel,
        Guid person,
        IReadOnlyList<string>? names,
        CancellationToken ct
    ) =>
        names switch
        {
            null => Result.Success(),
            _ => await PickAsync(channel, person, names, ct),
        };

    /// <summary>The first of these steps this person may not run now; null when they may run them all.</summary>
    public async Task<string?> FirstRefusedAsync(
        Guid channel,
        Guid person,
        IReadOnlyCollection<string> steps,
        CancellationToken ct
    )
    {
        IReadOnlySet<string> runnable = await RunnableAsync(channel, person, steps, ct);
        return steps.FirstOrDefault(step => !runnable.Contains(step));
    }

    /// <summary>The steps this person holds every right for now. A step without a line in the table is never one.</summary>
    public async Task<IReadOnlySet<string>> RunnableAsync(
        Guid channel,
        Guid? person,
        IReadOnlyCollection<string> steps,
        CancellationToken ct
    )
    {
        HashSet<string> held = new(StringComparer.Ordinal);
        foreach (string right in steps.SelectMany(StepRights.Of).Distinct(StringComparer.Ordinal))
            if (await HoldsAsync(channel, person, right, ct))
                held.Add(right);

        return steps
            .Where(step =>
                StepRights.Of(step) is { Count: > 0 } rights && rights.All(held.Contains)
            )
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> HoldsAsync(
        Guid channel,
        Guid? person,
        string right,
        CancellationToken ct
    )
    {
        if (person is not { } userId)
            return false;

        Result<bool> authorized = await authorization.AuthorizeActionAsync(
            userId,
            channel,
            right,
            ct
        );
        return authorized is { IsSuccess: true, Value: true };
    }
}
