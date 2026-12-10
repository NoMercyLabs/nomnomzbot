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

namespace NomNomzBot.E2E.Tests.Harness;

/// <summary>
/// Runtime configuration for the end-to-end harness, read from the environment so the same tests can
/// target the deployed dev instance, a local <c>dotnet run</c>, or a CI-provisioned instance without a
/// code change.
/// </summary>
internal static class E2ESettings
{
    /// <summary>
    /// Set <c>NOMNOMZ_E2E=1</c> to actually run the browser tests. When unset (the default, including CI)
    /// every <see cref="E2EFactAttribute"/> test skips itself, so <c>dotnet test</c> needs neither a live
    /// server nor an installed browser to stay green.
    /// </summary>
    internal const string EnableVariable = "NOMNOMZ_E2E";

    /// <summary>Override the target instance with <c>NOMNOMZ_E2E_BASE_URL</c>; defaults to the deployed dev box.</summary>
    internal const string BaseUrlVariable = "NOMNOMZ_E2E_BASE_URL";

    /// <summary>
    /// A session token (<c>scripts/mint-jwt.py</c>) in <c>NOMNOMZ_E2E_TOKEN</c>, for tests that read an authorized
    /// endpoint of the instance under test.
    /// </summary>
    internal const string TokenVariable = "NOMNOMZ_E2E_TOKEN";

    private const string DefaultBaseUrl = "http://192.168.2.60:5080";

    /// <summary>True only when the operator opted in via <see cref="EnableVariable"/>.</summary>
    internal static bool Enabled =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnableVariable));

    /// <summary>The instance under test, without a trailing slash.</summary>
    internal static string BaseUrl
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable(BaseUrlVariable);
            return string.IsNullOrWhiteSpace(configured) ? DefaultBaseUrl : configured.TrimEnd('/');
        }
    }

    /// <summary>The session token, or a failure that names the variable to set.</summary>
    internal static string Token =>
        Environment.GetEnvironmentVariable(TokenVariable) switch
        {
            { Length: > 0 } token => token,
            _ => throw new InvalidOperationException(
                $"Set {TokenVariable} to a session token for {BaseUrl} (scripts/mint-jwt.py)."
            ),
        };
}
