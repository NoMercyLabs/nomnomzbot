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
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace NomNomzBot.Infrastructure.Tests.Platform.Auth;

/// <summary>
/// A token built byte by byte, with no JWT library: it stands for a token that somebody already holds, or that an
/// attacker made. The secret, issuer and audience match <c>PlatformAdminServiceTests.Jwt()</c>.
/// </summary>
internal static class HandSignedJwt
{
    public const string Secret = "super-secret-key-that-is-at-least-32-bytes-long!";
    public const string Hs256Header = """{"alg":"HS256","typ":"JWT"}""";
    public const string UnsignedHeader = """{"alg":"none","typ":"JWT"}""";

    /// <summary>The issuer, audience and lifetime every token needs; a test adds its own claims.</summary>
    public static JsonObject Payload(
        TimeSpan expiresIn,
        string issuer = "TestIssuer",
        string audience = "TestAudience"
    ) =>
        new()
        {
            ["exp"] = DateTimeOffset.UtcNow.Add(expiresIn).ToUnixTimeSeconds(),
            ["iss"] = issuer,
            ["aud"] = audience,
        };

    public static string Sign(
        JsonObject payload,
        string header = Hs256Header,
        string secret = Secret
    )
    {
        string content = Content(payload, header);
        byte[] signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.ASCII.GetBytes(content)
        );
        return $"{content}.{Base64UrlEncoder.Encode(signature)}";
    }

    /// <summary>The "none" form: the header says there is no signature, and there is none.</summary>
    public static string Unsigned(JsonObject payload) => $"{Content(payload, UnsignedHeader)}.";

    private static string Content(JsonObject payload, string header) =>
        $"{Base64UrlEncoder.Encode(header)}.{Base64UrlEncoder.Encode(payload.ToJsonString())}";
}
