# Background workers and the run-once guard

Checked 2026-12-21 from `server/src`. A search for classes that derive from `BackgroundService` or `IHostedService` finds 58 files (M = 58). Paths are under `server/src/NomNomzBot.`.

Marks:
- guarded: the worker takes an `IRunOnceGuard` lease (`Application/Common/Interfaces/IRunOnceGuard.cs`), or stands down through `IActiveInstanceGate`, so two instances in a blue/green deploy run the job once.
- safe: needs no guard; the reason is stated.
- list only: a live connection worker. Stoney decides if it is once per deploy or once per instance. The code is left alone.
- to do: not checked yet. Owner is WP-XTR-57.

Count: guarded 23, safe 2, list only 0, to do 33. N of M done: 25 of 58 (guarded plus safe plus list only). The two folders of WP-XTR-07 (`Infrastructure/BackgroundServices`, `Infrastructure/Services`) are done: 7 of 7 files marked.

## The two folders of WP-XTR-07

- Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs: guarded (lease `webhook-delivery-drain`)
- Infrastructure/BackgroundServices/OnboardedChannelSeedBackfillService.cs: guarded (lease `onboarded-channel-seed-backfill`, since WP-XTR-07)
- Infrastructure/BackgroundServices/BotShutdownAnnouncementService.cs: safe (posts only when no successor waits)
- Infrastructure/Services/Ipc/IpcDevModeListenerService.cs: safe (per-instance local IPC)
- Infrastructure/BackgroundServices/BotLifecycleService.cs: guarded (stands down on a standby instance through `IActiveInstanceGate`; two-instance test in `BotLifecycleServiceSyncTests.cs`)
- Infrastructure/BackgroundServices/MusicStatePollingService.cs: guarded (stands down on a standby instance through `IActiveInstanceGate`; two-instance test in `MusicStatePollingServiceTests.cs`)

## Guarded (21)

- Infrastructure/Commands/Jobs/TimerService.cs
- Infrastructure/Content/Widgets/InstalledWidgetSourceUpgradeWorker.cs
- Infrastructure/EventStore/EventJournalRetentionService.cs
- Infrastructure/Moderation/Lockdown/LockdownExpiryWorker.cs
- Infrastructure/Moderation/MassBan/MassBanExecutionWorker.cs
- Infrastructure/Platform/Eventing/TwitchEventSubHostedService.cs
- Infrastructure/BackgroundServices/OnboardedChannelSeedBackfillService.cs
- Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs
- Infrastructure/CustomEvents/CustomDataSocketHostedService.cs
- Infrastructure/CustomEvents/CustomDataPollHostedService.cs
- Infrastructure/Discord/DiscordLiveRoleReconciliationHostedService.cs
- Infrastructure/Giveaways/GiveawayAutoCloseWorker.cs
- Infrastructure/Giveaways/GiveawayClaimSweepWorker.cs
- Infrastructure/Moderation/AutoModQueueExpiryWorker.cs
- Infrastructure/Platform/Pipeline/WaitForEventTimeoutSweepWorker.cs
- Infrastructure/Sound/SoundClipDurationRepairHostedService.cs
- Infrastructure/Supporters/SupporterPollHostedService.cs
- Infrastructure/Supporters/SupporterSocketHostedService.cs
- Infrastructure/Widgets/MusicPlayerMigrationHostedService.cs
- Infrastructure/EventStore/EventStoreProjectionDriver.cs
- Infrastructure/Games/LiveGameRunner.cs

## To do, WP-XTR-57 (33)

- Api/Configuration/SystemTrayHostedService.cs
- Api/Hubs/Broadcasters/AdminHubStatusPublisher.cs
- Api/Hubs/Broadcasters/ChatSafetyStatusBroadcaster.cs
- Api/Hubs/ObsBridgeRegistryHealService.cs
- Api/Hubs/Overlay/OverlayTokenSweepService.cs
- Infrastructure/Analytics/ChatterPresencePollService.cs
- Infrastructure/Chat/Jobs/ChatDecorationRefreshService.cs
- Infrastructure/Chat/Kick/KickEventSubscriptionWorker.cs
- Infrastructure/Chat/YouTube/YouTubeLiveChatPollWorker.cs
- Infrastructure/Commands/Jobs/ScheduledPipelineExpiryService.cs
- Infrastructure/Discord/Gateway/DiscordPresenceGatewayHostedService.cs
- Infrastructure/Identity/Jobs/CommunityStandingReconcileService.cs
- Infrastructure/Identity/Jobs/ManagementRoleReconcileService.cs
- Infrastructure/Identity/Jobs/TenantAccessGrantExpiryService.cs
- Infrastructure/Identity/Jobs/UserProfileHydrationService.cs
- Infrastructure/Moderation/RaidDefence/RaidWaveSweepWorker.cs
- Infrastructure/Music/MusicHeldWriteFlushHostedService.cs
- Infrastructure/Music/SongRequestQueueRestoreHostedService.cs
- Infrastructure/Obs/Transport/ObsDirectConnectionKeeper.cs
- Infrastructure/Platform/ChannelRegistry.cs
- Infrastructure/Platform/ChannelRegistryBootstrapService.cs
- Infrastructure/Platform/Deployment/MdnsAdvertiserHostedService.cs
- Infrastructure/Platform/Scheduling/IntegrationTokenBootSweepService.cs
- Infrastructure/Platform/Scheduling/TokenRefreshService.cs
- Infrastructure/Rewards/Jobs/RedemptionTimerExpiryService.cs
- Infrastructure/Stream/AdBreak/AdBreakEndWorker.cs
- Infrastructure/Stream/AdBreak/AdScheduleWorker.cs
- Infrastructure/Stream/AdBreak/AdSchedulerWorker.cs
- Infrastructure/Stream/AutoShoutout/AutoShoutoutWorker.cs
- Infrastructure/Stream/Clips/ClipDetectorWorker.cs
- Infrastructure/Stream/Jobs/StreamStatusPollingService.cs
- Infrastructure/Stream/ShoutoutQueueWorker.cs
- Infrastructure/Tts/TtsVoiceSampleWarmer.cs

## How the list was made

Search for `: BackgroundService`, `, IHostedService` and `: IHostedService` in `server/src/**/*.cs`; for each file count `IRunOnceGuard`. The guard implementations themselves (`PostgresRunOnceGuard`, `NoOpRunOnceGuard`) are not workers.

## Proof that two instances run one job once

`OnboardedChannelSeedBackfillServiceTests.Two_instances_over_one_database_backfill_each_channel_once` (Infrastructure.Tests) and `WebhookDeliveryWorkerTests` (two instances sharing one lease).
