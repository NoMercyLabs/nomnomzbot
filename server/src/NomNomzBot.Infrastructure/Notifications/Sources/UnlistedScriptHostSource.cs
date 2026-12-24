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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Infrastructure.CustomCode;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A saved script calls a host its channel has not put on the allowed-hosts list, so http.fetch refuses that call.
/// One item per host, naming the host and every script that calls it. Derived from the saved scripts and the list,
/// so listing the host ends the item. A URL built at run time is not seen here; that refusal shows in the script's
/// own error.
/// </summary>
public sealed class UnlistedScriptHostSource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "script-host-unlisted:";

    public string SourceKey => "script_hosts";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        IReadOnlyList<UnlistedScriptHost> unlisted = await new ScriptFetchHostAudit(
            db
        ).FindUnlistedAsync(channelId, cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. unlisted
                .GroupBy(found => found.Host, StringComparer.Ordinal)
                .Select(ToItem)
                .Where(item => !dismissedKeys.Contains(item.Id)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(IGrouping<string, UnlistedScriptHost> host)
    {
        List<string> scripts =
        [
            .. host.Select(found => found.ScriptName)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        return new(
            Id: $"{KeyPrefix}{host.Key}",
            Kind: "script_host_unlisted",
            Severity: "warning",
            TitleKey: "attention_script_host_unlisted_title",
            MessageKey: "attention_script_host_unlisted_message",
            Parameters: new Dictionary<string, string>
            {
                ["host"] = host.Key,
                ["scripts"] = string.Join(", ", scripts),
            },
            DetectedAt: host.Max(found => found.SavedAt),
            DeepLinkRoute: DeepLinkRoutes.Webhooks,
            SourceUserId: null,
            SourceUserName: null,
            Count: scripts.Count,
            QueueItemIds: []
        );
    }
}
