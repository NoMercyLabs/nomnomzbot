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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// Device pairing (stream-deck.md §3/D2/D6). Codes are 8 chars from an unambiguous alphabet, live in
/// the cache under <c>pair:{code}</c> for 5 minutes, and are consumed BEFORE the token mints so a
/// replay can never yield a second credential. The minted credential is a plain automation token — it
/// appears in the normal token list and revoke = unpair (D3). Redeems are brute-force-guarded per caller
/// AND globally; a denied or failed attempt mints nothing. The default scope grant is
/// <c>invoke</c>+<c>events</c>+<c>read</c>. Who chooses the scopes differs per flow: the operator picks
/// them for a code minted in the dashboard, while a device that starts pairing itself asks for its own,
/// which the operator sees before approving.
/// </summary>
public class AutomationPairingService : IAutomationPairingService
{
    /// <summary>No 0/O/1/I/L — operators read these aloud or type them from a small screen.</summary>
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 8;
    private static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(5);
    private static readonly string[] DefaultScopes = ["invoke", "events", "read"];
    private static readonly string[] KnownScopes = ["invoke", "read", "events", "chat"];

    private const int RedeemsPerClientPerMinute = 5;
    private const int RedeemsGlobalPerMinute = 30;
    private static readonly TimeSpan GuardWindow = TimeSpan.FromMinutes(1);

    /// <summary>A paired device token expires 30 days out (stream-deck.md D8) — unlike a human-managed
    /// dashboard-created token (no-expiry default via the management-plane CreateAsync), an unattended
    /// device credential should die if abandoned. The plugin self-refreshes via RefreshSelfAsync well
    /// before this, so a healthy device never re-pairs.</summary>
    private static readonly TimeSpan PairedTokenLifetime = TimeSpan.FromDays(30);

    /// <summary>Device-initiated flow (RFC 8628-shaped): longer than the dashboard-mint code's 5
    /// minutes since a human has to notice the prompt, open a browser, and log in — not just glance
    /// at a code already on screen.</summary>
    private static readonly TimeSpan DeviceCodeTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DevicePollInterval = TimeSpan.FromSeconds(3);

    private readonly ICacheService _cache;
    private readonly IAutomationApiTokenService _tokens;
    private readonly IRateLimiterPartitionStore _rateLimiter;
    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly AutomationStepAccess _steps;

    public AutomationPairingService(
        ICacheService cache,
        IAutomationApiTokenService tokens,
        IRateLimiterPartitionStore rateLimiter,
        IApplicationDbContext db,
        TimeProvider clock,
        AutomationStepAccess steps
    )
    {
        _steps = steps;
        _cache = cache;
        _tokens = tokens;
        _rateLimiter = rateLimiter;
        _db = db;
        _clock = clock;
    }

    /// <summary>The cached envelope a code resolves to — everything the redeem needs to mint the token.</summary>
    public sealed record PairingCodeEnvelope(
        Guid BroadcasterId,
        Guid ActorUserId,
        string DeviceLabel,
        IReadOnlyList<string> Scopes,
        IReadOnlyList<string>? AllowedSteps = null
    );

    /// <summary>
    /// The cached envelope a device-initiated pairing resolves to. Unapproved (<see cref="BroadcasterId"/>
    /// / <see cref="ActorUserId"/> both null) until an operator approves by <see cref="UserCode"/>.
    /// </summary>
    public sealed record DevicePairingEnvelope(
        string DeviceCode,
        string UserCode,
        string BackendUrl,
        DeviceInfo Device,
        IReadOnlyList<string> Scopes,
        DateTime ExpiresAt,
        Guid? BroadcasterId,
        Guid? ActorUserId,
        IReadOnlyList<string>? AllowedSteps = null
    );

    public async Task<Result<PairingCodeDto>> MintCodeAsync(
        Guid broadcasterId,
        Guid actorUserId,
        MintPairingCodeRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.DeviceLabel))
            return Errors.ValidationFailed("A device label is required.").ToTyped<PairingCodeDto>();

        IReadOnlyList<string> scopes = (request.Scopes is { Count: > 0 }) switch
        {
            true => request.Scopes,
            false => DefaultScopes,
        };
        foreach (string scope in scopes)
            if (!KnownScopes.Contains(scope))
                return Errors
                    .ValidationFailed(
                        $"Unknown scope '{scope}' — valid scopes: {string.Join(", ", KnownScopes)}."
                    )
                    .ToTyped<PairingCodeDto>();

        Result picks = await _steps.CheckPicksAsync(
            broadcasterId,
            actorUserId,
            request.AllowedSteps,
            ct
        );
        if (picks.IsFailure)
            return picks.ToTyped<PairingCodeDto>();

        string code = MintCode();
        PairingCodeEnvelope envelope = new(
            broadcasterId,
            actorUserId,
            request.DeviceLabel.Trim(),
            [.. scopes.Distinct()],
            request.AllowedSteps
        );
        await _cache.SetAsync($"pair:{code}", envelope, CodeTtl, ct);

        DateTime expiresAt = _clock.GetUtcNow().UtcDateTime.Add(CodeTtl);
        return Result.Success(new PairingCodeDto(code, expiresAt));
    }

    public async Task<Result<PairingRedemptionDto>> RedeemCodeAsync(
        string code,
        string clientKey,
        string backendUrl,
        CancellationToken ct = default
    )
    {
        // Brute-force guard FIRST (per caller + global), so guessing burns budget, never codes.
        RateLimitLease clientLease = await _rateLimiter.AcquireAsync(
            $"automation:pair:{clientKey}",
            RedeemsPerClientPerMinute,
            GuardWindow,
            ct
        );
        RateLimitLease globalLease = clientLease.IsAcquired switch
        {
            true => await _rateLimiter.AcquireAsync(
                "automation:pair:global",
                RedeemsGlobalPerMinute,
                GuardWindow,
                ct
            ),
            false => clientLease,
        };
        if (!clientLease.IsAcquired || !globalLease.IsAcquired)
        {
            TimeSpan retryAfter = clientLease.IsAcquired switch
            {
                true => globalLease.RetryAfter,
                false => clientLease.RetryAfter,
            };
            return TooManyAttempts(retryAfter).ToTyped<PairingRedemptionDto>();
        }

        string normalized = code.Trim().ToUpperInvariant();
        PairingCodeEnvelope? envelope = await _cache.GetAsync<PairingCodeEnvelope>(
            $"pair:{normalized}",
            ct
        );
        if (envelope is null)
            return InvalidCode().ToTyped<PairingRedemptionDto>();

        // Consume BEFORE minting: a raced second redeem must fail, never receive a second secret.
        await _cache.RemoveAsync($"pair:{normalized}", ct);

        Result<IssuedAutomationTokenDto> issued = await MintDeviceTokenAsync(
            envelope.BroadcasterId,
            envelope.ActorUserId,
            new()
            {
                Name = envelope.DeviceLabel,
                Scopes = envelope.Scopes,
                AllowedSteps = envelope.AllowedSteps,
            },
            normalized[^4..],
            ct
        );
        if (issued.IsFailure)
            return Result.Failure<PairingRedemptionDto>(
                issued.ErrorMessage!,
                issued.ErrorCode!,
                issued.ErrorDetail
            );

        DateTime expiresAt = _clock.GetUtcNow().UtcDateTime.Add(PairedTokenLifetime);
        return Result.Success(
            new PairingRedemptionDto(backendUrl, issued.Value.Secret, envelope.Scopes, expiresAt)
        );
    }

    public async Task<Result<DeviceInitDto>> InitDeviceAsync(
        DeviceInfo device,
        string backendUrl,
        IReadOnlyList<string>? scopes,
        CancellationToken ct = default
    )
    {
        IReadOnlyList<string> resolvedScopes = scopes is { Count: > 0 } ? scopes : DefaultScopes;
        foreach (string scope in resolvedScopes)
            if (!KnownScopes.Contains(scope))
                return Errors
                    .ValidationFailed(
                        $"Unknown scope '{scope}' — valid scopes: {string.Join(", ", KnownScopes)}."
                    )
                    .ToTyped<DeviceInitDto>();

        string deviceCode = Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        string userCode = MintCode();
        DateTime expiresAt = _clock.GetUtcNow().UtcDateTime.Add(DeviceCodeTtl);

        DevicePairingEnvelope envelope = new(
            deviceCode,
            userCode,
            backendUrl,
            device,
            [.. resolvedScopes.Distinct()],
            expiresAt,
            BroadcasterId: null,
            ActorUserId: null
        );
        await _cache.SetAsync($"devpair:{deviceCode}", envelope, DeviceCodeTtl, ct);
        await _cache.SetAsync($"devpair:code:{userCode}", deviceCode, DeviceCodeTtl, ct);

        return Result.Success(
            new DeviceInitDto(
                deviceCode,
                userCode,
                $"{backendUrl}/api/v1/automation/pair/device/approve?code={userCode}",
                expiresAt,
                (int)DevicePollInterval.TotalSeconds
            )
        );
    }

    public async Task<Result<PendingDeviceDto>> GetPendingDeviceAsync(
        Guid actorUserId,
        string userCode,
        CancellationToken ct = default
    )
    {
        Result<DevicePairingEnvelope> pending = await FindPendingDeviceAsync(
            $"automation:approve-look:{actorUserId}",
            userCode,
            ct
        );
        if (pending.IsFailure)
            return pending.ToTyped<PendingDeviceDto>();

        DevicePairingEnvelope envelope = pending.Value;
        return Result.Success(
            new PendingDeviceDto(
                envelope.Device.Kind,
                envelope.Device.Name,
                envelope.Scopes,
                envelope.ExpiresAt
            )
        );
    }

    public async Task<Result> ApproveDeviceAsync(
        Guid broadcasterId,
        Guid actorUserId,
        string userCode,
        IReadOnlyList<string>? shownScopes = null,
        IReadOnlyList<string>? allowedSteps = null,
        CancellationToken ct = default
    )
    {
        Result<DevicePairingEnvelope> pending = await FindPendingDeviceAsync(
            $"automation:approve:{actorUserId}",
            userCode,
            ct
        );
        if (pending.IsFailure)
            return pending;

        DevicePairingEnvelope envelope = pending.Value;
        if (shownScopes is not null && !envelope.Scopes.ToHashSet().SetEquals(shownScopes))
            return Result.Failure(
                "This device asks for other actions than the ones you saw. Check the code again.",
                "PREVIEW_STALE"
            );
        Result picks = await _steps.CheckPicksAsync(broadcasterId, actorUserId, allowedSteps, ct);
        if (picks.IsFailure)
            return picks;

        // Single-use: the userCode index is gone the moment it's approved, so a second approve attempt
        // (or a raced concurrent one) can never rebind an already-approved device to a different caller.
        await _cache.RemoveAsync($"devpair:code:{envelope.UserCode}", ct);

        DevicePairingEnvelope approved = envelope with
        {
            BroadcasterId = broadcasterId,
            ActorUserId = actorUserId,
            AllowedSteps = allowedSteps,
        };
        await _cache.SetAsync($"devpair:{envelope.DeviceCode}", approved, DeviceCodeTtl, ct);
        return Result.Success();
    }

    /// <summary>
    /// The unapproved pairing behind a user code. The caller is signed in, but the code is short enough to
    /// guess at someone else's device, so every lookup first spends an attempt from <paramref name="guardKey"/>.
    /// </summary>
    private async Task<Result<DevicePairingEnvelope>> FindPendingDeviceAsync(
        string guardKey,
        string userCode,
        CancellationToken ct
    )
    {
        RateLimitLease lease = await _rateLimiter.AcquireAsync(
            guardKey,
            RedeemsPerClientPerMinute,
            GuardWindow,
            ct
        );
        if (!lease.IsAcquired)
            return TooManyAttempts(lease.RetryAfter).ToTyped<DevicePairingEnvelope>();

        string normalized = userCode.Trim().ToUpperInvariant();
        string? deviceCode = await _cache.GetAsync<string>($"devpair:code:{normalized}", ct);
        if (deviceCode is null)
            return InvalidCode().ToTyped<DevicePairingEnvelope>();

        DevicePairingEnvelope? envelope = await _cache.GetAsync<DevicePairingEnvelope>(
            $"devpair:{deviceCode}",
            ct
        );
        return envelope switch
        {
            null => InvalidCode().ToTyped<DevicePairingEnvelope>(),
            _ => Result.Success(envelope),
        };
    }

    private static Result InvalidCode() =>
        Result.Failure("Invalid or expired pairing code.", "UNAUTHENTICATED");

    private static Result TooManyAttempts(TimeSpan retryAfter)
    {
        int retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        return Result.Failure(
            $"Too many attempts — retry in {retryAfterSeconds}s.",
            "RATE_LIMITED",
            retryAfterSeconds.ToString()
        );
    }

    public async Task<Result<DevicePollDto>> PollDeviceAsync(
        string deviceCode,
        CancellationToken ct = default
    )
    {
        DevicePairingEnvelope? envelope = await _cache.GetAsync<DevicePairingEnvelope>(
            $"devpair:{deviceCode}",
            ct
        );
        if (envelope is null)
            return Result.Failure<DevicePollDto>(
                "Unknown, expired, or already-claimed device code.",
                "NOT_FOUND"
            );
        if (
            envelope.BroadcasterId is not { } broadcasterId
            || envelope.ActorUserId is not { } actorUserId
        )
            return Result.Success(new DevicePollDto("pending"));

        // Consume BEFORE minting: a raced second poll after approval must never yield a second secret.
        await _cache.RemoveAsync($"devpair:{deviceCode}", ct);

        Result<IssuedAutomationTokenDto> issued = await MintDeviceTokenAsync(
            broadcasterId,
            actorUserId,
            new()
            {
                Name = DeviceTokenName(envelope.Device),
                Scopes = envelope.Scopes,
                AllowedSteps = envelope.AllowedSteps,
            },
            envelope.UserCode[^4..],
            ct
        );
        if (issued.IsFailure)
            return Result.Failure<DevicePollDto>(
                issued.ErrorMessage!,
                issued.ErrorCode!,
                issued.ErrorDetail
            );

        DateTime expiresAt = _clock.GetUtcNow().UtcDateTime.Add(PairedTokenLifetime);
        return Result.Success(
            new DevicePollDto(
                "approved",
                envelope.BackendUrl,
                issued.Value.Secret,
                envelope.Scopes,
                expiresAt
            )
        );
    }

    /// <summary>The key name for a device that started pairing itself: "kind: name".</summary>
    private static string DeviceTokenName(DeviceInfo device)
    {
        string deviceName = string.IsNullOrWhiteSpace(device.Name) switch
        {
            true => device.Kind.Trim(),
            false => device.Name.Trim(),
        };
        return $"{device.Kind.Trim()}: {deviceName}";
    }

    /// <summary>
    /// Shared mint step for both pairing flows: sets the lifetime, names the token as given and retries once with a short
    /// disambiguator when the channel already has a token with that name. Callers report the expiry to
    /// the device themselves.
    /// </summary>
    private async Task<Result<IssuedAutomationTokenDto>> MintDeviceTokenAsync(
        Guid broadcasterId,
        Guid actorUserId,
        CreateAutomationTokenRequest key,
        string disambiguator,
        CancellationToken ct
    )
    {
        CreateAutomationTokenRequest expiring = key with
        {
            ExpiresAt = _clock.GetUtcNow().UtcDateTime.Add(PairedTokenLifetime),
        };

        Result<IssuedAutomationTokenDto> issued = await _tokens.CreateAsync(
            broadcasterId,
            actorUserId,
            expiring,
            ct
        );
        if (issued is { IsFailure: true, ErrorCode: "ALREADY_EXISTS" })
        {
            // Same device paired again under the same label — disambiguate rather than failing a
            // pairing the operator deliberately approved.
            issued = await _tokens.CreateAsync(
                broadcasterId,
                actorUserId,
                expiring with
                {
                    Name = $"{key.Name} ({disambiguator})",
                },
                ct
            );
        }
        return issued;
    }

    private static string MintCode()
    {
        char[] chars = new char[CodeLength];
        byte[] bytes = RandomNumberGenerator.GetBytes(CodeLength);
        for (int i = 0; i < CodeLength; i++)
            chars[i] = CodeAlphabet[bytes[i] % CodeAlphabet.Length];
        return new(chars);
    }
}
