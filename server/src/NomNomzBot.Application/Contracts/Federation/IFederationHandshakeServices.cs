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

/// <summary>Signs this server's own descriptor and checks another server's.</summary>
public interface IFederationDescriptorSigner
{
    Result<SignedFederationDescriptor> SignOwn();

    /// <summary>Fails with <c>signature_invalid</c>, <c>algorithm_unsupported</c>, or <c>replay</c> past <paramref name="maxAge"/>.</summary>
    Result Verify(SignedFederationDescriptor signed, TimeSpan maxAge);
}

/// <summary>What this server shows about itself to everyone: public data only.</summary>
public interface IFederationDescriptorPublisher
{
    /// <summary>A freshly signed descriptor; fails when this server has no instance id or no signing key.</summary>
    Result<PublishedFederationDescriptor> Publish();
}

/// <summary>
/// The hosted origin: it only passes two signed descriptors between servers, through the cache, for at most
/// 10 minutes. Every call answers <c>NOT_FOUND</c> on a server that is not the hosted one.
/// </summary>
public interface IFederationHandshakeOriginService
{
    Task<Result<FederationHandshakeOffer>> InitAsync(
        SignedFederationDescriptor offer,
        CancellationToken cancellationToken = default
    );

    /// <summary>Single use: returns server A's descriptor and hands server B's to A's next poll.</summary>
    Task<Result<SignedFederationDescriptor>> AcceptAsync(
        FederationHandshakeAcceptRequest request,
        string clientKey,
        CancellationToken cancellationToken = default
    );

    Task<Result<FederationHandshakePollResponse>> PollAsync(
        string handshakeCode,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// The one door for another server's descriptor: checks it, then stores the server as Pending. A new key of a
/// known server is stored as awaiting acceptance; it never becomes active here.
/// </summary>
public interface IFederationPeerIntake
{
    Task<Result<FederationHandshakePeer>> StoreAsync(
        SignedFederationDescriptor signed,
        CancellationToken cancellationToken = default
    );
}

/// <summary>Connects a server without the origin: by its address, or by its pasted descriptor.</summary>
public interface IFederationPeerImporter
{
    Task<Result<FederationHandshakePeer>> ImportAsync(
        ImportFederationPeerRequest request,
        CancellationToken cancellationToken = default
    );
}

/// <summary>This server's side of the handshake: it talks to the origin and stores the other server as Pending.</summary>
public interface IFederationHandshakeClient
{
    Task<Result<FederationHandshakeStarted>> StartAsync(
        CancellationToken cancellationToken = default
    );

    Task<Result<FederationHandshakePeer>> JoinAsync(
        string userCode,
        CancellationToken cancellationToken = default
    );

    Task<Result<FederationHandshakeProgress>> PollAsync(
        string handshakeCode,
        CancellationToken cancellationToken = default
    );
}
