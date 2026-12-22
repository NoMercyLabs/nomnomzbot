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

namespace NomNomzBot.Application.Contracts.Federation;

/// <summary>The wire names both sides of a signed federation request agree on.</summary>
public static class FederationHeaders
{
    public const string Instance = "X-Federation-Instance";
    public const string KeyId = "X-Federation-Key-Id";
    public const string Algorithm = "X-Federation-Algorithm";
    public const string Signature = "X-Federation-Signature";
    public const string InboundPath = "api/v1/federation/inbound";
}

/// <summary>One inbound request as it arrived: the four signature headers (any may be missing) and the body.</summary>
public sealed record FederationInboundRequest(
    string? InstanceId,
    string? KeyId,
    string? Algorithm,
    string? Signature,
    FederationEventEnvelope Envelope
);

/// <summary>
/// The inbound road: finds the peer by its instance header, refuses a missing header, a stale envelope or a
/// flood, then hands the envelope to the gateway. Nothing is journaled on any refusal.
/// </summary>
public interface IFederationInboundReceiver
{
    Task<Result<FederationInboundOutcome>> ReceiveAsync(
        FederationInboundRequest request,
        CancellationToken cancellationToken = default
    );
}

/// <summary>The outbound road: signs the envelope and posts it to a trusted peer's inbound endpoint.</summary>
public interface IFederationOutboundSender
{
    /// <summary>Sends only to a Trusted peer with an address; a signing failure means nothing is sent.</summary>
    Task<Result> SendAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default
    );
}
