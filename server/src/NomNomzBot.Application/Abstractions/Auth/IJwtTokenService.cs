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

using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace NomNomzBot.Application.Abstractions.Auth;

/// <summary>
/// Mints and validates the platform access JWT (identity-auth §3.2). Signing-algorithm-agnostic: the impl
/// chooses HS256 (single-user self-host, the default) or RS256/ES256 + JWKS (federation/SSO path) behind
/// this unchanged surface. The <c>sub</c> claim is the internal user <see cref="Guid"/>; the resolved tenant
/// and session ride along as the <c>tenant</c> / <c>sid</c> claims.
/// </summary>
public interface IJwtTokenService
{
    /// <summary>
    /// Mints a short-lived access JWT: <c>sub=userId</c>, <c>tenant=broadcasterId</c>, <c>sid=sessionId</c>,
    /// plus any roles and the login-provider <c>idp</c> claim (platform-identity §3.3). Pure — no persistence.
    /// When <paramref name="actorUserId"/> is supplied the token is an act-as (impersonation) token: the
    /// non-authoritative <c>act</c> claim names the operator ACTING AS the subject (by id only — the token sits in
    /// the browser of someone who must see nothing of the operator), while <c>sub</c> and the roles remain the
    /// impersonated user's — no authorization path reads <c>act</c>.
    /// </summary>
    /// <param name="userId">The internal user id — becomes the <c>sub</c> claim.</param>
    /// <param name="username">The subject's username — becomes the <c>ClaimTypes.Name</c> claim.</param>
    /// <param name="broadcasterId">The resolved tenant (channel), if any — becomes the <c>tenant</c> claim.</param>
    /// <param name="sessionId">The auth-session id — becomes the <c>sid</c> claim.</param>
    /// <param name="roles">The subject's roles, added as <c>ClaimTypes.Role</c> claims.</param>
    /// <param name="idp">The login provider this session authenticated with — becomes the <c>idp</c> claim.</param>
    /// <param name="actorUserId">
    /// When set, this is an act-as (impersonation) token: the operator's id rides the non-authoritative
    /// <c>act</c> claim while <paramref name="userId"/>/<paramref name="roles"/> stay the impersonated
    /// subject's.
    /// </param>
    /// <param name="maxExpiresAt">
    /// When supplied, the minted token's expiry is <c>min(now + configured lifetime, maxExpiresAt)</c> —
    /// never later than this instant. Used to clamp an act-as (impersonation) token's lifetime to its
    /// backing support session's remaining time (S089a); omitted for a normal login token.
    /// </param>
    string GenerateAccessToken(
        Guid userId,
        string username,
        Guid? broadcasterId,
        Guid sessionId,
        IEnumerable<string>? roles = null,
        string? idp = null,
        string? actorUserId = null,
        DateTime? maxExpiresAt = null
    );

    /// <summary>
    /// Returns a cryptographically-random opaque refresh-token string. The CALLER hashes and persists it;
    /// the JWT layer never stores it (refresh tokens are no longer self-describing JWTs).
    /// </summary>
    string GenerateRefreshTokenValue();

    /// <summary>
    /// Validates signature + lifetime + issuer/audience and returns the principal, or null on any failure.
    /// No state change.
    /// </summary>
    Task<ClaimsPrincipal?> ValidateAccessTokenAsync(string token);

    /// <summary>
    /// The exact <see cref="TokenValidationParameters"/> this instance signs with — issuer, audience,
    /// signing key(s), AND <see cref="TokenValidationParameters.ValidAlgorithms"/> pinned to the single
    /// algorithm this instance uses (HS256 / RS256 / ES256). The Api host's JwtBearer scheme MUST build its
    /// bearer validation from this, never a hand-rolled duplicate, so the accepted algorithm set can never
    /// drift from what actually signs tokens (S098b — closes the missing-ValidAlgorithms gap).
    /// </summary>
    TokenValidationParameters GetValidationParameters();
}
