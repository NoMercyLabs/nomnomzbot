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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Community;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The channel settings about one person. The ban mark stays with only the account id, because a ban must not go
/// away with an erasure; the trust level guards nothing and goes. A ban the person made loses their name.
/// </summary>
internal sealed class PersonSettingRows(
    DbContext db,
    Guid userId,
    IReadOnlyList<PersonAccount> accounts,
    IReadOnlyList<string> names
)
{
    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        (await TrustIdsAsync(cancellationToken)).Count
        + (await NamelessBansAsync(cancellationToken)).Count;

    public async Task<int> EraseAsync(CancellationToken cancellationToken)
    {
        List<int> trust = await TrustIdsAsync(cancellationToken);
        await Settings()
            .Where(setting => trust.Contains(setting.Id))
            .ExecuteDeleteAsync(cancellationToken);

        Dictionary<int, string?> bans = await NamelessBansAsync(cancellationToken);
        foreach ((int id, string? value) in bans)
            await Settings()
                .Where(setting => setting.Id == id)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(setting => setting.Value, value),
                    cancellationToken
                );
        return trust.Count + bans.Count;
    }

    private async Task<List<int>> TrustIdsAsync(CancellationToken cancellationToken)
    {
        List<Configuration> about = await AboutAsync(PersonConfigKeys.Trust, cancellationToken);
        return [.. about.Select(setting => setting.Id)];
    }

    /// <summary>The new value of every ban mark that still names the person, by row id.</summary>
    private async Task<Dictionary<int, string?>> NamelessBansAsync(
        CancellationToken cancellationToken
    )
    {
        Dictionary<int, string?> nameless = [];
        foreach (Configuration ban in await AboutAsync(PersonConfigKeys.Ban, cancellationToken))
        {
            string? value = WithoutTarget(ban.Value);
            if (value != ban.Value)
                nameless[ban.Id] = value;
        }

        foreach (Configuration ban in await SignedAsync(cancellationToken))
            if (BanRecords.Read(nameless.GetValueOrDefault(ban.Id, ban.Value)) is { } entry)
                nameless[ban.Id] = BanRecords.Write(
                    entry with
                    {
                        BannedBy = PersonTableEraser.ErasedId,
                    }
                );
        return nameless;
    }

    private async Task<List<Configuration>> AboutAsync(
        Func<string, string, string> keyOf,
        CancellationToken cancellationToken
    )
    {
        ILookup<string, PersonAccount> holders = accounts.ToLookup(account =>
            keyOf(account.Provider, account.Id)
        );
        List<string> keys = [.. holders.Select(holder => holder.Key)];
        List<Configuration> rows = await Settings()
            .AsNoTracking()
            .Where(setting => keys.Contains(setting.Key))
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Where(row => holders[row.Key].Any(account => account.HeldAt(row.CreatedAt))),
        ];
    }

    /// <summary>The bans the person made; an old one has their user id in place of a name.</summary>
    private async Task<List<Configuration>> SignedAsync(CancellationToken cancellationToken)
    {
        List<Configuration> signed = [];
        foreach (string name in names.Append(userId.ToString()))
        {
            string signature = $"\"bannedBy\":{JsonSerializer.Serialize(name)}";
            signed.AddRange(
                await Settings()
                    .AsNoTracking()
                    .Where(setting =>
                        setting.Key.StartsWith(PersonConfigKeys.BanPrefix)
                        && setting.Value!.Contains(signature)
                    )
                    .ToListAsync(cancellationToken)
            );
        }
        return signed;
    }

    // An unreadable mark still bans, by its key alone.
    private static string? WithoutTarget(string? value) =>
        BanRecords.Read(value) switch
        {
            null => null,
            { } ban => BanRecords.Write(
                ban with
                {
                    Username = "",
                    DisplayName = "",
                    ProfileImageUrl = null,
                    Reason = "",
                }
            ),
        };

    private IQueryable<Configuration> Settings() => db.Set<Configuration>().IgnoreQueryFilters();
}
