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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.PlatformContent.Entities;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// See <see cref="IPlatformBuiltinReplyDefaults"/>. The table is tiny and global, so the whole set is read at
/// once and kept in the shared <see cref="ICacheService"/> (Redis on full/SaaS, memory on lite) — every API
/// instance sees an admin save as soon as the editor drops the key. Singleton: it opens its own scope for the
/// database read because the composer that calls it is a singleton too.
/// </summary>
public sealed class PlatformBuiltinReplyDefaultsReader(
    IServiceScopeFactory scopeFactory,
    ICacheService cache
) : IPlatformBuiltinReplyDefaults
{
    private const string CacheKey = "platform-defaults:builtin-replies";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    public async Task<string?> GetAsync(
        string builtinKey,
        string slot,
        CancellationToken ct = default
    )
    {
        Dictionary<string, string> texts = await LoadAsync(ct);
        return texts.GetValueOrDefault(Key(builtinKey, slot));
    }

    public Task InvalidateAsync(CancellationToken ct = default) => cache.RemoveAsync(CacheKey, ct);

    private async Task<Dictionary<string, string>> LoadAsync(CancellationToken ct)
    {
        Dictionary<string, string>? cached = await cache.GetAsync<Dictionary<string, string>>(
            CacheKey,
            ct
        );
        if (cached is not null)
            return cached;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Dictionary<string, string> texts = await ReadAsync(db, ct);
        await cache.SetAsync(CacheKey, texts, CacheLifetime, ct);
        return texts;
    }

    /// <summary>
    /// The operator has two places to set a reply: the reply editor and a published version of the command. The
    /// newest of the two wins per slot, so a channel without its own text always speaks the last one set.
    /// </summary>
    private static async Task<Dictionary<string, string>> ReadAsync(
        IApplicationDbContext db,
        CancellationToken ct
    )
    {
        List<PlatformBuiltinReplyDefault> edited = await db
            .PlatformBuiltinReplyDefaults.AsNoTracking()
            .ToListAsync(ct);
        List<PublishedCommand> published = await (
            from definition in db.PlatformContentDefinitions.AsNoTracking()
            join version in db.PlatformContentVersions.AsNoTracking()
                on definition.CurrentVersionId equals version.Id
            where definition.Kind == PlatformContentKinds.Command && definition.RetiredAt == null
            select new PublishedCommand(definition.Key, version.PayloadJson, version.PublishedAt)
        ).ToListAsync(ct);

        IEnumerable<DatedReply> replies =
        [
            .. edited.Select(d => new DatedReply(
                Key(d.BuiltinKey, d.Slot),
                d.Template,
                d.UpdatedAt
            )),
            .. published.SelectMany(command =>
                BuiltinOverridesJson
                    .EffectiveResponses(command.Key, command.PayloadJson)
                    .Select(reply => new DatedReply(
                        Key(command.Key, reply.Key),
                        reply.Value,
                        command.PublishedAt ?? DateTime.MinValue
                    ))
            ),
        ];

        return replies
            .GroupBy(reply => reply.Key, StringComparer.Ordinal)
            .ToDictionary(slot => slot.Key, slot => slot.MaxBy(reply => reply.SetAt).Template);
    }

    private readonly record struct DatedReply(string Key, string Template, DateTime SetAt);

    private sealed record PublishedCommand(string Key, string PayloadJson, DateTime? PublishedAt);

    private static string Key(string builtinKey, string slot) => builtinKey + "|" + slot;
}
