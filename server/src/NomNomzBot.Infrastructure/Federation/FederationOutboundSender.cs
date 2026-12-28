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
/// Why the last send to a trusted peer failed is kept on the peer until a send succeeds.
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

        Result delivered = await DeliverAsync(peer.BaseUrl, envelope, cancellationToken);
        peer.LastSendFailure = delivered.ErrorCode;
        await db.SaveChangesAsync(cancellationToken);
        return delivered;
    }

    private async Task<Result> DeliverAsync(
        string? baseUrl,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken
    )
    {
        Result<Uri> server = FederationPeerAddress.Parse(baseUrl);
        if (server.IsFailure)
            return server;

        Result<FederationSignature> signature = await signer.SignAsync(envelope, cancellationToken);
        if (signature.IsFailure)
            return signature;

        using HttpRequestMessage request = new(
            HttpMethod.Post,
            new Uri(server.Value, FederationHeaders.InboundPath)
        );
        request.Headers.Add(FederationHeaders.Instance, envelope.OriginInstanceId);
        request.Headers.Add(FederationHeaders.KeyId, signature.Value.KeyId);
        request.Headers.Add(FederationHeaders.Algorithm, signature.Value.Algorithm);
        request.Headers.Add(FederationHeaders.Signature, signature.Value.SignatureBase64);
        request.Content = JsonContent.Create(envelope, options: FederationWire.Json);

        Result<HttpResponseMessage> sent = await FederationWire.SendAsync(
            httpClientFactory.CreateClient(FederationWire.PeerHttpClientName),
            request,
            cancellationToken
        );
        if (sent.IsFailure)
            return sent;

        using HttpResponseMessage response = sent.Value;
        if (response.IsSuccessStatusCode)
            return Result.Success();
        return Result.Failure(
            $"The peer refused the envelope ({(int)response.StatusCode}).",
            await FederationWire.ReadReasonAsync(response, cancellationToken)
        );
    }
}
