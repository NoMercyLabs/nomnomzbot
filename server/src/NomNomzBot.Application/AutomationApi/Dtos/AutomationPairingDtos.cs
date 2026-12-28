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

using System.ComponentModel.DataAnnotations;

namespace NomNomzBot.Application.AutomationApi.Dtos;

/// <summary>Request to mint a device pairing code (stream-deck.md §3) — the dashboard side of pairing.</summary>
public sealed record MintPairingCodeRequest
{
    /// <summary>The name of the device's key in the token list, exactly as typed here.</summary>
    [Required]
    [MaxLength(80)]
    public string DeviceLabel { get; init; } = null!;

    /// <summary>
    /// Scopes the paired device receives. Empty = the safe default (<c>invoke</c>, <c>events</c>,
    /// <c>read</c>); <c>chat</c> is granted ONLY when explicitly listed here.
    /// </summary>
    public IReadOnlyList<string> Scopes { get; init; } = [];

    /// <summary>The steps the device's key may run; see <see cref="CreateAutomationTokenRequest.AllowedSteps"/>.</summary>
    public IReadOnlyList<string>? AllowedSteps { get; init; }
}

/// <summary>A short-lived single-use pairing code the operator types (or scans) into the device.</summary>
public sealed record PairingCodeDto(string Code, DateTime ExpiresAt);

/// <summary>
/// What a device says about itself; nothing proves it. A key approved from a device's own request is named
/// after it, e.g. "Stream Deck: Office".
/// </summary>
public sealed record DeviceInfo
{
    /// <summary>Device family, e.g. <c>Stream Deck</c>, <c>Touch Portal</c>.</summary>
    [Required]
    [MaxLength(50)]
    public string Kind { get; init; } = null!;

    [MaxLength(80)]
    public string? Name { get; init; }
}

/// <summary>Body of <c>POST /automation/v1/pair</c> — the code IS the credential.</summary>
public sealed record RedeemPairingCodeRequest
{
    [Required]
    [MaxLength(16)]
    public string Code { get; init; } = null!;

    /// <summary>What the device says about itself. The key keeps the name its code was made with.</summary>
    [Required]
    public DeviceInfo Device { get; init; } = null!;
}

/// <summary>
/// Everything a freshly-paired device needs to talk to this instance: where (<see cref="BackendUrl"/>),
/// as whom (<see cref="Token"/> — the one-time automation token secret, never retrievable again), and
/// what it may do (<see cref="Scopes"/>).
/// </summary>
public sealed record PairingRedemptionDto(
    string BackendUrl,
    string Token,
    IReadOnlyList<string> Scopes,
    DateTime TokenExpiresAt
);

/// <summary>Body of <c>POST /automation/v1/pair/device/init</c> — the device names itself and the scopes it asks for.</summary>
public sealed record DeviceInitRequest
{
    [Required]
    public DeviceInfo Device { get; init; } = null!;

    /// <summary>Empty = the safe default (<c>invoke</c>, <c>events</c>, <c>read</c>).</summary>
    public IReadOnlyList<string> Scopes { get; init; } = [];
}

/// <summary>
/// What a device gets back immediately from <c>init</c> — enough to poll AND enough for a human to
/// approve in a browser (<see cref="VerificationUri"/> already carries <see cref="UserCode"/>).
/// </summary>
public sealed record DeviceInitDto(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    DateTime ExpiresAt,
    int PollIntervalSeconds
);

/// <summary>Body of the look at a pending device: the code travels here so it never lands in an address or a log.</summary>
public sealed record PendingDeviceRequest
{
    [Required]
    [MaxLength(16)]
    public string UserCode { get; init; } = null!;
}

/// <summary>
/// What a waiting device asks for, shown before anyone approves it. The kind and name are what the device
/// reported about itself, not a proven identity.
/// </summary>
public sealed record PendingDeviceDto(
    string DeviceKind,
    string? DeviceName,
    IReadOnlyList<string> Scopes,
    DateTime ExpiresAt
);

/// <summary>Body of the dashboard-authenticated approve action.</summary>
public sealed record ApproveDeviceRequest
{
    [Required]
    [MaxLength(16)]
    public string UserCode { get; init; } = null!;

    /// <summary>
    /// The scopes the person saw before approving. When sent, they must be the pending ones or the approve is
    /// refused; leave it out to approve by code alone.
    /// </summary>
    public IReadOnlyList<string>? ShownScopes { get; init; }

    /// <summary>The steps the device's key may run; see <see cref="CreateAutomationTokenRequest.AllowedSteps"/>.</summary>
    public IReadOnlyList<string>? AllowedSteps { get; init; }
}

/// <summary>Body of the anonymous device-poll action.</summary>
public sealed record AutomationDevicePollRequest
{
    [Required]
    public string DeviceCode { get; init; } = null!;
}

/// <summary>
/// Poll response: <c>Status</c> is <c>"pending"</c> until approved, then the mint fields are populated
/// exactly once (the envelope is gone on the next poll — same one-shot contract as
/// <see cref="PairingRedemptionDto"/>).
/// </summary>
public sealed record DevicePollDto(
    string Status,
    string? BackendUrl = null,
    string? Token = null,
    IReadOnlyList<string>? Scopes = null,
    DateTime? TokenExpiresAt = null
);
