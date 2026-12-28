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

using NomNomzBot.Application.DTOs.Federation;

namespace NomNomzBot.Application.Contracts.Federation;

/// <summary>The three origin routes, shared by the origin controller and the handshake client.</summary>
public static class FederationHandshakeRoutes
{
    public const string Init = "/federation/v1/handshake/init";
    public const string Accept = "/federation/v1/handshake/accept";
    public const string Poll = "/federation/v1/handshake/poll";

    /// <summary>Where every server publishes its own descriptor.</summary>
    public const string Descriptor = "/.well-known/federation-descriptor";
}

public static class FederationHandshakeStatus
{
    public const string Pending = "pending";
    public const string Complete = "complete";
}

/// <summary>The origin's answer to server A: the code its owner shares, and the secret only A polls with.</summary>
public sealed record FederationHandshakeOffer(string UserCode, string HandshakeCode);

public sealed record FederationHandshakeAcceptRequest(
    string UserCode,
    SignedFederationDescriptor Descriptor
);

public sealed record FederationHandshakePollRequest(string HandshakeCode);

public sealed record FederationHandshakePollResponse(
    string Status,
    SignedFederationDescriptor? Peer
);

/// <summary>Server A's view after starting: the code to share and its own fingerprint to read out.</summary>
public sealed record FederationHandshakeStarted(
    string UserCode,
    string HandshakeCode,
    string Fingerprint
);

/// <summary>The other server, stored as a Pending peer, with the fingerprint both owners compare.</summary>
public sealed record FederationHandshakePeer(FederationPeerDto Peer, string Fingerprint);

public sealed record JoinFederationHandshakeRequest(string UserCode);

/// <summary>The other server by its <c>https</c> address, or by its pasted descriptor; exactly one of the two.</summary>
public sealed record ImportFederationPeerRequest(
    string? Address,
    SignedFederationDescriptor? Descriptor
);

public sealed record FederationHandshakeProgress(string Status, FederationHandshakePeer? Peer);

/// <summary>The body every refused federation call answers with: the reason code only.</summary>
public sealed record FederationRefusal(string Reason);
