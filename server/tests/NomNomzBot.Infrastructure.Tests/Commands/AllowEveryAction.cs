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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>For tests that are not about permissions: every action is allowed.</summary>
internal sealed class AllowEveryAction : IActionPermissionGuard
{
    public static readonly AllowEveryAction Instance = new();

    public Task<Result> CheckTargetAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        BindingTarget target,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());

    public Task<Result> CheckActionAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string actionType,
        IReadOnlyDictionary<string, JsonElement>? parameters,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());

    public Task<Result> CheckGraphAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string? graphJson,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success());
}
