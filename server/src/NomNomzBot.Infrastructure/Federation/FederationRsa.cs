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
using System.Text;
using Newtonsoft.Json;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>The one rsa-sha256 (PKCS#1 v1.5) sign and verify step every federation signature uses.</summary>
internal static class FederationRsa
{
    /// <summary>Deterministic sorted-key UTF-8 JSON: both sides build the same bytes from the same fields.</summary>
    public static byte[] CanonicalBytes(SortedDictionary<string, string?> fields) =>
        Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(fields));

    public static string Sign(string privateKeyPem, byte[] data)
    {
        using RSA rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(
            rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
        );
    }

    /// <summary>False for a malformed signature or key as well as for a signature that does not match.</summary>
    public static bool Verify(string publicKeyPem, byte[] data, string signatureBase64)
    {
        try
        {
            using RSA rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            return rsa.VerifyData(
                data,
                Convert.FromBase64String(signatureBase64),
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1
            );
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>The public key PEM that belongs to a private key PEM.</summary>
    public static string PublicKeyPemOf(string privateKeyPem)
    {
        using RSA rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
