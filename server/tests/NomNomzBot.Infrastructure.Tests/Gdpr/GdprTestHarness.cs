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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Converters;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
// Disambiguate the domain Record entity from xunit's Record helper (the test project globally imports Xunit).
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Gdpr;

/// <summary>
/// A focused <see cref="IApplicationDbContext"/> for the GDPR erasure/consent tests, mapping ONLY the
/// entities the pipeline touches. Runs on a real relational SQLite connection (unlike the old InMemory GDPR
/// fake) because the erasure pipeline's two-phase semantics are load-bearing here: collaborators save
/// mid-transaction, and the rollback-on-failure guarantee can only be proven against a provider with real
/// transactions. Every other entity type discovered from the interface's DbSet surface is swept out of the
/// model in one pass, so <c>EnsureCreated</c> creates exactly the tables under test.
/// </summary>
internal sealed class GdprTestDbContext : DbContext, IApplicationDbContext
{
    /// <summary>The entity types the GDPR pipeline actually touches — everything else is swept from the model.</summary>
    private static readonly HashSet<Type> KeptEntityTypes =
    [
        typeof(User),
        typeof(UserIdentity),
        typeof(Pronoun),
        typeof(ChatMessage),
        typeof(ChannelEvent),
        typeof(Record),
        typeof(Service),
        typeof(NomNomzBot.Domain.ViewerData.Entities.ViewerDatum),
        typeof(IntegrationConnection),
        typeof(IntegrationToken),
        typeof(CryptoKey),
        typeof(KeyUsageBinding),
        typeof(NomNomzBot.Domain.EventStore.Entities.EventSubjectKey),
        typeof(ConsentRecord),
        typeof(ErasureRequest),
        typeof(ComplianceAuditLog),
        typeof(RefreshToken),
        typeof(AuthSession),
        typeof(NomNomzBot.Domain.Analytics.Entities.ViewerProfile),
        typeof(NomNomzBot.Domain.Economy.Entities.CurrencyAccount),
        typeof(NomNomzBot.Domain.Economy.Entities.CurrencyLedgerEntry),
        typeof(NomNomzBot.Domain.Economy.Entities.LeaderboardOptOut),
        typeof(NomNomzBot.Domain.Economy.Entities.ViewerAgeConsent),
        typeof(NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot),
        typeof(NomNomzBot.Domain.Tts.Entities.UserTtsVoice),
        typeof(NomNomzBot.Domain.Tts.Entities.TtsUsageRecord),
        typeof(NomNomzBot.Domain.Tts.Entities.TtsApprovalQueueEntry),
        typeof(NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest),
        typeof(ModerationQueueItem),
        typeof(ModerationHistoryEntry),
        typeof(SpamDetection),
        typeof(FollowBotBlock),
        typeof(NetworkBlock),
        typeof(NetworkNukeBatch),
        typeof(MassBanBatch),
        typeof(MassBanBatchTarget),
        typeof(RaidWave),
        typeof(RaidWaveMember),
        typeof(ViewerReport),
        typeof(YouTubeLiveChatBan),
        typeof(Channel),
        typeof(NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment),
        typeof(NomNomzBot.Domain.Commands.Entities.CommandUsage),
        typeof(NomNomzBot.Domain.EventStore.Entities.EventJournal),
        typeof(NomNomzBot.Domain.Webhooks.Entities.OutboundWebhookDelivery),
        typeof(NomNomzBot.Domain.Rewards.Entities.Redemption),
        typeof(NomNomzBot.Domain.Rewards.Entities.WatchStreak),
        typeof(NomNomzBot.Domain.Economy.Entities.CatalogPurchase),
        typeof(NomNomzBot.Domain.Supporters.Entities.SupporterEvent),
    ];

    public GdprTestDbContext(DbContextOptions<GdprTestDbContext> options)
        : base(options) { }

    // ── Mapped surface (what the erasure/export/opt-out/consent flows touch) ──
    public DbSet<User> Users => Set<User>();
    public DbSet<UserIdentity> UserIdentities => Set<UserIdentity>();
    public DbSet<Pronoun> Pronouns => Set<Pronoun>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChannelEvent> ChannelEvents => Set<ChannelEvent>();
    public DbSet<Record> Records => Set<Record>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum> ViewerData =>
        Set<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum>();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<IntegrationToken> IntegrationTokens => Set<IntegrationToken>();
    public DbSet<CryptoKey> CryptoKeys => Set<CryptoKey>();
    public DbSet<KeyUsageBinding> KeyUsageBindings => Set<KeyUsageBinding>();
    public DbSet<NomNomzBot.Domain.EventStore.Entities.EventSubjectKey> EventSubjectKeys =>
        Set<NomNomzBot.Domain.EventStore.Entities.EventSubjectKey>();
    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();
    public DbSet<ErasureRequest> ErasureRequests => Set<ErasureRequest>();
    public DbSet<ComplianceAuditLog> ComplianceAuditLogs => Set<ComplianceAuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.ViewerProfile> ViewerProfiles =>
        Set<NomNomzBot.Domain.Analytics.Entities.ViewerProfile>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.CurrencyAccount> CurrencyAccounts =>
        Set<NomNomzBot.Domain.Economy.Entities.CurrencyAccount>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.CurrencyLedgerEntry> CurrencyLedgerEntries =>
        Set<NomNomzBot.Domain.Economy.Entities.CurrencyLedgerEntry>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.LeaderboardOptOut> LeaderboardOptOuts =>
        Set<NomNomzBot.Domain.Economy.Entities.LeaderboardOptOut>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.ViewerAgeConsent> ViewerAgeConsents =>
        Set<NomNomzBot.Domain.Economy.Entities.ViewerAgeConsent>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot> LeaderboardSnapshots =>
        Set<NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // One sweep: drop every entity type the DbSet surface pulled in that these tests do not map.
        // Ignore is sticky, so navigations into swept types are dropped from the kept entities too.
        foreach (IMutableEntityType entityType in b.Model.GetEntityTypes().ToList())
        {
            if (!KeptEntityTypes.Contains(entityType.ClrType))
                b.Ignore(entityType.ClrType);
        }

        // The tests seed rows without their channel, so no row may carry a foreign key to one.
        foreach (Type kept in KeptEntityTypes)
        foreach (
            System.Reflection.PropertyInfo channel in kept.GetProperties()
                .Where(property => property.PropertyType == typeof(Channel))
        )
            b.Entity(kept).Ignore(channel.Name);
        b.Entity<Channel>().HasKey(e => e.Id);
        b.Entity<Channel>().Ignore(e => e.User).Ignore(e => e.Events);
        b.Entity<NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Commands.Entities.CommandUsage>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.EventStore.Entities.EventJournal>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Webhooks.Entities.OutboundWebhookDelivery>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Rewards.Entities.Redemption>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Rewards.Entities.WatchStreak>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.CatalogPurchase>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Supporters.Entities.SupporterEvent>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Supporters.Entities.SupporterEvent>()
            .Ignore(e => e.SupporterUser);

        b.Entity<User>().HasKey(e => e.Id);
        b.Entity<UserIdentity>().HasKey(e => e.Id);

        b.Entity<ChatMessage>().HasKey(e => e.Id);
        b.Entity<ChatMessage>()
            .Property(e => e.Fragments)
            .HasConversion(
                JsonValueConverter.Converter<List<ChatMessageFragment>>(),
                JsonValueConverter.Comparer<List<ChatMessageFragment>>()
            );
        b.Entity<ChatMessage>()
            .Property(e => e.Badges)
            .HasConversion(
                JsonValueConverter.Converter<List<ChatBadge>>(),
                JsonValueConverter.Comparer<List<ChatBadge>>()
            );
        b.Entity<ChatMessage>()
            .Property(nameof(ChatMessage.SourceBadges))
            .HasConversion(
                JsonValueConverter.Converter<List<ChatBadge>>(),
                JsonValueConverter.Comparer<List<ChatBadge>>()
            );

        b.Entity<ChannelEvent>().HasKey(e => e.Id);
        b.Entity<ChannelEvent>().Ignore(e => e.Channel).Ignore(e => e.User);

        b.Entity<Record>().HasKey(e => e.Id);
        b.Entity<Service>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum>().HasKey(e => e.Id);

        b.Entity<IntegrationConnection>().HasKey(e => e.Id);
        b.Entity<IntegrationConnection>().Ignore(e => e.Tokens);
        b.Entity<IntegrationToken>().HasKey(e => e.Id);
        b.Entity<IntegrationToken>().Ignore(e => e.Connection);

        b.Entity<CryptoKey>().HasKey(e => e.Id);
        b.Entity<KeyUsageBinding>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.EventStore.Entities.EventSubjectKey>().HasKey(e => e.Id);
        b.Entity<ConsentRecord>().HasKey(e => e.Id);
        b.Entity<ErasureRequest>().HasKey(e => e.Id);
        b.Entity<ComplianceAuditLog>().HasKey(e => e.Id);
        b.Entity<RefreshToken>().HasKey(e => e.Id);
        b.Entity<AuthSession>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Analytics.Entities.ViewerProfile>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.CurrencyAccount>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.CurrencyLedgerEntry>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.LeaderboardOptOut>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.ViewerAgeConsent>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Economy.Entities.LeaderboardSnapshot>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Tts.Entities.UserTtsVoice>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Tts.Entities.TtsUsageRecord>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Tts.Entities.TtsApprovalQueueEntry>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.Tts.Entities.TtsApprovalQueueEntry>().Ignore(e => e.Channel);
        b.Entity<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest>().HasKey(e => e.Id);
        b.Entity<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest>()
            .Ignore(e => e.Channel)
            .Ignore(e => e.Requester);
        b.Entity<ModerationQueueItem>().HasKey(e => e.Id);
        b.Entity<ModerationHistoryEntry>().HasKey(e => e.Id);
        b.Entity<SpamDetection>().HasKey(e => e.Id);
        b.Entity<FollowBotBlock>().HasKey(e => e.Id);
        b.Entity<NetworkBlock>().HasKey(e => e.Id);
        b.Entity<NetworkNukeBatch>().HasKey(e => e.Id);
        b.Entity<MassBanBatch>().HasKey(e => e.Id);
        b.Entity<MassBanBatchTarget>().HasKey(e => e.Id);
        b.Entity<RaidWave>().HasKey(e => e.Id);
        b.Entity<RaidWaveMember>().ToTable("RaidWaveMembers").HasKey(e => e.Id);
        b.Entity<ViewerReport>().HasKey(e => e.Id);
        b.Entity<YouTubeLiveChatBan>().HasKey(e => e.Id);
    }

    // ── Unmapped IApplicationDbContext surface — never reached by these tests ──
    public DbSet<Channel> Channels => Set<Channel>();
    public DbSet<NomNomzBot.Domain.Billing.Entities.TenantLimitOverride> TenantLimitOverrides =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.EntitlementGrant> EntitlementGrants =>
        throw new NotSupportedException();
    public DbSet<PlatformConnection> PlatformConnections => throw new NotSupportedException();
    public DbSet<ChannelModerator> ChannelModerators => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.Command> Commands =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Rewards.Entities.Reward> Rewards =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Rewards.Entities.Redemption> Redemptions =>
        Set<NomNomzBot.Domain.Rewards.Entities.Redemption>();
    public DbSet<NomNomzBot.Domain.Rewards.Entities.RedemptionTimer> RedemptionTimers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.ChatTrigger> ChatTriggers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.VoiceTrigger> VoiceTriggers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment> VoiceTranscriptSegments =>
        Set<NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment>();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ChannelModerationStanding> ChannelModerationStandings =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ChannelLowTrustStatus> ChannelLowTrustStatuses =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.SharedBanSettings> SharedBanSettings =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.SharedBanTrustedChannel> SharedBanTrustedChannels =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.NetworkNukeBatch> NetworkNukeBatches =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.MassBanBatch> MassBanBatches =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn> ModeratorMassBanOptIns =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.NetworkBlock> NetworkBlocks =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.UserModerationHistory> UserModerationHistories =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationHistoryEntry> ModerationHistoryEntries =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.UserTrustScore> UserTrustScores =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationEscalationPolicy> ModerationEscalationPolicies =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationEscalationState> ModerationEscalationStates =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ChatFilter> ChatFilters =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem> ModerationQueueItems =>
        Set<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem>();
    public DbSet<NomNomzBot.Domain.Notifications.Entities.ActionRequiredDismissal> ActionRequiredDismissals =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Trust.Entities.TrustPolicy> TrustPolicies =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDefensePolicy> SpamDefensePolicies =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDetection> SpamDetections =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamCampaignRecord> SpamCampaigns =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.FollowBotBlock> FollowBotBlocks =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.RaidAssessment> RaidAssessments =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.LockdownWindowRecord> LockdownWindows =>
        throw new NotSupportedException();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamSignature> SpamSignatures =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Community.Entities.ChatPoll> ChatPolls =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Community.Entities.ChatPollVote> ChatPollVotes =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Quotes.Entities.Quote> Quotes =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Music.Entities.BlockedTrack> BlockedTracks =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.PickLists.Entities.PickList> PickLists =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Giveaways.Entities.Giveaway> Giveaways =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayEntry> GiveawayEntries =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayWinner> GiveawayWinners =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayCodePool> GiveawayCodePools =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Giveaways.Entities.GiveawayCode> GiveawayCodes =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Widgets.Entities.Widget> Widgets =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Widgets.Entities.WidgetVersion> WidgetVersions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Widgets.Entities.WidgetGalleryItem> WidgetGalleryItems =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Widgets.Entities.WidgetGallerySubmissionEvent> WidgetGallerySubmissionEvents =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Widgets.Entities.RenderedAlertCapture> RenderedAlertCaptures =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Alerts.Entities.AlertQueueEntry> AlertQueueEntries =>
        throw new NotSupportedException();
    public DbSet<EventSubSubscription> EventSubSubscriptions => throw new NotSupportedException();
    public DbSet<EventSubConduit> EventSubConduits => throw new NotSupportedException();
    public DbSet<EventSubConduitShard> EventSubConduitShards => throw new NotSupportedException();
    public DbSet<IdempotencyKey> IdempotencyKeys => throw new NotSupportedException();
    public DbSet<FavoriteEmote> FavoriteEmotes => throw new NotSupportedException();
    public DbSet<ChatterAssignedColor> ChatterAssignedColors => throw new NotSupportedException();
    public DbSet<YouTubeLiveChatBan> YouTubeLiveChatBans => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Stream.Entities.Stream> Streams =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Stream.Entities.StreamRecap> StreamRecaps =>
        throw new NotSupportedException();
    public DbSet<Configuration> Configurations => throw new NotSupportedException();
    public DbSet<Storage> Storages => throw new NotSupportedException();
    public DbSet<Permission> Permissions => throw new NotSupportedException();
    public DbSet<ChannelFeature> ChannelFeatures => throw new NotSupportedException();
    public DbSet<ChannelBotAuthorization> ChannelBotAuthorizations =>
        throw new NotSupportedException();
    public DbSet<BotAccount> BotAccounts => throw new NotSupportedException();
    public DbSet<IpcDevModeKey> IpcDevModeKeys => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordGuildConnection> DiscordGuildConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordNotificationConfig> DiscordNotificationConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordNotificationRole> DiscordNotificationRoles =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordMemberOptIn> DiscordMemberOptIns =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordNotificationDispatch> DiscordNotificationDispatches =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Discord.Entities.DiscordLiveRoleConfig> DiscordLiveRoleConfigs =>
        throw new NotSupportedException();
    public DbSet<ChannelSubscription> ChannelSubscriptions => throw new NotSupportedException();
    public DbSet<Domain.Automation.Entities.AutomationApiToken> AutomationApiTokens =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Obs.Entities.ObsConnection> ObsConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Vts.Entities.VtsConnection> VtsConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsConfig> TtsConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsVoice> TtsVoices =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Tts.Entities.UserTtsVoice> UserTtsVoices =>
        Set<NomNomzBot.Domain.Tts.Entities.UserTtsVoice>();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsUsageRecord> TtsUsageRecords =>
        Set<NomNomzBot.Domain.Tts.Entities.TtsUsageRecord>();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsCacheEntry> TtsCacheEntries =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsLexiconEntry> TtsLexiconEntries =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Tts.Entities.TtsApprovalQueueEntry> TtsApprovalQueueEntries =>
        Set<NomNomzBot.Domain.Tts.Entities.TtsApprovalQueueEntry>();
    public DbSet<DeletionAuditLog> DeletionAuditLogs => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Stream.Entities.ShoutoutOverride> ShoutoutOverrides =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.Timer> Timers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.EventResponse> EventResponses =>
        throw new NotSupportedException();
    public DbSet<Domain.Commands.Entities.PlatformEventResponseDefault> PlatformEventResponseDefaults =>
        throw new NotSupportedException();
    public DbSet<Domain.Commands.Entities.PlatformBuiltinReplyDefault> PlatformBuiltinReplyDefaults =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Rewards.Entities.WatchStreak> WatchStreaks =>
        Set<NomNomzBot.Domain.Rewards.Entities.WatchStreak>();
    public DbSet<NomNomzBot.Domain.Commands.Entities.ScheduledPipelineTask> ScheduledPipelineTasks =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.Pipeline> Pipelines =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.PipelineStep> PipelineSteps =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.PipelineStepCondition> PipelineStepConditions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.PipelineTrigger> PipelineTriggers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.PipelineExecution> PipelineExecutions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.PipelineRunState> PipelineRunStates =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.ChannelBuiltinCommand> ChannelBuiltinCommands =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.CommandCooldownState> CommandCooldownStates =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Commands.Entities.NamedCounter> NamedCounters =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Engagement.Entities.EngagementConfig> EngagementConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Engagement.Entities.ViewerEngagementState> ViewerEngagementStates =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ViewerReport> ViewerReports =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareConfig> MediaShareConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest> MediaShareRequests =>
        Set<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest>();
    public DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterConnection> SupporterConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterEvent> SupporterEvents =>
        Set<NomNomzBot.Domain.Supporters.Entities.SupporterEvent>();
    public DbSet<NomNomzBot.Domain.Commands.Entities.CommandUsage> CommandUsages =>
        Set<NomNomzBot.Domain.Commands.Entities.CommandUsage>();
    public DbSet<NomNomzBot.Domain.EventStore.Entities.EventJournal> EventJournals =>
        Set<NomNomzBot.Domain.EventStore.Entities.EventJournal>();
    public DbSet<NomNomzBot.Domain.EventStore.Entities.TenantSequence> TenantSequences =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.EventStore.Entities.ProjectionCheckpoint> ProjectionCheckpoints =>
        throw new NotSupportedException();
    public DbSet<ChannelMembership> ChannelMemberships => throw new NotSupportedException();
    public DbSet<ChannelCommunityStanding> ChannelCommunityStandings =>
        throw new NotSupportedException();
    public DbSet<ActionDefinition> ActionDefinitions => throw new NotSupportedException();
    public DbSet<ChannelActionOverride> ChannelActionOverrides => throw new NotSupportedException();
    public DbSet<PermitGrant> PermitGrants => throw new NotSupportedException();
    public DbSet<ChannelMissingScope> ChannelMissingScopes => throw new NotSupportedException();
    public DbSet<IamPermission> IamPermissions => throw new NotSupportedException();
    public DbSet<IamRole> IamRoles => throw new NotSupportedException();
    public DbSet<IamRolePermission> IamRolePermissions => throw new NotSupportedException();
    public DbSet<IamPrincipal> IamPrincipals => throw new NotSupportedException();
    public DbSet<IamRoleAssignment> IamRoleAssignments => throw new NotSupportedException();
    public DbSet<SecurityNotice> SecurityNotices => throw new NotSupportedException();
    public DbSet<IamAuditLog> IamAuditLogs => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.CurrencyConfig> CurrencyConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.EarningRule> EarningRules =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.CatalogItem> CatalogItems =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.CatalogPurchase> CatalogPurchases =>
        Set<NomNomzBot.Domain.Economy.Entities.CatalogPurchase>();
    public DbSet<NomNomzBot.Domain.Economy.Entities.GameConfig> GameConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.GamePlay> GamePlays =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.GameSession> GameSessions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.SavingsJar> SavingsJars =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.SavingsJarMembership> SavingsJarMemberships =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.JarContribution> JarContributions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Economy.Entities.LeaderboardConfig> LeaderboardConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.BillingTier> BillingTiers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.TierLimit> TierLimits =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.PricedUnit> PricedUnits =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.Subscription> Subscriptions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.Invoice> Invoices =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.UsageRecord> UsageRecords =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.FoundersBadge> FoundersBadges =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Billing.Entities.InviteCode> InviteCodes =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Federation.Entities.FederationPeer> FederationPeers =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Federation.Entities.FederationPeerKey> FederationPeerKeys =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Federation.Entities.ChannelFederationOptIn> ChannelFederationOptIns =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Webhooks.Entities.OutboundWebhookEndpoint> OutboundWebhookEndpoints =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Webhooks.Entities.OutboundWebhookDelivery> OutboundWebhookDeliveries =>
        Set<NomNomzBot.Domain.Webhooks.Entities.OutboundWebhookDelivery>();
    public DbSet<NomNomzBot.Domain.Webhooks.Entities.InboundWebhookEndpoint> InboundWebhookEndpoints =>
        throw new NotSupportedException();
    public DbSet<HttpEgressAllowlist> HttpEgressAllowlists => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.WatchSession> WatchSessions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.MessageActivityDaily> MessageActivityDailies =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.ViewerEngagementDaily> ViewerEngagementDailies =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.ChannelAnalyticsDaily> ChannelAnalyticsDailies =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Analytics.Entities.ChannelChatterDay> ChannelChatterDays =>
        throw new NotSupportedException();
    public DbSet<FeatureFlag> FeatureFlags => throw new NotSupportedException();
    public DbSet<FeatureFlagOverride> FeatureFlagOverrides => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.CustomCode.Entities.CodeScript> CodeScripts =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.CustomCode.Entities.CodeScriptVersion> CodeScriptVersions =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Sound.Entities.SoundClip> SoundClips =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Sound.Entities.ChannelAudioMix> ChannelAudioMixes =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Assets.Entities.ChannelAsset> ChannelAssets =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.CustomEvents.Entities.CustomDataSource> CustomDataSources =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Marketplace.Entities.InstalledBundle> InstalledBundles =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentDefinition> PlatformContentDefinitions =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentVersion> PlatformContentVersions =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentPublishJob> PlatformContentPublishJobs =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformAudioAsset> PlatformAudioAssets =>
        throw new NotSupportedException();
}

/// <summary>
/// Adapts <see cref="GdprTestDbContext"/> to the <see cref="IUnitOfWork"/> the erasure service drives —
/// real SQLite transactions, so the rollback-on-failure guarantee is actually exercised.
/// </summary>
internal sealed class GdprTestUnitOfWork : IUnitOfWork
{
    private readonly GdprTestDbContext _db;
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _transaction;

    public GdprTestUnitOfWork(GdprTestDbContext db) => _db = db;

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);

    /// <summary>Same shape as the production UnitOfWork: the whole operation runs inside ONE
    /// transaction of this fake, so a test sees exactly the commit/rollback the service asked for.</summary>
    public Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken ct = default
    ) =>
        ExecuteInTransactionAsync(
            async token =>
            {
                await operation(token);

                return true;
            },
            ct
        );

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct = default,
        Func<T, bool>? shouldCommit = null
    )
    {
        await BeginTransactionAsync(ct);

        try
        {
            T result = await operation(ct);

            if (shouldCommit is null || shouldCommit(result))
                await CommitTransactionAsync(ct);
            else
                await RollbackTransactionAsync(ct);

            return result;
        }
        catch
        {
            await RollbackTransactionAsync(ct);

            throw;
        }
    }

    public async Task BeginTransactionAsync(CancellationToken ct = default) =>
        _transaction = await _db.Database.BeginTransactionAsync(ct);

    public async Task CommitTransactionAsync(CancellationToken ct = default)
    {
        if (_transaction is not null)
        {
            await _transaction.CommitAsync(ct);
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackTransactionAsync(CancellationToken ct = default)
    {
        if (_transaction is not null)
        {
            await _transaction.RollbackAsync(ct);
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}

/// <summary>Opens a fresh, isolated SQLite database (one connection kept open for the test's lifetime).</summary>
internal sealed class GdprSqliteDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    private GdprSqliteDatabase(SqliteConnection connection) => _connection = connection;

    public static GdprSqliteDatabase Open()
    {
        SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        GdprSqliteDatabase db = new(connection);
        using GdprTestDbContext context = db.NewContext();
        context.Database.EnsureCreated();
        return db;
    }

    public GdprTestDbContext NewContext()
    {
        DbContextOptions<GdprTestDbContext> options =
            new DbContextOptionsBuilder<GdprTestDbContext>()
                .UseSqlite(_connection)
                .AddInterceptors(
                    new SoftDeleteInterceptor(
                        TimeProvider.System,
                        new NomNomzBot.Infrastructure.Tests.Platform.Persistence.NullCurrentUserService()
                    )
                )
                .Options;
        return new(options);
    }

    public void Dispose() => _connection.Dispose();
}

/// <summary>A passthrough scope-grant so the vault's reconcile call is a no-op for these tests.</summary>
internal sealed class NoopScopeGrantService : IScopeGrantService
{
    public IReadOnlyList<string> RequiredScopesFor(string featureKey) => [];

    public Task<Result<ScopeGrantState>> EnsureFeatureScopesAsync(
        Guid broadcasterId,
        string featureKey,
        string? baseUrl = null,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success(new ScopeGrantState(true, null, [])));

    public Task<Result<IReadOnlyList<string>>> ReconcileGrantedScopesAsync(
        Guid connectionId,
        IReadOnlyList<string> actualScopes,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success(actualScopes));
}
