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
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Configurations;
using NomNomzBot.Infrastructure.Platform.Persistence.Extensions;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A focused <see cref="IApplicationDbContext"/> over only the few entities the Api controller/authorization
/// tests read — platform <see cref="Configuration"/> rows (the Discord client credentials),
/// <see cref="Channel"/>, <see cref="DiscordGuildConnection"/>, and the six Plane-C IAM tables (so the
/// platform-IAM handler tests run the REAL <c>PlatformIamService</c> against a seeded store) — on the EF Core
/// SQLite harness. Everything else throws, since these tests never reach it. The
/// <c>DiscordGuildConnection</c> soft-delete global filter is applied so the "non-deleted connection" read
/// semantics match production.
/// </summary>
internal sealed class ApiTestDbContext : DbContext, IApplicationDbContext
{
    // One private, non-shared in-memory SQLite connection per context instance — a REAL relational
    // database (S-API-TESTS-INMEMORY; the EF InMemory provider is retired here because it ignores unique
    // indexes, FK constraints and query translation, so it green-lights writes the real database rejects).
    // Opened by New(), closed by this context's own Dispose/DisposeAsync overrides.
    private readonly SqliteConnection _connection;

    private ApiTestDbContext(
        DbContextOptions<ApiTestDbContext> options,
        SqliteConnection connection
    )
        : base(options) => _connection = connection;

    public static ApiTestDbContext New()
    {
        SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        ApiTestDbContext db = new(
            new DbContextOptionsBuilder<ApiTestDbContext>().UseSqlite(connection).Options,
            connection
        );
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

    public DbSet<Domain.Platform.Entities.Configuration> Configurations =>
        Set<Domain.Platform.Entities.Configuration>();
    public DbSet<Channel> Channels => Set<Channel>();
    public DbSet<TenantLimitOverride> TenantLimitOverrides => throw new NotSupportedException();
    public DbSet<EntitlementGrant> EntitlementGrants => throw new NotSupportedException();
    public DbSet<PlatformConnection> PlatformConnections => Set<PlatformConnection>();
    public DbSet<Redemption> Redemptions => Set<Redemption>();
    public DbSet<RedemptionTimer> RedemptionTimers => throw new NotSupportedException();
    public DbSet<ChatTrigger> ChatTriggers => throw new NotSupportedException();
    public DbSet<VoiceTrigger> VoiceTriggers => throw new NotSupportedException();
    public DbSet<VoiceTranscriptSegment> VoiceTranscriptSegments =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ChannelModerationStanding> ChannelModerationStandings =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ChannelLowTrustStatus> ChannelLowTrustStatuses =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.SharedBanSettings> SharedBanSettings =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.SharedBanTrustedChannel> SharedBanTrustedChannels =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.NetworkNukeBatch> NetworkNukeBatches =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.MassBanBatch> MassBanBatches =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ModeratorMassBanOptIn> ModeratorMassBanOptIns =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.NetworkBlock> NetworkBlocks =>
        Set<Domain.Moderation.Entities.NetworkBlock>();
    public DbSet<Domain.Moderation.Entities.UserModerationHistory> UserModerationHistories =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ModerationHistoryEntry> ModerationHistoryEntries =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.UserTrustScore> UserTrustScores =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ModerationEscalationPolicy> ModerationEscalationPolicies =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ModerationEscalationState> ModerationEscalationStates =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ChatFilter> ChatFilters =>
        throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ModerationQueueItem> ModerationQueueItems =>
        throw new NotSupportedException();
    public DbSet<Domain.Notifications.Entities.ActionRequiredDismissal> ActionRequiredDismissals =>
        throw new NotSupportedException();
    public DbSet<Domain.Trust.Entities.TrustPolicy> TrustPolicies =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.SpamDefensePolicy> SpamDefensePolicies =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.SpamDetection> SpamDetections =>
        Set<Domain.Moderation.Entities.SpamDetection>();

    public DbSet<Domain.Moderation.Entities.SpamCampaignRecord> SpamCampaigns =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.FollowBotBlock> FollowBotBlocks =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.RaidAssessment> RaidAssessments =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.LockdownWindowRecord> LockdownWindows =>
        throw new NotSupportedException();

    public DbSet<Domain.Moderation.Entities.SpamSignature> SpamSignatures =>
        throw new NotSupportedException();
    public DbSet<Domain.Community.Entities.ChatPoll> ChatPolls => throw new NotSupportedException();
    public DbSet<Domain.Community.Entities.ChatPollVote> ChatPollVotes =>
        throw new NotSupportedException();
    public DbSet<DiscordGuildConnection> DiscordGuildConnections => Set<DiscordGuildConnection>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Domain.Platform.Entities.Configuration>().HasKey(e => e.Id);
        b.Entity<Domain.Platform.Entities.Configuration>().Ignore(e => e.Channel);

        b.Entity<Channel>().HasKey(e => e.Id);
        b.Entity<Channel>()
            .Ignore(e => e.Tags)
            .Ignore(e => e.ContentLabels)
            .Ignore(e => e.User)
            .Ignore(e => e.Moderators)
            .Ignore(e => e.Streams)
            .Ignore(e => e.Events);

        b.Entity<Domain.Stream.Entities.ShoutoutOverride>().HasKey(e => e.Id);

        b.Entity<IntegrationConnection>().HasKey(e => e.Id);
        b.Entity<IntegrationConnection>().Ignore(e => e.Channel).Ignore(e => e.Tokens);

        b.Entity<UserIdentity>().HasKey(e => e.Id);
        b.Entity<UserIdentity>().Ignore(e => e.User).Ignore(e => e.Connection);

        b.Entity<ChannelEvent>().HasKey(e => e.Id);
        b.Entity<ChannelEvent>().Ignore(e => e.Channel).Ignore(e => e.User);

        b.Entity<SavingsJar>().HasKey(e => e.Id);
        b.Entity<SavingsJar>().HasQueryFilter(e => e.DeletedAt == null);
        b.Entity<SavingsJarMembership>().HasKey(e => e.Id);
        b.Entity<SavingsJarMembership>().HasQueryFilter(e => e.DeletedAt == null);

        b.Entity<DiscordGuildConnection>().HasKey(e => e.Id);
        b.Entity<DiscordGuildConnection>().Ignore(e => e.Channel);
        b.Entity<DiscordGuildConnection>().HasQueryFilter(e => e.DeletedAt == null);

        // Widgets — the test-event route reads them to report which subscribing widgets the event could
        // actually reach.
        b.Entity<Widget>().HasKey(e => e.Id);
        // Settings/EventSubscriptions are value-converted collections in production; these tests only read
        // EventSubscriptions, so map that one and drop Settings rather than reproduce its converter.
        b.Entity<Widget>().Ignore(e => e.Channel).Ignore(e => e.Settings);
        b.Entity<Widget>()
            .Property(e => e.EventSubscriptions)
            .HasConversion(
                v => string.Join(',', v),
                v =>
                    v.Length == 0
                        ? new List<string>()
                        : v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList()
            );

        // The gallery row a widget came from: the test-event route reads its NaturalKey to pick the
        // widget's own samples. Its two collections are value-converted in production and unread here.
        b.Entity<WidgetGalleryItem>().HasKey(e => e.Id);
        b.Entity<WidgetGalleryItem>()
            .Ignore(e => e.DefaultSettings)
            .Ignore(e => e.DefaultEventSubscriptions);

        // Plane-C IAM tables — scalar/enum-only, so they materialize on SQLite as-is.
        b.Entity<IamPermission>().HasKey(e => e.Id);
        b.Entity<IamRole>().HasKey(e => e.Id);
        b.Entity<IamRolePermission>().HasKey(e => e.Id);
        b.Entity<IamPrincipal>().HasKey(e => e.Id);
        b.Entity<IamRoleAssignment>().HasKey(e => e.Id);
        b.Entity<IamAuditLog>().HasKey(e => e.Id);

        // Management memberships — the channel list lazily grants Moderator from the caller's Twitch mod list.
        b.Entity<ChannelMembership>().HasKey(e => e.Id);

        // The rest of what the real RoleResolver, PermitService and action gate read.
        b.Entity<ChannelCommunityStanding>().HasKey(e => e.Id);
        b.Entity<ActionDefinition>().HasKey(e => e.Id);
        b.Entity<ChannelActionOverride>().HasKey(e => e.Id);
        b.Entity<PermitGrant>().HasKey(e => e.Id);
        b.Entity<Domain.Moderation.Entities.NetworkBlock>().HasKey(e => e.Id);

        // The admin channel diagnostics read: a channel's pipeline runs and the name of its billing tier.
        b.Entity<PipelineExecution>().HasKey(e => e.Id);
        b.Entity<PipelineExecution>().Ignore(e => e.Pipeline);
        b.Entity<BillingTier>().HasKey(e => e.Id);

        // ...and its TTS clips (the diagnostics tts section).
        b.Entity<TtsUsageRecord>().HasKey(e => e.Id);

        // ...and its EventSub subscription rows (the diagnostics eventsub section); the Condition dictionary
        // is a value-converted column in production and is not read here.
        b.Entity<EventSubSubscription>().HasKey(e => e.Id);
        b.Entity<EventSubSubscription>().Ignore(e => e.Condition);

        // ...and its Discord dispatches and spam detections (the diagnostics dispatch and moderation sections).
        b.Entity<DiscordNotificationDispatch>().HasKey(e => e.Id);
        b.Entity<DiscordNotificationDispatch>()
            .Ignore(e => e.Channel)
            .Ignore(e => e.NotificationConfig);
        b.Entity<Domain.Moderation.Entities.SpamDetection>().HasKey(e => e.Id);

        // The store: the catalog endpoint tests run the real CatalogService.
        b.ApplyConfiguration(new CatalogItemConfiguration());
        b.ApplyConfiguration(new CatalogPurchaseConfiguration());

        // EF discovers entity types from the DbSet<T> property declarations regardless of the throwing getter
        // bodies; ignore every entity these tests do not exercise so the model stays minimal + provider-agnostic.
        foreach (Type entity in UnmappedEntities)
            b.Ignore(entity);

        b.ApplySqliteCompatibility();
    }

    private static readonly HashSet<Type> Mapped =
    [
        typeof(Domain.Platform.Entities.Configuration),
        typeof(Channel),
        typeof(ChannelEvent),
        typeof(Domain.Stream.Entities.ShoutoutOverride),
        typeof(DiscordGuildConnection),
        typeof(SavingsJar),
        typeof(SavingsJarMembership),
        typeof(Widget),
        typeof(WidgetGalleryItem),
        typeof(RenderedAlertCapture),
        typeof(IamPermission),
        typeof(IamRole),
        typeof(IamRolePermission),
        typeof(IamPrincipal),
        typeof(IamRoleAssignment),
        typeof(IamAuditLog),
        typeof(ChannelMembership),
        typeof(ChannelCommunityStanding),
        typeof(ActionDefinition),
        typeof(ChannelActionOverride),
        typeof(PermitGrant),
        typeof(Domain.Moderation.Entities.NetworkBlock),
        typeof(PipelineExecution),
        typeof(Pipeline),
        typeof(User),
        typeof(UserIdentity),
        typeof(BillingTier),
        typeof(TtsUsageRecord),
        typeof(EventSubSubscription),
        typeof(DiscordNotificationDispatch),
        typeof(Domain.Moderation.Entities.SpamDetection),
        typeof(IntegrationConnection),
        typeof(CatalogItem),
        typeof(CatalogPurchase),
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
    public DbSet<User> Users => Set<User>();
    public DbSet<UserIdentity> UserIdentities => Set<UserIdentity>();
    public DbSet<ConsentRecord> ConsentRecords => throw new NotSupportedException();
    public DbSet<ErasureRequest> ErasureRequests => throw new NotSupportedException();
    public DbSet<ChannelModerator> ChannelModerators => throw new NotSupportedException();
    public DbSet<Service> Services => throw new NotSupportedException();
    public DbSet<Command> Commands => throw new NotSupportedException();
    public DbSet<Reward> Rewards => throw new NotSupportedException();
    public DbSet<Quote> Quotes => throw new NotSupportedException();
    public DbSet<Domain.Music.Entities.BlockedTrack> BlockedTracks =>
        throw new NotSupportedException();
    public DbSet<Domain.PickLists.Entities.PickList> PickLists => throw new NotSupportedException();
    public DbSet<Widget> Widgets => Set<Widget>();
    public DbSet<WidgetVersion> WidgetVersions => throw new NotSupportedException();
    public DbSet<WidgetGalleryItem> WidgetGalleryItems => Set<WidgetGalleryItem>();
    public DbSet<WidgetGallerySubmissionEvent> WidgetGallerySubmissionEvents =>
        throw new NotSupportedException();
    public DbSet<RenderedAlertCapture> RenderedAlertCaptures => Set<RenderedAlertCapture>();
    public DbSet<AlertQueueEntry> AlertQueueEntries => Set<AlertQueueEntry>();
    public DbSet<EventSubSubscription> EventSubSubscriptions => Set<EventSubSubscription>();
    public DbSet<EventSubConduit> EventSubConduits => throw new NotSupportedException();
    public DbSet<EventSubConduitShard> EventSubConduitShards => throw new NotSupportedException();
    public DbSet<IdempotencyKey> IdempotencyKeys => throw new NotSupportedException();
    public DbSet<ChatMessage> ChatMessages => throw new NotSupportedException();
    public DbSet<FavoriteEmote> FavoriteEmotes => throw new NotSupportedException();
    public DbSet<ChatterAssignedColor> ChatterAssignedColors => throw new NotSupportedException();
    public DbSet<YouTubeLiveChatBan> YouTubeLiveChatBans => throw new NotSupportedException();
    public DbSet<Domain.Giveaways.Entities.Giveaway> Giveaways => throw new NotSupportedException();
    public DbSet<Domain.Giveaways.Entities.GiveawayEntry> GiveawayEntries =>
        throw new NotSupportedException();
    public DbSet<Domain.Giveaways.Entities.GiveawayWinner> GiveawayWinners =>
        throw new NotSupportedException();
    public DbSet<Domain.Giveaways.Entities.GiveawayCodePool> GiveawayCodePools =>
        throw new NotSupportedException();
    public DbSet<Domain.Giveaways.Entities.GiveawayCode> GiveawayCodes =>
        throw new NotSupportedException();
    public DbSet<ChannelEvent> ChannelEvents => Set<ChannelEvent>();
    public DbSet<Domain.Stream.Entities.Stream> Streams => throw new NotSupportedException();
    public DbSet<Domain.Stream.Entities.StreamRecap> StreamRecaps =>
        throw new NotSupportedException();
    public DbSet<Storage> Storages => throw new NotSupportedException();
    public DbSet<Domain.Platform.Entities.Record> Records => throw new NotSupportedException();
    public DbSet<Permission> Permissions => throw new NotSupportedException();
    public DbSet<ChannelFeature> ChannelFeatures => throw new NotSupportedException();
    public DbSet<ChannelBotAuthorization> ChannelBotAuthorizations =>
        throw new NotSupportedException();
    public DbSet<BotAccount> BotAccounts => throw new NotSupportedException();
    public DbSet<AuthSession> AuthSessions => throw new NotSupportedException();
    public DbSet<RefreshToken> RefreshTokens => throw new NotSupportedException();
    public DbSet<IpcDevModeKey> IpcDevModeKeys => throw new NotSupportedException();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<IntegrationToken> IntegrationTokens => throw new NotSupportedException();
    public DbSet<CryptoKey> CryptoKeys => throw new NotSupportedException();
    public DbSet<KeyUsageBinding> KeyUsageBindings => throw new NotSupportedException();
    public DbSet<EventSubjectKey> EventSubjectKeys => throw new NotSupportedException();
    public DbSet<DiscordNotificationConfig> DiscordNotificationConfigs =>
        throw new NotSupportedException();
    public DbSet<DiscordNotificationRole> DiscordNotificationRoles =>
        throw new NotSupportedException();
    public DbSet<DiscordMemberOptIn> DiscordMemberOptIns => throw new NotSupportedException();
    public DbSet<DiscordLiveRoleConfig> DiscordLiveRoleConfigs => throw new NotSupportedException();
    public DbSet<DiscordNotificationDispatch> DiscordNotificationDispatches =>
        Set<DiscordNotificationDispatch>();
    public DbSet<ChannelSubscription> ChannelSubscriptions => throw new NotSupportedException();
    public DbSet<Domain.Vts.Entities.VtsConnection> VtsConnections =>
        Set<Domain.Vts.Entities.VtsConnection>();
    public DbSet<Domain.Obs.Entities.ObsConnection> ObsConnections =>
        Set<Domain.Obs.Entities.ObsConnection>();
    public DbSet<Domain.Automation.Entities.AutomationApiToken> AutomationApiTokens =>
        Set<Domain.Automation.Entities.AutomationApiToken>();
    public DbSet<TtsConfig> TtsConfigs => throw new NotSupportedException();
    public DbSet<TtsVoice> TtsVoices => throw new NotSupportedException();
    public DbSet<UserTtsVoice> UserTtsVoices => throw new NotSupportedException();
    public DbSet<TtsUsageRecord> TtsUsageRecords => Set<TtsUsageRecord>();
    public DbSet<TtsCacheEntry> TtsCacheEntries => throw new NotSupportedException();
    public DbSet<TtsLexiconEntry> TtsLexiconEntries => throw new NotSupportedException();
    public DbSet<TtsApprovalQueueEntry> TtsApprovalQueueEntries =>
        throw new NotSupportedException();
    public DbSet<Pronoun> Pronouns => throw new NotSupportedException();
    public DbSet<DeletionAuditLog> DeletionAuditLogs => throw new NotSupportedException();
    public DbSet<Domain.Stream.Entities.ShoutoutOverride> ShoutoutOverrides =>
        Set<Domain.Stream.Entities.ShoutoutOverride>();
    public DbSet<ComplianceAuditLog> ComplianceAuditLogs => throw new NotSupportedException();
    public DbSet<Domain.Commands.Entities.Timer> Timers => throw new NotSupportedException();
    public DbSet<EventResponse> EventResponses => throw new NotSupportedException();
    public DbSet<PlatformEventResponseDefault> PlatformEventResponseDefaults =>
        throw new NotSupportedException();
    public DbSet<PlatformBuiltinReplyDefault> PlatformBuiltinReplyDefaults =>
        throw new NotSupportedException();
    public DbSet<WatchStreak> WatchStreaks => throw new NotSupportedException();
    public DbSet<ScheduledPipelineTask> ScheduledPipelineTasks => throw new NotSupportedException();
    public DbSet<Pipeline> Pipelines => Set<Pipeline>();
    public DbSet<PipelineStep> PipelineSteps => throw new NotSupportedException();
    public DbSet<PipelineStepCondition> PipelineStepConditions => throw new NotSupportedException();
    public DbSet<PipelineTrigger> PipelineTriggers => throw new NotSupportedException();
    public DbSet<PipelineExecution> PipelineExecutions => Set<PipelineExecution>();

    public DbSet<PipelineRunState> PipelineRunStates => throw new NotSupportedException();
    public DbSet<ChannelBuiltinCommand> ChannelBuiltinCommands => throw new NotSupportedException();
    public DbSet<CommandCooldownState> CommandCooldownStates => throw new NotSupportedException();
    public DbSet<NamedCounter> NamedCounters => throw new NotSupportedException();
    public DbSet<Domain.ViewerData.Entities.ViewerDatum> ViewerData =>
        throw new NotSupportedException();
    public DbSet<Domain.Engagement.Entities.EngagementConfig> EngagementConfigs =>
        throw new NotSupportedException();
    public DbSet<Domain.Engagement.Entities.ViewerEngagementState> ViewerEngagementStates =>
        throw new NotSupportedException();
    public DbSet<Domain.MediaShare.Entities.MediaShareConfig> MediaShareConfigs =>
        throw new NotSupportedException();
    public DbSet<Domain.MediaShare.Entities.MediaShareRequest> MediaShareRequests =>
        throw new NotSupportedException();
    public DbSet<CommandUsage> CommandUsages => throw new NotSupportedException();
    public DbSet<EventJournal> EventJournals => throw new NotSupportedException();
    public DbSet<TenantSequence> TenantSequences => throw new NotSupportedException();
    public DbSet<ProjectionCheckpoint> ProjectionCheckpoints => throw new NotSupportedException();
    public DbSet<ChannelMembership> ChannelMemberships => Set<ChannelMembership>();
    public DbSet<ChannelCommunityStanding> ChannelCommunityStandings =>
        Set<ChannelCommunityStanding>();
    public DbSet<ActionDefinition> ActionDefinitions => Set<ActionDefinition>();
    public DbSet<ChannelActionOverride> ChannelActionOverrides => Set<ChannelActionOverride>();
    public DbSet<PermitGrant> PermitGrants => Set<PermitGrant>();
    public DbSet<ChannelMissingScope> ChannelMissingScopes => throw new NotSupportedException();
    public DbSet<IamPermission> IamPermissions => Set<IamPermission>();
    public DbSet<IamRole> IamRoles => Set<IamRole>();
    public DbSet<IamRolePermission> IamRolePermissions => Set<IamRolePermission>();
    public DbSet<IamPrincipal> IamPrincipals => Set<IamPrincipal>();
    public DbSet<IamRoleAssignment> IamRoleAssignments => Set<IamRoleAssignment>();
    public DbSet<SecurityNotice> SecurityNotices => throw new NotSupportedException();
    public DbSet<IamAuditLog> IamAuditLogs => Set<IamAuditLog>();
    public DbSet<CurrencyConfig> CurrencyConfigs => throw new NotSupportedException();
    public DbSet<EarningRule> EarningRules => throw new NotSupportedException();
    public DbSet<CurrencyAccount> CurrencyAccounts => throw new NotSupportedException();
    public DbSet<CurrencyLedgerEntry> CurrencyLedgerEntries => throw new NotSupportedException();
    public DbSet<CatalogItem> CatalogItems => Set<CatalogItem>();
    public DbSet<CatalogPurchase> CatalogPurchases => Set<CatalogPurchase>();
    public DbSet<GameConfig> GameConfigs => throw new NotSupportedException();
    public DbSet<GamePlay> GamePlays => throw new NotSupportedException();
    public DbSet<Domain.Marketplace.Entities.InstalledBundle> InstalledBundles =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentDefinition> PlatformContentDefinitions =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentVersion> PlatformContentVersions =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformContentPublishJob> PlatformContentPublishJobs =>
        throw new NotSupportedException();
    public DbSet<Domain.PlatformContent.Entities.PlatformAudioAsset> PlatformAudioAssets =>
        throw new NotSupportedException();
    public DbSet<GameSession> GameSessions => throw new NotSupportedException();
    public DbSet<ViewerAgeConsent> ViewerAgeConsents => throw new NotSupportedException();
    public DbSet<SavingsJar> SavingsJars => Set<SavingsJar>();
    public DbSet<SavingsJarMembership> SavingsJarMemberships => Set<SavingsJarMembership>();
    public DbSet<JarContribution> JarContributions => throw new NotSupportedException();
    public DbSet<LeaderboardConfig> LeaderboardConfigs => throw new NotSupportedException();
    public DbSet<LeaderboardOptOut> LeaderboardOptOuts => throw new NotSupportedException();
    public DbSet<LeaderboardSnapshot> LeaderboardSnapshots => throw new NotSupportedException();
    public DbSet<BillingTier> BillingTiers => Set<BillingTier>();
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
    public DbSet<OutboundWebhookEndpoint> OutboundWebhookEndpoints =>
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
    public DbSet<CodeScript> CodeScripts => throw new NotSupportedException();
    public DbSet<CodeScriptVersion> CodeScriptVersions => throw new NotSupportedException();
    public DbSet<SoundClip> SoundClips => throw new NotSupportedException();
    public DbSet<ChannelAudioMix> ChannelAudioMixes => throw new NotSupportedException();
    public DbSet<Domain.Assets.Entities.ChannelAsset> ChannelAssets =>
        throw new NotSupportedException();
    public DbSet<CustomDataSource> CustomDataSources => throw new NotSupportedException();
    public DbSet<Domain.Moderation.Entities.ViewerReport> ViewerReports =>
        throw new NotSupportedException();
    public DbSet<Domain.Supporters.Entities.SupporterConnection> SupporterConnections =>
        throw new NotSupportedException();
    public DbSet<Domain.Supporters.Entities.SupporterEvent> SupporterEvents =>
        throw new NotSupportedException();
}
