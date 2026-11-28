# R6: routes with no permission key and not anonymous (script-generated)

Generated 2026-11-28 from `rest.json`: 66 routes in 16 controllers. Each needs a written reason ("any signed-in user", "owner-scoped by route") or a key. The check reads `policies` and `actionKeys`; an inline check in the method body would not show here, so a route may still be guarded in code. Verify each before assigning a key.

## Read so far (2 of 16 controllers)
- `AutomationData` (16 routes): the controller carries `[Authorize(AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]` (`AutomationDataController.cs:32`). The guard is an API token, not a policy key. Scope checks inside the methods: not read. Proposed reason: "token-scoped, scope list in the token". Needs the scope-to-capability join (R6).
- `Gdpr` `POST gdpr/erasure` is the one destructive route with no key. It is a self-service request by the signed-in user: not read whether the method checks the caller. Must be verified before the reason "own data only" is written.
- Attribute read of the other 15 controllers (grep of `[Authorize]`, `[AllowAnonymous]`, `[RequireAction]`, one pass, positive control: `[RequireAction("analytics:read")]` found at `AnalyticsController.cs:46`):
  - Every one has class-level `[Authorize]` (signed in), except `Pronouns` and `WidgetGallery`, which mix `[AllowAnonymous]` and `[Authorize]` per method, and `Auth` (per method), and `ViewerSelf` (class-level `[Authorize]`, no route prefix).
  - The no-key routes in them are the methods that carry only `[Authorize]` next to siblings with `[RequireAction(...)]`. Examples: 4 routes in `Analytics`, 3 in `TtsConfig`, 2 in `PlatformTemplates`, 1 each in `Roles`, `Currency`, `Community`, `Channels` (4).
  - Extractor gap found: `AnalyticsController.cs:23-28` (doc comment) and `:269` show viewer routes authorize in the method body (`authorization.AuthorizeActionAsync(...)`), "self-or-Gate-2", not by attribute. `rest.json` reads attributes only, so in-body checks show as "no key". Fix for R1: extend the extractor to find `AuthorizeActionAsync` calls and their key argument, then re-run this list. Until then, the 66 are an upper bound.
  - Result of the follow-up read: 9 `AuthorizeActionAsync` calls sit in 6 controllers (`Analytics`, `Chat`, `Currency`, `EconomyLeaderboards`, `Games`, `Users`). They use the keys `analytics:viewer:read`, `moderation:read`, `community:read` and three constants (`MoveOthersMoneyAction`, `ManageOthersConsentAction`, `ReadOthersHistoryAction`). Of the 26 channel-scoped no-key route rows left after removing `AutomationData` and `Gdpr`, 20 are `me` routes (own data) and 4 are viewer routes guarded by that in-body helper. The write route `POST platform-templates/{id}/install` has no attribute, but its service authorizes: `PlatformTemplateUpdateService.cs:103` (and `:87`) call `AuthorizeActionAsync`. So guards sit in the controller body AND in services. No unguarded route is confirmed; the keys for these routes need a source read per service. The extractor must follow service calls too, or each capability row records its key by hand from the owner service.
  - Remaining open: `GET users/{userId}` (`Users`, in-body `community:read` at `UsersController.cs:72`, likely this one), `POST channels` (onboard, any signed-in user, by design), `GET channels/directory`, `GET channels/moderated`, `GET channels/{channelId}/render-manifest`: reason not yet written.
  - Old open check, kept for the record: for the other channel-scoped ones (`channels/{channelId}/...`) whether a channel-membership filter runs when no `[RequireAction]` is present. Not read. If none runs, any signed-in user could call them for any channel: a possible security gap, to verify first, before any reason is written.
  - Self-service routes (`users/me/...`, `ViewerSelf`, `Gdpr`, `FavoriteEmotes`, `Pronouns`) fit the reason "own data only, caller id from the token". The caller check inside each method is not read.

## Analytics (4)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}` (GetViewer)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/engagement` (GetViewerEngagement)
- POST `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/opt-out` (SetViewerOptOut)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/streak` (GetViewerStreak)

## Auth (9)
- GET `auth/identities` (GetMyIdentities)
- DELETE `auth/identities/{identityId:guid}` (UnlinkIdentity)
- POST `auth/identities/{identityId:guid}/primary` (SetPrimaryIdentity)
- POST `auth/identities/{provider}/link` (StartIdentityLink)
- POST `auth/identities/{provider}/link/poll` (PollIdentityLink)
- POST `auth/impersonation/exit` (ExitImpersonation)
- POST `auth/logout` (Logout)
- POST `auth/logout/all` (LogoutAll)
- GET `auth/me` (GetCurrentUser)

## AutomationData (16)
- POST `automation/v1/chat` (SendChat)
- GET `automation/v1/commands` (ListCommands)
- GET `automation/v1/events/history` (GetEventHistory)
- GET `automation/v1/info` (GetInfo)
- POST `automation/v1/invoke` (Invoke)
- GET `automation/v1/music/devices` (GetMusicDevices)
- GET `automation/v1/music/now-playing` (GetNowPlaying)
- GET `automation/v1/music/playlists` (GetMusicPlaylists)
- GET `automation/v1/obs/inputs` (GetObsInputs)
- GET `automation/v1/obs/scene-items` (GetObsSceneItems)
- GET `automation/v1/obs/scene-transitions` (GetObsSceneTransitions)
- GET `automation/v1/obs/scenes` (GetObsScenes)
- GET `automation/v1/obs/source-filters` (GetObsSourceFilters)
- GET `automation/v1/obs/state` (GetObsState)
- GET `automation/v1/pipelines` (ListPipelines)
- POST `automation/v1/refresh` (Refresh)

## Channels (4)
- GET `channels` (ListChannels)
- POST `channels` (OnboardChannel)
- GET `channels/directory` (SearchDirectory)
- GET `channels/moderated` (GetModeratedChannels)

## Community (1)
- GET `channels/{channelId}/community/me/standing` (GetMyStanding)

## Currency (1)
- GET `channels/{channelId}/economy/accounts/me` (GetMyAccount)

## FavoriteEmotes (3)
- PUT `users/me/favorite-emotes` (Add)
- GET `users/me/favorite-emotes` (List)
- DELETE `users/me/favorite-emotes/{provider}/{emoteId}` (Remove)

## Gdpr (9)
- POST `gdpr/consents` (GrantConsent)
- GET `gdpr/consents` (ListConsents)
- DELETE `gdpr/consents/{consentType}` (WithdrawConsent)
- POST `gdpr/erasure` (RequestErasure) DESTRUCTIVE
- GET `gdpr/erasure/preview` (PreviewErasure)
- GET `gdpr/export` (ExportData)
- POST `gdpr/opt-out` (RequestOptOut)
- GET `gdpr/requests` (ListRequests)
- GET `gdpr/requests/{id:guid}` (GetRequest)

## PlatformTemplates (2)
- POST `channels/{channelId}/platform-templates/{definitionId:guid}/copies/{rowId:guid}/update` (ApplyUpdate)
- POST `channels/{channelId}/platform-templates/{definitionId:guid}/install` (Install)

## Pronouns (1)
- GET `pronouns/me` (GetMe)

## RenderManifest (1)
- GET `channels/{channelId}/render-manifest` (GetManifest)

## Roles (1)
- GET `channels/{channelId}/roles/effective/me` (EffectiveMe)

## TtsConfig (3)
- DELETE `channels/{channelId}/tts/me/voice` (ClearOwnVoice)
- GET `channels/{channelId}/tts/me/voice` (GetOwnVoice)
- PUT `channels/{channelId}/tts/me/voice` (SetOwnVoice)

## Users (5)
- GET `users/{userId}` (GetUser)
- GET `users/{userId}/channels` (GetUserChannels)
- GET `users/{userId}/profile` (GetUserProfile)
- PUT `users/{userId}/profile` (UpdateUserProfile)
- GET `users/{userId}/stats` (GetUserStats)

## ViewerSelf (5)
- GET `channels/{channelId:guid}/viewer/me` (GetMySummary)
- GET `channels/{channelId:guid}/viewer/me/commands` (GetMyCommands)
- GET `channels/{channelId:guid}/viewer/me/messages` (GetMyMessages)
- GET `channels/{channelId:guid}/viewer/me/queue` (GetMyQueue)
- GET `me/watched-channels` (GetWatchedChannels)

## WidgetGallery (1)
- POST `widget-gallery` (SubmitGalleryItem)

