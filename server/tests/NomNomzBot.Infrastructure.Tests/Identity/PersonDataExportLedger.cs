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

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Where every person-keyed table stands in the GDPR data export. A table is person-keyed when the model
/// has a column that names the data subject (<see cref="SubjectKeyColumns"/>). Actor columns such as
/// CreatedByUserId are not person data and are not scanned. Each table is in exactly one of three sets.
/// </summary>
internal static class PersonDataExportLedger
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
        "SupporterUserId",
        "RecipientUserId",
        "ReportedUserId",
        "ReporterUserId",
        "SubmitterUserId",
        "RequestedByUserId",
        "TargetUserId",
        "ConnectedByUserId",
    };

    /// <summary>Exported table to the JSON section of the export document that carries it.</summary>
    public static readonly IReadOnlyDictionary<string, string> Exported = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["ChatMessages"] = "ChatMessages",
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
    public static readonly IReadOnlyDictionary<string, string> NotPersonData = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["ErasureRequests"] =
            "The compliance ledger of the export and erasure requests themselves.",
        ["RefreshTokens"] =
            "Credential hashes only; the person's session facts are in AuthSessions.",
    };

    /// <summary>
    /// Person-keyed tables that still need an export section. This set only shrinks: a table that
    /// gets an export section moves to <see cref="Exported"/>.
    /// </summary>
    public static readonly IReadOnlySet<string> StillToExport = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "CatalogPurchases",
        "ChannelCommunityStandings",
        "ChannelEvents",
        "ChannelMemberships",
        "ChannelModerationStandings",
        "ChannelModerators",
        "ChatPollVotes",
        "ChatterAssignedColors",
        "CommandCooldownStates",
        "CommandUsages",
        "FavoriteEmotes",
        "GamePlays",
        "GiveawayEntries",
        "GiveawayWinners",
        "IamPrincipals",
        "JarContributions",
        "MediaShareRequests",
        "MessageActivityDailies",
        "ModerationEscalationStates",
        "ModerationHistoryEntries",
        "ModerationQueueItems",
        "NetworkBlocks",
        "NetworkNukeBatches",
        "PermitGrants",
        "Quotes",
        "Redemptions",
        "SecurityNotices",
        "SongRequestQueueItems",
        "SupporterEvents",
        "TtsApprovalQueueEntries",
        "TtsUsageRecords",
        "UserIdentities",
        "UserModerationHistories",
        "UserTrustScores",
        "UserTtsVoices",
        "ViewerEngagementDailies",
        "ViewerEngagementStates",
        "ViewerReports",
        "WatchSessions",
        "WatchStreaks",
        "WidgetGalleryItems",
    };
}
