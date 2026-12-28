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

using System.Text.Json.Serialization;

namespace NomNomzBot.Application.Contracts.Federation;

/// <summary>What a server says about itself in a handshake. Public data only; the private key never leaves.</summary>
public sealed record FederationDescriptor(
    string InstanceId,
    string? DisplayName,
    string? BaseUrl,
    string DeploymentMode,
    string KeyId,
    string Algorithm,
    string PublicKeyPem
);

/// <summary>A descriptor signed with the key it names: proof that the sender holds that private key.</summary>
public sealed record SignedFederationDescriptor(
    [property: JsonRequired] FederationDescriptor Descriptor,
    string Nonce,
    DateTimeOffset IssuedAt,
    string SignatureBase64
);

/// <summary>
/// What <c>GET /.well-known/federation-descriptor</c> answers: a <see cref="SignedFederationDescriptor"/> with
/// the fingerprint people compare and the versions of this server.
/// </summary>
public sealed record PublishedFederationDescriptor(
    FederationDescriptor Descriptor,
    string Nonce,
    DateTimeOffset IssuedAt,
    string SignatureBase64,
    string Fingerprint,
    string BotVersion,
    int ProtocolVersion
)
{
    /// <summary>The version of the server-to-server protocol this build speaks.</summary>
    public const int CurrentProtocolVersion = 1;
}
