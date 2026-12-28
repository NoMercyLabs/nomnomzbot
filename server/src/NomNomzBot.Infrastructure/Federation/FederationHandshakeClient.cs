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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Server A and server B's calls to the handshake origin (config <c>Federation:HandshakeOrigin</c>, default the
/// hosted server; empty means no origin). The other server's descriptor goes to the intake, which checks it
/// again and stores the server as Pending.
/// </summary>
public sealed class FederationHandshakeClient(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    IFederationDescriptorSigner descriptors,
    IFederationPeerIntake intake
) : IFederationHandshakeClient
{
    private const string DefaultOrigin = "https://nomnomz.bot";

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
        return await intake.StoreAsync(initiator.Value, cancellationToken);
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

        Result<FederationHandshakePeer> stored = await intake.StoreAsync(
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

    private async Task<Result<T>> PostAsync<T>(
        string route,
        object body,
        CancellationToken cancellationToken
    )
        where T : class
    {
        string origin = configuration["Federation:HandshakeOrigin"] ?? DefaultOrigin;
        if (string.IsNullOrWhiteSpace(origin))
            return Result.Failure<T>(
                "No handshake origin is set; exchange descriptors by hand.",
                "SERVICE_UNAVAILABLE"
            );

        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(new Uri(origin), route));
        request.Content = JsonContent.Create(body, body.GetType(), options: FederationWire.Json);
        Result<HttpResponseMessage> sent = await FederationWire.SendAsync(
            httpClientFactory.CreateClient(FederationWire.HttpClientName),
            request,
            cancellationToken
        );
        if (sent.IsFailure)
            return Result.Failure<T>(sent.ErrorMessage, sent.ErrorCode);

        using HttpResponseMessage response = sent.Value;
        if (!response.IsSuccessStatusCode)
            return Result.Failure<T>(
                $"The handshake origin refused the call ({(int)response.StatusCode}).",
                await FederationWire.ReadReasonAsync(response, cancellationToken)
            );

        T? value = await FederationWire.ReadAsync<T>(response, cancellationToken);
        return value switch
        {
            null => Result.Failure<T>(
                "The handshake origin sent an answer this server cannot read.",
                FederationWire.UpstreamError
            ),
            { } found => Result.Success(found),
        };
    }
}
