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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The in-process <see cref="IChatterNameMemory"/>. The first read of a channel fills it from the stored chat of the
/// last hours, so a restart in the middle of a stream forgets nobody; after that every chat line keeps it current.
/// </summary>
public sealed class ChatterNameMemory(IServiceScopeFactory scopes, TimeProvider clock)
    : IChatterNameMemory
{
    /// <summary>As long as a long stream.</summary>
    private static readonly TimeSpan Recent = TimeSpan.FromHours(12);

    /// <summary>Past this many names a channel starts again from its stored chat, so the memory stays small.</summary>
    private const int MostNames = 20_000;

    private readonly ConcurrentDictionary<Guid, Names> _channels = new();

    public void Remember(Guid broadcasterId, KnownChatter chatter)
    {
        // A channel nobody read yet is filled from the stored chat at its first read.
        if (!_channels.TryGetValue(broadcasterId, out Names? names))
            return;

        if (names.ByName.Count > MostNames)
        {
            _channels.TryRemove(broadcasterId, out _);
            return;
        }

        names.Add(chatter);
    }

    public async Task<IReadOnlyDictionary<string, KnownChatter>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Names names = _channels.GetOrAdd(broadcasterId, _ => new());
        if (names.IsFilled)
            return names.ByName;

        await names.Filling.WaitAsync(ct);
        try
        {
            if (!names.IsFilled)
            {
                foreach (KnownChatter chatter in await ReadStoredAsync(broadcasterId, ct))
                    names.AddOlder(chatter);
                names.IsFilled = true;
            }
        }
        finally
        {
            names.Filling.Release();
        }

        return names.ByName;
    }

    private async Task<List<KnownChatter>> ReadStoredAsync(Guid broadcasterId, CancellationToken ct)
    {
        using IServiceScope scope = scopes.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        DateTime since = clock.GetUtcNow().UtcDateTime - Recent;
        return await db
            .ChatMessages.IgnoreQueryFilters()
            .Where(line =>
                line.BroadcasterId == broadcasterId
                && line.CreatedAt >= since
                && line.UserId != ""
                && line.Username != ""
            )
            .Select(line => new
            {
                line.UserId,
                line.Username,
                line.DisplayName,
                line.ColorHex,
            })
            .Distinct()
            .Select(line => new KnownChatter(
                line.UserId,
                line.Username,
                line.DisplayName,
                line.ColorHex
            ))
            .ToListAsync(ct);
    }

    private sealed class Names
    {
        public ConcurrentDictionary<string, KnownChatter> ByName { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public SemaphoreSlim Filling { get; } = new(1, 1);

        public volatile bool IsFilled;

        public void Add(KnownChatter chatter)
        {
            foreach (string name in NamesOf(chatter))
                ByName.AddOrUpdate(
                    name,
                    chatter,
                    (_, before) => chatter with { ColorHex = chatter.ColorHex ?? before.ColorHex }
                );
        }

        /// <summary>A stored line never replaces what a newer line said; it only fills a missing color.</summary>
        public void AddOlder(KnownChatter chatter)
        {
            foreach (string name in NamesOf(chatter))
                ByName.AddOrUpdate(
                    name,
                    chatter,
                    (_, newer) => newer with { ColorHex = newer.ColorHex ?? chatter.ColorHex }
                );
        }

        private static IEnumerable<string> NamesOf(KnownChatter chatter) =>
            new[] { chatter.Login, chatter.DisplayName }.Where(name =>
                !string.IsNullOrWhiteSpace(name)
            );
    }
}
