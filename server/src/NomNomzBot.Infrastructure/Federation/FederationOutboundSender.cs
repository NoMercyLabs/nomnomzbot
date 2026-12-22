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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Federation.Entities;
using NomNomzBot.Domain.Federation.Enums;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Signs every envelope and posts it to <c>{BaseUrl}/api/v1/federation/inbound</c> of a Trusted peer, with the
/// four signature headers. An untrusted peer, a peer without an address, or a signing failure sends nothing.
/// </summary>
public sealed class FederationOutboundSender(
    IApplicationDbContext db,
    IFederationEventSigner signer,
    IHttpClientFactory httpClientFactory
) : IFederationOutboundSender
{
    public async Task<Result> SendAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default
    )
    {
        FederationPeer? peer = await db.FederationPeers.FirstOrDefaultAsync(
            candidate => candidate.Id == peerId && candidate.DeletedAt == null,
            cancellationToken
        );
        if (peer is not { TrustState: FederationTrustState.Trusted })
            return Result.Failure("The peer is not trusted.", "peer_untrusted");
        if (string.IsNullOrWhiteSpace(peer.BaseUrl))
            return Result.Failure("The peer has no address.", "VALIDATION_ERROR");

        Result<FederationSignature> signature = await signer.SignAsync(envelope, cancellationToken);
        if (signature.IsFailure)
            return Result.Failure(signature.ErrorMessage, signature.ErrorCode);

        using HttpRequestMessage request = new(HttpMethod.Post, InboundUri(peer.BaseUrl));
        request.Headers.Add(FederationHeaders.Instance, envelope.OriginInstanceId);
        request.Headers.Add(FederationHeaders.KeyId, signature.Value.KeyId);
        request.Headers.Add(FederationHeaders.Algorithm, signature.Value.Algorithm);
        request.Headers.Add(FederationHeaders.Signature, signature.Value.SignatureBase64);
        request.Content = JsonContent.Create(envelope, options: FederationWire.Json);

        HttpClient client = httpClientFactory.CreateClient(FederationWire.HttpClientName);
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
            return Result.Success();
        return Result.Failure(
            $"The peer refused the envelope ({(int)response.StatusCode}).",
            await FederationWire.ReadReasonAsync(response, cancellationToken)
        );
    }

    private static Uri InboundUri(string baseUrl) =>
        new(new Uri(baseUrl.TrimEnd('/') + "/"), FederationHeaders.InboundPath);
}
