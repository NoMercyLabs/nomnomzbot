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
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Community.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Tts.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Which tables hold a person's data, read from the EF model. A table is person-keyed when it has a
/// column that names the data subject (<see cref="SubjectKeyColumns"/>); actor columns such as
/// CreatedByUserId are not scanned. Every person-keyed table is exported, so a new one joins the GDPR
/// export without a code change.
/// </summary>
internal static class PersonDataTables
{
    /// <summary>Columns that hold the person the row is about.</summary>
    public static readonly IReadOnlySet<string> SubjectKeyColumns = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "UserId",
        "ViewerUserId",
        "VoterUserId",
        "PlayerUserId",
        "BuyerUserId",
        "ContributorUserId",
        "SubjectUserId",
        "RequesterUserId",
        "RequesterTwitchUserId",
        "SupporterUserId",
        "RecipientUserId",
        "ReportedUserId",
        "ReporterUserId",
        "SubmitterUserId",
        "RequestedByUserId",
        "RequestedByTwitchUserId",
        "TargetUserId",
        "ConnectedByUserId",
    };

    /// <summary>Tables with a hand-written export section: table to the section of the document.</summary>
    public static readonly IReadOnlyDictionary<string, string> HandWrittenSections = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["ChatMessages"] = "ChatMessages",
        ["ChannelEvents"] = "ChannelEvents",
        ["Records"] = "Records",
        ["Services"] = "ConnectedServices",
        ["IntegrationConnections"] = "Connections",
        ["ConsentRecords"] = "Consents",
        ["ViewerData"] = "ViewerData",
        ["CurrencyAccounts"] = "CurrencyAccounts",
        ["CurrencyLedgerEntries"] = "CurrencyLedgerEntries",
        ["LeaderboardOptOuts"] = "LeaderboardOptOuts",
        ["ViewerAgeConsents"] = "ViewerAgeConsents",
        ["LeaderboardSnapshots"] = "LeaderboardSnapshots",
        ["ViewerProfiles"] = "ViewerProfiles",
        ["AuthSessions"] = "AuthSessions",
    };

    /// <summary>Person-keyed tables that are deliberately not in the export, with the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> ExemptTables = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["ErasureRequests"] =
            "The compliance ledger of the export and erasure requests themselves.",
        ["RefreshTokens"] =
            "Credential hashes only; the person's session facts are in AuthSessions.",
    };

    /// <summary>The section of the export document that carries a person-keyed table.</summary>
    public static string SectionOf(string table) =>
        HandWrittenSections.TryGetValue(table, out string? section) ? section : table;

    /// <summary>Every person-keyed table the export must carry, one entity type per table, by table name.</summary>
    public static IReadOnlyList<IEntityType> PersonKeyedTables(IModel model) =>
        model
            .GetEntityTypes()
            .Where(entityType =>
                entityType.GetTableName() is { } table
                && table != "Users"
                && !ExemptTables.ContainsKey(table)
                && entityType.GetProperties().Any(IsSubjectKey)
            )
            .DistinctBy(entityType => entityType.GetTableName())
            .OrderBy(entityType => entityType.GetTableName(), StringComparer.Ordinal)
            .ToList();

    // A held chat line of someone the bot does not know has only the platform id. Other tables use the same
    // column name for the target of a channel's own decision, so it counts here alone.
    public static bool IsSubjectKey(IProperty property) =>
        SubjectKeyColumns.Contains(property.Name)
        || (
            property.Name == nameof(ModerationQueueItem.TargetTwitchUserId)
            && property.DeclaringType.ClrType == typeof(ModerationQueueItem)
        );

    /// <summary>
    /// The column that says which platform a row's person id belongs to; null when the table has none. On the speech
    /// tables <c>Provider</c> is the speech engine, so the requester's own column wins.
    /// </summary>
    public static IProperty? PlatformColumnOf(IEntityType entityType) =>
        entityType.FindProperty(nameof(TtsUsageRecord.RequesterPlatform))
        ?? entityType.FindProperty(nameof(ChatPollVote.VoterProvider))
        ?? entityType.FindProperty(nameof(ChatMessage.Provider));

    /// <summary>
    /// A column stays out of the export when it names another person (an actor or moderator id; the
    /// person's own id is the document's owner) or holds a secret.
    /// </summary>
    public static bool IsExportedColumn(string column) =>
        !column.EndsWith("UserId", StringComparison.Ordinal)
        && !column.EndsWith("PrincipalId", StringComparison.Ordinal)
        && !column.StartsWith("Moderator", StringComparison.Ordinal)
        && column != "DeletedBy"
        && !column.Contains("Cipher", StringComparison.Ordinal)
        && !column.Contains("Hash", StringComparison.Ordinal)
        && !column.Contains("Secret", StringComparison.Ordinal)
        && !column.Contains("Token", StringComparison.Ordinal);
}
