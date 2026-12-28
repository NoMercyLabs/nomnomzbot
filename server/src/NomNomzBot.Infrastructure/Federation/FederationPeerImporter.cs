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
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Takes a pasted descriptor, or fetches it from the address of the other server. The fetch goes through the
/// guarded peer client; the intake then checks and stores what came back.
/// </summary>
public sealed class FederationPeerImporter(
    IHttpClientFactory httpClientFactory,
    IFederationPeerIntake intake
) : IFederationPeerImporter
{
    public async Task<Result<FederationHandshakePeer>> ImportAsync(
        ImportFederationPeerRequest request,
        CancellationToken cancellationToken = default
    )
    {
        bool hasAddress = !string.IsNullOrWhiteSpace(request.Address);
        bool hasDescriptor = request.Descriptor is not null;
        if (hasAddress == hasDescriptor)
            return Result.Failure<FederationHandshakePeer>(
                "Give the address or the descriptor of the other server, not both.",
                "VALIDATION_FAILED"
            );
        if (request.Descriptor is { } pasted)
            return await intake.StoreAsync(pasted, cancellationToken);

        Result<SignedFederationDescriptor> fetched = await FetchAsync(
            request.Address,
            cancellationToken
        );
        if (fetched.IsFailure)
            return Result.Failure<FederationHandshakePeer>(fetched.ErrorMessage, fetched.ErrorCode);
        return await intake.StoreAsync(fetched.Value, cancellationToken);
    }

    private async Task<Result<SignedFederationDescriptor>> FetchAsync(
        string? address,
        CancellationToken cancellationToken
    )
    {
        Result<Uri> server = FederationPeerAddress.Parse(address);
        if (server.IsFailure)
            return Result.Failure<SignedFederationDescriptor>(
                server.ErrorMessage,
                server.ErrorCode
            );

        using HttpRequestMessage request = new(
            HttpMethod.Get,
            new Uri(server.Value, FederationHandshakeRoutes.Descriptor.TrimStart('/'))
        );
        Result<HttpResponseMessage> sent = await FederationWire.SendAsync(
            httpClientFactory.CreateClient(FederationWire.PeerHttpClientName),
            request,
            cancellationToken
        );
        if (sent.IsFailure)
            return Result.Failure<SignedFederationDescriptor>(sent.ErrorMessage, sent.ErrorCode);

        using HttpResponseMessage response = sent.Value;
        SignedFederationDescriptor? descriptor = response.IsSuccessStatusCode switch
        {
            true => await FederationWire.ReadAsync<SignedFederationDescriptor>(
                response,
                cancellationToken
            ),
            false => null,
        };
        return descriptor switch
        {
            null => Result.Failure<SignedFederationDescriptor>(
                "No server descriptor was found at this address.",
                FederationWire.UpstreamError
            ),
            { } found => Result.Success(found),
        };
    }
}
