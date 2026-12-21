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

using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// The read-only count that comes before script web calls obey the allowed-hosts list: every saved script whose
/// live version names a literal https host that is not on its channel's enabled list. A URL built at run time
/// cannot be seen in the source, so the count is a floor. It reads across all channels and writes nothing.
/// </summary>
public sealed partial class ScriptFetchHostAudit(IApplicationDbContext db)
{
    public Task<IReadOnlyList<UnlistedScriptHost>> FindUnlistedAsync(CancellationToken ct) =>
        FindUnlistedAsync(channelId: null, ct);

    /// <summary>The same count for one channel (null: every channel).</summary>
    public async Task<IReadOnlyList<UnlistedScriptHost>> FindUnlistedAsync(
        Guid? channelId,
        CancellationToken ct
    )
    {
        List<LiveSource> sources = await LoadLiveSourcesAsync(channelId, ct);

        HashSet<(Guid Channel, string Host)> listed =
        [
            .. (
                await EgressHostAllowlist
                    .Listed(db)
                    .AsNoTracking()
                    .Where(row => channelId == null || row.BroadcasterId == channelId)
                    .Select(row => new { row.BroadcasterId, row.Fqdn })
                    .ToListAsync(ct)
            ).Select(row => (row.BroadcasterId, row.Fqdn.ToLowerInvariant())),
        ];

        return
        [
            .. sources.SelectMany(source =>
                HostsIn(source)
                    .Where(host => !listed.Contains((source.BroadcasterId, host)))
                    .Select(host => new UnlistedScriptHost(
                        source.BroadcasterId,
                        source.ScriptId,
                        source.ScriptName,
                        host,
                        source.SavedAt
                    ))
            ),
        ];
    }

    /// <summary>The names of one channel's saved scripts whose live version names this host, listed or not.</summary>
    public async Task<IReadOnlyList<string>> FindScriptNamesCallingAsync(
        Guid channelId,
        string host,
        CancellationToken ct
    )
    {
        string wanted = host.ToLowerInvariant();
        List<LiveSource> sources = await LoadLiveSourcesAsync(channelId, ct);
        return
        [
            .. sources
                .Where(source => HostsIn(source).Contains(wanted))
                .Select(source => source.ScriptName)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
    }

    private async Task<List<LiveSource>> LoadLiveSourcesAsync(
        Guid? channelId,
        CancellationToken ct
    ) =>
        await db
            .CodeScripts.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(script =>
                script.DeletedAt == null
                && script.CurrentVersionId != null
                && (channelId == null || script.BroadcasterId == channelId)
            )
            .Join(
                db.CodeScriptVersions.IgnoreQueryFilters().AsNoTracking(),
                script => script.CurrentVersionId,
                version => (Guid?)version.Id,
                (script, version) =>
                    new LiveSource(
                        script.BroadcasterId,
                        script.Id,
                        script.Name,
                        version.SourceCode,
                        version.FilesJson,
                        version.CreatedAt
                    )
            )
            .ToListAsync(ct);

    private static IEnumerable<string> HostsIn(LiveSource source) =>
        HttpsHost()
            .Matches(source.SourceCode + "\n" + source.FilesJson)
            .Select(match => match.Groups["host"].Value.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal);

    [GeneratedRegex(
        @"https://(?<host>[A-Za-z0-9.-]+)",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex HttpsHost();

    private sealed record LiveSource(
        Guid BroadcasterId,
        Guid ScriptId,
        string ScriptName,
        string SourceCode,
        string? FilesJson,
        DateTime SavedAt
    );
}
