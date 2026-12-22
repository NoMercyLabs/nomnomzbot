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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Application.DTOs.Federation;
using NomNomzBot.Domain.Federation.Entities;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Server A and server B's calls to the handshake origin (config <c>Federation:HandshakeOrigin</c>, default the
/// hosted server; empty means no origin). The other server's descriptor is checked again here, then stored as a
/// Pending peer with its key. Trust is never set by the handshake: both owners compare fingerprints first.
/// </summary>
public sealed class FederationHandshakeClient(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    IFederationDescriptorSigner descriptors,
    IFederationPeerService peers,
    IApplicationDbContext db,
    TimeProvider clock
) : IFederationHandshakeClient
{
    private const string DefaultOrigin = "https://nomnomz.bot";
    private static readonly TimeSpan PeerDescriptorMaxAge = TimeSpan.FromMinutes(10);

    public async Task<Result<FederationHandshakeStarted>> StartAsync(
        CancellationToken cancellationToken = default
    )
    {
        Result<SignedFederationDescriptor> own = descriptors.SignOwn();
        if (own.IsFailure)
            return Result.Failure<FederationHandshakeStarted>(own.ErrorMessage, own.ErrorCode);

        Result<FederationHandshakeOffer> offer = await PostAsync<FederationHandshakeOffer>(
            FederationHandshakeRoutes.Init,
            own.Value,
            cancellationToken
        );
        if (offer.IsFailure)
            return Result.Failure<FederationHandshakeStarted>(offer.ErrorMessage, offer.ErrorCode);
        return Result.Success(
            new FederationHandshakeStarted(
                offer.Value.UserCode,
                offer.Value.HandshakeCode,
                FederationKeyFingerprint.Of(own.Value.Descriptor.PublicKeyPem)
            )
        );
    }

    public async Task<Result<FederationHandshakePeer>> JoinAsync(
        string userCode,
        CancellationToken cancellationToken = default
    )
    {
        Result<SignedFederationDescriptor> own = descriptors.SignOwn();
        if (own.IsFailure)
            return Result.Failure<FederationHandshakePeer>(own.ErrorMessage, own.ErrorCode);

        Result<SignedFederationDescriptor> initiator = await PostAsync<SignedFederationDescriptor>(
            FederationHandshakeRoutes.Accept,
            new FederationHandshakeAcceptRequest(userCode, own.Value),
            cancellationToken
        );
        if (initiator.IsFailure)
            return Result.Failure<FederationHandshakePeer>(
                initiator.ErrorMessage,
                initiator.ErrorCode
            );
        return await StorePendingPeerAsync(initiator.Value, cancellationToken);
    }

    public async Task<Result<FederationHandshakeProgress>> PollAsync(
        string handshakeCode,
        CancellationToken cancellationToken = default
    )
    {
        Result<FederationHandshakePollResponse> polled =
            await PostAsync<FederationHandshakePollResponse>(
                FederationHandshakeRoutes.Poll,
                new FederationHandshakePollRequest(handshakeCode),
                cancellationToken
            );
        if (polled.IsFailure)
            return Result.Failure<FederationHandshakeProgress>(
                polled.ErrorMessage,
                polled.ErrorCode
            );
        if (polled.Value.Peer is not { } acceptor)
            return Result.Success(
                new FederationHandshakeProgress(FederationHandshakeStatus.Pending, Peer: null)
            );

        Result<FederationHandshakePeer> stored = await StorePendingPeerAsync(
            acceptor,
            cancellationToken
        );
        if (stored.IsFailure)
            return Result.Failure<FederationHandshakeProgress>(
                stored.ErrorMessage,
                stored.ErrorCode
            );
        return Result.Success(
            new FederationHandshakeProgress(FederationHandshakeStatus.Complete, stored.Value)
        );
    }

    private async Task<Result<FederationHandshakePeer>> StorePendingPeerAsync(
        SignedFederationDescriptor signed,
        CancellationToken cancellationToken
    )
    {
        Result verified = descriptors.Verify(signed, PeerDescriptorMaxAge);
        if (verified.IsFailure)
            return Result.Failure<FederationHandshakePeer>(
                verified.ErrorMessage,
                verified.ErrorCode
            );

        FederationDescriptor descriptor = signed.Descriptor;
        Result<FederationPeerDto> registered = await peers.RegisterPeerAsync(
            new(
                descriptor.InstanceId,
                descriptor.DisplayName,
                descriptor.BaseUrl,
                descriptor.DeploymentMode,
                descriptor.PublicKeyPem,
                descriptor.KeyId,
                descriptor.Algorithm
            ),
            cancellationToken
        );
        if (registered.IsFailure)
            return Result.Failure<FederationHandshakePeer>(
                registered.ErrorMessage,
                registered.ErrorCode
            );

        // A known server with a different key is a rotation: it waits for the owner, never auto-trusted.
        bool sameKey = await db.FederationPeerKeys.AnyAsync(
            key => key.PeerId == registered.Value.Id && key.PublicKey == descriptor.PublicKeyPem,
            cancellationToken
        );
        if (!sameKey)
            return Result.Failure<FederationHandshakePeer>(
                "This server is already known with another key. Revoke it, then connect again.",
                "ALREADY_EXISTS"
            );

        FederationPeer peer = await db.FederationPeers.SingleAsync(
            stored => stored.Id == registered.Value.Id,
            cancellationToken
        );
        peer.LastHandshakeAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(
            new FederationHandshakePeer(
                registered.Value with
                {
                    LastHandshakeAt = peer.LastHandshakeAt,
                },
                FederationKeyFingerprint.Of(descriptor.PublicKeyPem)
            )
        );
    }

    private async Task<Result<T>> PostAsync<T>(
        string route,
        object body,
        CancellationToken cancellationToken
    )
    {
        string origin = configuration["Federation:HandshakeOrigin"] ?? DefaultOrigin;
        if (string.IsNullOrWhiteSpace(origin))
            return Result.Failure<T>(
                "No handshake origin is set; exchange descriptors by hand.",
                "SERVICE_UNAVAILABLE"
            );

        HttpClient client = httpClientFactory.CreateClient(FederationWire.HttpClientName);
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            new Uri(new Uri(origin), route),
            body,
            FederationWire.Json,
            cancellationToken
        );
        if (!response.IsSuccessStatusCode)
            return Result.Failure<T>(
                $"The handshake origin refused the call ({(int)response.StatusCode}).",
                await FederationWire.ReadReasonAsync(response, cancellationToken)
            );

        T? value = await response.Content.ReadFromJsonAsync<T>(
            FederationWire.Json,
            cancellationToken
        );
        return value switch
        {
            null => Result.Failure<T>(
                "The handshake origin sent an empty answer.",
                "UPSTREAM_ERROR"
            ),
            { } found => Result.Success(found),
        };
    }
}
