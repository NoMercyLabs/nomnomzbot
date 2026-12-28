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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>Lets a substitute wallet run the points step it is given. It undoes nothing when the step fails.</summary>
internal static class PointsStepStub
{
    public static ICurrencyAccountService RunningSteps<TRecord>(
        this ICurrencyAccountService accounts
    )
    {
        accounts
            .InOneStepAsync(
                Arg.Any<Func<CancellationToken, Task<Result<TRecord>>>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                call.Arg<Func<CancellationToken, Task<Result<TRecord>>>>()(CancellationToken.None)
            );
        return accounts;
    }
}
