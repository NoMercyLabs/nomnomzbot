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
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Durable, cross-process implementation of <see cref="IDuplicateNotificationSuppressor"/> over the shared
/// <see cref="IdempotencyKey"/> table (schema §O.4) every deployment profile already has — Postgres on
/// full/SaaS, SQLite on self_host_lite — rather than an in-process cache, which is blind to the SECOND live
/// process a zero-downtime deploy always runs (S-DUPE): <c>scripts/switchover.ps1</c> starts the incoming
/// colour and waits for it to pass health-ready WHILE the outgoing colour is still serving, so for that
/// overlap both hold a live EventSub session and both can receive the same real event.
/// <para>
/// Every claim is one row under the table's unique <c>(Scope, Key, BroadcasterId)</c> index, so a race is
/// decided by the insert, never by a check-then-act. One triple is a group of keys that share the payload
/// hash: <c>{hash}:d:{subscription}:{n}</c> numbers a subscription's deliveries, <c>{hash}:f:{n}</c> marks
/// that the n-th copy was fanned out. Each delivery refreshes the whole group's expiry, so the group lives
/// until the window passes without a delivery, and never half-expires.
/// </para>
/// </summary>
public sealed class DuplicateNotificationSuppressor : IDuplicateNotificationSuppressor
{
    // A namespace distinct from every other IdempotencyKey writer (kick-webhook, deployment, ...) so this
    // guard's claims can never collide with an unrelated feature's.
    private const string SemanticScope = "eventsub-semantic";

    private readonly IApplicationDbContext _db;

    public DuplicateNotificationSuppressor(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<bool> TryClaimAsync(
        Guid broadcasterId,
        string subscriptionType,
        string subscriptionId,
        string rawPayloadJson,
        DateTimeOffset now,
        TimeSpan window,
        CancellationToken ct = default
    )
    {
        string group = BuildGroupKey(subscriptionType, rawPayloadJson);
        ClaimStamp stamp = new(broadcasterId, now.UtcDateTime, now.Add(window).UtcDateTime);

        await RefreshGroupAsync(group, stamp, ct);

        int delivery = await ClaimNextDeliveryAsync($"{group}:d:{subscriptionId}:", stamp, ct);
        return await TryInsertAsync($"{group}:f:{delivery}", stamp, ct);
    }

    /// <summary>Drops the group once its window has passed, then moves every live key's expiry to the new end.</summary>
    private async Task RefreshGroupAsync(string group, ClaimStamp stamp, CancellationToken ct)
    {
        IQueryable<IdempotencyKey> groupKeys = KeysStartingWith(group, stamp.BroadcasterId);
        await groupKeys.Where(k => k.ExpiresAt <= stamp.Now).ExecuteDeleteAsync(ct);
        await groupKeys.ExecuteUpdateAsync(
            setters => setters.SetProperty(k => k.ExpiresAt, stamp.ExpiresAt),
            ct
        );
    }

    /// <summary>Takes this subscription's next free delivery number; a racing delivery takes the one after.</summary>
    private async Task<int> ClaimNextDeliveryAsync(
        string deliveryPrefix,
        ClaimStamp stamp,
        CancellationToken ct
    )
    {
        int delivery = await KeysStartingWith(deliveryPrefix, stamp.BroadcasterId).CountAsync(ct);
        do
        {
            delivery++;
        } while (!await TryInsertAsync($"{deliveryPrefix}{delivery}", stamp, ct));

        return delivery;
    }

    private IQueryable<IdempotencyKey> KeysStartingWith(string prefix, Guid broadcasterId) =>
        _db.IdempotencyKeys.Where(k =>
            k.Scope == SemanticScope && k.BroadcasterId == broadcasterId && k.Key.StartsWith(prefix)
        );

    /// <summary>Inserts one claim key. False when the key is already held; any other failure is rethrown.</summary>
    private async Task<bool> TryInsertAsync(string key, ClaimStamp stamp, CancellationToken ct)
    {
        _db.IdempotencyKeys.Add(
            new IdempotencyKey
            {
                Scope = SemanticScope,
                Key = key,
                BroadcasterId = stamp.BroadcasterId,
                CreatedAt = stamp.Now,
                ExpiresAt = stamp.ExpiresAt,
            }
        );

        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex)
        {
            // Detach so the failed insert never lingers in this scope's change tracker.
            foreach (EntityEntry entry in ex.Entries)
                entry.State = EntityState.Detached;

            bool held = await _db.IdempotencyKeys.AnyAsync(
                k =>
                    k.Scope == SemanticScope
                    && k.Key == key
                    && k.BroadcasterId == stamp.BroadcasterId,
                ct
            );
            if (!held)
                throw;
            return false;
        }
    }

    private readonly record struct ClaimStamp(Guid BroadcasterId, DateTime Now, DateTime ExpiresAt);

    private static string BuildGroupKey(string subscriptionType, string rawPayloadJson)
    {
        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes($"{subscriptionType}|{rawPayloadJson}")
        );
        return Convert.ToHexStringLower(hash);
    }
}
