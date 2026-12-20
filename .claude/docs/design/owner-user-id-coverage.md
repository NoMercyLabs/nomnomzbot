# Channel.OwnerUserId coverage (WP-MOD-10)

Question per use: on a channel that never signed up, the owner is a stub user with no Twitch token.
Does this use treat that stub owner as the operator who signs a platform call? Then it is "fix".
A use that reads the channel's own data, checks "is this the broadcaster", or maps the schema is "legit".

Population: `grep OwnerUserId server/src`, migrations excluded. 61 files on 2026-12-20 (the plan said 54 on 2026-12-19).

## Fix

- Infrastructure/Moderation/SpamCampaignReversalExecutor.cs - FIXED. The campaign undo signed every unban as the owner. Now signs as the acting moderator from `IActingModeratorResolverService`: the owner on a signed-up channel; on a channel that is not signed up the asking moderator, else an opted-in moderator, never the owner whatever their token (WP-MOD-10, Arc 2026-12-20). Tests: `SpamCampaignReversalExecutorTests`; the rule is proven in `ActingModeratorResolverServiceTests.An_owner_token_never_signs_spam_removal_on_a_channel_that_is_not_signed_up` and `The_asking_moderator_signs_on_a_not_signed_up_channel_whose_owner_has_a_moderator_token`.
- Infrastructure/Moderation/TrustSafetyReviewService.cs - FIXED. The overturn signed the unban as the owner. Decision (Arc, 2026-12-20): an undo is signed by the identity that made the action. The row does not store that actor, so the undo signs as the bot's acting moderator from `IActingModeratorResolverService` (the same resolver the automatic ban used): the owner on a signed-up channel, the acting moderator otherwise, never the stub owner. Tests: `TrustSafetyReviewServiceTests.Overturn_OnANotSignedUpChannel_SignsTheUnbanAsTheBotsModerator_NotTheStubOwner`, `Overturn_OnASignedUpChannel_StillSignsTheUnbanAsTheChannelOwner`, `Overturn_OnANotSignedUpChannel_WithNoBotModerator_SendsNoUnban_AndLeavesTheRow`, `Overturn_OnANotSignedUpChannelWhoseOwnerHasAModeratorToken_SignsAsTheBotsModerator` (WP-MOD-10: on a channel that is not signed up the owner never signs, whatever their token).
- Infrastructure/Moderation/PipelineModerationService.cs - FIXED. Pipeline ban, timeout and warn signed as the owner. A pipeline can run on a not-signed-up channel: the event bus gate (Platform/Eventing/EventBus.cs:72) closes only channel-ingress events, but other entry points call the engine directly, for example Commands/EventResponseTestService.cs, Commands/Jobs/TimerService.cs and Commands/ScheduledPipelineDispatcher.cs. Decision (Arc, 2026-12-20, WP-MOD-10): a moderator's "remove spam in my name" covers spam removal and its undo only, so a pipeline action signs through `IActingModeratorResolverService.ResolveOwnerAsync`: the owner when the channel is onboarded; otherwise nothing is sent and it fails `CHANNEL_NOT_SIGNED_UP`, even when the owner has a full moderator token. Tests: `PipelineModerationSignerTests` (per action, through the real resolver: not signed up with an opted-in, reading and asking moderator, with and without an owner token = nothing sent + code); `PipelineModerationLogTests` proves the signed-up channel still signs as the owner.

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
- Infrastructure/Moderation/ActingModeratorResolverService.cs - the resolver itself; the owner signs only when the channel is onboarded (signed up); on a channel that is not signed up the owner never signs, whatever their token, and the moderator paths (asking moderator, then the spam opt-ins) apply (WP-MOD-10, Arc 2026-12-20). `ResolveOwnerAsync` follows the same signed-up test and never falls back to a moderator. Tests: `ActingModeratorResolverServiceTests`.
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

Count: 3 fix (3 fixed) + 58 legit = 61. After the fixes, TrustSafetyReviewService.cs and PipelineModerationService.cs no longer name `OwnerUserId`, so a new grep finds 59 files.

## Not done here

Live proof on geennoob as Stoney_Eagle: not run in this lane (needs the browser sign-in and a running stack).
