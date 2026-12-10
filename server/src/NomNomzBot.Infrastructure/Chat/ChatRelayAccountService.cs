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
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Platform;
using ChannelConfiguration = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Keeps each owner's relay accounts in one <c>Configuration</c> row on the main channel, as JSON, so a
/// mark made in the dashboard also covers the owner's YouTube and Kick tenant rows. The list is cached,
/// because every chat line asks; a write replaces the cached list.
/// </summary>
public sealed class ChatRelayAccountService(IServiceScopeFactory scopeFactory)
    : IChatRelayAccountService
{
    internal const string ConfigKey = "chat:relay-accounts";

    private const int MaxAccounts = 20;

    private readonly ConcurrentDictionary<Guid, IReadOnlyList<ChatRelayAccountDto>> _cache = new();

    // A YouTube or Kick tenant row reads its owner's list; which main channel owns a row never changes.
    private readonly ConcurrentDictionary<Guid, Guid> _owners = new();

    public async Task<bool> IsRelayAsync(
        Guid tenantId,
        string provider,
        string userId,
        CancellationToken ct = default
    )
    {
        IReadOnlyList<ChatRelayAccountDto> accounts = await ListAsync(tenantId, ct);
        return accounts.Any(a => a.Provider == provider && a.UserId == userId);
    }

    public async Task<IReadOnlyList<ChatRelayAccountDto>> ListAsync(
        Guid tenantId,
        CancellationToken ct = default
    )
    {
        if (
            _owners.TryGetValue(tenantId, out Guid known)
            && _cache.TryGetValue(known, out IReadOnlyList<ChatRelayAccountDto>? cached)
        )
            return cached;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Guid owner = await OwnerOfAsync(db, tenantId, ct);
        if (_cache.TryGetValue(owner, out IReadOnlyList<ChatRelayAccountDto>? shared))
            return shared;

        string? json = await db
            .Configurations.AsNoTracking()
            .Where(c => c.BroadcasterId == owner && c.Key == ConfigKey)
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);
        IReadOnlyList<ChatRelayAccountDto> accounts = Parse(json);
        _cache[owner] = accounts;
        return accounts;
    }

    private async Task<Guid> OwnerOfAsync(
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken ct
    )
    {
        if (_owners.TryGetValue(tenantId, out Guid known))
            return known;

        Guid owner = await ConfigOwner.ResolveAsync(db, tenantId, ct);
        _owners[tenantId] = owner;
        return owner;
    }

    public async Task<Result<IReadOnlyList<ChatRelayAccountDto>>> SetAsync(
        Guid tenantId,
        ChatRelayAccountDto account,
        bool isRelay,
        CancellationToken ct = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(account.Provider) || string.IsNullOrWhiteSpace(account.UserId)
        )
            return Result.Failure<IReadOnlyList<ChatRelayAccountDto>>(
                "Name the platform and the account.",
                "VALIDATION_FAILED"
            );

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Guid owner = await OwnerOfAsync(db, tenantId, ct);
        ChannelConfiguration? row = await db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == owner && c.Key == ConfigKey,
            ct
        );
        List<ChatRelayAccountDto> accounts =
        [
            .. Parse(row?.Value)
                .Where(a => !(a.Provider == account.Provider && a.UserId == account.UserId)),
        ];
        if (isRelay)
            accounts.Add(account with { DisplayName = account.DisplayName.Trim() });
        if (accounts.Count > MaxAccounts)
            return Result.Failure<IReadOnlyList<ChatRelayAccountDto>>(
                $"A channel can mark at most {MaxAccounts} relay accounts.",
                "VALIDATION_FAILED"
            );

        string json = JsonSerializer.Serialize(accounts);
        if (row is null)
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = owner,
                    Key = ConfigKey,
                    Value = json,
                }
            );
        else
            row.Value = json;
        await db.SaveChangesAsync(ct);

        _cache[owner] = accounts;
        return Result.Success<IReadOnlyList<ChatRelayAccountDto>>(accounts);
    }

    private static List<ChatRelayAccountDto> Parse(string? json) =>
        string.IsNullOrWhiteSpace(json) switch
        {
            true => [],
            false => JsonSerializer.Deserialize<List<ChatRelayAccountDto>>(json) ?? [],
        };
}
