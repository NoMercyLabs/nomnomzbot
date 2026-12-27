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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Alerts.Entities;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Automation.Entities;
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
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.PlatformContent.Entities;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Extensions;
using DomainTimer = NomNomzBot.Domain.Commands.Entities.Timer;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// A focused <see cref="IApplicationDbContext"/> over just the entities the action-required inbox aggregation
/// exercises (S071a) — <see cref="IntegrationConnection"/>, <see cref="NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem"/>,
/// and <see cref="Reward"/> — on a real relational SQLite connection, mirroring the "declare every DbSet, throw
/// on the unmapped ones" shape of <c>Moderation/ModerationServiceTestDbContext.cs</c>.
/// </summary>
internal sealed class ActionRequiredInboxServiceTestDbContext : DbContext, IApplicationDbContext
{
    private readonly SqliteConnection _connection;

    private ActionRequiredInboxServiceTestDbContext(
        DbContextOptions<ActionRequiredInboxServiceTestDbContext> options,
        SqliteConnection connection
    )
        : base(options) => _connection = connection;

    public static ActionRequiredInboxServiceTestDbContext New()
    {
        SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        DbContextOptionsBuilder<ActionRequiredInboxServiceTestDbContext> optionsBuilder =
            new DbContextOptionsBuilder<ActionRequiredInboxServiceTestDbContext>().UseSqlite(
                connection
            );
        ActionRequiredInboxServiceTestDbContext db = new(optionsBuilder.Options, connection);
        db.Database.EnsureCreated();
        return db;
    }

    public override void Dispose()
    {
        base.Dispose();
        _connection.Dispose();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync();
    }

    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem> ModerationQueueItems =>
        Set<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem>();

    public DbSet<NomNomzBot.Domain.Notifications.Entities.ActionRequiredDismissal> ActionRequiredDismissals =>
        Set<NomNomzBot.Domain.Notifications.Entities.ActionRequiredDismissal>();

    public DbSet<NomNomzBot.Domain.Trust.Entities.TrustPolicy> TrustPolicies =>
        Set<NomNomzBot.Domain.Trust.Entities.TrustPolicy>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDefensePolicy> SpamDefensePolicies =>
        Set<NomNomzBot.Domain.Moderation.Entities.SpamDefensePolicy>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamDetection> SpamDetections =>
        Set<NomNomzBot.Domain.Moderation.Entities.SpamDetection>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamCampaignRecord> SpamCampaigns =>
        Set<NomNomzBot.Domain.Moderation.Entities.SpamCampaignRecord>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.FollowBotBlock> FollowBotBlocks =>
        Set<NomNomzBot.Domain.Moderation.Entities.FollowBotBlock>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.RaidAssessment> RaidAssessments =>
        Set<NomNomzBot.Domain.Moderation.Entities.RaidAssessment>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.LockdownWindowRecord> LockdownWindows =>
        Set<NomNomzBot.Domain.Moderation.Entities.LockdownWindowRecord>();

    public DbSet<NomNomzBot.Domain.Moderation.Entities.SpamSignature> SpamSignatures =>
        Set<NomNomzBot.Domain.Moderation.Entities.SpamSignature>();

    public DbSet<Reward> Rewards => Set<Reward>();

    public DbSet<Channel> Channels => Set<Channel>();

    public DbSet<Widget> Widgets => Set<Widget>();

    public DbSet<WidgetVersion> WidgetVersions => Set<WidgetVersion>();

    public DbSet<EventSubSubscription> EventSubSubscriptions => Set<EventSubSubscription>();

    public DbSet<ChannelMissingScope> ChannelMissingScopes => Set<ChannelMissingScope>();

    public DbSet<OutboundWebhookEndpoint> OutboundWebhookEndpoints =>
        Set<OutboundWebhookEndpoint>();

    public DbSet<EventJournal> EventJournals => Set<EventJournal>();

    public DbSet<IntegrationToken> IntegrationTokens => Set<IntegrationToken>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<IntegrationConnection>(e =>
        {
            e.HasKey(c => c.Id);
            e.Ignore(c => c.Channel);
            e.Ignore(c => c.Tokens);
        });

        b.Entity<NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem>(e =>
        {
            e.HasKey(i => i.Id);
        });

        b.Entity<Reward>(e =>
        {
            e.HasKey(r => r.Id);
            e.Ignore(r => r.Channel);
            e.Ignore(r => r.ReplyDelivery);
        });

        b.Entity<NomNomzBot.Domain.Moderation.Entities.ViewerReport>(e =>
        {
            e.HasKey(r => r.Id);
            e.Ignore(r => r.Channel);
            e.Ignore(r => r.ReportedUser);
        });
        b.Entity<User>(e =>
        {
            e.HasKey(u => u.Id);
            e.Ignore(u => u.Pronoun);
            e.Ignore(u => u.AltPronoun);
        });

        b.ApplyConfiguration(
            new Infrastructure.Notifications.Persistence.ActionRequiredDismissalConfiguration()
        );
        b.ApplyConfiguration(new Infrastructure.Identity.Persistence.SecurityNoticeConfiguration());

        b.Entity<Channel>(e =>
        {
            e.HasKey(c => c.Id);
            e.Ignore(c => c.Tags);
            e.Ignore(c => c.ContentLabels);
            e.Ignore(c => c.User);
            e.Ignore(c => c.Moderators);
            e.Ignore(c => c.Streams);
            e.Ignore(c => c.Events);
            e.Ignore(c => c.PlatformConnections);
        });
        b.Entity<NomNomzBot.Domain.Stream.Entities.Stream>(e =>
        {
            e.HasKey(s => s.Id);
            e.Ignore(s => s.Tags);
            e.Ignore(s => s.ContentLabels);
            e.Ignore(s => s.Channel);
        });
        b.Entity<BotAccount>(e => e.HasKey(a => a.Id));
        b.Entity<NomNomzBot.Domain.Moderation.Entities.SpamDetection>(e => e.HasKey(d => d.Id));
        b.Entity<ChannelMembership>(e => e.HasKey(m => m.Id));
        b.Entity<NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn>(e =>
            e.HasKey(o => o.Id)
        );
        b.Entity<ChannelBotAuthorization>(e =>
        {
            e.HasKey(a => a.Id);
            e.Ignore(a => a.Channel);
            e.Ignore(a => a.BotAccount);
        });
        b.Entity<IntegrationToken>(e =>
        {
            e.HasKey(t => t.Id);
            e.Ignore(t => t.Connection);
            e.Ignore(t => t.Channel);
        });
        b.Entity<DiscordNotificationDispatch>(e =>
        {
            e.HasKey(d => d.Id);
            e.Ignore(d => d.Channel);
            e.Ignore(d => d.NotificationConfig);
        });
        b.Entity<DiscordLiveRoleConfig>(e =>
        {
            e.HasKey(c => c.Id);
            e.Ignore(c => c.Channel);
            e.Ignore(c => c.GuildConnection);
        });
        b.ApplyConfiguration(new Infrastructure.Commands.Persistence.PipelineConfiguration());
        b.Entity<Pipeline>(e =>
        {
            e.Ignore(p => p.Channel);
            e.Ignore(p => p.Triggers);
        });
        b.ApplyConfiguration(new Infrastructure.Commands.Persistence.PipelineStepConfiguration());
        b.ApplyConfiguration(
            new Infrastructure.Commands.Persistence.PipelineStepConditionConfiguration()
        );
        b.ApplyConfiguration(
            new Infrastructure.Platform.Persistence.Configurations.CodeScriptConfiguration()
        );
        b.ApplyConfiguration(new Infrastructure.Widgets.Persistence.WidgetConfiguration());
        b.ApplyConfiguration(new Infrastructure.Widgets.Persistence.WidgetVersionConfiguration());
        b.ApplyConfiguration(
            new Infrastructure.Platform.Persistence.Configurations.EventSubSubscriptionConfiguration()
        );
        b.ApplyConfiguration(
            new Infrastructure.Identity.Persistence.ChannelMissingScopeConfiguration()
        );
        b.ApplyConfiguration(
            new Infrastructure.Platform.Persistence.Configurations.OutboundWebhookEndpointConfiguration()
        );
        b.ApplyConfiguration(new Infrastructure.EventStore.Persistence.EventJournalConfiguration());
        b.ApplyConfiguration(new Infrastructure.Moderation.Persistence.MassBanBatchConfiguration());
        b.ApplyConfiguration(
            new Infrastructure.Moderation.Persistence.MassBanBatchTargetConfiguration()
        );

        foreach (Type entity in UnmappedEntities)
            b.Ignore(entity);

        b.ApplySqliteCompatibility();
    }

    private static readonly HashSet<Type> Mapped =
    [
        typeof(IntegrationConnection),
        typeof(NomNomzBot.Domain.Moderation.Entities.ModerationQueueItem),
        typeof(NomNomzBot.Domain.Notifications.Entities.ActionRequiredDismissal),
        typeof(Reward),
        typeof(NomNomzBot.Domain.Moderation.Entities.ViewerReport),
        typeof(User),
        typeof(Channel),
        typeof(Widget),
        typeof(WidgetVersion),
        typeof(CodeScript),
        typeof(EventSubSubscription),
        typeof(ChannelMissingScope),
        typeof(OutboundWebhookEndpoint),
        typeof(EventJournal),
        typeof(IntegrationToken),
        typeof(SecurityNotice),
        typeof(BotAccount),
        typeof(ChannelBotAuthorization),
        typeof(NomNomzBot.Domain.Stream.Entities.Stream),
        typeof(NomNomzBot.Domain.Moderation.Entities.MassBanBatch),
        typeof(NomNomzBot.Domain.Moderation.Entities.SpamDetection),
        typeof(ChannelMembership),
        typeof(NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn),
        typeof(DiscordNotificationDispatch),
        typeof(DiscordLiveRoleConfig),
        typeof(Pipeline),
        typeof(PipelineStep),
        typeof(PipelineStepCondition),
    ];

    private static readonly IReadOnlyList<Type> UnmappedEntities =
    [
        .. typeof(IApplicationDbContext)
            .GetProperties()
            .Where(p =>
                p.PropertyType.IsGenericType
                && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>)
            )
            .Select(p => p.PropertyType.GetGenericArguments()[0])
            .Where(t => !Mapped.Contains(t)),
    ];

    // ── Unused IApplicationDbContext surface — never reached by these tests ──
    public DbSet<RecordEntity> Records => throw new NotSupportedException();
    public DbSet<UserIdentity> UserIdentities => throw new NotSupportedException();
    public DbSet<ConsentRecord> ConsentRecords => throw new NotSupportedException();
    public DbSet<ErasureRequest> ErasureRequests => throw new NotSupportedException();
    public DbSet<TenantLimitOverride> TenantLimitOverrides => throw new NotSupportedException();
    public DbSet<EntitlementGrant> EntitlementGrants => throw new NotSupportedException();
    public DbSet<PlatformConnection> PlatformConnections => throw new NotSupportedException();
    public DbSet<ChannelModerator> ChannelModerators => throw new NotSupportedException();
    public DbSet<User> Users => Set<User>();
    public DbSet<Service> Services => throw new NotSupportedException();
    public DbSet<Redemption> Redemptions => throw new NotSupportedException();
    public DbSet<RedemptionTimer> RedemptionTimers => throw new NotSupportedException();
    public DbSet<ChatTrigger> ChatTriggers => throw new NotSupportedException();
    public DbSet<VoiceTrigger> VoiceTriggers => throw new NotSupportedException();
    public DbSet<VoiceTranscriptSegment> VoiceTranscriptSegments =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ViewerReport> ViewerReports =>
        Set<NomNomzBot.Domain.Moderation.Entities.ViewerReport>();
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
        Set<NomNomzBot.Domain.Moderation.Entities.MassBanBatch>();
    public DbSet<NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn> ModeratorMassBanOptIns =>
        Set<NomNomzBot.Domain.Moderation.Entities.ModeratorMassBanOptIn>();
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
    public DbSet<WidgetGalleryItem> WidgetGalleryItems => throw new NotSupportedException();
    public DbSet<WidgetGallerySubmissionEvent> WidgetGallerySubmissionEvents =>
        throw new NotSupportedException();
    public DbSet<RenderedAlertCapture> RenderedAlertCaptures => throw new NotSupportedException();
    public DbSet<AlertQueueEntry> AlertQueueEntries => throw new NotSupportedException();
    public DbSet<EventSubConduit> EventSubConduits => throw new NotSupportedException();
    public DbSet<EventSubConduitShard> EventSubConduitShards => throw new NotSupportedException();
    public DbSet<IdempotencyKey> IdempotencyKeys => throw new NotSupportedException();
    public DbSet<ChatMessage> ChatMessages => throw new NotSupportedException();
    public DbSet<FavoriteEmote> FavoriteEmotes => throw new NotSupportedException();
    public DbSet<ChatterAssignedColor> ChatterAssignedColors => throw new NotSupportedException();
    public DbSet<YouTubeLiveChatBan> YouTubeLiveChatBans => throw new NotSupportedException();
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
    public DbSet<ChannelEvent> ChannelEvents => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Stream.Entities.Stream> Streams =>
        Set<NomNomzBot.Domain.Stream.Entities.Stream>();
    public DbSet<NomNomzBot.Domain.Stream.Entities.StreamRecap> StreamRecaps =>
        throw new NotSupportedException();
    public DbSet<Configuration> Configurations => throw new NotSupportedException();
    public DbSet<Storage> Storages => throw new NotSupportedException();
    public DbSet<Command> Commands => throw new NotSupportedException();
    public DbSet<DomainTimer> Timers => throw new NotSupportedException();
    public DbSet<Permission> Permissions => throw new NotSupportedException();
    public DbSet<ChannelFeature> ChannelFeatures => throw new NotSupportedException();
    public DbSet<ChannelBotAuthorization> ChannelBotAuthorizations =>
        Set<ChannelBotAuthorization>();
    public DbSet<BotAccount> BotAccounts => Set<BotAccount>();
    public DbSet<AuthSession> AuthSessions => throw new NotSupportedException();
    public DbSet<RefreshToken> RefreshTokens => throw new NotSupportedException();
    public DbSet<IpcDevModeKey> IpcDevModeKeys => throw new NotSupportedException();
    public DbSet<CryptoKey> CryptoKeys => throw new NotSupportedException();
    public DbSet<KeyUsageBinding> KeyUsageBindings => throw new NotSupportedException();
    public DbSet<EventSubjectKey> EventSubjectKeys => throw new NotSupportedException();
    public DbSet<DiscordGuildConnection> DiscordGuildConnections =>
        throw new NotSupportedException();
    public DbSet<DiscordNotificationConfig> DiscordNotificationConfigs =>
        throw new NotSupportedException();
    public DbSet<DiscordNotificationRole> DiscordNotificationRoles =>
        throw new NotSupportedException();
    public DbSet<DiscordMemberOptIn> DiscordMemberOptIns => throw new NotSupportedException();
    public DbSet<DiscordLiveRoleConfig> DiscordLiveRoleConfigs => Set<DiscordLiveRoleConfig>();
    public DbSet<DiscordNotificationDispatch> DiscordNotificationDispatches =>
        Set<DiscordNotificationDispatch>();
    public DbSet<ChannelSubscription> ChannelSubscriptions => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Vts.Entities.VtsConnection> VtsConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Obs.Entities.ObsConnection> ObsConnections =>
        throw new NotSupportedException();
    public DbSet<AutomationApiToken> AutomationApiTokens => throw new NotSupportedException();
    public DbSet<TtsConfig> TtsConfigs => throw new NotSupportedException();
    public DbSet<TtsVoice> TtsVoices => throw new NotSupportedException();
    public DbSet<UserTtsVoice> UserTtsVoices => throw new NotSupportedException();
    public DbSet<TtsUsageRecord> TtsUsageRecords => throw new NotSupportedException();
    public DbSet<TtsCacheEntry> TtsCacheEntries => throw new NotSupportedException();
    public DbSet<TtsLexiconEntry> TtsLexiconEntries => throw new NotSupportedException();
    public DbSet<TtsApprovalQueueEntry> TtsApprovalQueueEntries =>
        throw new NotSupportedException();
    public DbSet<Pronoun> Pronouns => throw new NotSupportedException();
    public DbSet<DeletionAuditLog> DeletionAuditLogs => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Stream.Entities.ShoutoutOverride> ShoutoutOverrides =>
        throw new NotSupportedException();
    public DbSet<ComplianceAuditLog> ComplianceAuditLogs => throw new NotSupportedException();
    public DbSet<EventResponse> EventResponses => throw new NotSupportedException();
    public DbSet<PlatformEventResponseDefault> PlatformEventResponseDefaults =>
        throw new NotSupportedException();
    public DbSet<PlatformBuiltinReplyDefault> PlatformBuiltinReplyDefaults =>
        throw new NotSupportedException();
    public DbSet<WatchStreak> WatchStreaks => throw new NotSupportedException();
    public DbSet<ScheduledPipelineTask> ScheduledPipelineTasks => throw new NotSupportedException();
    public DbSet<Pipeline> Pipelines => Set<Pipeline>();
    public DbSet<PipelineStep> PipelineSteps => Set<PipelineStep>();
    public DbSet<PipelineStepCondition> PipelineStepConditions => Set<PipelineStepCondition>();
    public DbSet<PipelineTrigger> PipelineTriggers => throw new NotSupportedException();
    public DbSet<PipelineExecution> PipelineExecutions => throw new NotSupportedException();
    public DbSet<PipelineRunState> PipelineRunStates => throw new NotSupportedException();
    public DbSet<ChannelBuiltinCommand> ChannelBuiltinCommands => throw new NotSupportedException();
    public DbSet<CommandCooldownState> CommandCooldownStates => throw new NotSupportedException();
    public DbSet<NamedCounter> NamedCounters => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.ViewerData.Entities.ViewerDatum> ViewerData =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Engagement.Entities.EngagementConfig> EngagementConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Engagement.Entities.ViewerEngagementState> ViewerEngagementStates =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareConfig> MediaShareConfigs =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.MediaShare.Entities.MediaShareRequest> MediaShareRequests =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterConnection> SupporterConnections =>
        throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Supporters.Entities.SupporterEvent> SupporterEvents =>
        throw new NotSupportedException();
    public DbSet<CommandUsage> CommandUsages => throw new NotSupportedException();
    public DbSet<TenantSequence> TenantSequences => throw new NotSupportedException();
    public DbSet<ProjectionCheckpoint> ProjectionCheckpoints => throw new NotSupportedException();
    public DbSet<ChannelMembership> ChannelMemberships => Set<ChannelMembership>();
    public DbSet<ChannelCommunityStanding> ChannelCommunityStandings =>
        throw new NotSupportedException();
    public DbSet<ActionDefinition> ActionDefinitions => throw new NotSupportedException();
    public DbSet<ChannelActionOverride> ChannelActionOverrides => throw new NotSupportedException();
    public DbSet<PermitGrant> PermitGrants => throw new NotSupportedException();
    public DbSet<IamPermission> IamPermissions => throw new NotSupportedException();
    public DbSet<IamRole> IamRoles => throw new NotSupportedException();
    public DbSet<IamRolePermission> IamRolePermissions => throw new NotSupportedException();
    public DbSet<IamPrincipal> IamPrincipals => throw new NotSupportedException();
    public DbSet<IamRoleAssignment> IamRoleAssignments => throw new NotSupportedException();
    public DbSet<SecurityNotice> SecurityNotices => Set<SecurityNotice>();
    public DbSet<IamAuditLog> IamAuditLogs => throw new NotSupportedException();
    public DbSet<CurrencyConfig> CurrencyConfigs => throw new NotSupportedException();
    public DbSet<EarningRule> EarningRules => throw new NotSupportedException();
    public DbSet<CurrencyAccount> CurrencyAccounts => throw new NotSupportedException();
    public DbSet<CurrencyLedgerEntry> CurrencyLedgerEntries => throw new NotSupportedException();
    public DbSet<CatalogItem> CatalogItems => throw new NotSupportedException();
    public DbSet<CatalogPurchase> CatalogPurchases => throw new NotSupportedException();
    public DbSet<GameConfig> GameConfigs => throw new NotSupportedException();
    public DbSet<GamePlay> GamePlays => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Marketplace.Entities.InstalledBundle> InstalledBundles =>
        throw new NotSupportedException();
    public DbSet<PlatformContentDefinition> PlatformContentDefinitions =>
        throw new NotSupportedException();
    public DbSet<PlatformContentVersion> PlatformContentVersions =>
        throw new NotSupportedException();
    public DbSet<PlatformContentPublishJob> PlatformContentPublishJobs =>
        throw new NotSupportedException();
    public DbSet<PlatformAudioAsset> PlatformAudioAssets => throw new NotSupportedException();
    public DbSet<GameSession> GameSessions => throw new NotSupportedException();
    public DbSet<ViewerAgeConsent> ViewerAgeConsents => throw new NotSupportedException();
    public DbSet<SavingsJar> SavingsJars => throw new NotSupportedException();
    public DbSet<SavingsJarMembership> SavingsJarMemberships => throw new NotSupportedException();
    public DbSet<JarContribution> JarContributions => throw new NotSupportedException();
    public DbSet<LeaderboardConfig> LeaderboardConfigs => throw new NotSupportedException();
    public DbSet<LeaderboardOptOut> LeaderboardOptOuts => throw new NotSupportedException();
    public DbSet<LeaderboardSnapshot> LeaderboardSnapshots => throw new NotSupportedException();
    public DbSet<BillingTier> BillingTiers => throw new NotSupportedException();
    public DbSet<TierLimit> TierLimits => throw new NotSupportedException();
    public DbSet<PricedUnit> PricedUnits => throw new NotSupportedException();
    public DbSet<Subscription> Subscriptions => throw new NotSupportedException();
    public DbSet<Invoice> Invoices => throw new NotSupportedException();
    public DbSet<UsageRecord> UsageRecords => throw new NotSupportedException();
    public DbSet<FoundersBadge> FoundersBadges => throw new NotSupportedException();
    public DbSet<InviteCode> InviteCodes => throw new NotSupportedException();
    public DbSet<FederationPeer> FederationPeers => throw new NotSupportedException();
    public DbSet<FederationPeerKey> FederationPeerKeys => throw new NotSupportedException();
    public DbSet<ChannelFederationOptIn> ChannelFederationOptIns =>
        throw new NotSupportedException();
    public DbSet<OutboundWebhookDelivery> OutboundWebhookDeliveries =>
        throw new NotSupportedException();
    public DbSet<InboundWebhookEndpoint> InboundWebhookEndpoints =>
        throw new NotSupportedException();
    public DbSet<HttpEgressAllowlist> HttpEgressAllowlists => throw new NotSupportedException();
    public DbSet<ViewerProfile> ViewerProfiles => throw new NotSupportedException();
    public DbSet<WatchSession> WatchSessions => throw new NotSupportedException();
    public DbSet<MessageActivityDaily> MessageActivityDailies => throw new NotSupportedException();
    public DbSet<ViewerEngagementDaily> ViewerEngagementDailies =>
        throw new NotSupportedException();
    public DbSet<ChannelAnalyticsDaily> ChannelAnalyticsDailies =>
        throw new NotSupportedException();
    public DbSet<ChannelChatterDay> ChannelChatterDays => throw new NotSupportedException();
    public DbSet<FeatureFlag> FeatureFlags => throw new NotSupportedException();
    public DbSet<FeatureFlagOverride> FeatureFlagOverrides => throw new NotSupportedException();
    public DbSet<CodeScript> CodeScripts => Set<CodeScript>();
    public DbSet<CodeScriptVersion> CodeScriptVersions => throw new NotSupportedException();
    public DbSet<SoundClip> SoundClips => throw new NotSupportedException();
    public DbSet<ChannelAudioMix> ChannelAudioMixes => throw new NotSupportedException();
    public DbSet<NomNomzBot.Domain.Assets.Entities.ChannelAsset> ChannelAssets =>
        throw new NotSupportedException();
    public DbSet<CustomDataSource> CustomDataSources => throw new NotSupportedException();
}
