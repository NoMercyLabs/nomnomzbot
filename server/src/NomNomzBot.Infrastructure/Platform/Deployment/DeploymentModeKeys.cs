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

using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Platform.Deployment;

/// <summary>The stored word of a <see cref="DeploymentMode"/>, on a channel and in a federation descriptor.</summary>
internal static class DeploymentModeKeys
{
    public static string KeyOf(DeploymentMode mode) =>
        mode switch
        {
            DeploymentMode.Saas => AuthEnums.DeploymentMode.Saas,
            DeploymentMode.SelfHostFull => AuthEnums.DeploymentMode.SelfHostFull,
            DeploymentMode.SelfHostLite => AuthEnums.DeploymentMode.SelfHostLite,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
}
