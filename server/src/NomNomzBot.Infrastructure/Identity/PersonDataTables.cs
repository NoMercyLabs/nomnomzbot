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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The one list of every table that holds data of a person. The export and the erasure both find their rows through
/// it, and a table with a person column that is missing here fails a test.
/// </summary>
internal static class PersonDataTables
{
    private const string Broadcaster = "BroadcasterId";
    private const string ChannelColumn = "ChannelId";
    private const string UserKey = "UserId";
    private const string ViewerKey = "ViewerUserId";
    private const string SubjectKey = "SubjectUserId";
    private const string ProviderColumn = "Provider";

    // Why an erasure leaves a table alone for now.
    private const string CountsOnly =
        "It holds counts, choices or settings under the internal user id, no name.";
    private const string AccessRecord =
        "It says what the person may do on a channel, under the internal user id.";
    private const string ModerationRecord = "A channel or the platform still uses it to moderate.";
    private const string StillNamesThem = "It still holds an id, a name or words of the person.";

    // Why an export leaves a table out.
    private const string StaffAction =
        "It is a channel's or the platform's own data; the id only says who set it.";
    private const string RequestLedger =
        "It is the ledger of the privacy requests and holds a one-way hash.";
    private const string NoPlatform =
        "The id has no platform next to it, so it could be someone else's.";
    private const string NameOnly =
        "It names a person without a matchable id, and a name can move to someone else.";
    private const string DiscordId =
        "The bot does not know which person a Discord account belongs to.";
    private const string ManyPeople =
        "The name is inside a stored message that can also name other people.";
    private const string OwnedChannel =
        "It describes a channel; its data goes with the channel, not with the person.";

    public static readonly IReadOnlyList<PersonTable> All =
    [
        // ── Exported and erased ────────────────────────────────────────────────
        new("AuthSessions")
        {
            Keys = [UserKey],
            Texts = ["UserAgent"],
            Channel = Broadcaster,
            Section = "AuthSessions",
            LeftByErasure = ["UserAgent"],
        },
        new("CatalogPurchases")
        {
            Keys = ["BuyerUserId"],
            Texts = ["InputArgs"],
            Channel = Broadcaster,
        },
        new("ChannelEvents")
        {
            Keys = [UserKey],
            Texts = ["Data"],
            Channel = ChannelColumn,
            Section = "ChannelEvents",
            Reader = nameof(ChannelEventPerson),
        },
        new("ChatMessages")
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            Names = ["Username", "DisplayName"],
            Texts = ["Message"],
            Withheld =
            [
                "RecipientUserId",
                "RecipientDisplayName",
                "ReplyParentUserName",
                "ReplyParentMessageBody",
            ],
            Channel = Broadcaster,
            Section = "ChatMessages",
        },
        new("CommandUsages")
        {
            Keys = [ViewerKey],
            Texts = ["ArgsSnapshot"],
            Channel = Broadcaster,
        },
        new("ConsentRecords")
        {
            Keys = [SubjectKey],
            Channel = Broadcaster,
            Section = "Consents",
        },
        new("CurrencyAccounts")
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "CurrencyAccounts",
        },
        new("CurrencyLedgerEntries")
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Withheld = ["ActorUserId"],
            Channel = Broadcaster,
            Section = "CurrencyLedgerEntries",
        },
        new("IntegrationConnections")
        {
            Keys = ["ConnectedByUserId"],
            Names = ["ProviderAccountId", "ProviderAccountName"],
            Channel = Broadcaster,
            Section = "Connections",
            LeftByErasure = ["ProviderAccountId", "ProviderAccountName"],
        },
        new("LeaderboardOptOuts")
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "LeaderboardOptOuts",
        },
        new("LeaderboardSnapshots")
        {
            Keys = [SubjectKey],
            WrittenAt = "CapturedAt",
            Names = ["SubjectTwitchUserId", "DisplayNameSnapshot"],
            Channel = Broadcaster,
            Section = "LeaderboardSnapshots",
        },
        new("MediaShareRequests")
        {
            Keys = ["RequesterUserId", "RequesterTwitchUserId"],
            Platform = ProviderColumn,
            Texts = ["Title", "SourceUrl"],
            Withheld = ["DecidedByUserId"],
            Channel = Broadcaster,
        },
        new("ModerationQueueItems")
        {
            // A held line of someone the bot does not know has only the platform id.
            Keys = ["TargetUserId", "TargetTwitchUserId"],
            Platform = ProviderColumn,
            Names = ["TargetUsernameSnapshot"],
            Texts = ["MessageContentSnapshot"],
            Withheld = ["ResolvedByUserId"],
            Channel = Broadcaster,
        },
        new("Records")
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            Texts = ["Data"],
            Channel = Broadcaster,
            Section = "Records",
        },
        new("Redemptions")
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            WrittenAt = "RedeemedAt",
            Names = ["UserDisplayName"],
            Texts = ["UserInput"],
            Channel = Broadcaster,
        },
        new("Services")
        {
            Keys = [UserKey],
            Names = ["UserName"],
            Channel = Broadcaster,
            Section = "ConnectedServices",
        },
        new("SupporterEvents")
        {
            Keys = ["SupporterUserId"],
            Names = ["SupporterDisplayName"],
            Texts = ["MessageText", "PayloadJson"],
            // The raw tip message of the tip service can hold the channel's own verification token.
            Withheld = ["PayloadJson"],
            Channel = Broadcaster,
        },
        new("TtsApprovalQueueEntries")
        {
            // Provider is the speech engine here and in the usage records.
            Keys = ["RequestedByUserId", "RequestedByTwitchUserId"],
            Platform = "RequesterPlatform",
            Names = ["RequestedByDisplayName", "SpokenNames"],
            Texts = ["OriginalText", "CensoredText"],
            Withheld = ["ReviewedByUserId"],
            Channel = Broadcaster,
        },
        new("TtsUsageRecords")
        {
            Keys = [UserKey],
            Platform = "RequesterPlatform",
            Texts = ["Text"],
            Channel = Broadcaster,
        },
        new("UserIdentities")
        {
            Keys = [UserKey],
            OwnId = "ProviderUserId",
            Names =
            [
                "ProviderUserId",
                "ProviderUsername",
                "ProviderDisplayName",
                "ProviderAvatarUrl",
            ],
        },
        new("Users")
        {
            Reader = nameof(ErasureService),
            Names =
            [
                "TwitchUserId",
                "Username",
                "UsernameNormalized",
                "DisplayName",
                "NickName",
                "ProfileImageUrl",
                "OfflineImageUrl",
            ],
            Texts = ["Description"],
            Section = "Profile",
            LeftByErasure = ["TwitchUserId"],
        },
        new("UserTtsVoices")
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            WrittenAt = "UpdatedAt",
            Channel = Broadcaster,
        },
        new("ViewerAgeConsents")
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "ViewerAgeConsents",
        },
        new("ViewerData")
        {
            Keys = [ViewerKey],
            Texts = ["Value"],
            Channel = Broadcaster,
            Section = "ViewerData",
        },
        new("ViewerProfiles")
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId", "UsernameSnapshot", "DisplayNameSnapshot"],
            Channel = Broadcaster,
            Section = "ViewerProfiles",
        },
        new("VoiceTranscriptSegments")
        {
            Reader = nameof(OwnerSpeechRows),
            Texts = ["Text"],
            Channel = Broadcaster,
            Section = "SpokenPhrases",
        },
        new("WatchStreaks")
        {
            Keys = [UserKey],
            Names = ["UserDisplayName"],
            Channel = Broadcaster,
        },
        // Only the phrases that the owner of a channel said out loud; the other rows wait for WP-IAM-10.
        new("EventJournals")
        {
            Reader = nameof(OwnerSpeechRows),
            Names = ["ActorUserId", "ActorExternalUserId", "OnBehalfOfUserId"],
            Texts = ["Payload"],
            Channel = Broadcaster,
            Section = "SpokenPhrases",
            LeftByErasure = ["ActorUserId", "ActorExternalUserId", "OnBehalfOfUserId"],
        },
        // ── Erased, with nothing to export ─────────────────────────────────────
        new("CryptoKeys")
        {
            Reader = nameof(ErasureService),
            Channel = Broadcaster,
            NotExported = "It holds only secret keys.",
        },
        new("OutboundWebhookDeliveries")
        {
            Reader = nameof(OwnerSpeechRows),
            Texts = ["RenderedBody"],
            Channel = Broadcaster,
            NotExported = "It holds a second copy of the phrases that are in SpokenPhrases.",
        },
        new("RefreshTokens")
        {
            Keys = [UserKey],
            NotExported = "It holds only credential hashes; the session facts are in AuthSessions.",
        },
        // ── Exported, not erased yet ───────────────────────────────────────────
        NotErased("ChannelCommunityStandings", CountsOnly, Broadcaster, UserKey),
        NotErased("ChannelLowTrustStatuses", ModerationRecord, Broadcaster, "TwitchUserId") with
        {
            WrittenAt = "UpdatedAt",
        },
        NotErased("ChannelMemberships", AccessRecord, Broadcaster, UserKey) with
        {
            Withheld = ["GrantedByUserId"],
        },
        NotErased("ChannelModerationStandings", ModerationRecord, Broadcaster, UserKey) with
        {
            Platform = ProviderColumn,
            WrittenAt = "UpdatedAt",
            Texts = ["Reason"],
            Withheld = ["CreatedByUserId"],
        },
        NotErased("ChannelModerators", AccessRecord, ChannelColumn, UserKey) with
        {
            Withheld = ["GrantedByUserId"],
        },
        NotErased("ChatPollVotes", StillNamesThem, Broadcaster, "VoterUserId") with
        {
            Platform = "VoterProvider",
            WrittenAt = "VotedAt",
        },
        NotErased("ChatterAssignedColors", StillNamesThem, Broadcaster, UserKey) with
        {
            Platform = ProviderColumn,
        },
        NotErased("CommandCooldownStates", CountsOnly, Broadcaster, UserKey),
        NotErased("FavoriteEmotes", CountsOnly, channel: null, UserKey),
        NotErased("FollowBotBlocks", ModerationRecord, Broadcaster, "SubjectPlatformUserId") with
        {
            Names = ["SubjectUsername"],
        },
        NotErased("GamePlays", CountsOnly, Broadcaster, "PlayerUserId"),
        NotErased("GiveawayEntries", StillNamesThem, Broadcaster, ViewerKey) with
        {
            Names = ["ProviderUserId", "ViewerTwitchUserId"],
        },
        NotErased("GiveawayWinners", StillNamesThem, Broadcaster, ViewerKey) with
        {
            Names = ["ProviderUserId", "ViewerTwitchUserId"],
        },
        NotErased("IamPrincipals", AccessRecord, channel: null, UserKey) with
        {
            Names = ["Name"],
        },
        NotErased("JarContributions", CountsOnly, "SourceBroadcasterId", "ContributorUserId") with
        {
            Withheld = ["ActorUserId"],
        },
        NotErased("MassBanBatchTarget", ModerationRecord, channel: null, "TwitchUserId") with
        {
            WrittenAt = null,
            Texts = ["Reason"],
        },
        NotErased("MessageActivityDailies", CountsOnly, Broadcaster, ViewerKey),
        NotErased("ModerationEscalationStates", ModerationRecord, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
        },
        NotErased("ModerationHistoryEntries", ModerationRecord, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
            Texts = ["Reason"],
            Withheld = ["ModeratorUserId", "ModeratorTwitchUserId", "ModeratorDisplayName"],
        },
        NotErased("NetworkBlocks", ModerationRecord, channel: null, "TargetUserId") with
        {
            Names = ["TargetTwitchUserId", "TargetDisplayName"],
            Texts = ["Reason", "Justification"],
            Withheld = ["AppliedByPrincipalId", "LiftedByPrincipalId"],
        },
        NotErased(
            "NetworkNukeBatches",
            ModerationRecord,
            "OriginBroadcasterId",
            "TargetUserId",
            "TargetTwitchUserId"
        ) with
        {
            Names = ["TargetDisplayName"],
            Texts = ["Reason"],
            Withheld = ["InitiatedByUserId", "RevertedByUserId"],
        },
        NotErased("PermitGrants", AccessRecord, Broadcaster, UserKey) with
        {
            Texts = ["Reason"],
            Withheld = ["GrantedByUserId"],
        },
        NotErased("PipelineExecutions", CountsOnly, Broadcaster, "TriggeredByUserId") with
        {
            Withheld = ["ErrorMessage", "StepLogsJson"],
        },
        NotErased("PipelineRunStates", StillNamesThem, Broadcaster, "TriggeredByUserId") with
        {
            Names = ["TriggeredByDisplayName"],
            Withheld = ["VariablesJson", "CursorJson", "DefinitionJson"],
        },
        NotErased("Quotes", StillNamesThem, Broadcaster, UserKey) with
        {
            Names = ["QuotedDisplayName"],
            Texts = ["Text"],
            Withheld = ["CreatedByUserId"],
        },
        NotErased("RaidAssessments", ModerationRecord, Broadcaster, "RaiderTwitchUserId") with
        {
            Names = ["RaiderLogin", "RaiderDisplayName"],
        },
        NotErased("RaidWaveMembers", ModerationRecord, channel: null, "PlatformUserId") with
        {
            Platform = ProviderColumn,
            PlatformParent = "Wave",
            Names = ["Login"],
            Texts = ["Sample"],
            Withheld = ["ReleasedBy"],
        },
        NotErased("SecurityNotices", AccessRecord, Broadcaster, "TargetUserId") with
        {
            Texts = ["Summary", "Reason"],
            Withheld = ["AcknowledgedByUserId", "ActorPrincipalId"],
        },
        NotErased("SongRequestQueueItems", StillNamesThem, Broadcaster, "RequesterUserId") with
        {
            Names = ["OwnerKey"],
        },
        NotErased("SpamDetections", ModerationRecord, Broadcaster, "SubjectPlatformUserId") with
        {
            Platform = ProviderColumn,
            Names = ["SubjectDisplayName"],
            Texts = ["MessageText", "Skeleton"],
            // The matched form and the signals show how the filter caught the message.
            Withheld = ["Skeleton", "Signals", "ConfirmedByUserId", "OverturnedByUserId"],
        },
        NotErased("UnbanAppeals", ModerationRecord, Broadcaster, "RequesterTwitchId") with
        {
            Names = ["RequesterLogin"],
            Texts = ["Text"],
        },
        NotErased("UserModerationHistories", ModerationRecord, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
        },
        NotErased("UserTrustScores", ModerationRecord, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
        },
        NotErased("ViewerEngagementDailies", CountsOnly, Broadcaster, ViewerKey),
        NotErased("ViewerEngagementStates", StillNamesThem, Broadcaster, ViewerKey) with
        {
            Names = ["ViewerTwitchUserId"],
        },
        NotErased(
            "ViewerReports",
            ModerationRecord,
            Broadcaster,
            "ReportedUserId",
            "ReporterUserId"
        ) with
        {
            Names = ["ReportedTwitchUserId"],
            Texts = ["Reason"],
            // The reporter's words can give the reporter away.
            Withheld = ["Reason", "ResolvedByUserId"],
        },
        NotErased("WatchSessions", CountsOnly, Broadcaster, ViewerKey),
        NotErased("WidgetGalleryItems", StillNamesThem, channel: null, "SubmitterUserId") with
        {
            Names = ["SubmitterTwitchUserId", "SubmitterDisplayNameSnapshot"],
            Withheld = ["ReviewedByUserId"],
        },
        NotErased("YouTubeLiveChatBans", ModerationRecord, Broadcaster, "BannedChannelId") with
        {
            OnlyPlatform = AuthEnums.Platform.YouTube,
        },
        // ── Neither exported nor erased ────────────────────────────────────────
        Neither("ActionDefinitions", StaffAction, channel: null, "PlatformDefaultSetByUserId"),
        Neither("ActionRequiredDismissals", StaffAction, ChannelColumn, "DismissedByUserId"),
        Neither("AlertQueueEntries", ManyPeople, Broadcaster, "PayloadJson"),
        Neither("AutomationApiTokens", StaffAction, Broadcaster, "CreatedByUserId"),
        Neither("BlockedTracks", StaffAction, Broadcaster, "BlockedByUserId"),
        Neither("BotAccounts", StaffAction, channel: null, "BotUserId", "BotUsername"),
        Neither("ChannelActionOverrides", StaffAction, Broadcaster, "SetByUserId"),
        Neither("ChannelAssets", StaffAction, Broadcaster, "CreatedByUserId"),
        Neither("ChannelBotAuthorizations", StaffAction, Broadcaster, "AuthorizedByUserId"),
        Neither("ChannelChatterDays", "It holds a one-way hash.", Broadcaster, "ChatterHash"),
        Neither("ChannelFederationOptIns", StaffAction, Broadcaster, "EnabledByUserId"),
        Neither(
            "Channels",
            OwnedChannel,
            "Id",
            "OwnerUserId",
            "Name",
            "NameNormalized",
            "TwitchChannelId",
            "ExternalChannelId",
            "UsernamePronunciation",
            "BotModeratorStatusBotUserId"
        ),
        Neither("CodeScripts", StaffAction, Broadcaster, "AuthorUserId"),
        Neither("CodeScriptVersions", StaffAction, Broadcaster, "AuthorUserId"),
        Neither("ComplianceAuditLogs", RequestLedger, Broadcaster, "SubjectIdHash"),
        Neither("CustomDataSources", StaffAction, Broadcaster, "CreatedByUserId"),
        Neither("DeletionAuditLogs", RequestLedger, channel: null, "SubjectIdHash"),
        Neither("DiscordGuildConnections", DiscordId, Broadcaster, "ApprovedByDiscordUserId"),
        Neither("DiscordLiveRoleConfigs", DiscordId, Broadcaster, "DiscordMemberId"),
        Neither("DiscordMemberOptIns", DiscordId, Broadcaster, "DiscordMemberId"),
        Neither("DiscordPresencePosts", DiscordId, Broadcaster, "DiscordUserId", "TwitchLogin"),
        Neither("EntitlementGrants", StaffAction, Broadcaster, "IssuedByAdminId"),
        Neither("ErasureRequests", RequestLedger, Broadcaster, SubjectKey, "SubjectIdHash"),
        Neither(
            "EventSubInboxMessages",
            ManyPeople,
            channel: null,
            "TwitchBroadcasterUserId",
            "EventJson"
        ),
        Neither("EventSubjectKeys", RequestLedger, Broadcaster, "SubjectIdHash"),
        Neither("GameSessions", StaffAction, Broadcaster, "StartedByUserId", "StateJson"),
        Neither("HttpEgressAllowlists", StaffAction, Broadcaster, "ApprovedByUserId"),
        Neither(
            "IamAuditLogs",
            StaffAction,
            "TargetBroadcasterId",
            "PrincipalId",
            "TargetPrincipalId"
        ),
        Neither(
            "IamRoleAssignments",
            StaffAction,
            channel: null,
            "PrincipalId",
            "AssignedByPrincipalId"
        ),
        Neither("InstalledBundles", StaffAction, Broadcaster, "InstalledByUserId", "Author"),
        Neither("IntegrationTokenReadLogs", StaffAction, Broadcaster, "ActorUserId"),
        Neither("IpcDevModeKeys", StaffAction, channel: null, "CreatedByUserId"),
        Neither(
            "MassBanBatches",
            StaffAction,
            ChannelColumn,
            "OperatorUserId",
            "OperatorDisplayName",
            "DecidedByDisplayName",
            "ChannelTwitchId",
            "ChannelLogin"
        ),
        Neither(
            "ModeratorMassBanOptIns",
            StaffAction,
            channel: null,
            "OperatorUserId",
            "BroadcasterTwitchId",
            "BroadcasterLogin"
        ),
        Neither("Permissions", NoPlatform, Broadcaster, "SubjectId"),
        Neither("PlatformAudioAssets", StaffAction, channel: null, "UploadedByPrincipalId"),
        Neither("PlatformBuiltinReplyDefaults", StaffAction, channel: null, "UpdatedByUserId"),
        Neither(
            "PlatformConnections",
            OwnedChannel,
            ChannelColumn,
            "ExternalChannelId",
            "DisplayName"
        ),
        Neither("PlatformContentDefinitions", StaffAction, channel: null, "CreatedByPrincipalId"),
        Neither("PlatformContentPublishJobs", StaffAction, channel: null, "RequestedByPrincipalId"),
        Neither(
            "PlatformContentVersions",
            StaffAction,
            channel: null,
            "DraftedByPrincipalId",
            "PublishedByPrincipalId"
        ),
        Neither("PlatformEventResponseDefaults", StaffAction, channel: null, "UpdatedByUserId"),
        Neither("RaidWaves", StaffAction, Broadcaster, "DecidedBy"),
        Neither("RedemptionTimers", NameOnly, Broadcaster, "RedeemedByDisplayName"),
        Neither("RenderedAlertCaptures", ManyPeople, Broadcaster, "Payload"),
        Neither(
            "ScheduledPipelineTasks",
            NoPlatform,
            Broadcaster,
            "TriggeredByUserId",
            "TriggeredByDisplayName",
            "VariablesJson"
        ),
        Neither("SharedBanTrustedChannels", StaffAction, Broadcaster, "AddedByUserId"),
        Neither(
            "ShoutoutOverrides",
            "It is the channel's own text about someone.",
            Broadcaster,
            "TargetTwitchUserId",
            "TargetDisplayName",
            "MessageTemplate"
        ),
        Neither("SoundClips", StaffAction, Broadcaster, "CreatedByUserId"),
        Neither(
            "SpamCampaigns",
            NoPlatform,
            Broadcaster,
            "MemberAccountIds",
            "ActionedAccountIds",
            "StandingAccountIds",
            "RestorationFailedAccountIds",
            "ReversedByActorId"
        ),
        Neither("StreamRecaps", ManyPeople, ChannelColumn, "DataJson"),
        Neither("TenantLimitOverrides", StaffAction, Broadcaster, "GrantedByPrincipalId"),
        Neither("WidgetGallerySubmissionEvents", StaffAction, channel: null, "ChangedByUserId"),
    ];

    private static readonly IReadOnlyDictionary<string, PersonTable> ByName = All.ToDictionary(
        entry => entry.Table,
        StringComparer.Ordinal
    );

    /// <summary>The entry of a table. A table that is not on the list cannot be read for a person at all.</summary>
    public static PersonTable Of(IReadOnlyEntityType entityType) =>
        ByName.GetValueOrDefault(entityType.GetTableName() ?? "")
        ?? throw new InvalidOperationException(
            $"{entityType.GetTableName()} is not on the list of tables with data of a person."
        );

    /// <summary>The tables whose export section is the plain rows, one entity type per table, by table name.</summary>
    public static IReadOnlyList<IEntityType> PlainSections(IModel model) =>
        Listed(model, entry => entry is { IsExported: true, Section: null });

    /// <summary>The listed tables that <paramref name="takes"/> accepts, one entity type per table, by table name.</summary>
    public static IReadOnlyList<IEntityType> Listed(IModel model, Func<PersonTable, bool> takes) =>
        [
            .. model
                .GetEntityTypes()
                .Where(entityType =>
                    !entityType.IsOwned()
                    && entityType.GetTableName() is { } table
                    && ByName.TryGetValue(table, out PersonTable? entry)
                    && takes(entry)
                )
                .DistinctBy(entityType => entityType.GetTableName())
                .OrderBy(entityType => entityType.GetTableName(), StringComparer.Ordinal),
        ];

    private static PersonTable NotErased(
        string table,
        string reason,
        string? channel,
        params string[] keys
    ) =>
        new(table)
        {
            Keys = keys,
            Channel = channel,
            NotErasedYet = reason,
        };

    private static PersonTable Neither(
        string table,
        string reason,
        string? channel,
        params string[] columns
    ) =>
        new(table)
        {
            Withheld = columns,
            Channel = channel,
            NotExported = reason,
            NotErasedYet = reason,
        };
}
