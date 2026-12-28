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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Application.DTOs.Federation;
using NomNomzBot.Domain.Federation.Entities;
using NomNomzBot.Domain.Federation.Enums;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Checks another server's descriptor and stores the server as Pending with its key. Trust is never set here:
/// both owners compare fingerprints first. A new key of a known server waits until a person accepts it.
/// </summary>
public sealed class FederationPeerIntake(
    IFederationDescriptorSigner descriptors,
    IFederationPeerService peers,
    IApplicationDbContext db,
    IConfiguration configuration,
    TimeProvider clock
) : IFederationPeerIntake
{
    // The lengths of the columns these texts go into.
    private const int MaxInstanceIdLength = 36;
    private const int MaxDisplayNameLength = 100;
    private const int MaxDeploymentModeLength = 20;
    private const int MaxKeyIdLength = 64;
    private const int MaxAddressLength = 2048;
    private static readonly TimeSpan DescriptorMaxAge = TimeSpan.FromMinutes(10);

    public async Task<Result<FederationHandshakePeer>> StoreAsync(
        SignedFederationDescriptor signed,
        CancellationToken cancellationToken = default
    )
    {
        Result allowed = Check(signed);
        if (allowed.IsFailure)
            return Refuse(allowed);

        FederationDescriptor descriptor = signed.Descriptor;
        Result<FederationPeerDto> registered = await RegisterAsync(descriptor, cancellationToken);
        if (registered.IsFailure)
            return Refuse(registered);

        Guid peerId = registered.Value.Id;
        Result offered = await OfferKeyAsync(peerId, descriptor, cancellationToken);
        if (offered.IsFailure)
            return Refuse(offered);
        FederationPeer peer = await db.FederationPeers.SingleAsync(
            stored => stored.Id == peerId,
            cancellationToken
        );
        peer.LastHandshakeAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        Result<FederationPeerDto> current = await peers.GetPeerAsync(peerId, cancellationToken);
        if (current.IsFailure)
            return Refuse(current);
        return Result.Success(
            new FederationHandshakePeer(
                current.Value,
                FederationKeyFingerprint.Of(descriptor.PublicKeyPem)
            )
        );
    }

    private Result Check(SignedFederationDescriptor signed)
    {
        Result verified = descriptors.Verify(signed, DescriptorMaxAge);
        if (verified.IsFailure)
            return verified;

        FederationDescriptor descriptor = signed.Descriptor;
        if (!FitsColumns(descriptor))
            return Result.Failure(
                "The descriptor misses a value, or a value is too long.",
                "schema_invalid"
            );
        if (descriptor.InstanceId == configuration["Federation:InstanceId"])
            return Result.Failure("A server cannot connect to itself.", "VALIDATION_FAILED");
        return AddressOf(descriptor) switch
        {
            null => Result.Success(),
            { } address => FederationPeerAddress.Parse(address),
        };
    }

    private static bool FitsColumns(FederationDescriptor descriptor) =>
        descriptor
            is {
                InstanceId.Length: <= MaxInstanceIdLength,
                KeyId.Length: <= MaxKeyIdLength,
                DeploymentMode.Length: > 0 and <= MaxDeploymentModeLength,
                DisplayName: null or { Length: <= MaxDisplayNameLength },
                BaseUrl: null or { Length: <= MaxAddressLength }
            };

    /// <summary>The server's address; a server without one sends an empty text or nothing.</summary>
    private static string? AddressOf(FederationDescriptor descriptor) =>
        string.IsNullOrWhiteSpace(descriptor.BaseUrl) switch
        {
            true => null,
            false => descriptor.BaseUrl,
        };

    /// <summary>The stored server, new or known. A blocked one is refused: a block is final.</summary>
    private async Task<Result<FederationPeerDto>> RegisterAsync(
        FederationDescriptor descriptor,
        CancellationToken cancellationToken
    )
    {
        Result<FederationPeerDto> registered = await peers.RegisterPeerAsync(
            new(
                descriptor.InstanceId,
                descriptor.DisplayName,
                AddressOf(descriptor),
                descriptor.DeploymentMode,
                descriptor.PublicKeyPem,
                descriptor.KeyId,
                descriptor.Algorithm
            ),
            cancellationToken
        );
        if (registered.IsFailure || registered.Value.TrustState != FederationTrustState.Blocked)
            return registered;
        return Result.Failure<FederationPeerDto>("This server is blocked here.", "PEER_BLOCKED");
    }

    /// <summary>Leaves an active key as it is; any other key of this server waits for a person.</summary>
    private async Task<Result> OfferKeyAsync(
        Guid peerId,
        FederationDescriptor descriptor,
        CancellationToken cancellationToken
    )
    {
        FederationPeerKey? known = await db.FederationPeerKeys.FirstOrDefaultAsync(
            key => key.PeerId == peerId && key.KeyId == descriptor.KeyId,
            cancellationToken
        );
        if (known is null)
        {
            db.FederationPeerKeys.Add(
                new()
                {
                    PeerId = peerId,
                    PublicKey = descriptor.PublicKeyPem,
                    Algorithm = descriptor.Algorithm,
                    KeyId = descriptor.KeyId,
                    ValidFrom = clock.GetUtcNow().UtcDateTime,
                    IsActive = false,
                    IsAwaitingAcceptance = true,
                }
            );
            return Result.Success();
        }
        if (known.PublicKey != descriptor.PublicKeyPem)
            return Result.Failure(
                "This server already has another key with the same key id.",
                "ALREADY_EXISTS"
            );
        known.IsAwaitingAcceptance = !known.IsActive;
        return Result.Success();
    }

    private static Result<FederationHandshakePeer> Refuse(Result failure) =>
        Result.Failure<FederationHandshakePeer>(failure.ErrorMessage, failure.ErrorCode);
}
