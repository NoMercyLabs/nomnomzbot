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
using NomNomzBot.Infrastructure.Music;
using static NomNomzBot.Infrastructure.Identity.ErasureOutcome;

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

    // Why an erasure keeps the rows, with the platform id and without names and words.
    private const string ChannelProtection =
        "A ban or a strike in a channel must not go away with an erasure.";
    private const string PlatformProtection =
        "A block on the whole platform must not go away with an erasure.";
    private const string ConsentProof =
        "It proves which choice was made and when it was withdrawn.";
    private const string WayBack =
        "The id of an account with a ban or a strike stays, or its person could come back without them.";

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
        new("AuthSessions", Nameless)
        {
            Keys = [UserKey],
            Texts = ["UserAgent"],
            AlsoCleared = ["IpAddressCipher"],
            ErasedBy = nameof(ErasureService),
            Channel = Broadcaster,
            Section = "AuthSessions",
        },
        new("CatalogPurchases", Nameless)
        {
            Keys = ["BuyerUserId"],
            Texts = ["InputArgs"],
            Channel = Broadcaster,
        },
        new("ChannelEvents", Nameless)
        {
            Keys = [UserKey],
            Texts = ["Data"],
            Channel = ChannelColumn,
            Section = "ChannelEvents",
            Reader = nameof(ChannelEventPerson),
        },
        // Only a line that a moderator removed stays, because it is a strike; every other line goes.
        new("ChatMessages", Kept)
        {
            KeptBecause = ChannelProtection,
            ErasedBy = nameof(PersonModerationRows),
            Keys = [UserKey],
            Platform = ProviderColumn,
            Names = ["Username", "DisplayName"],
            Texts = ["Message"],
            AlsoCleared =
            [
                "SystemText",
                "ColorHex",
                "CommandOutcomeJson",
                "ReplyParentUserName",
                "ReplyParentMessageBody",
                "RecipientUserId",
                "RecipientDisplayName",
            ],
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
        new("CommandUsages", Nameless)
        {
            Keys = [ViewerKey],
            Texts = ["ArgsSnapshot"],
            Channel = Broadcaster,
        },
        new("ConsentRecords", Kept)
        {
            KeptBecause = ConsentProof,
            ErasedBy = nameof(ErasureService),
            Keys = [SubjectKey],
            Channel = Broadcaster,
            Section = "Consents",
        },
        new("CurrencyAccounts", Nameless)
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "CurrencyAccounts",
        },
        new("CurrencyLedgerEntries", Nameless)
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Withheld = ["ActorUserId"],
            Channel = Broadcaster,
            Section = "CurrencyLedgerEntries",
        },
        new("IntegrationConnections", Nameless)
        {
            ErasedBy = nameof(ErasureService),
            Keys = ["ConnectedByUserId"],
            Names = ["ProviderAccountId", "ProviderAccountName"],
            Channel = Broadcaster,
            Section = "Connections",
        },
        new("LeaderboardOptOuts", Nameless)
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "LeaderboardOptOuts",
        },
        new("LeaderboardSnapshots", Nameless)
        {
            Keys = [SubjectKey],
            WrittenAt = "CapturedAt",
            Names = ["SubjectTwitchUserId", "DisplayNameSnapshot"],
            Channel = Broadcaster,
            Section = "LeaderboardSnapshots",
        },
        new("MediaShareRequests", Deleted)
        {
            Keys = ["RequesterUserId", "RequesterTwitchUserId"],
            Platform = ProviderColumn,
            Texts = ["Title", "SourceUrl"],
            Withheld = ["DecidedByUserId"],
            Channel = Broadcaster,
        },
        new("ModerationQueueItems", Deleted)
        {
            // A held line of someone the bot does not know has only the platform id.
            Keys = ["TargetUserId", "TargetTwitchUserId"],
            Platform = ProviderColumn,
            Names = ["TargetUsernameSnapshot"],
            Texts = ["MessageContentSnapshot"],
            Withheld = ["ResolvedByUserId"],
            Channel = Broadcaster,
        },
        new("Records", Deleted)
        {
            ErasedBy = nameof(PersonModerationRows),
            Keys = [UserKey],
            Platform = ProviderColumn,
            Texts = ["Data"],
            Channel = Broadcaster,
            Section = "Records",
        },
        new("Redemptions", Nameless)
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            WrittenAt = "RedeemedAt",
            Names = ["UserDisplayName"],
            Texts = ["UserInput"],
            Channel = Broadcaster,
        },
        new("Services", Deleted)
        {
            Keys = [UserKey],
            Names = ["UserName"],
            Channel = Broadcaster,
            Section = "ConnectedServices",
        },
        new("SupporterEvents", Nameless)
        {
            Keys = ["SupporterUserId"],
            Names = ["SupporterDisplayName"],
            Texts = ["MessageText", "PayloadJson"],
            // The raw tip message of the tip service can hold the channel's own verification token.
            Withheld = ["PayloadJson"],
            Channel = Broadcaster,
        },
        new("TtsApprovalQueueEntries", Deleted)
        {
            // Provider is the speech engine here and in the usage records.
            Keys = ["RequestedByUserId", "RequestedByTwitchUserId"],
            Platform = "RequesterPlatform",
            Names = ["RequestedByDisplayName", "SpokenNames"],
            Texts = ["OriginalText", "CensoredText"],
            Withheld = ["ReviewedByUserId"],
            Channel = Broadcaster,
        },
        new("TtsUsageRecords", Nameless)
        {
            Keys = [UserKey],
            Platform = "RequesterPlatform",
            Texts = ["Text"],
            Channel = Broadcaster,
        },
        new("UserIdentities", Kept)
        {
            Keys = [UserKey],
            KeptBecause = WayBack,
            ErasedBy = nameof(PersonAccountRows),
            LeftByErasure = ["ProviderUserId"],
            OwnId = "ProviderUserId",
            Names =
            [
                "ProviderUserId",
                "ProviderUsername",
                "ProviderDisplayName",
                "ProviderAvatarUrl",
            ],
        },
        new("Users", Nameless)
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
            AlsoCleared = ["ArrivalIntent"],
            Section = "Profile",
            LeftByErasure = ["TwitchUserId"],
        },
        new("UserTtsVoices", Deleted)
        {
            Keys = [UserKey],
            Platform = ProviderColumn,
            WrittenAt = "UpdatedAt",
            Channel = Broadcaster,
        },
        new("ViewerAgeConsents", Nameless)
        {
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId"],
            Channel = Broadcaster,
            Section = "ViewerAgeConsents",
        },
        new("ViewerData", Deleted)
        {
            Keys = [ViewerKey],
            Texts = ["Value"],
            Channel = Broadcaster,
            Section = "ViewerData",
        },
        new("ViewerProfiles", Nameless)
        {
            AlsoCleared = ["IsLurking"],
            Keys = [ViewerKey],
            Names = ["ViewerTwitchUserId", "UsernameSnapshot", "DisplayNameSnapshot"],
            Channel = Broadcaster,
            Section = "ViewerProfiles",
        },
        new("VoiceTranscriptSegments", Deleted)
        {
            Reader = nameof(OwnerSpeechRows),
            Texts = ["Text"],
            Channel = Broadcaster,
            Section = "SpokenPhrases",
        },
        new("WatchStreaks", Deleted)
        {
            Keys = [UserKey],
            Names = ["UserDisplayName"],
            Channel = Broadcaster,
        },
        // The export holds only the phrases that the owner of a channel said out loud.
        new("EventJournals", Nameless)
        {
            Reader = nameof(OwnerSpeechRows),
            Names = ["ActorUserId", "ActorExternalUserId", "OnBehalfOfUserId"],
            Texts = ["Payload"],
            Channel = Broadcaster,
            Section = "SpokenPhrases",
            ErasedBy = nameof(JournalPersonRows),
        },
        // ── Erased, with nothing to export ─────────────────────────────────────
        new("CryptoKeys", Deleted)
        {
            Reader = nameof(ErasureService),
            Channel = Broadcaster,
            NotExported = "It holds only secret keys.",
        },
        new("OutboundWebhookDeliveries", Deleted)
        {
            Reader = nameof(OwnerSpeechRows),
            Texts = ["RenderedBody"],
            Channel = Broadcaster,
            NotExported = "It holds a second copy of the phrases that are in SpokenPhrases.",
        },
        new("RefreshTokens", Nameless)
        {
            ErasedBy = nameof(ErasureService),
            Keys = [UserKey],
            NotExported = "It holds only credential hashes; the session facts are in AuthSessions.",
        },
        // The ban mark and the trust level of a person are settings of the channel, with the account in the key.
        new("Configurations", Kept)
        {
            KeptBecause = ChannelProtection,
            Reader = nameof(PersonSettingRows),
            ErasedBy = nameof(PersonModerationRows),
            Withheld = ["Key", "Value"],
            Channel = Broadcaster,
            NotExported = ManyPeople,
        },
        // ── Exported as plain rows ─────────────────────────────────────────────
        Exported("ChannelCommunityStandings", Deleted, Broadcaster, UserKey),
        Exported("ChannelLowTrustStatuses", Kept, Broadcaster, "TwitchUserId") with
        {
            WrittenAt = "UpdatedAt",
        },
        Exported("ChannelMemberships", Deleted, Broadcaster, UserKey) with
        {
            Withheld = ["GrantedByUserId"],
        },
        Exported("ChannelModerationStandings", Kept, Broadcaster, UserKey) with
        {
            Platform = ProviderColumn,
            WrittenAt = "UpdatedAt",
            Texts = ["Reason"],
            Withheld = ["CreatedByUserId"],
        },
        Exported("ChannelModerators", Deleted, ChannelColumn, UserKey) with
        {
            Withheld = ["GrantedByUserId"],
        },
        Exported("ChatPollVotes", Deleted, Broadcaster, "VoterUserId") with
        {
            Platform = "VoterProvider",
            WrittenAt = "VotedAt",
        },
        Exported("ChatterAssignedColors", Deleted, Broadcaster, UserKey) with
        {
            Platform = ProviderColumn,
        },
        Exported("CommandCooldownStates", Deleted, Broadcaster, UserKey),
        Exported("FavoriteEmotes", Deleted, channel: null, UserKey),
        Exported("FollowBotBlocks", Kept, Broadcaster, "SubjectPlatformUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            Names = ["SubjectUsername"],
        },
        Exported("GamePlays", Deleted, Broadcaster, "PlayerUserId"),
        Exported("GiveawayEntries", Deleted, Broadcaster, ViewerKey) with
        {
            Names = ["ProviderUserId", "ViewerTwitchUserId"],
        },
        // The giveaway still shows that there was a winner.
        Exported("GiveawayWinners", Nameless, Broadcaster, ViewerKey) with
        {
            Names = ["ProviderUserId", "ViewerTwitchUserId"],
        },
        // The audit log points at it, so the row stays.
        Exported("IamPrincipals", Nameless, channel: null, UserKey) with
        {
            Names = ["Name"],
            AlsoCleared = [UserKey, "EmailCipher", "IsActive"],
        },
        // The amounts stay, so the balance of the jar still adds up.
        Exported("JarContributions", Nameless, "SourceBroadcasterId", "ContributorUserId") with
        {
            AlsoCleared = ["ContributorUserId"],
            Withheld = ["ActorUserId"],
        },
        Exported("MassBanBatchTarget", Kept, channel: null, "TwitchUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            WrittenAt = null,
            Texts = ["Reason"],
        },
        Exported("MessageActivityDailies", Deleted, Broadcaster, ViewerKey),
        Exported("ModerationEscalationStates", Kept, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
            LeftByErasure = ["SubjectTwitchUserId"],
        },
        Exported("ModerationHistoryEntries", Kept, Broadcaster, SubjectKey) with
        {
            ErasedBy = nameof(PersonModerationRows),
            Names = ["SubjectTwitchUserId"],
            LeftByErasure = ["SubjectTwitchUserId"],
            Texts = ["Reason"],
            Withheld = ["ModeratorUserId", "ModeratorTwitchUserId", "ModeratorDisplayName"],
        },
        // The moderator wrote the note, about the streamer: it goes with either of them.
        Exported(
            "ModeratorMassBanOptIns",
            Deleted,
            channel: null,
            "OperatorUserId",
            "BroadcasterTwitchId"
        ) with
        {
            WrittenAt = "RecordedAt",
            Names = ["BroadcasterLogin"],
            Texts = ["Note"],
            Withheld = ["BroadcasterTwitchId"],
        },
        Exported("NetworkBlocks", Kept, channel: null, "TargetUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            KeptBecause = PlatformProtection,
            Names = ["TargetTwitchUserId", "TargetDisplayName"],
            LeftByErasure = ["TargetTwitchUserId"],
            Texts = ["Reason", "Justification"],
            Withheld = ["AppliedByPrincipalId", "LiftedByPrincipalId"],
        },
        Exported(
            "NetworkNukeBatches",
            Kept,
            "OriginBroadcasterId",
            "TargetUserId",
            "TargetTwitchUserId"
        ) with
        {
            ErasedBy = nameof(PersonModerationRows),
            KeptBecause = PlatformProtection,
            Names = ["TargetDisplayName"],
            Texts = ["Reason"],
            Withheld = ["InitiatedByUserId", "RevertedByUserId"],
        },
        Exported("PermitGrants", Deleted, Broadcaster, UserKey) with
        {
            Texts = ["Reason"],
            Withheld = ["GrantedByUserId"],
        },
        // The channel counts its runs. The error and the step log can repeat the person's name and words.
        Exported("PipelineExecutions", Nameless, Broadcaster, "TriggeredByUserId") with
        {
            AlsoCleared = ["TriggeredByUserId", "ErrorMessage", "StepLogsJson"],
            Withheld = ["ErrorMessage", "StepLogsJson"],
        },
        Exported("PipelineRunStates", Nameless, Broadcaster, "TriggeredByUserId") with
        {
            Names = ["TriggeredByDisplayName"],
            AlsoCleared = ["VariablesJson", "CursorJson", "DefinitionJson"],
            Withheld = ["VariablesJson", "CursorJson", "DefinitionJson"],
        },
        // The words of a quote belong to the channel.
        Exported("Quotes", Nameless, Broadcaster, UserKey) with
        {
            Names = ["QuotedDisplayName"],
            Texts = ["Text"],
            LeftByErasure = ["Text"],
            AlsoCleared = [UserKey],
            Withheld = ["CreatedByUserId"],
        },
        Exported("RaidAssessments", Deleted, Broadcaster, "RaiderTwitchUserId") with
        {
            Names = ["RaiderLogin", "RaiderDisplayName"],
        },
        Exported("RaidWaveMembers", Kept, channel: null, "PlatformUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            Platform = ProviderColumn,
            PlatformParent = "Wave",
            Names = ["Login"],
            Texts = ["Sample"],
            Withheld = ["ReleasedBy"],
        },
        Exported("SecurityNotices", Deleted, Broadcaster, "TargetUserId") with
        {
            Texts = ["Summary", "Reason"],
            Withheld = ["AcknowledgedByUserId", "ActorPrincipalId"],
        },
        Exported("SongRequestQueueItems", Deleted, Broadcaster, "RequesterUserId") with
        {
            ErasedBy = nameof(PersonLiveSongs),
            Names = ["OwnerKey"],
        },
        Exported("SpamDetections", Kept, Broadcaster, "SubjectPlatformUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            Platform = ProviderColumn,
            Names = ["SubjectDisplayName"],
            Texts = ["MessageText", "Skeleton"],
            // The matched form and the signals show how the filter caught the message.
            Withheld = ["Skeleton", "Signals", "ConfirmedByUserId", "OverturnedByUserId"],
        },
        // Twitch keeps the appeal itself; the row is only the bot's own look at it.
        Exported("UnbanAppeals", Deleted, Broadcaster, "RequesterTwitchId") with
        {
            Names = ["RequesterLogin"],
            Texts = ["Text"],
        },
        Exported("UserModerationHistories", Kept, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
            LeftByErasure = ["SubjectTwitchUserId"],
        },
        Exported("UserTrustScores", Kept, Broadcaster, SubjectKey) with
        {
            Names = ["SubjectTwitchUserId"],
            LeftByErasure = ["SubjectTwitchUserId"],
        },
        Exported("ViewerEngagementDailies", Deleted, Broadcaster, ViewerKey),
        Exported("ViewerEngagementStates", Deleted, Broadcaster, ViewerKey) with
        {
            Names = ["ViewerTwitchUserId"],
        },
        Exported("ViewerReports", Kept, Broadcaster, "ReportedUserId", "ReporterUserId") with
        {
            ErasedBy = nameof(PersonModerationRows),
            Names = ["ReportedTwitchUserId"],
            LeftByErasure = ["ReportedTwitchUserId"],
            Texts = ["Reason"],
            // The reporter's words can give the reporter away.
            Withheld = ["Reason", "ResolvedByUserId"],
        },
        Exported("WatchSessions", Deleted, Broadcaster, ViewerKey),
        // Channels use the item, so it stays without its author.
        Exported("WidgetGalleryItems", Nameless, channel: null, "SubmitterUserId") with
        {
            AlsoCleared = ["SubmitterUserId"],
            Names = ["SubmitterTwitchUserId", "SubmitterDisplayNameSnapshot"],
            Withheld = ["ReviewedByUserId"],
        },
        Exported("YouTubeLiveChatBans", Kept, Broadcaster, "BannedChannelId") with
        {
            ErasedBy = nameof(PersonModerationRows),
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
        ) with
        {
            ErasedBy = nameof(PersonModerationRows),
        },
        Neither("Permissions", NoPlatform, Broadcaster, "SubjectId"),
        Neither("PlatformAudioAssets", StaffAction, channel: null, "UploadedByPrincipalId"),
        Neither("PlatformBuiltinReplyDefaults", StaffAction, channel: null, "UpdatedByUserId"),
        Neither(
            "PlatformConnections",
            OwnedChannel,
            ChannelColumn,
            "ExternalChannelId",
            "DisplayName",
            "Login",
            "BotModeratorStatusBotUserId"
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
        Neither("RaidWaves", StaffAction, Broadcaster, "DecidedBy") with
        {
            ErasedBy = nameof(PersonModerationRows),
        },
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

    /// <summary>The tables that <see cref="PersonTableEraser"/> erases by their outcome alone, by table name.</summary>
    public static IReadOnlyList<IEntityType> PlainlyErased(IModel model) =>
        Listed(model, entry => entry is { Keys.Count: > 0, Reader: null, ErasedBy: null });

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

    private static PersonTable Exported(
        string table,
        ErasureOutcome outcome,
        string? channel,
        params string[] keys
    ) =>
        new(table, outcome)
        {
            Keys = keys,
            Channel = channel,
            KeptBecause = outcome switch
            {
                Kept => ChannelProtection,
                _ => null,
            },
        };

    private static PersonTable Neither(
        string table,
        string reason,
        string? channel,
        params string[] columns
    ) =>
        new(table, Kept)
        {
            Withheld = columns,
            Channel = channel,
            NotExported = reason,
            KeptBecause = reason,
        };
}
