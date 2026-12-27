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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// <see cref="IBotSelfEchoGuard"/>: singleton so the accounts the bot sends from survive across the scoped
/// DbContext each ingest call runs under (mirrors <c>ChannelRegistry</c>'s scope-factory pattern).
/// The accounts of one tenant are its own custom bots (a <c>ChannelBotAuthorization</c> or a Kick bot
/// connection), the shared bot of each platform, the bot of the Kick app once it was seen
/// (<see cref="KickBotLines"/>), and the channel's own account. Cached once per tenant and evicted by
/// <see cref="InvalidateTenant"/> / <see cref="InvalidateAll"/> when one of them changes.
/// </summary>
public sealed class BotSelfEchoGuard : IBotSelfEchoGuard, IBotIdentityCacheInvalidation
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<Guid, SigningAccounts> _perTenant = new();

    public BotSelfEchoGuard(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<bool> ShouldSuppressAsync(
        Guid tenantId,
        string provider,
        string senderId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        SigningAccounts accounts = await ResolveAccountsAsync(tenantId, cancellationToken);
        Account sender = Account.Of(provider, senderId);

        return accounts.Bots.Contains(sender)
            || (accounts.SharedWithPeople.Contains(sender) && BotEmittedLine.IsMarked(message));
    }

    public void InvalidateTenant(Guid tenantId) => _perTenant.TryRemove(tenantId, out _);

    public void InvalidateAll() => _perTenant.Clear();

    private async Task<SigningAccounts> ResolveAccountsAsync(Guid tenantId, CancellationToken ct)
    {
        if (_perTenant.TryGetValue(tenantId, out SigningAccounts? cached))
            return cached;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<Account> own = await OwnAccountsAsync(db, tenantId, ct);
        List<Account> custom = await CustomBotsAsync(db, tenantId, ct);
        List<Account> shared = await SharedBotsAsync(db, ct);

        // A shared bot can still sign for a channel with its own bot, but a person may also chat from it there.
        HashSet<string> customPlatforms = [.. custom.Select(account => account.Provider)];
        ILookup<bool, Account> sharedByRole = shared.ToLookup(account =>
            customPlatforms.Contains(account.Provider)
        );

        // The maker of the Kick app may chat from the account its bot uses.
        string? kickAppBotId = await KickBotLines.AppBotAccountAsync(db, tenantId, ct);
        List<Account> kickAppBot = kickAppBotId switch
        {
            null => [],
            _ => [Account.Of(AuthEnums.Platform.Kick, kickAppBotId)],
        };

        // The streamer types from the own account, so it never counts as a bot account.
        SigningAccounts resolved = new(
            Bots: [.. custom.Concat(sharedByRole[false]).Except(own)],
            SharedWithPeople: [.. own.Concat(sharedByRole[true]).Concat(kickAppBot)]
        );

        _perTenant[tenantId] = resolved;
        return resolved;
    }

    private static async Task<List<Account>> OwnAccountsAsync(
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken ct
    )
    {
        var rows = await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == tenantId)
            .Select(c => new { c.Provider, SenderId = c.TwitchChannelId ?? c.ExternalChannelId })
            .ToListAsync(ct);

        return
        [
            .. rows.Where(row => !string.IsNullOrEmpty(row.SenderId))
                .Select(row => Account.Of(row.Provider, row.SenderId)),
        ];
    }

    private static async Task<List<Account>> CustomBotsAsync(
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken ct
    )
    {
        var bots = await db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == tenantId && a.IsActive && a.DeletedAt == null)
            .Join(
                db.BotAccounts.IgnoreQueryFilters(),
                a => a.BotAccountId,
                b => b.Id,
                (a, b) =>
                    new
                    {
                        b.Platform,
                        b.BotUserId,
                        b.IsActive,
                        b.DeletedAt,
                    }
            )
            .Where(x => x.IsActive && x.DeletedAt == null)
            .Select(x => new { x.Platform, x.BotUserId })
            .ToListAsync(ct);

        List<Account> accounts = [.. bots.Select(bot => Account.Of(bot.Platform, bot.BotUserId))];
        IntegrationConnection? kickBot = await KickConnections.OwnBotAsync(db, tenantId, ct);
        if (kickBot is { ProviderAccountId: { } kickBotId })
            accounts.Add(Account.Of(AuthEnums.Platform.Kick, kickBotId));
        return accounts;
    }

    private static async Task<List<Account>> SharedBotsAsync(
        IApplicationDbContext db,
        CancellationToken ct
    )
    {
        var bots = await db
            .BotAccounts.IgnoreQueryFilters()
            .Where(b =>
                b.IdentityType == AuthEnums.BotIdentityType.Shared
                && b.IsActive
                && b.DeletedAt == null
                && b.ConnectionId != null
            )
            .Select(b => new { b.Platform, b.BotUserId })
            .ToListAsync(ct);

        return [.. bots.Select(bot => Account.Of(bot.Platform, bot.BotUserId))];
    }

    private readonly record struct Account(string Provider, string SenderId)
    {
        public static Account Of(string provider, string senderId) =>
            new(provider.ToLowerInvariant(), senderId);
    }

    /// <summary>The accounts the bot sends from in one channel: every line of the first kind is the bot's.</summary>
    private sealed record SigningAccounts(HashSet<Account> Bots, HashSet<Account> SharedWithPeople);
}
