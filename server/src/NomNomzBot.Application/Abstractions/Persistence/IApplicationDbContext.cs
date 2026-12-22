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
using NomNomzBot.Domain.Alerts.Entities;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Federation.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.PickLists.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Widgets.Entities;

namespace NomNomzBot.Application.Abstractions.Persistence;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<UserIdentity> UserIdentities { get; }
    DbSet<ConsentRecord> ConsentRecords { get; }
    DbSet<Channel> Channels { get; }
    DbSet<PlatformConnection> PlatformConnections { get; }
    DbSet<ChannelModerator> ChannelModerators { get; }
    DbSet<Service> Services { get; }
    DbSet<Command> Commands { get; }
    DbSet<Reward> Rewards { get; }
    DbSet<Redemption> Redemptions { get; }
    DbSet<RedemptionTimer> RedemptionTimers { get; }
    DbSet<ChatTrigger> ChatTriggers { get; }
    DbSet<VoiceTrigger> VoiceTriggers { get; }
    DbSet<VoiceTranscriptSegment> VoiceTranscriptSegments { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ChannelModerationStanding> ChannelModerationStandings { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ChannelLowTrustStatus> ChannelLowTrustStatuses { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SharedBanSettings> SharedBanSettings { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SharedBanTrustedChannel> SharedBanTrustedChannels { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.NetworkNukeBatch> NetworkNukeBatches { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.MassBanBatch> MassBanBatches { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn> ModeratorMassBanOptIns { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.NetworkBlock> NetworkBlocks { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.UserModerationHistory> UserModerationHistories { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationHistoryEntry> ModerationHistoryEntries { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.UserTrustScore> UserTrustScores { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationEscalationPolicy> ModerationEscalationPolicies { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationEscalationState> ModerationEscalationStates { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ChatFilter> ChatFilters { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem> ModerationQueueItems { get; }
    DbSet<NomNomzBot.Domain.Notifications.Entities.ActionRequiredDismissal> ActionRequiredDismissals { get; }
    DbSet<NomNomzBot.Domain.Trust.Entities.TrustPolicy> TrustPolicies { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDefensePolicy> SpamDefensePolicies { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDetection> SpamDetections { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SpamCampaignRecord> SpamCampaigns { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.FollowBotBlock> FollowBotBlocks { get; }

    DbSet<NomNomzBot.Domain.Moderation.Entities.RaidAssessment> RaidAssessments { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.LockdownWindowRecord> LockdownWindows { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.SpamSignature> SpamSignatures { get; }
    DbSet<NomNomzBot.Domain.Community.Entities.ChatPoll> ChatPolls { get; }
    DbSet<NomNomzBot.Domain.Community.Entities.ChatPollVote> ChatPollVotes { get; }
    DbSet<Quote> Quotes { get; }
    DbSet<NomNomzBot.Domain.Music.Entities.BlockedTrack> BlockedTracks { get; }
    DbSet<PickList> PickLists { get; }
    DbSet<NomNomzBot.Domain.Giveaways.Entities.Giveaway> Giveaways { get; }
    DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayEntry> GiveawayEntries { get; }
    DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayWinner> GiveawayWinners { get; }
    DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayCodePool> GiveawayCodePools { get; }
    DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayCode> GiveawayCodes { get; }
    DbSet<Widget> Widgets { get; }
    DbSet<WidgetVersion> WidgetVersions { get; }
    DbSet<WidgetGalleryItem> WidgetGalleryItems { get; }
    DbSet<WidgetGallerySubmissionEvent> WidgetGallerySubmissionEvents { get; }
    DbSet<RenderedAlertCapture> RenderedAlertCaptures { get; }

    DbSet<AlertQueueEntry> AlertQueueEntries { get; }
    DbSet<EventSubSubscription> EventSubSubscriptions { get; }
    DbSet<EventSubConduit> EventSubConduits { get; }
    DbSet<EventSubConduitShard> EventSubConduitShards { get; }
    DbSet<IdempotencyKey> IdempotencyKeys { get; }
    DbSet<ChatMessage> ChatMessages { get; }
    DbSet<YouTubeLiveChatBan> YouTubeLiveChatBans { get; }
    DbSet<FavoriteEmote> FavoriteEmotes { get; }
    DbSet<ChatterAssignedColor> ChatterAssignedColors { get; }
    DbSet<ChannelEvent> ChannelEvents { get; }
    DbSet<NomNomzBot.Domain.Stream.Entities.Stream> Streams { get; }
    DbSet<NomNomzBot.Domain.Stream.Entities.StreamRecap> StreamRecaps { get; }
    DbSet<Configuration> Configurations { get; }
    DbSet<Storage> Storages { get; }
    DbSet<Record> Records { get; }
    DbSet<Permission> Permissions { get; }
    DbSet<ChannelFeature> ChannelFeatures { get; }
    DbSet<ChannelBotAuthorization> ChannelBotAuthorizations { get; }
    DbSet<BotAccount> BotAccounts { get; }
    DbSet<AuthSession> AuthSessions { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<IpcDevModeKey> IpcDevModeKeys { get; }
    DbSet<IntegrationConnection> IntegrationConnections { get; }
    DbSet<IntegrationToken> IntegrationTokens { get; }

    // Per-subject/tenant DEK registry (schema Q.1) — the crypto-shred linchpin. Persisting it is what lets a
    // token sealed in one process decrypt in the next; FK'd by IntegrationToken.EncryptionKeyId, Users.SubjectKeyId, …
    DbSet<CryptoKey> CryptoKeys { get; }

    // DEK usage inventory (schema Q.2) — which table/column is sealed under each DEK; asserted on every
    // ProtectAsync, feeds shred-impact reporting and the rotation planner.
    DbSet<KeyUsageBinding> KeyUsageBindings { get; }
    DbSet<DiscordGuildConnection> DiscordGuildConnections { get; }
    DbSet<DiscordNotificationConfig> DiscordNotificationConfigs { get; }
    DbSet<DiscordNotificationRole> DiscordNotificationRoles { get; }
    DbSet<DiscordMemberOptIn> DiscordMemberOptIns { get; }
    DbSet<DiscordLiveRoleConfig> DiscordLiveRoleConfigs { get; }
    DbSet<DiscordNotificationDispatch> DiscordNotificationDispatches { get; }

    // Default body keeps the many reduced test contexts compiling; AppDbContext supplies the real set.
    DbSet<DiscordPresencePost> DiscordPresencePosts => throw new NotSupportedException();

    // Same default body: only AppDbContext and the tests that use it hold the web-API capability health.
    DbSet<TwitchWebCapabilityState> TwitchWebCapabilityStates => throw new NotSupportedException();

    // Same default body: only AppDbContext holds the ad scheduler policies.
    DbSet<NomNomzBot.Domain.Stream.Entities.AdSchedulePolicy> AdSchedulePolicies =>
        throw new NotSupportedException();
    DbSet<ChannelSubscription> ChannelSubscriptions { get; }
    DbSet<Domain.Automation.Entities.AutomationApiToken> AutomationApiTokens { get; }
    DbSet<NomNomzBot.Domain.Obs.Entities.ObsConnection> ObsConnections { get; }
    DbSet<NomNomzBot.Domain.Vts.Entities.VtsConnection> VtsConnections { get; }
    DbSet<TtsConfig> TtsConfigs { get; }
    DbSet<TtsVoice> TtsVoices { get; }
    DbSet<UserTtsVoice> UserTtsVoices { get; }
    DbSet<TtsUsageRecord> TtsUsageRecords { get; }
    DbSet<TtsCacheEntry> TtsCacheEntries { get; }
    DbSet<TtsLexiconEntry> TtsLexiconEntries { get; }
    DbSet<TtsApprovalQueueEntry> TtsApprovalQueueEntries { get; }
    DbSet<Pronoun> Pronouns { get; }
    DbSet<DeletionAuditLog> DeletionAuditLogs { get; }
    DbSet<NomNomzBot.Domain.Stream.Entities.ShoutoutOverride> ShoutoutOverrides { get; }

    // GDPR erasure pipeline (gdpr-crypto.md O.6/O.10): request lifecycle + append-only compliance audit
    // (ComplianceAuditLog supersedes DeletionAuditLog, which stays for its historical rows).
    DbSet<ErasureRequest> ErasureRequests { get; }
    DbSet<ComplianceAuditLog> ComplianceAuditLogs { get; }
    DbSet<NomNomzBot.Domain.Commands.Entities.Timer> Timers { get; }
    DbSet<EventResponse> EventResponses { get; }
    DbSet<PlatformEventResponseDefault> PlatformEventResponseDefaults { get; }
    DbSet<PlatformBuiltinReplyDefault> PlatformBuiltinReplyDefaults { get; }
    DbSet<WatchStreak> WatchStreaks { get; }
    DbSet<NomNomzBot.Domain.Commands.Entities.Pipeline> Pipelines { get; }
    DbSet<ScheduledPipelineTask> ScheduledPipelineTasks { get; }
    DbSet<PipelineStep> PipelineSteps { get; }
    DbSet<PipelineStepCondition> PipelineStepConditions { get; }
    DbSet<PipelineTrigger> PipelineTriggers { get; }
    DbSet<PipelineExecution> PipelineExecutions { get; }
    DbSet<PipelineRunState> PipelineRunStates { get; }
    DbSet<ChannelBuiltinCommand> ChannelBuiltinCommands { get; }
    DbSet<CommandCooldownState> CommandCooldownStates { get; }
    DbSet<NamedCounter> NamedCounters { get; }
    DbSet<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum> ViewerData { get; }
    DbSet<NomNomzBot.Domain.Engagement.Entities.EngagementConfig> EngagementConfigs { get; }
    DbSet<NomNomzBot.Domain.Engagement.Entities.ViewerEngagementState> ViewerEngagementStates { get; }
    DbSet<NomNomzBot.Domain.Moderation.Entities.ViewerReport> ViewerReports { get; }
    DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareConfig> MediaShareConfigs { get; }
    DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest> MediaShareRequests { get; }
    DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterConnection> SupporterConnections { get; }
    DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterEvent> SupporterEvents { get; }
    DbSet<CommandUsage> CommandUsages { get; }

    // Event store (append-only journal + per-tenant sequences + projection checkpoints)
    DbSet<EventJournal> EventJournals { get; }
    DbSet<TenantSequence> TenantSequences { get; }
    DbSet<ProjectionCheckpoint> ProjectionCheckpoints { get; }

    // Multi-subject journal events → each subject's DEK (schema O.1a) — lets an erasure shred only the
    // requesting subject's payload slice of a gift/raid event.
    DbSet<EventSubjectKey> EventSubjectKeys { get; }

    // Roles & permissions (Plane A/B) — the authorization data the gates read.
    DbSet<ChannelMembership> ChannelMemberships { get; }
    DbSet<ChannelCommunityStanding> ChannelCommunityStandings { get; }
    DbSet<ActionDefinition> ActionDefinitions { get; }
    DbSet<ChannelActionOverride> ChannelActionOverrides { get; }
    DbSet<PermitGrant> PermitGrants { get; }

    // Reactive Twitch scope gaps — scopes a channel's streamer token was found missing at runtime, so the
    // dashboard + chat can surface them and the one-click re-grant can request exactly the delta (identity-auth §3.4a).
    DbSet<ChannelMissingScope> ChannelMissingScopes { get; }

    // Platform IAM (Plane C) — SaaS operator/admin access control. Empty on self-host (owner = full).
    DbSet<IamPermission> IamPermissions { get; }
    DbSet<IamRole> IamRoles { get; }
    DbSet<IamRolePermission> IamRolePermissions { get; }
    DbSet<IamPrincipal> IamPrincipals { get; }
    DbSet<IamRoleAssignment> IamRoleAssignments { get; }
    DbSet<IamAuditLog> IamAuditLogs { get; }
    DbSet<SecurityNotice> SecurityNotices { get; }

    // Economy — currency core (economy.md K.1-K.3) + catalog (K.10-K.11).
    DbSet<CurrencyConfig> CurrencyConfigs { get; }
    DbSet<EarningRule> EarningRules { get; }
    DbSet<CurrencyAccount> CurrencyAccounts { get; }
    DbSet<CurrencyLedgerEntry> CurrencyLedgerEntries { get; }
    DbSet<CatalogItem> CatalogItems { get; }
    DbSet<CatalogPurchase> CatalogPurchases { get; }
    DbSet<GameConfig> GameConfigs { get; }
    DbSet<GamePlay> GamePlays { get; }
    DbSet<GameSession> GameSessions { get; }
    DbSet<ViewerAgeConsent> ViewerAgeConsents { get; }
    DbSet<SavingsJar> SavingsJars { get; }
    DbSet<SavingsJarMembership> SavingsJarMemberships { get; }
    DbSet<JarContribution> JarContributions { get; }
    DbSet<LeaderboardConfig> LeaderboardConfigs { get; }
    DbSet<LeaderboardOptOut> LeaderboardOptOuts { get; }
    DbSet<LeaderboardSnapshot> LeaderboardSnapshots { get; }
    DbSet<BillingTier> BillingTiers { get; }
    DbSet<TierLimit> TierLimits { get; }
    DbSet<PricedUnit> PricedUnits { get; }
    DbSet<TenantLimitOverride> TenantLimitOverrides { get; }
    DbSet<EntitlementGrant> EntitlementGrants { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<UsageRecord> UsageRecords { get; }
    DbSet<FoundersBadge> FoundersBadges { get; }
    DbSet<InviteCode> InviteCodes { get; }
    DbSet<FederationPeer> FederationPeers { get; }
    DbSet<FederationPeerKey> FederationPeerKeys { get; }
    DbSet<ChannelFederationOptIn> ChannelFederationOptIns { get; }
    DbSet<OutboundWebhookEndpoint> OutboundWebhookEndpoints { get; }
    DbSet<OutboundWebhookDelivery> OutboundWebhookDeliveries { get; }
    DbSet<InboundWebhookEndpoint> InboundWebhookEndpoints { get; }
    DbSet<HttpEgressAllowlist> HttpEgressAllowlists { get; }
    DbSet<ViewerProfile> ViewerProfiles { get; }
    DbSet<WatchSession> WatchSessions { get; }
    DbSet<MessageActivityDaily> MessageActivityDailies { get; }
    DbSet<ViewerEngagementDaily> ViewerEngagementDailies { get; }
    DbSet<ChannelAnalyticsDaily> ChannelAnalyticsDailies { get; }
    DbSet<ChannelChatterDay> ChannelChatterDays { get; }
    DbSet<FeatureFlag> FeatureFlags { get; }
    DbSet<FeatureFlagOverride> FeatureFlagOverrides { get; }
    DbSet<CodeScript> CodeScripts { get; }
    DbSet<CodeScriptVersion> CodeScriptVersions { get; }
    DbSet<SoundClip> SoundClips { get; }
    DbSet<ChannelAudioMix> ChannelAudioMixes { get; }
    DbSet<NomNomzBot.Domain.Assets.Entities.ChannelAsset> ChannelAssets { get; }
    DbSet<CustomDataSource> CustomDataSources { get; }

    // Marketplace — the installed-bundle ledger (marketplace.md D6, schema H.11).
    DbSet<NomNomzBot.Domain.Marketplace.Entities.InstalledBundle> InstalledBundles { get; }

    // Platform content authoring + propagation (platform-admin.md §3) — global, NOT tenant-scoped.
    DbSet<Domain.PlatformContent.Entities.PlatformContentDefinition> PlatformContentDefinitions { get; }
    DbSet<Domain.PlatformContent.Entities.PlatformContentVersion> PlatformContentVersions { get; }
    DbSet<Domain.PlatformContent.Entities.PlatformContentPublishJob> PlatformContentPublishJobs { get; }
    DbSet<Domain.PlatformContent.Entities.PlatformAudioAsset> PlatformAudioAssets { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Exposes the tracked entry for an entity — used to detach a rejected write (e.g. a
    /// failed insert) so it cannot poison a later SaveChangesAsync on the same shared scope.</summary>
    Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry(object entity);
}
