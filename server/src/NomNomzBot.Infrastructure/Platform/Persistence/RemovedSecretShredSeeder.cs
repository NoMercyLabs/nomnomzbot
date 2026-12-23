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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Platform.Persistence;

/// <summary>
/// Empties the secrets of rows that were disconnected or removed before a delete shredded them. It runs at
/// every startup, reads only deleted rows and disconnected logins, and finds nothing the second time.
/// </summary>
public sealed class RemovedSecretShredSeeder(
    IApplicationDbContext db,
    IMusicProviderTokenMirror musicTokenMirror
) : ISeeder
{
    public int Order => 970;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await ShredAsync(
            db.IntegrationTokens.Where(row => row.DeletedAt != null && row.CipherText != ""),
            ct
        );
        await ShredAsync(
            db.SupporterConnections.Where(row =>
                row.DeletedAt != null && row.AuthSecretCipher != null
            ),
            ct
        );
        await ShredAsync(
            db.InboundWebhookEndpoints.Where(row =>
                row.DeletedAt != null && row.VerificationSecretEnvelope != ""
            ),
            ct
        );
        await ShredAsync(
            db.OutboundWebhookEndpoints.Where(row =>
                row.DeletedAt != null
                && (row.SigningSecretEnvelope != "" || row.SecondarySigningSecretEnvelope != null)
            ),
            ct
        );
        await ShredAsync(
            db.CustomDataSources.Where(row =>
                row.DeletedAt != null && row.AuthSecretCipher != null
            ),
            ct
        );
        await ShredAsync(
            db.GiveawayCodes.Where(row => row.DeletedAt != null && row.CodeCipher != ""),
            ct
        );
        await db.SaveChangesAsync(ct);
        await RemoveDisconnectedMusicCopiesAsync(ct);
    }

    private static async Task ShredAsync<TRow>(IQueryable<TRow> removed, CancellationToken ct)
        where TRow : class, ISealedSecretHolder
    {
        foreach (TRow row in await removed.IgnoreQueryFilters().ToListAsync(ct))
            row.ShredSecrets();
    }

    /// <summary>A Spotify copy goes only when the channel has a revoked login and no other one.</summary>
    private async Task RemoveDisconnectedMusicCopiesAsync(CancellationToken ct)
    {
        const string provider = AuthEnums.IntegrationProvider.Spotify;
        List<Guid?> disconnected = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(row =>
                row.Provider == provider && row.Status == AuthEnums.IntegrationStatus.Revoked
            )
            .Select(row => row.BroadcasterId)
            .Distinct()
            .ToListAsync(ct);
        List<Guid?> inUse = await db
            .IntegrationConnections.Where(row =>
                row.Provider == provider && row.Status != AuthEnums.IntegrationStatus.Revoked
            )
            .Select(row => row.BroadcasterId)
            .ToListAsync(ct);

        foreach (Guid broadcasterId in disconnected.Except(inUse).OfType<Guid>())
            await musicTokenMirror.RemoveAsync(broadcasterId, provider, ct);
    }
}
