# Channel.OwnerUserId coverage (WP-MOD-10)

Question per use: on a channel that never signed up, the owner is a stub user with no Twitch token.
Does this use treat that stub owner as the operator who signs a platform call? Then it is "fix".
A use that reads the channel's own data, checks "is this the broadcaster", or maps the schema is "legit".

Population: `grep OwnerUserId server/src`, migrations excluded. 61 files on 2026-12-20 (the plan said 54 on 2026-12-19).

## Fix

- Infrastructure/Moderation/SpamCampaignReversalExecutor.cs - FIXED. The campaign undo signed every unban as the owner. Now signs as the acting moderator from `IActingModeratorResolverService`. Test: `SpamCampaignReversalExecutorTests`.
- Infrastructure/Moderation/TrustSafetyReviewService.cs:245 - LEFT. Overturn signs the unban as the owner. On a not-signed-up channel it fails with REVERSAL_FAILED. The resolver reads the request's own moderator role; a platform operator has none, so the fix needs a decision on whose name signs.
- Infrastructure/Moderation/PipelineModerationService.cs:173 - LEFT. Pipeline ban, timeout and warn sign as the owner. Only matters if a pipeline runs on a not-signed-up channel; the bot is silent there (rule of 2026-11-18). Needs a check of that path before a change.

## Legit (reads the managed channel's own data, a broadcaster check, or schema)

- Api/Controllers/V1/ChatIdentityController.cs - only the owner changes their own chat color.
- Api/Controllers/V1/DashboardController.cs - live platforms of this channel's owner, read by channel id.
- Api/Controllers/V1/WidgetTestEventController.cs - the channel's own name and avatar on a sample.
- Api/Hubs/ChatHistoryMapper.cs - the channel's own time zone.
- Api/Middleware/TenantResolutionMiddleware.cs - comment.
- Application/Identity/Dtos/PlatformAdminDtos.cs - DTO field.
- Application/Identity/Services/IChannelAccessService.cs - doc comment.
- Domain/Identity/Entities/Channel.cs - the column.
- Domain/Identity/Events/AuthEvents.cs - event field.
- Infrastructure/BackgroundServices/OnboardedChannelSeedBackfillService.cs - onboarded channels only.
- Infrastructure/Billing/EntitlementGrantService.cs - billing belongs to the owner.
- Infrastructure/Billing/InviteCodeService.cs - the user's own onboarded channel.
- Infrastructure/Billing/UsageMeteringService.cs - billing belongs to the owner.
- Infrastructure/Chat/Kick/KickEventSubscriptionWorker.cs - the owner's own linked platform.
- Infrastructure/Chat/YouTube/YouTubeLiveChatPollWorker.cs - the owner's own linked platform.
- Infrastructure/Chat/YouTube/YouTubeOfflineSendNotifier.cs - notice to the owner of their own channel.
- Infrastructure/Chat/YouTube/YouTubeSuperStickerAssetResolver.cs - the owner's own YouTube connection.
- Infrastructure/Commands/OwnerActionService.cs - an owner-only action by design.
- Infrastructure/Content/Identity/ChannelOnboardingBackfillSeeder.cs - onboarding seed.
- Infrastructure/Dashboard/Replay/ShoutoutReplayPresenter.cs - TTS attribution, the bot voice speaks.
- Infrastructure/Discord/DiscordChannelLinks.cs - the owner's own Discord link.
- Infrastructure/Giveaways/GiveawayService.cs - the broadcaster cannot win their own giveaway.
- Infrastructure/Identity/AdminSupportService.cs - admin lookup of a user's channel.
- Infrastructure/Identity/AuthService.cs - sign-in creates or finds the user's own channel.
- Infrastructure/Identity/ChannelAccessService.cs - the caller's own tenant; dashboard users include moderators and members.
- Infrastructure/Identity/ChannelService.cs - own channel; the channel list marks broadcaster or moderator.
- Infrastructure/Identity/EventHandlers/OwnerProfileSeedOnOnboardingHandler.cs - onboarding seed.
- Infrastructure/Identity/ImpersonationTokenMinter.cs - the target's own channel.
- Infrastructure/Identity/MembershipService.cs - broadcaster is not a grantable role.
- Infrastructure/Identity/PermissionService.cs - broadcaster check.
- Infrastructure/Identity/Persistence/ChannelConfiguration.cs - EF mapping.
- Infrastructure/Identity/Persistence/UserConfiguration.cs - EF mapping.
- Infrastructure/Identity/PlatformAdminService.cs - admin list of users and their channels.
- Infrastructure/Identity/PlatformChannelProvisioner.cs - the owner's own platform channels.
- Infrastructure/Identity/RoleResolver.cs - grants Moderator on a not-signed-up channel; broadcaster check.
- Infrastructure/Identity/TenantMemberDirectoryService.cs - the owner listed in the member directory.
- Infrastructure/Identity/UserIdentityService.cs - method name only.
- Infrastructure/Identity/UserService.cs - the user's own channel.
- Infrastructure/Integrations/IntegrationOAuthService.cs - the owner's Kick sign-in, shown on the connections page.
- Infrastructure/Moderation/ActingModeratorResolverService.cs - the resolver itself; owner only when onboarded.
- Infrastructure/Moderation/EventHandlers/HeatThresholdAutoTimeoutHandler.cs - the broadcaster is immune.
- Infrastructure/Moderation/MassBan/MassBanChannelPlanner.cs - the operator's own channel is left out.
- Infrastructure/Moderation/MassBan/MassBanConsentService.cs - the operator's own channel needs no consent.
- Infrastructure/Moderation/NetworkBlockService.cs - the target's own channel.
- Infrastructure/Moderation/OperatorModeratedSenders.cs - the streamer's own moderated list; no token means fallback.
- Infrastructure/Moderation/ProtectedAccounts.cs - the broadcaster is protected.
- Infrastructure/Music/AbsentRequesterSweep.cs - the broadcaster never leaves the queue.
- Infrastructure/Notifications/Sources/MassBanFailureSource.cs - batches of this channel or run by its owner.
- Infrastructure/Platform/ConfigOwner.cs - the owner's Twitch channel holds shared config.
- Infrastructure/Platform/Eventing/EventResponseExecutor.cs - "is the viewer the broadcaster".
- Infrastructure/Platform/Templating/Helpers/Emotes/DbEmoteChatSource.cs - the owner's own emotes.
- Infrastructure/Platform/Templating/Helpers/Emotes/EmoteData.cs - the owner's own emotes.
- Infrastructure/Platform/Templating/Helpers/Emotes/IEmoteChatSource.cs - interface method.
- Infrastructure/Platform/Templating/Helpers/Platforms/DbPlatformDirectory.cs - the owner's own platforms.
- Infrastructure/Rewards/RewardService.cs - the channel's broadcaster type (affiliate or partner).
- Infrastructure/Services/Analytics/ChannelAnalyticsService.cs - the streamer's own runs are left out.
- Infrastructure/Services/Viewer/ViewerSelfService.cs - channels the caller does not own.
- Infrastructure/Stream/ShoutoutSender.cs - TTS attribution, the bot voice speaks.

Count: 3 fix (1 fixed, 2 left) + 58 legit = 61.

## Not done here

Live proof on geennoob as Stoney_Eagle: not run in this lane (needs the browser sign-in and a running stack).
