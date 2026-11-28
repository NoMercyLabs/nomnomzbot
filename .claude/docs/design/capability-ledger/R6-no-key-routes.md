# R6: routes with no permission key and not anonymous (script-generated)

Generated 2026-11-28 from `rest.json`: 66 routes in 16 controllers. Each needs a written reason ("any signed-in user", "owner-scoped by route") or a key. The check reads `policies` and `actionKeys`; an inline check in the method body would not show here, so a route may still be guarded in code. Verify each before assigning a key.

## Read so far (2 of 16 controllers)
- `AutomationData` (16 routes): the controller carries `[Authorize(AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]` (`AutomationDataController.cs:32`). The guard is an API token, not a policy key. Scope checks inside the methods: not read. Proposed reason: "token-scoped, scope list in the token". Needs the scope-to-capability join (R6).
- `Gdpr` `POST gdpr/erasure` is the one destructive route with no key. It is a self-service request by the signed-in user: not read whether the method checks the caller. Must be verified before the reason "own data only" is written.
- The other 14 controllers: not read.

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

