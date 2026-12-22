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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Federation.Entities;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// The transport checks in front of the inbound gateway: all four signature headers present, the sending
/// server known, the envelope fresh, the sender under its rate limit. Each refusal happens before any write;
/// the gateway then verifies the signature, the trust, the accept-set and the opt-in.
/// </summary>
public sealed class FederationInboundReceiver(
    IApplicationDbContext db,
    IFederationInboundGateway gateway,
    IRateLimiterPartitionStore rateLimiter,
    TimeProvider clock
) : IFederationInboundReceiver
{
    private const int EnvelopesPerPeerPerMinute = 120;
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(2);

    public async Task<Result<FederationInboundOutcome>> ReceiveAsync(
        FederationInboundRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(request.InstanceId)
            || string.IsNullOrWhiteSpace(request.KeyId)
            || string.IsNullOrWhiteSpace(request.Algorithm)
            || string.IsNullOrWhiteSpace(request.Signature)
        )
            return Refuse("A federation signature header is missing.", "signature_missing");

        FederationPeer? peer = await db.FederationPeers.FirstOrDefaultAsync(
            candidate => candidate.InstanceId == request.InstanceId && candidate.DeletedAt == null,
            cancellationToken
        );
        if (peer is null)
            return Refuse("The sending server is unknown.", "key_unknown");

        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset occurredAt = request.Envelope.OccurredAt;
        if (occurredAt < now - MaxAge || occurredAt > now + MaxFutureSkew)
            return Refuse("The envelope is outside its freshness window.", "replay");

        RateLimitLease lease = await rateLimiter.AcquireAsync(
            $"federation:inbound:{peer.Id}",
            EnvelopesPerPeerPerMinute,
            RateWindow,
            cancellationToken
        );
        if (!lease.IsAcquired)
            return Refuse("Too many envelopes from this server.", "RATE_LIMITED");

        return await gateway.ReceiveInboundAsync(
            peer.Id,
            request.Envelope,
            new(request.KeyId, request.Algorithm, request.Signature),
            cancellationToken
        );
    }

    private static Result<FederationInboundOutcome> Refuse(string message, string reason) =>
        Result.Failure<FederationInboundOutcome>(message, reason);
}
