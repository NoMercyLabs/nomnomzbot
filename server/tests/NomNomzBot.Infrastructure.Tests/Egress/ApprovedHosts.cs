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

using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Tests.Egress;

/// <summary>The approved-host row a test seeds for a channel that may send to a host.</summary>
internal static class ApprovedHosts
{
    public static HttpEgressAllowlist Row(Guid channel, string host) =>
        new()
        {
            BroadcasterId = channel,
            Fqdn = host,
            IsEnabled = true,
        };
}
