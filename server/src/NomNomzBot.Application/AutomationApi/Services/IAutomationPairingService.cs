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

using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.AutomationApi.Services;

/// <summary>
/// Generic device pairing over the automation API (stream-deck.md §3): the dashboard mints a
/// short-lived single-use code; the device redeems it once and receives a freshly-minted scoped
/// automation token — no copy-pasting a secret or URL into a device. Revoking the token unpairs.
/// </summary>
public interface IAutomationPairingService
{
    /// <summary>Mint a pairing code for the channel (cached ~5 min, single-use).</summary>
    Task<Result<PairingCodeDto>> MintCodeAsync(
        Guid broadcasterId,
        Guid actorUserId,
        MintPairingCodeRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Redeem a code exactly once: consumes it and mints the device's automation token under the name
    /// the code was made with. <paramref name="clientKey"/> partitions the brute-force guard (the
    /// caller's IP); <paramref name="backendUrl"/> is the public origin the device should connect back to.
    /// </summary>
    Task<Result<PairingRedemptionDto>> RedeemCodeAsync(
        string code,
        string clientKey,
        string backendUrl,
        CancellationToken ct = default
    );

    /// <summary>
    /// Device-initiated pairing (RFC 8628-shaped, mirroring this project's own Twitch device-code
    /// login): the DEVICE calls this anonymously, with no dashboard interaction, and gets back its own
    /// opaque <c>DeviceCode</c> (for polling) plus a short human <c>UserCode</c> + a verification URL an
    /// operator opens in any logged-in browser to approve. No pairing code is ever typed into the
    /// device itself.
    /// </summary>
    Task<Result<DeviceInitDto>> InitDeviceAsync(
        DeviceInfo device,
        string backendUrl,
        IReadOnlyList<string>? scopes,
        CancellationToken ct = default
    );

    /// <summary>
    /// What the device behind a <c>UserCode</c> asks for, so the operator sees it before approving. Changes
    /// nothing. Limited per person apart from approve, so it is no cheap way to guess codes.
    /// </summary>
    Task<Result<PendingDeviceDto>> GetPendingDeviceAsync(
        Guid actorUserId,
        string userCode,
        CancellationToken ct = default
    );

    /// <summary>
    /// The operator approves a pending device pairing by its short <c>UserCode</c> (dashboard JWT
    /// auth) — binds the caller's channel + identity to the envelope so the next poll mints a token.
    /// Refuses when <paramref name="shownScopes"/> is given and differs from what the device asks for.
    /// <paramref name="allowedSteps"/> are the steps picked for the device's key: refused here, not at the
    /// device, when the operator may not run one of them.
    /// </summary>
    Task<Result> ApproveDeviceAsync(
        Guid broadcasterId,
        Guid actorUserId,
        string userCode,
        IReadOnlyList<string>? shownScopes = null,
        IReadOnlyList<string>? allowedSteps = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// The device polls by its <c>DeviceCode</c> (anonymous) until an operator approves — <c>Pending</c>
    /// while waiting, then a one-time <see cref="PairingRedemptionDto"/>-shaped mint on approval; the
    /// envelope is consumed the moment it's returned, exactly like <see cref="RedeemCodeAsync"/>.
    /// </summary>
    Task<Result<DevicePollDto>> PollDeviceAsync(string deviceCode, CancellationToken ct = default);
}
