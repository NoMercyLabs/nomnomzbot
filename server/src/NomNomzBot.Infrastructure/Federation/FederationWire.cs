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

using System.Net.Http.Json;
using System.Text.Json;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>The JSON both federation HTTP callers speak, and how they read a refusal's reason code.</summary>
internal static class FederationWire
{
    public const string HttpClientName = "federation";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The refusal's reason code, or <c>UPSTREAM_ERROR</c> when the body is not a refusal.</summary>
    public static async Task<string> ReadReasonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        try
        {
            FederationRefusal? refusal =
                await response.Content.ReadFromJsonAsync<FederationRefusal>(
                    Json,
                    cancellationToken
                );
            return refusal?.Reason ?? "UPSTREAM_ERROR";
        }
        catch (JsonException)
        {
            return "UPSTREAM_ERROR";
        }
    }
}
