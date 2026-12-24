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

using System.Net.Sockets;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>
/// Which address a direct OBS or VTube Studio link may have. The hosted bot connects to public addresses only;
/// a self-hosted bot connects anywhere. The dial (<see cref="ClientObsSocketFactory"/>) holds the rule; the
/// save asks the same question early.
/// </summary>
internal static class DirectLinkAddress
{
    public const string ObsRefusedCode = "OBS_ADDRESS_NOT_PUBLIC";
    public const string VtsRefusedCode = "VTS_ADDRESS_NOT_PUBLIC";

    /// <summary>The stored VTube Studio status of a link whose address was refused.</summary>
    public const string RefusedStatus = "address_refused";

    // The dashboard finds a refused OBS link by the words "public address" in the stored error.
    private const string NotPublic = "is not at a public address.";

    public static string Reason(string app) =>
        $"{app} {NotPublic} This bot connects to public addresses only. Use the bridge instead.";

    public static bool IsReason(string? storedError) => storedError?.Contains(NotPublic) == true;

    public static bool PublicOnly(DeploymentContext deployment) =>
        deployment.Mode == DeploymentMode.Saas;

    /// <summary>True when the dial failed on the address rule: the web socket wraps the cause.</summary>
    public static bool IsRefusal(Exception? failure)
    {
        for (Exception? cause = failure; cause is not null; cause = cause.InnerException)
            if (cause is NonPublicAddressException)
                return true;
        return false;
    }

    /// <summary>Whether the dial would refuse this endpoint. A name that does not resolve is left to the dial.</summary>
    public static async Task<bool> IsRefusedAsync(
        DeploymentContext deployment,
        string endpoint,
        CancellationToken ct
    )
    {
        if (!PublicOnly(deployment) || !Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri))
            return false;

        try
        {
            await EgressHttpClient.ResolvePublicAsync(uri.IdnHost, ct);
            return false;
        }
        catch (NonPublicAddressException)
        {
            return true;
        }
        catch (Exception ex)
            when (ex is SocketException or HttpRequestException or ArgumentException)
        {
            return false;
        }
    }
}
