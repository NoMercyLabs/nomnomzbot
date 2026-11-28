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
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Tests.Commands;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests;

/// <summary>The binding check for tests that are not about permissions: every binding is allowed.</summary>
internal static class TestBinding
{
    public static readonly BindingAccess Allowed = new(
        AllowEveryAction.Instance,
        Substitute.For<ICurrentUserService>()
    );
}
