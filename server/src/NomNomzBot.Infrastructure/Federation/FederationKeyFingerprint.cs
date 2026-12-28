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

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// SHA-256 of a public key's bytes, shown as 8 groups of 4 hex characters. Two owners read it to each other to
/// prove the origin did not swap a key during the handshake.
/// </summary>
public static class FederationKeyFingerprint
{
    private const int Groups = 8;
    private const int GroupLength = 4;

    /// <summary>Null for a stored key that is not an RSA public key, for example an ed25519 key.</summary>
    public static string? TryOf(string publicKeyPem)
    {
        try
        {
            return Of(publicKeyPem);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public static string Of(string publicKeyPem)
    {
        using RSA rsa = RSA.Create();
        rsa.ImportFromPem(publicKeyPem);
        string hex = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
        IEnumerable<string> groups = Enumerable
            .Range(0, Groups)
            .Select(index => hex.Substring(index * GroupLength, GroupLength));
        return string.Join(' ', groups);
    }
}
