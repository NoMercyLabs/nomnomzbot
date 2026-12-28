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
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Infrastructure.Platform.Http;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>Adds the fingerprint and the versions to this server's own signed descriptor.</summary>
public sealed class FederationDescriptorPublisher(IFederationDescriptorSigner descriptors)
    : IFederationDescriptorPublisher
{
    public Result<PublishedFederationDescriptor> Publish()
    {
        Result<SignedFederationDescriptor> own = descriptors.SignOwn();
        if (own.IsFailure)
            return Result.Failure<PublishedFederationDescriptor>(own.ErrorMessage, own.ErrorCode);

        SignedFederationDescriptor signed = own.Value;
        return Result.Success(
            new PublishedFederationDescriptor(
                signed.Descriptor,
                signed.Nonce,
                signed.IssuedAt,
                signed.SignatureBase64,
                FederationKeyFingerprint.Of(signed.Descriptor.PublicKeyPem),
                AppUserAgent.Version,
                PublishedFederationDescriptor.CurrentProtocolVersion
            )
        );
    }
}
