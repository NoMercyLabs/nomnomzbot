# Background workers and the run-once guard

Checked 2026-12-22 from `server/src`. A search for classes that derive from `BackgroundService` or `IHostedService` finds 63 files (M = 63). Paths are under `server/src/NomNomzBot.`.

Marks:
- guarded: the worker takes an `IRunOnceGuard` lease (`Application/Common/Interfaces/IRunOnceGuard.cs`), or stands down through `IActiveInstanceGate` (`Application/Common/Interfaces/IActiveInstanceGate.cs`), so two instances in a blue/green deploy run the job once.
- safe: needs no guard; the reason is stated.
- list only: a live connection worker. Stoney decides if it is once per deploy or once per instance. The code is left alone.

Count: guarded 47, safe 15, list only 2, to do 0. N of M done: 64 of 64.

The check `BackgroundWorkerListTests` (Infrastructure.Tests) fails when a worker file is not on this list, when a section count is wrong, and when a guarded worker names neither the gate nor the lease. A new worker is added to the right section below, with its reason.

## Guarded (48)

- Infrastructure/BackgroundServices/BotLifecycleService.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/BackgroundServices/EarningHistoryBackfillService.cs: waits for the hand-over (`IActiveInstanceGate`), then lease `earning-history-backfill` (`IRunOnceGuard`)
- Infrastructure/BackgroundServices/GameWinChanceBackfillService.cs: lease `game-win-chance-backfill` (`IRunOnceGuard`)
- Infrastructure/BackgroundServices/MusicStatePollingService.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/BackgroundServices/OnboardedChannelSeedBackfillService.cs: lease `onboarded-channel-seed-backfill`
- Infrastructure/BackgroundServices/WatchTimeEarningWorker.cs: lease `watch-time-earning` (`IRunOnceGuard`)
- Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs: lease `webhook-delivery-drain`
- Infrastructure/Chat/Kick/KickEventSubscriptionWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Chat/YouTube/YouTubeLiveChatPollWorker.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Analytics/ChatterPresencePollService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Commands/Jobs/ScheduledPipelineExpiryService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Commands/Jobs/TimerService.cs: lease (`IRunOnceGuard`)
- Infrastructure/Content/Widgets/InstalledWidgetSourceUpgradeWorker.cs: lease (`IRunOnceGuard`)
- Infrastructure/CustomEvents/CustomDataPollHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/CustomEvents/CustomDataSocketHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/Discord/DiscordLiveRoleReconciliationHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/EventStore/EventJournalRetentionService.cs: lease (`IRunOnceGuard`)
- Infrastructure/EventStore/EventStoreProjectionDriver.cs: lease (`IRunOnceGuard`)
- Infrastructure/Games/LiveGameRunner.cs: lease (`IRunOnceGuard`)
- Infrastructure/Giveaways/GiveawayAutoCloseWorker.cs: lease (`IRunOnceGuard`)
- Infrastructure/Giveaways/GiveawayClaimSweepWorker.cs: lease (`IRunOnceGuard`)
- Infrastructure/Identity/Jobs/ChannelPurgeWorker.cs: lease `channel-purge` (`IRunOnceGuard`); each channel is also claimed by a guarded update inside its transaction
- Infrastructure/Identity/Jobs/CommunityStandingReconcileService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Identity/Jobs/ManagementRoleReconcileService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Identity/Jobs/UserProfileHydrationService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Moderation/AutoModQueueExpiryWorker.cs: lease (`IRunOnceGuard`)
- Infrastructure/Moderation/Lockdown/LockdownExpiryWorker.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Moderation/MassBan/MassBanExecutionWorker.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Moderation/MassBan/SharedBanListRetentionWorker.cs: lease `shared-ban-list-retention` (`IRunOnceGuard`)
- Infrastructure/Moderation/RaidDefence/RaidWaveSweepWorker.cs: a standby sweep does nothing (`IActiveInstanceGate`)
- Infrastructure/Music/MusicHeldWriteFlushHostedService.cs: waits until the instance is active before it sends (`IActiveInstanceGate`)
- Infrastructure/Platform/Eventing/TwitchEventSubHostedService.cs: is the gate itself (`IActiveInstanceGate`)
- Infrastructure/Platform/Pipeline/WaitForEventTimeoutSweepWorker.cs: lease (`IRunOnceGuard`)
- Infrastructure/Platform/Scheduling/IntegrationTokenBootSweepService.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Platform/Scheduling/TokenRefreshService.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Rewards/Jobs/RedemptionTimerExpiryService.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Sound/SoundClipDurationRepairHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/Stream/AdBreak/AdBreakEndWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Stream/AdBreak/AdScheduleWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Stream/AdBreak/AdSchedulerWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Stream/AutoShoutout/AutoShoutoutWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Stream/Clips/ClipDetectorWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Stream/Jobs/StreamStatusPollingService.cs: stands down on a standby instance (`IActiveInstanceGate`)
- Infrastructure/Stream/ShoutoutQueueWorker.cs: a standby tick does nothing (`IActiveInstanceGate`)
- Infrastructure/Supporters/SupporterPollHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/Supporters/SupporterSocketHostedService.cs: lease (`IRunOnceGuard`)
- Infrastructure/Tts/TtsApprovalExpiryWorker.cs: lease `tts-approval-expiry` (`IRunOnceGuard`); the row is closed before the refund, so a line is refunded once
- Infrastructure/Widgets/MusicPlayerMigrationHostedService.cs: lease (`IRunOnceGuard`)

## Safe (17)

- Api/Configuration/SystemTrayHostedService.cs: the tray icon of this one process on this one desktop
- Api/Hubs/Broadcasters/AdminHubStatusPublisher.cs: pushes only to the hub connections of its own node
- Api/Hubs/Broadcasters/ChatSafetyStatusBroadcaster.cs: reads this node's meters and pushes to this node's connections
- Api/Hubs/ObsBridgeRegistryHealService.cs: lists only this node's live bridges, and listing one twice changes nothing
- Api/Hubs/Access/ConnectionSweepService.cs: ends only the connections of its own node
- Infrastructure/BackgroundServices/BotShutdownAnnouncementService.cs: posts only when no successor waits
- Infrastructure/BackgroundServices/LinkedChannelWalletCheckService.cs: only counts and writes one log line per start; a second run changes nothing
- Infrastructure/Chat/Jobs/ChatDecorationRefreshService.cs: warms the cache of its own process
- Infrastructure/Platform/Eventing/DetachedWork.cs: starts nothing by itself; it only waits for the work of its own process at a stop
- Infrastructure/Identity/Jobs/TenantAccessGrantExpiryService.cs: sets a revoke time that is the same on every run
- Infrastructure/Music/SongRequestQueueRestoreHostedService.cs: refills the queue in the memory of its own process
- Infrastructure/Platform/ChannelRegistry.cs: the channel cache of its own process, evicted by its own timer
- Infrastructure/Platform/ChannelRegistryBootstrapService.cs: fills the channel cache of its own process
- Infrastructure/Platform/Deployment/MdnsAdvertiserHostedService.cs: self-host only; announces the port of its own process on the LAN
- Infrastructure/Services/Ipc/IpcDevModeListenerService.cs: per-instance local IPC
- Infrastructure/Tts/TtsVoiceSampleWarmer.cs: makes a sample only when none is stored, with a free provider; a double run costs one more free clip
- Infrastructure/Twitch/WebApi/TwitchWebRecheckService.cs: runs only the read-only probe of a broken capability; a second probe in the same minute reads the same answer and sets the same state

## List only (2)

- Infrastructure/Discord/Gateway/DiscordPresenceGatewayHostedService.cs: a live gateway connection; one per instance or one per deploy is Stoney's call
- Infrastructure/Obs/Transport/ObsDirectConnectionKeeper.cs: a live connection to the streamer's OBS; one per instance or one per deploy is Stoney's call

## How the list was made

Search for `: BackgroundService`, `, IHostedService` and `: IHostedService` in `server/src/**/*.cs`; the check does the same search. The guard implementations themselves (`PostgresRunOnceGuard`, `NoOpRunOnceGuard`) are not workers.

## Proof that two instances run one job once

`OnboardedChannelSeedBackfillServiceTests.Two_instances_over_one_database_backfill_each_channel_once` (Infrastructure.Tests), `WebhookDeliveryWorkerTests` (two instances sharing one lease), and `WorkerStandbyGateTests` (a standby colour does no work in a tick; the active colour does).
