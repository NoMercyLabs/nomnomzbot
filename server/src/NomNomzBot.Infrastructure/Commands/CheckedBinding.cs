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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// A request binding that passed validation and the permission check. Only <see cref="CheckAsync"/> can make
/// one, and <see cref="BindingTargetBinder.ApplyTo"/> accepts nothing else.
/// </summary>
public sealed class CheckedBinding
{
    private CheckedBinding(BindingTarget? target) => Target = target;

    /// <summary>The request target to write; null leaves the row's target to the legacy pipeline field.</summary>
    public BindingTarget? Target { get; }

    internal static async Task<Result<CheckedBinding>> CheckAsync(
        IApplicationDbContext db,
        BindingAccess access,
        Guid broadcasterId,
        IBindingTargetHolder? row,
        BindingTarget? target,
        Guid? legacyPipelineId,
        CancellationToken ct
    )
    {
        Result valid = await BindingTargetBinder.ValidateAsync(db, broadcasterId, target, ct);
        if (valid.IsFailure)
            return valid.WithValue<CheckedBinding>(null!);

        // A target wins over the legacy field, so only the one that ends up on the row is checked.
        BindingTarget? requested =
            target
            ?? (
                legacyPipelineId is { } pipelineId
                    ? new(BindingTargetKind.Pipeline, pipelineId.ToString())
                    : null
            );
        if (
            requested is not null
            && !IsClear(requested)
            && !Same(row?.GetBindingTarget(), requested)
        )
        {
            Result allowed = await access.CheckAsync(broadcasterId, requested, ct);
            if (allowed.IsFailure)
                return allowed.WithValue<CheckedBinding>(null!);
        }

        return Result.Success(new CheckedBinding(target));
    }

    private static bool IsClear(BindingTarget target) =>
        target.Kind == BindingTargetKind.Pipeline
        && (
            string.IsNullOrEmpty(target.Id)
            || (Guid.TryParse(target.Id, out Guid id) && id == Guid.Empty)
        );

    // An unchanged binding was checked when it was set; the dashboard sends it again on every save.
    private static bool Same(BindingTarget? stored, BindingTarget requested)
    {
        if (stored is null || stored.Kind != requested.Kind)
            return false;

        if (requested.Kind != BindingTargetKind.Action)
            return Guid.TryParse(stored.Id, out Guid storedId)
                && Guid.TryParse(requested.Id, out Guid requestedId)
                && storedId == requestedId;

        return string.Equals(stored.ActionType, requested.ActionType, StringComparison.Ordinal)
            && SameParams(stored.Params, requested.Params);
    }

    private static bool SameParams(
        IReadOnlyDictionary<string, JsonElement>? stored,
        IReadOnlyDictionary<string, JsonElement>? requested
    ) =>
        (stored?.Count ?? 0) == (requested?.Count ?? 0)
        && (stored ?? new Dictionary<string, JsonElement>()).All(pair =>
            requested!.TryGetValue(pair.Key, out JsonElement value)
            && JsonElement.DeepEquals(pair.Value, value)
        );
}
