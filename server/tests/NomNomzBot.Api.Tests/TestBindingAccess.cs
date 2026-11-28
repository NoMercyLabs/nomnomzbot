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

using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Commands;
using NSubstitute;

namespace NomNomzBot.Api.Tests;

/// <summary>A binding check with a fixed answer, for tests that build a controller or service by hand.</summary>
internal static class TestBindingAccess
{
    public static BindingAccess Returning(Result answer)
    {
        IActionPermissionGuard guard = Substitute.For<IActionPermissionGuard>();
        guard
            .CheckTargetAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid?>(),
                Arg.Any<BindingTarget>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(answer);
        return new(guard, Substitute.For<ICurrentUserService>());
    }
}
