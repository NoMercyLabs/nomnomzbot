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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Federation.Enums;
using NomNomzBot.Infrastructure.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Signs this server's descriptor with its own federation key (config <c>Federation:InstanceId</c>,
/// <c>Federation:DisplayName</c>, <c>Federation:PublicBaseUrl</c>), and checks another server's descriptor
/// against the public key the descriptor itself carries: proof the sender holds that private key.
/// </summary>
public sealed class FederationDescriptorSigner(
    IFederationSigningKeyProvider keyProvider,
    IConfiguration configuration,
    DeploymentContext deployment,
    TimeProvider clock
) : IFederationDescriptorSigner
{
    private static readonly TimeSpan FutureSkew = TimeSpan.FromMinutes(2);

    public Result<SignedFederationDescriptor> SignOwn()
    {
        string? instanceId = configuration["Federation:InstanceId"];
        if (string.IsNullOrWhiteSpace(instanceId))
            return Result.Failure<SignedFederationDescriptor>(
                "Federation instance id is not configured.",
                "SERVICE_UNAVAILABLE"
            );
        Result<FederationSigningKey> key = keyProvider.GetActiveSigningKey();
        if (key.IsFailure)
            return Result.Failure<SignedFederationDescriptor>(key.ErrorMessage, key.ErrorCode);

        FederationDescriptor descriptor = new(
            instanceId,
            configuration["Federation:DisplayName"],
            configuration["Federation:PublicBaseUrl"],
            DeploymentModeName(deployment.Mode),
            key.Value.KeyId,
            FederationKeyAlgorithm.RsaSha256,
            FederationRsa.PublicKeyPemOf(key.Value.PrivateKeyPem)
        );
        string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        DateTimeOffset issuedAt = clock.GetUtcNow();
        string signature = FederationRsa.Sign(
            key.Value.PrivateKeyPem,
            CanonicalBytes(descriptor, nonce, issuedAt)
        );
        return Result.Success(
            new SignedFederationDescriptor(descriptor, nonce, issuedAt, signature)
        );
    }

    public Result Verify(SignedFederationDescriptor signed, TimeSpan maxAge)
    {
        FederationDescriptor descriptor = signed.Descriptor;
        if (descriptor.Algorithm != FederationKeyAlgorithm.RsaSha256)
            return Result.Failure("Unsupported key algorithm.", "algorithm_unsupported");
        if (
            string.IsNullOrWhiteSpace(descriptor.InstanceId)
            || string.IsNullOrWhiteSpace(descriptor.KeyId)
        )
            return Result.Failure("Descriptor misses its instance or key id.", "schema_invalid");

        DateTimeOffset now = clock.GetUtcNow();
        if (signed.IssuedAt < now - maxAge || signed.IssuedAt > now + FutureSkew)
            return Result.Failure("Descriptor is outside its freshness window.", "replay");

        bool valid = FederationRsa.Verify(
            descriptor.PublicKeyPem,
            CanonicalBytes(descriptor, signed.Nonce, signed.IssuedAt),
            signed.SignatureBase64
        );
        return valid switch
        {
            true => Result.Success(),
            false => Result.Failure("Descriptor signature does not verify.", "signature_invalid"),
        };
    }

    private static string DeploymentModeName(DeploymentMode mode) =>
        mode switch
        {
            DeploymentMode.Saas => "saas",
            DeploymentMode.SelfHostFull => "self_host_full",
            DeploymentMode.SelfHostLite => "self_host_lite",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };

    private static byte[] CanonicalBytes(
        FederationDescriptor descriptor,
        string nonce,
        DateTimeOffset issuedAt
    ) =>
        FederationRsa.CanonicalBytes(
            new(StringComparer.Ordinal)
            {
                ["algorithm"] = descriptor.Algorithm,
                ["baseUrl"] = descriptor.BaseUrl,
                ["deploymentMode"] = descriptor.DeploymentMode,
                ["displayName"] = descriptor.DisplayName,
                ["instanceId"] = descriptor.InstanceId,
                ["issuedAt"] = issuedAt.ToUnixTimeMilliseconds().ToString(),
                ["keyId"] = descriptor.KeyId,
                ["nonce"] = nonce,
                ["publicKeyPem"] = descriptor.PublicKeyPem,
            }
        );
}
