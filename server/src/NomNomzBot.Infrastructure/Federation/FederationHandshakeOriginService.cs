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

using System.Security.Cryptography;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Infrastructure.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// The hosted server as meeting place for two servers, modeled on the Stream Deck device pairing in
/// <c>AutomationPairingService</c>: <c>fedhs:{handshakeCode}</c> holds the offer, <c>fedhs:code:{userCode}</c>
/// points to it, both for 10 minutes. No table rows and no keys stay after server A collected B's descriptor.
/// </summary>
public sealed class FederationHandshakeOriginService(
    ICacheService cache,
    IRateLimiterPartitionStore rateLimiter,
    IFederationDescriptorSigner descriptors,
    DeploymentContext deployment
) : IFederationHandshakeOriginService
{
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 8;
    private const int AcceptsPerClientPerMinute = 5;
    private const int AcceptsGlobalPerMinute = 30;
    private static readonly TimeSpan OfferTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DescriptorMaxAge = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan GuardWindow = TimeSpan.FromMinutes(1);

    /// <summary>The cached offer: A's descriptor, and B's once B accepted.</summary>
    public sealed record HandshakeEntry(
        SignedFederationDescriptor Initiator,
        SignedFederationDescriptor? Acceptor
    );

    public async Task<Result<FederationHandshakeOffer>> InitAsync(
        SignedFederationDescriptor offer,
        CancellationToken cancellationToken = default
    )
    {
        Result allowed = CheckOrigin(offer);
        if (allowed.IsFailure)
            return Result.Failure<FederationHandshakeOffer>(
                allowed.ErrorMessage,
                allowed.ErrorCode
            );

        string userCode = MintUserCode();
        string handshakeCode = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        await cache.SetAsync(
            EntryKey(handshakeCode),
            new HandshakeEntry(offer, Acceptor: null),
            OfferTtl,
            cancellationToken
        );
        await cache.SetAsync(CodeKey(userCode), handshakeCode, OfferTtl, cancellationToken);
        return Result.Success(new FederationHandshakeOffer(userCode, handshakeCode));
    }

    public async Task<Result<SignedFederationDescriptor>> AcceptAsync(
        FederationHandshakeAcceptRequest request,
        string clientKey,
        CancellationToken cancellationToken = default
    )
    {
        Result allowed = CheckOrigin(request.Descriptor);
        if (allowed.IsFailure)
            return Result.Failure<SignedFederationDescriptor>(
                allowed.ErrorMessage,
                allowed.ErrorCode
            );
        Result limited = await GuardAsync(clientKey, cancellationToken);
        if (limited.IsFailure)
            return Result.Failure<SignedFederationDescriptor>(
                limited.ErrorMessage,
                limited.ErrorCode
            );

        string normalized = request.UserCode.Trim().ToUpperInvariant();
        string? handshakeCode = await cache.GetAsync<string>(
            CodeKey(normalized),
            cancellationToken
        );
        HandshakeEntry? entry = handshakeCode switch
        {
            null => null,
            _ => await cache.GetAsync<HandshakeEntry>(EntryKey(handshakeCode), cancellationToken),
        };
        if (handshakeCode is null || entry is null)
            return InvalidCode();
        if (entry.Initiator.Descriptor.InstanceId == request.Descriptor.Descriptor.InstanceId)
            return Result.Failure<SignedFederationDescriptor>(
                "A server cannot join its own handshake.",
                "VALIDATION_FAILED"
            );

        // Single use: two joins at once both read the code from the cache, so the counter lets only one win.
        RateLimitLease claim = await rateLimiter.AcquireAsync(
            $"federation:handshake:claim:{normalized}",
            permitLimit: 1,
            OfferTtl,
            cancellationToken
        );
        if (!claim.IsAcquired)
            return InvalidCode();
        await cache.RemoveAsync(CodeKey(normalized), cancellationToken);
        await cache.SetAsync(
            EntryKey(handshakeCode),
            entry with
            {
                Acceptor = request.Descriptor,
            },
            OfferTtl,
            cancellationToken
        );
        return Result.Success(entry.Initiator);
    }

    public async Task<Result<FederationHandshakePollResponse>> PollAsync(
        string handshakeCode,
        CancellationToken cancellationToken = default
    )
    {
        if (deployment.Mode != DeploymentMode.Saas)
            return NotOrigin<FederationHandshakePollResponse>();
        HandshakeEntry? entry = await cache.GetAsync<HandshakeEntry>(
            EntryKey(handshakeCode),
            cancellationToken
        );
        if (entry is null)
            return Result.Failure<FederationHandshakePollResponse>(
                "Unknown, expired, or already collected handshake.",
                "NOT_FOUND"
            );
        if (entry.Acceptor is not { } acceptor)
            return Result.Success(
                new FederationHandshakePollResponse(FederationHandshakeStatus.Pending, Peer: null)
            );

        await cache.RemoveAsync(EntryKey(handshakeCode), cancellationToken);
        return Result.Success(
            new FederationHandshakePollResponse(FederationHandshakeStatus.Complete, acceptor)
        );
    }

    private Result CheckOrigin(SignedFederationDescriptor descriptor) =>
        (deployment.Mode == DeploymentMode.Saas) switch
        {
            false => NotOrigin(),
            true => descriptors.Verify(descriptor, DescriptorMaxAge),
        };

    private async Task<Result> GuardAsync(string clientKey, CancellationToken cancellationToken)
    {
        RateLimitLease perClient = await rateLimiter.AcquireAsync(
            $"federation:handshake:{clientKey}",
            AcceptsPerClientPerMinute,
            GuardWindow,
            cancellationToken
        );
        RateLimitLease global = await rateLimiter.AcquireAsync(
            "federation:handshake:global",
            AcceptsGlobalPerMinute,
            GuardWindow,
            cancellationToken
        );
        return (perClient.IsAcquired && global.IsAcquired) switch
        {
            true => Result.Success(),
            false => Result.Failure("Too many handshake attempts.", "RATE_LIMITED"),
        };
    }

    private static Result<SignedFederationDescriptor> InvalidCode() =>
        Result.Failure<SignedFederationDescriptor>(
            "Invalid or expired handshake code.",
            "UNAUTHENTICATED"
        );

    private static Result NotOrigin() =>
        Result.Failure("This server is not a handshake origin.", "NOT_FOUND");

    private static Result<T> NotOrigin<T>() =>
        Result.Failure<T>("This server is not a handshake origin.", "NOT_FOUND");

    private static string EntryKey(string handshakeCode) => $"fedhs:{handshakeCode}";

    private static string CodeKey(string userCode) => $"fedhs:code:{userCode}";

    private static string MintUserCode()
    {
        char[] chars = new char[CodeLength];
        byte[] bytes = RandomNumberGenerator.GetBytes(CodeLength);
        for (int i = 0; i < CodeLength; i++)
            chars[i] = CodeAlphabet[bytes[i] % CodeAlphabet.Length];
        return new(chars);
    }
}
