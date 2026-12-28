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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>The JSON every federation HTTP caller speaks, how it sends, and how it reads an answer.</summary>
internal static class FederationWire
{
    /// <summary>The client for the handshake origin, whose address the operator of this server sets.</summary>
    public const string HttpClientName = "federation";

    /// <summary>The client for an address another server gives: public addresses only, no redirects.</summary>
    public const string PeerHttpClientName = "federation-peer";

    /// <summary>The most bytes one answer of another server may hold.</summary>
    public const int MaxPeerAnswerBytes = 64 * 1024;

    public const string UpstreamError = "UPSTREAM_ERROR";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
    };

    /// <summary>Sends once. A refused address, a dead connection and a timeout come back as a failure.</summary>
    public static async Task<Result<HttpResponseMessage>> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return Result.Success(await client.SendAsync(request, cancellationToken));
        }
        catch (HttpRequestException failure) when (NonPublicAddressException.IsCauseOf(failure))
        {
            return Result.Failure<HttpResponseMessage>(
                "The other server is not at a public address.",
                "EGRESS_NOT_ALLOWED"
            );
        }
        catch (HttpRequestException)
        {
            return NoAnswer();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NoAnswer();
        }
    }

    /// <summary>The answer's body, or null when it is not the expected JSON.</summary>
    public static async Task<T?> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
        where T : class
    {
        byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The refusal's reason code when it is one we know, else <c>UPSTREAM_ERROR</c>.</summary>
    public static async Task<string> ReadReasonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        FederationRefusal? refusal = await ReadAsync<FederationRefusal>(
            response,
            cancellationToken
        );
        return KnownReason(refusal?.Reason);
    }

    // The other server writes this text, so only listed codes pass. UNAUTHENTICATED means a wrong or late
    // code here; under its own name our API would answer as if the person is signed out.
    private static string KnownReason(string? reason) =>
        reason switch
        {
            "UNAUTHENTICATED" => "HANDSHAKE_CODE_INVALID",
            "VALIDATION_ERROR" => "VALIDATION_FAILED",
            "VALIDATION_FAILED"
            or "NOT_FOUND"
            or "RATE_LIMITED"
            or "SERVICE_UNAVAILABLE"
            or "signature_missing"
            or "signature_invalid"
            or "algorithm_unsupported"
            or "schema_invalid"
            or "replay"
            or "key_unknown"
            or "peer_untrusted"
            or "no_opt_in" => reason,
            _ => UpstreamError,
        };

    private static Result<HttpResponseMessage> NoAnswer() =>
        Result.Failure<HttpResponseMessage>(
            "The other server did not answer.",
            "SERVICE_UNAVAILABLE"
        );
}
