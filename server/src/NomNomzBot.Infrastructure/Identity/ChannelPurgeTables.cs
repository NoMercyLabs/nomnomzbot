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
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>A column that holds the id of a row in a table that is purged too.</summary>
internal sealed record ChannelPurgeParent(string Column, string Table);

/// <summary>
/// A table whose rows go with their channel. A row belongs to the channel when one of <see cref="Columns"/>
/// names the channel, or when one of <see cref="Parents"/> points to a row that goes.
/// </summary>
internal sealed record ChannelPurgeTable(string Table)
{
    public IReadOnlyList<string> Columns { get; init; } = [];

    /// <summary>A column that holds the Twitch id of the channel instead of its own id.</summary>
    public string? TwitchIdColumn { get; init; }

    public IReadOnlyList<ChannelPurgeParent> Parents { get; init; } = [];
}

/// <summary>A purge table with its entity type in the EF model.</summary>
internal sealed record ChannelPurgeStep(IEntityType Entity, ChannelPurgeTable Table);

/// <summary>
/// What the purge of a deleted channel removes and what it keeps. A test fails for a table that points to a
/// channel and is on neither list.
/// </summary>
internal static class ChannelPurgeTables
{
    public const string Channels = "Channels";
    private const string Broadcaster = "BroadcasterId";
    private const string Jars = "SavingsJars";

    private const string PrivacyRecord =
        "It proves what was asked and done with a person's data, so it outlives the channel.";
    private const string AccessRecord =
        "It is the platform's own append-only record of who used or held access.";

    /// <summary>Tables that name a channel and stay, each with its reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> Kept = new Dictionary<string, string>
    {
        ["AuthSessions"] =
            "It is a person's sign-in. The database empties its link to the channel.",
        ["ConsentRecords"] = "It is a person's own consent, and people are not erased.",
        ["ComplianceAuditLogs"] = PrivacyRecord,
        ["ErasureRequests"] = PrivacyRecord,
        ["IamAuditLogs"] = AccessRecord,
        ["IamRoleAssignments"] = AccessRecord,
        ["IntegrationTokenReadLogs"] = AccessRecord,
        ["Invoices"] = "The seller must keep its invoices for the tax office.",
        ["ModeratorMassBanOptIns"] =
            "It is a moderator's own choice about a channel that never joined the bot.",
        ["NetworkBlocks"] =
            "It is one block of the platform for many channels; the id only says where a lift failed.",
        ["NetworkNukeBatches"] =
            "One batch acts on many channels, and the other channels still show it.",
    };

    /// <summary>Columns of purged tables that name a channel but do not make the row that channel's.</summary>
    public static readonly IReadOnlyDictionary<string, string> OtherChannelColumns = new Dictionary<
        string,
        string
    >
    {
        ["ChatMessages.SourceChannelId"] = "The channel a shared-chat line came from.",
        ["ChatMessages.SourceChannelName"] = "The channel a shared-chat line came from.",
        ["DiscordMemberOptIns.DmChannelId"] = "A Discord channel.",
        ["DiscordNotificationConfigs.TargetChannelId"] = "A Discord channel.",
        ["DiscordNotificationRoles.ButtonChannelId"] = "A Discord channel.",
        ["JarContributions.SourceBroadcasterId"] =
            "The jar's owner keeps the full history of the jar, or its balance no longer adds up.",
        ["MassBanBatches.ChannelLogin"] = "The name next to the ChannelId of the same row.",
        ["MassBanBatches.ChannelTwitchId"] = "The Twitch id next to the ChannelId of the same row.",
        ["PlatformConnections.ExternalChannelId"] =
            "The platform id next to the ChannelId of the same row.",
        ["PlatformConnections.FormerChannelId"] =
            "The linked channel this platform was; the purge first gives that channel its row back.",
        ["RenderedAlertCaptures.ChannelEventId"] = "The id of an event.",
        ["SavingsJarMemberships.InvitedByBroadcasterId"] =
            "The channel that sent the invite; the membership is the invited channel's.",
        ["YouTubeLiveChatBans.BannedChannelId"] = "The YouTube account of the banned viewer.",
        ["YouTubeLiveChatBans.PrimaryBroadcasterId"] =
            "The channel whose sign-in made the ban; the ban is the YouTube channel's.",
    };

    // The rows a tenant column alone does not find. Every other table comes from ChannelBlastRadiusSources.
    private static readonly IReadOnlyList<ChannelPurgeTable> Special =
    [
        new("EventSubInboxMessages") { TwitchIdColumn = "TwitchBroadcasterUserId" },
        new("JarContributions") { Parents = [new("JarId", Jars)] },
        new("LeaderboardConfigs") { Columns = [Broadcaster], Parents = [new("JarId", Jars)] },
        new("LeaderboardSnapshots")
        {
            Columns = [Broadcaster],
            Parents = [new("LeaderboardConfigId", "LeaderboardConfigs")],
        },
        new("MassBanBatchTarget") { Parents = [new("MassBanBatchId", "MassBanBatches")] },
        new("MusicHeldWrites") { Columns = [Broadcaster] },
        new("RaidWaveMembers") { Parents = [new("WaveId", "RaidWaves")] },
        new("RaidWaves") { Columns = [Broadcaster] },
        new("SavingsJarMemberships")
        {
            Columns = ["MemberBroadcasterId"],
            Parents = [new("JarId", Jars)],
        },
        new("SharedBanTrustedChannels") { Columns = [Broadcaster, "TrustedChannelId"] },
        new("SongRequestQueueItems") { Columns = [Broadcaster] },
        new("UnbanAppeals") { Columns = [Broadcaster] },
    ];

    /// <summary>Every table to purge, each before the tables its rows point to, the channel itself last.</summary>
    public static IReadOnlyList<ChannelPurgeStep> InDeleteOrder(IModel model)
    {
        List<ChannelPurgeStep> open = [.. All(model)];
        List<ChannelPurgeStep> ordered = [];
        while (open.Count > 0)
        {
            ChannelPurgeStep next =
                open.FirstOrDefault(step => !open.Any(other => PointsTo(other, step)))
                ?? throw new InvalidOperationException(
                    "The purge tables point to each other in a circle: "
                        + string.Join(", ", open.Select(step => step.Table.Table))
                );
            open.Remove(next);
            ordered.Add(next);
        }
        return ordered;
    }

    private static IEnumerable<ChannelPurgeStep> All(IModel model)
    {
        HashSet<string> special = [.. Special.Select(table => table.Table)];
        IEnumerable<ChannelPurgeStep> tenantTables = ChannelBlastRadiusSources
            .All.Select(source => model.FindEntityType(source.EntityType)!)
            .Where(entity => !IsKept(entity) && !special.Contains(entity.GetTableName()!))
            .Select(entity => new ChannelPurgeStep(
                entity,
                new(entity.GetTableName()!)
                {
                    Columns = [TenantKey.ResolveProperty(entity.ClrType)!.Name],
                }
            ));
        return
        [
            .. tenantTables,
            .. Special
                .Append(new(Channels) { Columns = ["Id"] })
                .Select(table => new ChannelPurgeStep(
                    model.GetEntityTypes().Single(type => type.GetTableName() == table.Table),
                    table
                )),
        ];
    }

    /// <summary>The kept tables that <see cref="ChannelBlastRadiusSources"/> counts; the delete dialog leaves them out.</summary>
    public static readonly IReadOnlySet<Type> KeptTypes = new HashSet<Type>
    {
        typeof(AuthSession),
        typeof(ConsentRecord),
        typeof(ComplianceAuditLog),
        typeof(ErasureRequest),
        typeof(Invoice),
    };

    private static bool IsKept(IEntityType entity) => Kept.ContainsKey(entity.GetTableName()!);

    private static bool PointsTo(ChannelPurgeStep from, ChannelPurgeStep to) =>
        from != to
        && (
            from.Table.Parents.Any(parent => parent.Table == to.Table.Table)
            || from.Entity.GetForeignKeys().Any(key => key.PrincipalEntityType == to.Entity)
        );
}
