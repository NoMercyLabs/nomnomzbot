// nnz.d.ts — generated from the NomNomzBot Event Catalog (dev-platform.md §2). DO NOT EDIT.
// context: widget
// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

/** THE canonical chat fact — published for every chat message the bot ingests on any platform: Twitch (EventSub channel.chat.message) and YouTube (Live Chat poller); Provider names the source. This is the HOT PATH event — handlers must be fast, and Twitch-only consumers (command replies, auto-mod enforcement, pronouns, decoration) gate on Provider. */
interface NnzChatMessageReceived {
  /** The unique id of this chat message. */
  messageId: string;
  /** The platform this message arrived on — Platform key (the vocabulary shared with Channel.Provider / UserIdentity.Provider). Defaults to Twitch, the dominant source. */
  provider: string;
  /** The id of the channel owner on the platform the message came from (a Twitch user id is a number as text). */
  twitchBroadcasterId: string;
  /** The id of the viewer who wrote the message on that platform (a Twitch user id is a number as text). */
  userId: string;
  /** The name of the viewer as shown in chat. */
  userDisplayName: string;
  /** The login name of the viewer, in lowercase. */
  userLogin: string;
  /** Raw plain-text content (concatenation of all fragment texts). */
  message: string;
  /** Structured fragments from EventSub: text, emote, cheermote, mention. Enables inline emote rendering, colored mentions, animated cheermotes. */
  fragments: NnzChatMessageFragment[];
  /** User's chat color as #RRGGBB hex (or null if unset). */
  colorHex?: string | null;
  /** Message type from EventSub: "text" | "channel_points_highlighted" | "channel_points_sub_only" | "user_intro" | "power_ups_message_effect" | "power_ups_gigantified_emote" */
  messageType: string;
  /** The Message Effect Power-up bought with this message, from EventSub channel_points_animation_id (for example "simmer", "rainbow-eclipse", "cosmic-abyss"). Kept as Twitch sends it; null when none. */
  animationId?: string | null;
  /** Parsed badges with their set ID, badge ID, and info field. */
  badges: NnzChatBadge[];
  /** True when the viewer is a subscriber of the channel. */
  isSubscriber: boolean;
  /** True when the viewer is a VIP of the channel. */
  isVip: boolean;
  /** True when Twitch's artist-badge is on the message: the channel named the chatter an artist. */
  isArtist: boolean;
  /** True when the viewer is a moderator of the channel. */
  isModerator: boolean;
  /** True when the viewer is the channel owner. */
  isBroadcaster: boolean;
  /** True when YouTube marks the author's channel as verified (authorDetails.isVerified); false on every other platform. */
  isYouTubeChannelVerified: boolean;
  /** Bits cheered in this message, or 0. */
  bits: number;
  /** If this is a reply, the parent message ID. */
  replyParentMessageId?: string | null;
  /** If this is a reply, the first message ID in its thread. */
  replyThreadParentMessageId?: string | null;
  /** The parent reply message text (for display in the UI thread). */
  replyParentMessageBody?: string | null;
  /** Display name of the user being replied to. */
  replyParentUserName?: string | null;
  /** Login of the user being replied to; Twitch prefixes a reply's text with "@" plus this or the display name. */
  replyParentUserLogin?: string | null;
  /** Platform id of the user being replied to; an erasure finds their quoted words by it. Null when the platform does not send it. */
  replyParentUserId?: string | null;
  /** Display name of the user who started the reply thread (Twitch thread_user_name). For a reply to the bot's own answer, this is the viewer the bot answered. */
  replyThreadUserName?: string | null;
  /** The Twitch id of the channel the line came from in shared chat. Empty when it came from this channel. */
  sourceChannelId?: string | null;
  /** The name of the channel the line came from in shared chat. Empty when it came from this channel. */
  sourceChannelName?: string | null;
  /** The badges the chatter wears in the channel they typed in (Twitch source_badges), for display only. Null when the line was typed here. Never a source for a role, identity or community read: Badges is. */
  sourceBadges?: NnzChatBadge[] | null;
  /** Set by the chat filter when it removed this line (delete or hold). Handlers that run later, such as the command handler, read it and do nothing with a removed line, so the bot never echoes it. */
  wasFiltered: boolean;
}

/** Published when a channel's stream goes offline (EventSub stream.offline). */
interface NnzChannelOffline {
  /** The platform the channel went offline on: twitch or kick. */
  provider: string;
  /** The name of the channel owner as shown in chat. */
  broadcasterDisplayName: string;
  /** How long the stream ran, from the moment the channel went live to this offline signal. Neither Twitch nor Kick sends a duration, so it is computed from the channel's recorded go-live time. It is zero when that time is unknown, for example when the stream started while the bot was down and no live check has run yet. */
  streamDuration: string;
  /** When the stream that just ended went live: the stream's own identity, the same instant the matching StartedAt carried. Null when the go-live time is unknown. */
  streamStartedAt?: string | null;
}

/** Published when a channel's stream goes online (EventSub stream.online). */
interface NnzChannelOnline {
  /** The platform the channel went live on: twitch or kick. */
  provider: string;
  /** The name of the channel owner as shown in chat. */
  broadcasterDisplayName: string;
  /** The title of the stream when it started. */
  streamTitle: string;
  /** The name of the game or category when the stream started. */
  gameName: string;
  /** When the stream started, in UTC time. */
  startedAt: string;
}

/** AvatarUrl/Pronouns/CommunityStanding are additive hub-broadcast-layer enrichment (IHubUserEnricher) — null when the viewer has no internal User row yet, no avatar/pronouns on file, or no recorded standing in this channel. Provider, here and on the alerts below, is the platform the viewer id belongs to: two people can have the same id on two platforms. Null means Twitch. */
interface NnzFollowAlertDto {
  userId: string;
  displayName: string;
  login: string;
  followedAt?: string | null;
  avatarUrl?: string | null;
  pronouns?: string | null;
  communityStanding?: string | null;
  provider?: string | null;
  /** The name of the viewer, as shown in chat. */
  user: string;
}

interface NnzSubscriptionAlertDto {
  userId: string;
  displayName: string;
  tier: string;
  provider?: string | null;
  /** The name of the viewer, as shown in chat. */
  user: string;
}

interface NnzResubAlertDto {
  userId: string;
  displayName: string;
  tier: string;
  months: number;
  streak: number;
  message?: string | null;
  provider?: string | null;
  /** The name of the viewer, as shown in chat. */
  user: string;
}

interface NnzGiftSubAlertDto {
  gifterId?: string | null;
  gifterDisplayName: string;
  tier: string;
  count: number;
  anonymous: boolean;
  provider?: string | null;
  /** The name of the viewer who gave the Twitch subs. */
  user: string;
  /** How many Twitch subs were given. */
  amount: number;
}

interface NnzCheerAlertDto {
  userId?: string | null;
  displayName: string;
  bits: number;
  message: string;
  anonymous: boolean;
  imageUrl?: string | null;
  provider?: string | null;
  /** The name of the viewer, as shown in chat. */
  user: string;
  /** How many bits were cheered. */
  amount: number;
  /** The viewer opted out of the leaderboards. A widget that ranks viewers leaves this cheer out. */
  leaderboardHidden: boolean;
  /** What a YouTube Super Chat or Super Sticker cost, as YouTube shows it ("$5.00"). Null for bits and Kicks. */
  amountDisplay?: string | null;
}

interface NnzRaidAlertDto {
  fromUserId: string;
  fromDisplayName: string;
  fromLogin: string;
  viewerCount: number;
  /** The name of the channel that raids. */
  user: string;
  /** How many viewers come along with the raid. */
  viewers: number;
}

/** The answer to stream-stats: the stream window plus one named property per requested metric key. A metric that was not requested (or has nothing to show, such as the peak of a stream that never recorded one) is omitted. A new metric adds a property here and a class implementing IStreamMetric; never an endpoint. */
interface NnzStreamStatsDto {
  /** The stream these numbers belong to. */
  stream: NnzStreamStatsWindowDto;
  /** Who streamed: the channel's display name and profile picture, for headers and watermarks. */
  channel?: NnzStreamStatsChannelDto | null;
  /** Seconds from the start of the stream to its end (or to now while live). */
  duration?: number | null;
  /** The highest viewer count the stream recorded. */
  peakViewers?: number | null;
  /** New followers during the stream. */
  followers?: number | null;
  /** Display names of the viewers who followed during the stream, oldest first. */
  newFollowers?: string[] | null;
  /** The newest follower of the whole stream; only the template helpers read it. */
  latestFollower?: string | null;
  /** Subscriptions during the stream: new, resubscribed, gifted and the total. */
  subs?: NnzStreamStatsSubsDto | null;
  /** Gifters by gift count; anonymous gifts are merged as "Anonymous". */
  gifters?: NnzStreamStatsNamedCountDto[] | null;
  /** Viewers who subscribed or resubscribed themselves (gift recipients excluded), in order. */
  selfSubs?: string[] | null;
  /** How many people SelfSubs counts before its list is cut; template helpers only. */
  selfSubCount?: number | null;
  /** Total bits and the top cheerers (count = bits). */
  bits?: NnzStreamStatsRankedDto | null;
  /** Raids that arrived during the stream: who raided and with how many viewers. */
  raidsIn?: NnzStreamStatsRaidDto[] | null;
  /** How many raids arrived before RaidsIn is cut; template helpers only. */
  raidCount?: number | null;
  /** Every raiding channel once, biggest raid first; template helpers only. */
  raiders?: string[] | null;
  /** The hype trains that ended during the stream. Absent when there was none. */
  hypeTrain?: NnzStreamStatsHypeTrainDto | null;
  /** Redemption total and the top reward titles. */
  redemptions?: NnzStreamStatsRankedDto | null;
  /** Song request total and the top requesters; never song titles. */
  songRequesters?: NnzStreamStatsRankedDto | null;
  /** Chat message count and the number of different chatters. */
  chat?: NnzStreamStatsChatDto | null;
  /** The chatters with the most messages. */
  topChatters?: NnzStreamStatsNamedCountDto[] | null;
  /** Commands run in the window and the most-used ones. */
  commandsRun?: NnzStreamStatsRankedDto | null;
}

/** What the shoutout_clip widget plays: the raw clip data, formatted by the widget at display. */
interface NnzShoutoutClipPayload {
  clipId: string;
  title: string;
  creatorName: string;
  broadcasterName: string;
  embedUrl: string;
  durationSeconds: number;
}

/** TargetDisplayName/TargetAvatarUrl/TargetPronouns/ TargetCommunityStanding are additive hub-broadcast-layer enrichment (IHubUserEnricher) for the moderated viewer — null when unavailable. ModeratorDisplayName comes straight off the originating domain event's own ModeratorDisplayName field (moderator_user_name on Twitch ingests) — no extra lookup. Timestamp is the originating event's OccurredAt. BroadcasterId is the channel the action happened in, so a client that watches several channels marks only that channel's lines; blank on payloads built without a channel (widget test samples). TargetPlatform is the platform TargetUserId belongs to; null means Twitch. */
interface NnzModActionDto {
  action: string;
  moderatorId: string;
  targetUserId: string;
  reason?: string | null;
  durationSeconds?: number | null;
  targetDisplayName?: string | null;
  targetAvatarUrl?: string | null;
  targetPronouns?: string | null;
  targetCommunityStanding?: string | null;
  moderatorDisplayName?: string | null;
  timestamp: string;
  broadcasterId: string;
  targetPlatform?: string | null;
}

/** Rich chat message DTO sent to dashboard/overlay clients via SignalR. Includes structured fragments for inline emote, mention, and cheermote rendering; field names match the frontend ChatMessagePayload type exactly. Message is the raw plain-text fallback for clients that don't render fragments; Fragments are the structured text/emote/cheermote/mention pieces; UserType is the derived role (broadcaster | moderator | vip | subscriber | viewer); Color is the user's chat color (#RRGGBB); MessageType is text | channel_points_highlighted | channel_points_sub_only | user_intro; AvatarUrl and Pronouns are additive hub-broadcast-layer enrichment (IHubUserEnricher), null when unavailable. */
interface NnzDashboardChatMessageDto {
  id: string;
  channelId: string;
  userId: string;
  displayName: string;
  username: string;
  message: string;
  fragments: NnzChatFragmentDto[];
  userType: string;
  isSubscriber: boolean;
  isVip: boolean;
  isModerator: boolean;
  isBroadcaster: boolean;
  isCheer: boolean;
  isCommand: boolean;
  badges: NnzChatBadgeDto[];
  bitsAmount: number;
  color?: string | null;
  messageType: string;
  replyToMessageId?: string | null;
  replyParentMessageBody?: string | null;
  replyParentUserName?: string | null;
  timestamp: string;
  replyThreadParentMessageId?: string | null;
  avatarUrl?: string | null;
  pronouns?: string | null;
  provider: string;
  paint?: NnzChatPaintDto | null;
  isArtist: boolean;
  overlayLine?: NnzOverlayLineDto | null;
  hints?: NnzChatHintsDto | null;
  kind: string;
  noticeType?: string | null;
  systemText?: string | null;
  announcementColor?: string | null;
  sourceChannelId?: string | null;
  sourceChannelName?: string | null;
  subTier?: string | null;
  cumulativeMonths?: number | null;
  giftCount?: number | null;
  raidViewerCount?: number | null;
  recipientUserId?: string | null;
  recipientDisplayName?: string | null;
  heldStatus?: string | null;
  removed?: string | null;
  sourceBadges?: NnzChatBadgeDto[] | null;
  sourceChannelAvatarUrl?: string | null;
  animationId?: string | null;
  botReplyKind?: string | null;
  answersMessageId?: string | null;
  commandOutcome?: NnzCommandOutcomeDto | null;
  event?: NnzChatEventDto | null;
  redemption?: NnzChatRedemptionDto | null;
}

interface NnzChatClearedDto {
  clearedByUserId: string;
  keepsMessages: boolean;
}

interface NnzMessageDeletedDto {
  messageId: string;
  deletedByUserId: string;
  targetUserId: string;
  deletedByDisplayName: string;
}

/** Every message of one viewer was removed. TargetPlatform is the platform TargetUserId belongs to; null means Twitch. */
interface NnzUserMessagesClearedDto {
  targetUserId: string;
  targetUserDisplayName: string;
  targetUserLogin: string;
  targetPlatform?: string | null;
}

/** Pushed to every overlay connection for the channel when moderation removes the content's source — a deleted message (SourceMessageId) or everything from one author (AuthorUserId, timeout/ban/nuke). AuthorUserId is the platform-native author id — the same id a widget already attached to what it rendered — not a resolved local user id. AuthorPlatform is the platform that id belongs to: two people can have the same id on two platforms. Null means Twitch. */
interface NnzRetractPayload {
  broadcasterId: string;
  sourceMessageId?: string | null;
  authorUserId?: string | null;
  reason: string;
  authorPlatform?: string | null;
}

/** ChatMessageEnriched: the link preview resolved for a chat message after it was shown. */
interface NnzChatMessageEnrichedWidgetPayload {
  messageId: string;
  linkUrl?: string | null;
  title?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  provider?: string | null;
  userDisplayName?: string | null;
  userLogin?: string | null;
}

interface NnzHypeTrainBeganAlertDto {
  hypeTrainId: string;
  level: number;
  total: number;
  progress: number;
  goal: number;
  topContributions: NnzHypeTrainContributionDto[];
  expiresAt: string;
}

interface NnzHypeTrainProgressAlertDto {
  hypeTrainId: string;
  level: number;
  total: number;
  progress: number;
  goal: number;
  topContributions: NnzHypeTrainContributionDto[];
  expiresAt: string;
}

interface NnzHypeTrainEndedAlertDto {
  hypeTrainId: string;
  level: number;
  total: number;
  topContributions: NnzHypeTrainContributionDto[];
  endedAt: string;
}

interface NnzPollBeganAlertDto {
  pollId: string;
  title: string;
  choices: NnzPollChoiceDto[];
  durationSeconds: number;
  endsAt: string;
}

interface NnzPollProgressAlertDto {
  pollId: string;
  title: string;
  choices: NnzPollChoiceDto[];
  endsAt: string;
}

interface NnzPollEndedAlertDto {
  pollId: string;
  title: string;
  status: string;
  choices: NnzPollChoiceDto[];
  winningChoiceId?: string | null;
}

interface NnzPredictionBeganAlertDto {
  predictionId: string;
  title: string;
  outcomes: NnzPredictionOutcomeDto[];
  windowSeconds: number;
  locksAt: string;
}

interface NnzPredictionProgressAlertDto {
  predictionId: string;
  title: string;
  outcomes: NnzPredictionOutcomeDto[];
  locksAt: string;
}

interface NnzPredictionLockedAlertDto {
  predictionId: string;
  title: string;
  outcomes: NnzPredictionOutcomeDto[];
}

interface NnzPredictionEndedAlertDto {
  predictionId: string;
  title: string;
  status: string;
  outcomes: NnzPredictionOutcomeDto[];
  winningOutcomeId?: string | null;
}

/** AvatarUrl/Pronouns/CommunityStanding are additive hub-broadcast-layer enrichment (IHubUserEnricher) for the redeeming viewer — null when unavailable. */
interface NnzRewardRedeemedDto {
  broadcasterId: string;
  rewardId: string;
  rewardTitle: string;
  redemptionId: string;
  userId: string;
  userDisplayName: string;
  cost: number;
  userInput?: string | null;
  timestamp: string;
  avatarUrl?: string | null;
  pronouns?: string | null;
  communityStanding?: string | null;
  eventId?: string | null;
  userColor?: string | null;
}

/** Shared shape for moderator and VIP role grants/revocations (identical fields on all four events). AvatarUrl/Pronouns/CommunityStanding are additive hub-broadcast-layer enrichment (IHubUserEnricher). */
interface NnzRoleChangedAlertDto {
  userId: string;
  userDisplayName: string;
  userLogin: string;
  avatarUrl?: string | null;
  pronouns?: string | null;
  communityStanding?: string | null;
}

interface NnzShoutoutSentAlertDto {
  toUserId: string;
  toDisplayName: string;
}

/** AvatarUrl/Pronouns/CommunityStanding are additive hub-broadcast-layer enrichment (IHubUserEnricher), keyed off the shouting-out broadcaster's Twitch id — usually null since that broadcaster is rarely also a recorded viewer of this channel. */
interface NnzShoutoutReceivedAlertDto {
  fromBroadcasterId: string;
  fromBroadcasterDisplayName: string;
  fromBroadcasterLogin: string;
  viewerCount: number;
  avatarUrl?: string | null;
  pronouns?: string | null;
  communityStanding?: string | null;
}

/** sr_queue: the whole song-request queue, in play order. */
interface NnzSrQueueWidgetPayload {
  items: NnzSongRequestQueueSnapshotItem[];
}

/** media_share_command: what the server tells the media-share player to do. Command is one of load | play | pause | stop | seek | volume; the item fields (RequestId … DurationSeconds) are set only for load, PositionSeconds for seek, Volume for volume (0-100). */
interface NnzMediaShareCommandWidgetPayload {
  command: string;
  requestId?: string | null;
  sourceType?: string | null;
  mediaRef?: string | null;
  sourceUrl?: string | null;
  title?: string | null;
  durationSeconds?: number | null;
  positionSeconds?: number | null;
  volume?: number | null;
}

/** now_playing: the standing music snapshot. RequestedBy is null when the streamer started the track themselves. */
interface NnzNowPlayingWidgetPayload {
  isPlaying: boolean;
  track?: string | null;
  artist?: string | null;
  artUrl?: string | null;
  provider?: string | null;
  trackUri?: string | null;
  durationMs: number;
  progressMs: number;
  observedAt: string;
  requestedBy?: string | null;
  requestedByColor?: string | null;
}

/** The wire form of the one now-playing shape (music-playback-determinism.md section 2.1), pushed as the hub event music.nowPlaying. Engine is "spotify" or "youtube"; every other field is filled the same way for both engines. State is the camelCase director state: idle, starting, playing, pausedByOwner or blocked. */
interface NnzNowPlayingShapeDto {
  engine: string;
  itemId?: string | null;
  title: string;
  artists: string[];
  albumArtUrl?: string | null;
  durationMs: number;
  progressMs: number;
  isPlaying: boolean;
  requestedBy?: string | null;
  volume: number;
  muted: boolean;
  state: string;
  blockedReason?: string | null;
}

/** ad_schedule: the channel's ad schedule, sent on every poll while live (times are UTC, null when none). */
interface NnzAdScheduleWidgetPayload {
  nextAdAt?: string | null;
  lastAdAt?: string | null;
  durationSeconds: number;
  prerollFreeTimeSeconds: number;
  snoozeCount: number;
  snoozeRefreshAt?: string | null;
  timeUntilNextAdSeconds?: number | null;
}

/** ad_upcoming: an ad is near; sent once per warn threshold (300, 120, 60, 30 and 10 seconds) for each next-ad slot. */
interface NnzAdUpcomingWidgetPayload {
  secondsUntilAd: number;
  thresholdSeconds: number;
  durationSeconds: number;
  nextAdAt: string;
}

/** youtube.play: the overlay player loads and plays this video now. Start and end, in seconds, are the music section of the video; null means the video plays whole. */
interface NnzYouTubePlayWidgetPayload {
  videoId: string;
  trackUri: string;
  startSeconds?: number | null;
  endSeconds?: number | null;
}

/** youtube.pause / youtube.resume / youtube.stop: the overlay player pauses, resumes or stops (and reports ENDED); no fields. */
interface NnzYouTubeTransportWidgetPayload {
}

/** youtube.seek: the overlay player jumps to this position, in milliseconds, in the video it plays. */
interface NnzYouTubeSeekWidgetPayload {
  positionMs: number;
}

/** youtube.volume: the overlay player plays at this volume (0-100) from now on, for this video and the ones after it. With fadeMs above 0 the player ramps to it over that time; a fade to 0 holds the silence until the next video and leaves the level the streamer set. */
interface NnzYouTubeVolumeWidgetPayload {
  percent: number;
  fadeMs: number;
}

/** track_saved_changed: the current track was liked or unliked. */
interface NnzTrackSavedWidgetPayload {
  trackUri: string;
  track?: string | null;
  artist?: string | null;
  isSaved: boolean;
}

/** tts_speak: one dispatched utterance. User is the requester's display name ("" when unknown). */
interface NnzTtsSpeakWidgetPayload {
  text: string;
  voice: string;
  user: string;
  durationMs: number;
  audioUrl?: string | null;
}

/** stage_effect: one effect for the stage widget to play. Text is plain text the widget sets through a text node, never markup. Intensity and Color are null when the caller left them out, and the widget then uses its own channel settings. */
interface NnzStageEffectPayload {
  preset: string;
  text?: string | null;
  durationMs: number;
  intensity?: number | null;
  color?: string | null;
}

/** media_pop_show: one picture or clip for the media pop widget to show. Kind is image or video. X, Y, Width and Height are pixels of the browser source, counted from its top left corner; a null value means the widget's own setting decides. Fit is contain, cover or fill. Animation is pop, fade, slide_up or none. Volume is 0 to 100 and only a video uses it. */
interface NnzMediaPopPayload {
  url: string;
  kind: string;
  durationMs: number;
  x?: number | null;
  y?: number | null;
  width?: number | null;
  height?: number | null;
  fit?: string | null;
  animation?: string | null;
  volume: number;
}

/** The wire shape `goal_bar.vue`/`labels.vue`'s nnz.on('goal', ...) handlers expect: the authoritative absolute value for one metric, not a delta. */
interface NnzGoalWidgetEventPayload {
  metric: string;
  value: number;
  target: number;
  goalId?: string | null;
  description?: string | null;
}

/** The wire shape of the count widget event: the authoritative absolute total of one metric (followers or subs), sent as a seed after an overlay reload. It is not a goal, so it never moves a goal bar; labels.vue sets its running count to Value. */
interface NnzCountWidgetEventPayload {
  metric: string;
  value: number;
}

/** The real wire shape a supporter.tip/supporter.membership/supporter.merch/ supporter.charity widget event carries — every field SupporterEventReceived actually publishes, reduced to what an overlay needs (no internal ids). Amounts stay in minor units (cents) so the widget, not this payload, decides how to format them. */
interface NnzSupporterAlertPayload {
  kind: string;
  supporterDisplayName: string;
  amountMinor?: number | null;
  currency?: string | null;
  tier?: string | null;
  quantity?: number | null;
  messageText?: string | null;
  isRecurring: boolean;
  /** The name of the supporter. Follows and raids use the same field name. */
  user: string;
  /** The amount in whole money, for example 5.50. Null when there is no amount. */
  amount?: number | null;
}

/** The wire shape the Alert widget's voice_trigger card reads: word + live count + sticker image. */
interface NnzVoiceTriggerWidgetEventPayload {
  word: string;
  count: number;
  stickerImageUrl?: string | null;
  voiceTriggerId?: string | null;
}

/** The lobby opened. The drop game adds the target its widget draws. */
interface NnzGameRoundOpenFrame {
  kind: 'round_open';
  lobbySeconds: number;
  target?: number | null;
  radius?: number | null;
  /** The drop game's type, pinned by the server when the round opened: parachute (PixelPlush) or seedlingdrop (Coding Garden). A setting changed mid-round does not change it. */
  gameType?: string | null;
}

/** A player bought in. The raffle adds the pot and the entrants so far. */
interface NnzGameJoinFrame {
  kind: 'join';
  player: string;
  stake: number;
  pot?: number | null;
  entrants?: NnzGameRosterEntry[] | null;
}

/** A drop-game player landed their marker. */
interface NnzGameDropFrame {
  kind: 'drop';
  /** 1 for the first drop of the round, then counting up; one per player. */
  dropId: number;
  player: string;
  landed: number;
  /** Where the server decided the drop lands, 0 to 100. The overlay path ends exactly here. */
  landingX: number;
  distance: number;
  hit: boolean;
  /** 0 to 100: 100 on the target center, 0 at the win radius edge or beyond. */
  score: number;
  /** The 64-bit flight seed as a decimal string; the overlay draws the same sway from it everywhere. */
  seed: string;
  /** Where the item enters at the top, 0 to 100; the flight still ends on LandingX. */
  spawnX: number;
  /** The picture the viewer dropped (!drop me, an emote or an emoji) in place of the pack's payload art; null drops the pack's own art. */
  image?: NnzGameDropImage | null;
  /** The seeded landing before any bump, 0 to 100; LandingX is where the drop finally rests. */
  rawLandingX?: number | null;
  /** True when an earlier drop bumped this one away from its seeded landing. */
  bumped?: boolean | null;
  /** How long the fall lasts, in milliseconds; Path times are inside this. */
  flightMs?: number | null;
  /** The server-resolved path: spawn, the seeded landing when bumped, and the final rest. Times in ms. */
  path?: NnzGameDropWaypoint[] | null;
}

/** The round resolved. Each game adds its own summary next to results: drop the target and radius, raffle the pot and the winner. */
interface NnzGameResultsFrame {
  kind: 'results';
  results: NnzGameResultRow[];
  target?: number | null;
  radius?: number | null;
  pot?: number | null;
  winner?: string | null;
  payout?: number | null;
}

/** The round was cancelled and every stake refunded. cancelled stays on the wire for older widgets. */
interface NnzGameCancelledFrame {
  kind: 'cancelled';
  cancelled: boolean;
  reason: string;
}

/** Payload the overlay receives to start playback of a clip on its audio bus. */
interface NnzPlaySoundPayload {
  playbackUrl: string;
  volume: number;
  handle?: string | null;
  synced: boolean;
}

/** Payload the overlay receives to stop in-progress clip playback. */
interface NnzStopSoundPayload {
  handle?: string | null;
  all: boolean;
}

/** custom.<source>: one reading from a custom data source; every value arrives as text. */
interface NnzCustomDataWidgetPayload {
  fields: Record<string, string>;
}

/** A single fragment of a Twitch chat message. Corresponds to one element in the EventSub channel.chat.message `fragments[]` array. A record so the decoration pipeline can copy a fragment with with { } — a hand-written field-by-field clone silently drops whatever field was added to this type last, which is how native GIFs reached every renderer with no url and rendered as their caption text. */
interface NnzChatMessageFragment {
  /** Fragment type: "text" | "emote" | "cheermote" | "mention" | "gif" */
  type: string;
  /** The raw text of this fragment. */
  text: string;
  /** Twitch emote ID (e.g. "25" for Kappa). */
  emoteId?: string | null;
  /** The emote set this emote belongs to. */
  emoteSetId?: string | null;
  /** Channel that owns this emote (for channel-specific emotes). */
  emoteOwnerId?: string | null;
  /** Available formats for this emote: "static" | "animated". Use "animated" if available, fall back to "static". */
  emoteFormats: string[];
  /** The fully-resolved, render-ready emote for this fragment (Type == "emote"), unifying Twitch and third-party (BTTV/FFZ/7TV) emotes behind one shape — provider tag, scale-keyed urls, animated and zero-width flags (chat-decoration spec §4). Null until the decoration pipeline resolves it; the flat Twitch Emote* fields above carry the raw EventSub payload until then. Settable so a decoration adapter can enrich the fragment in place (the orchestrator seeds the pipeline with copies, not the event's own fragments). */
  emote?: NnzChatEmote | null;
  /** Cheermote prefix (e.g. "Cheer", "PogChamp"). */
  cheermotePrefix?: string | null;
  /** Number of bits in this cheermote fragment. */
  cheermoteBits?: number | null;
  /** Cheer tier (1, 2, 3, 4, or 5) — determines animation and color. */
  cheermoteTier?: number | null;
  /** The resolved cheermote image (scale-keyed urls + animated flag + tier colour), filled in place by the cheermote decoration step from the cached Helix cheermotes (chat-decoration spec §4). Null until resolved, or on a miss. */
  cheermoteImage?: NnzCheermoteImage | null;
  /** Twitch user ID of the mentioned user. */
  mentionUserId?: string | null;
  /** Login (lowercase) of the mentioned user. */
  mentionUserLogin?: string | null;
  /** Display name of the mentioned user. */
  mentionUserName?: string | null;
  /** The mentioned user's chat colour as #RRGGBB, filled in place by the mention decoration step from the per-channel colour memory (chat-decoration spec §3.1). Null until resolved, or when that user has not been seen recently. */
  mentionColorHex?: string | null;
  /** The shared url, when this fragment is a standalone link (chat-decoration spec §4). */
  linkUrl?: string | null;
  /** The OpenGraph preview for LinkUrl, filled by the (opt-in, gated) link step. Null until resolved, when previews are off, or when the page exposes no OpenGraph tags — the link still renders with its url. */
  linkPreview?: NnzLinkPreview | null;
  /** GIPHY-backed GIF id Twitch assigns this fragment (the EventSub payload's gif.id). */
  gifId?: string | null;
  /** The GIF's directly-fetchable image url (the EventSub payload's gif.url). */
  gifUrl?: string | null;
}

/** One chat badge a user wears, such as moderator or subscriber. */
interface NnzChatBadge {
  /** The badge family, for example moderator or subscriber. */
  setId: string;
  /** The version inside the family, for example the number of subscribed months. */
  id: string;
  /** Extra text for the badge, such as the exact subscribed months. Null when there is none. */
  info?: string | null;
  /** Whether this badge is Twitch's artist badge. */
  isArtist: boolean;
}

/** The window of one stream: its id, start, end, title and game. */
interface NnzStreamStatsWindowDto {
  /** The stream id. */
  id: string;
  /** When the stream started. */
  startedAt: string;
  /** When the stream ended. Null while it is live. */
  endedAt?: string | null;
  /** The stream title. */
  title?: string | null;
  /** The game or category name. */
  game?: string | null;
}

/** The channel a stream belongs to. */
interface NnzStreamStatsChannelDto {
  /** The channel display name. */
  name: string;
  /** The channel profile picture URL. Null when the platform gave none. */
  avatarUrl?: string | null;
}

/** Subscription counts of a stream. */
interface NnzStreamStatsSubsDto {
  /** First-time subscriptions. */
  new: number;
  /** Resubscriptions. */
  resub: number;
  /** Gifted subscriptions. */
  gift: number;
  /** All subscriptions together. */
  total: number;
}

/** A name with a count. */
interface NnzStreamStatsNamedCountDto {
  /** The viewer or reward name. */
  name: string;
  /** How many times it counted. */
  count: number;
}

/** A total and its top entries, ranked by count then name. */
interface NnzStreamStatsRankedDto {
  /** The total across all entries. */
  total: number;
  /** The top entries, highest first. */
  top: NnzStreamStatsNamedCountDto[];
}

/** One raid that arrived. */
interface NnzStreamStatsRaidDto {
  /** The raiding channel. */
  name: string;
  /** How many viewers came with the raid. */
  viewers: number;
}

/** The hype trains that ended during a stream. */
interface NnzStreamStatsHypeTrainDto {
  /** The highest level any hype train reached. */
  level: number;
  /** How many hype trains ended during the stream. */
  trains: number;
}

/** Chat activity of a stream. */
interface NnzStreamStatsChatDto {
  /** The number of chat messages. */
  messages: number;
  /** The number of different chatters. */
  uniqueChatters: number;
}

/** A single fragment of a chat message: text | emote | cheermote | mention | link | gif. */
interface NnzChatFragmentDto {
  type: string;
  text: string;
  emote?: NnzChatEmoteDto | null;
  cheermote?: NnzChatCheermoteDto | null;
  mention?: NnzChatMentionDto | null;
  linkUrl?: string | null;
  linkPreview?: NnzChatLinkPreviewDto | null;
  gif?: NnzChatGifDto | null;
}

/** A chat badge (subscriber, moderator, etc.) resolved to its scale-keyed image urls ("1"/"2"/"4") from the cached Helix badge sets (chat-decoration spec §3.3). Urls is empty when the badge set is not yet warmed in cache. */
interface NnzChatBadgeDto {
  setId: string;
  id: string;
  info?: string | null;
  urls: Record<string, string>;
}

/** A 7TV paint, already flattened to the CSS a widget applies directly — the wire mirror of ChatPaint (chat-decoration spec, 7TV paint theming). */
interface NnzChatPaintDto {
  id: string;
  name: string;
  backgroundImage?: string | null;
  color?: string | null;
  textShadow?: string | null;
  isImageOnly: boolean;
}

/** What a chat widget needs to draw a bot overlay line beyond its text: the viewer who asked for it (drawn as "requested by ...", like the song request card; the line is never shown under the viewer's name) and the look the channel chose. A null look value means the widget's default for that part. */
interface NnzOverlayLineDto {
  /** The display name of the viewer who triggered the reply; null when nobody did. */
  requestedBy?: string | null;
  /** A design token name (primary | success | warning | destructive); null = the widget accent. */
  highlight?: string | null;
  /** normal | large. */
  size: string;
  /** How long the line stays before it fades; null = the widget's own show time. */
  durationSeconds?: number | null;
}

/** The facts behind a chat line's hints. The client decides what each one looks like and whether it shows, so a threshold such as "account younger than N days" is never baked in here. AccountCreatedAt is an ISO 8601 UTC time, null when the platform account date is unknown. */
interface NnzChatHintsDto {
  firstEver: boolean;
  firstOfDay: boolean;
  firstOfStream: boolean;
  accountCreatedAt?: string | null;
}

/** What a command run did, drawn on the line of the chat message that asked for it. The same shape goes out live (CommandExecutedDto) and with the stored chat history, so a reload shows the same line. */
interface NnzCommandOutcomeDto {
  commandName: string;
  arguments: string;
  succeeded: boolean;
  effects: string[];
  failure?: string | null;
  pipelineName?: string | null;
  songRequest?: NnzSongRequestOutcomeDto | null;
}

/** A channel event as a chat line. Type is the live event name (follow, hype_train_begin); Amount is its headline number (bits, viewers, level, subs given, seconds of ads, goal amount). AmountDisplay is the price of a Super Chat or Super Sticker, ImageUrl the picture of the sticker. */
interface NnzChatEventDto {
  type: string;
  amount?: number | null;
  title?: string | null;
  tier?: string | null;
  months?: number | null;
  amountDisplay?: string | null;
  imageUrl?: string | null;
}

/** A redemption as a chat line. Kind is reward | automatic_reward | power_up | custom_power_up; CostUnit is channel_points | bits. */
interface NnzChatRedemptionDto {
  kind: string;
  title: string;
  cost: number;
  costUnit: string;
}

interface NnzHypeTrainContributionDto {
  userId: string;
  userLogin: string;
  userDisplayName: string;
  type: string;
  total: number;
}

interface NnzPollChoiceDto {
  id: string;
  title: string;
  votes: number;
  channelPointsVotes: number;
}

interface NnzPredictionOutcomeDto {
  id: string;
  title: string;
  channelPoints: number;
  users: number;
  color: string;
}

/** One upcoming request in the snapshot: the whole track (uri, name, artist, album, cover, length, provider) plus the request fields (requester, number, code, cost). The first five fields are the older shape and stay. */
interface NnzSongRequestQueueSnapshotItem {
  /** The song title. */
  title: string;
  /** The display name of the viewer who requested the song. */
  requestedBy: string;
  /** The song length in seconds. */
  durationSec: number;
  /** The number viewers see for this entry: the same one !queue prints and !wrongsong N reads back (1 plays next). */
  number: number;
  /** The short handle a viewer says to name this request, for example K7QM. Empty only for a snapshot made before codes existed. */
  code: string;
  /** The artist name. Empty only when the provider gave none. */
  artist: string;
  /** The album name, or null when unknown (for example a request restored after a restart). */
  album?: string | null;
  /** The cover image URL, or null when the provider has none. */
  imageUrl?: string | null;
  /** The provider URI of the track, for example spotify:track:... or a YouTube link. */
  trackUri: string;
  /** The provider the track plays from: spotify or youtube. */
  provider: string;
  /** The song length in milliseconds. */
  durationMs: number;
  /** What the request cost; 0 for a free request. */
  cost: number;
}

/** One raffle entrant. */
interface NnzGameRosterEntry {
  player: string;
  stake: number;
}

/** A dropped picture: a server-built https link, and whether it is drawn as a circle (an avatar). */
interface NnzGameDropImage {
  src: string;
  round: boolean;
}

/** One point of a drop's path: milliseconds after it entered, and the track position 0 to 100. */
interface NnzGameDropWaypoint {
  t: number;
  x: number;
}

/** One player's outcome in a GameResultsFrame. Each game fills the fields it has: drop sends landed, distance (both null when the player never dropped) and won, with no stake; raffle sends won. */
interface NnzGameResultRow {
  player: string;
  stake?: number | null;
  landed?: number | null;
  distance?: number | null;
  /** The drop game's 0 to 100 score; null when the player never dropped. */
  score?: number | null;
  won?: boolean | null;
  payout: number;
}

/** The single emote shape for EVERY provider (Twitch emotes use it too). The decorator fills Urls/Animated/ZeroWidth so the client renders any emote identically (chat-decoration spec §4). Urls is keyed by scale "1".."4"; ZeroWidth (a 7TV overlay) lets the renderer stack this emote over the preceding one and is false for the rest. SetId/OwnerId/Formats are populated for Twitch only. */
interface NnzChatEmote {
  /** The service the emote comes from, such as Twitch or 7TV. */
  provider: 'Twitch' | 'Bttv' | 'Ffz' | 'SevenTv';
  /** The emote id at that service. */
  id: string;
  /** The text a viewer types to use the emote. */
  code: string;
  /** Image links keyed by scale, from "1" (small) to "4" (large). */
  urls: Record<string, string>;
  /** True when the emote image is animated. */
  animated: boolean;
  /** True when the emote draws on top of the emote before it (a 7TV overlay). */
  zeroWidth: boolean;
  /** The Twitch emote set id. Set for Twitch emotes only. */
  setId?: string | null;
  /** The user id of the channel that owns the emote. Set for Twitch emotes only. */
  ownerId?: string | null;
  /** The image formats Twitch offers, such as static or animated. Set for Twitch emotes only. */
  formats?: string[] | null;
  /** Twitch: the Helix emote_type (such as subscriptions, follower, bitstier, globals). Third party: "channel" or "global", the set the emote came from. Null when the cache does not know it. */
  type?: string | null;
  /** The subscription tier 1, 2 or 3 of a Twitch subscription emote. Null for every other emote. */
  tier?: number | null;
  /** The owning channel (Twitch) or the uploader (7TV, BTTV, FFZ). Null when the cache does not know it. */
  owner?: NnzChatEmoteOwner | null;
  /** The artist when the provider names one apart from the owner (FFZ). Null otherwise. */
  artist?: NnzChatEmoteOwner | null;
  /** Whose emote this is for the operator who asked for the catalogue. Set by the catalogue per request; null on a cached emote and on the live feed. */
  origin?: ('Own' | 'Channel' | 'Other' | 'Global') | null;
  /** The channel the picker groups this emote under: the owning channel of a Twitch emote, or the viewed channel for a 7TV, BTTV or FFZ channel set. Null for a global emote. Set by the catalogue per request. */
  ownerChannel?: NnzChatEmoteOwner | null;
  /** Still-image links with the same scales as Urls, for a viewer who asks for reduced motion. An emote that is not animated carries the same links as Urls. Null only on an entry cached before this field existed. */
  staticUrls?: Record<string, string> | null;
}

/** A cheermote fragment resolved to its render-ready image (chat-decoration spec §4): the scale-keyed CDN urls for the tier the cheer qualified for, whether that image is animated, and the tier's colour. Null on the fragment until the cheermote step resolves it from the cached Helix cheermotes; a miss leaves it null (the client falls back to text). */
interface NnzCheermoteImage {
  /** Image links keyed by scale, from "1" (small) to "4" (large). */
  urls: Record<string, string>;
  /** True when the cheermote image is animated. */
  animated: boolean;
  /** The colour of the tier the cheer reached, as a hex colour such as #979797. */
  colorHex: string;
}

/** An OpenGraph link preview for a url shared in chat (chat-decoration spec §4): the host plus the page's og:title, og:description and og:image when present. Null on the fragment until the (opt-in, gated) link step resolves it; any missing tag is simply null — the link still renders with its url. */
interface NnzLinkPreview {
  /** The site the link points to, for example example.com. */
  host: string;
  /** The page title (og:title). Null when the page has none. */
  title?: string | null;
  /** The page description (og:description). Null when the page has none. */
  description?: string | null;
  /** The preview image link (og:image). Null when the page has none. */
  imageUrl?: string | null;
}

/** Emote fragment data — the unified, render-ready shape covering Twitch and third-party (BTTV/FFZ/7TV) emotes (chat-decoration spec §4). Urls is scale-keyed ("1"/"2"/"3"); Provider is the source network. StaticUrls holds the still image per scale for reduced motion; a non-animated emote repeats Urls. */
interface NnzChatEmoteDto {
  id: string;
  setId?: string | null;
  format: string;
  provider: string;
  urls: Record<string, string>;
  animated: boolean;
  zeroWidth: boolean;
  code: string;
  type?: string | null;
  tier?: number | null;
  owner?: NnzChatEmoteOwnerDto | null;
  artist?: NnzChatEmoteOwnerDto | null;
  staticUrls?: Record<string, string> | null;
}

/** Cheermote fragment data — the raw prefix/bits/tier plus the resolved tier image (chat-decoration spec §3.4): scale-keyed Urls, whether animated, and the tier ColorHex. The image fields are null/empty until the channel's cheermotes are warmed in cache. */
interface NnzChatCheermoteDto {
  prefix: string;
  bits: number;
  tier: number;
  urls?: Record<string, string> | null;
  animated: boolean;
  colorHex?: string | null;
}

/** Mention fragment data (@user) plus the mentioned user's last-seen chat colour as #RRGGBB (chat-decoration spec §3.1), or null when that user has not been seen recently. */
interface NnzChatMentionDto {
  userId: string;
  username: string;
  displayName: string;
  color?: string | null;
}

/** OpenGraph link-preview data (chat-decoration spec §3.5); fields are null when the page exposes no tags. */
interface NnzChatLinkPreviewDto {
  host: string;
  title?: string | null;
  description?: string | null;
  imageUrl?: string | null;
}

/** Twitch's native chat GIF fragment data (GIPHY-backed, Tier 2+ subscriber feature): the wire payload already carries a directly-fetchable url, so — unlike emotes/cheermotes/badges — there is no separate resolve step. */
interface NnzChatGifDto {
  gifId: string;
  url: string;
}

/** The track a song request queued, or the music service's refusal code. */
interface NnzSongRequestOutcomeDto {
  queued: boolean;
  refusalCode?: string | null;
  title?: string | null;
  artist?: string | null;
  provider?: string | null;
  position?: number | null;
  url?: string | null;
  imageUrl?: string | null;
}

/** Who owns an emote. For a Twitch emote this is the owning channel (platform user id, login, display name). For a 7TV, BTTV or FFZ emote it is the uploader as that provider returns it. A field the provider or cache does not have is null. */
interface NnzChatEmoteOwner {
  /** The owner id at the emote's service. */
  id?: string | null;
  /** The owner login name (lowercase), when known. */
  login?: string | null;
  /** The owner display name, when known. */
  displayName?: string | null;
  /** A public profile link for the owner, when the provider has one. */
  profileUrl?: string | null;
  /** The owner profile image link, when the platform has one (Twitch owners). */
  avatarUrl?: string | null;
}

/** Who owns an emote: the channel for a Twitch emote, the uploader for a 7TV, BTTV or FFZ emote. A field the provider or cache does not have is null. */
interface NnzChatEmoteOwnerDto {
  id?: string | null;
  login?: string | null;
  displayName?: string | null;
  profileUrl?: string | null;
}

/** The window of one stream: its id, start, end, title and game. */
interface NnzStreamWindow {
  /** The stream id. */
  id: string;
  /** When the stream started. */
  startedAt: string;
  /** When the stream ended. Null while it is live. */
  endedAt: string | null;
  /** The stream title. */
  title: string | null;
  /** The game or category name. */
  game: string | null;
}

/** A total and its top entries, ranked by count then name. */
interface NnzStreamRanked {
  /** The total across all entries. */
  total: number;
  /** The top entries, highest first. */
  top: NnzStreamNamedCount[];
}

/** A name with a count. */
interface NnzStreamNamedCount {
  /** The viewer or reward name. */
  name: string;
  /** How many times it counted. */
  count: number;
}

/** The channel a stream belongs to. */
interface NnzStreamChannel {
  /** The channel display name. */
  name: string;
  /** The channel profile picture URL. Null when the platform gave none. */
  avatarUrl: string | null;
}

/** Chat activity of a stream. */
interface NnzStreamChat {
  /** The number of chat messages. */
  messages: number;
  /** The number of different chatters. */
  uniqueChatters: number;
}

/** The hype trains that ended during a stream. */
interface NnzStreamHypeTrain {
  /** The highest level any hype train reached. */
  level: number;
  /** How many hype trains ended during the stream. */
  trains: number;
}

/** One raid that arrived. */
interface NnzStreamRaid {
  /** The raiding channel. */
  name: string;
  /** How many viewers came with the raid. */
  viewers: number;
}

/** Subscription counts of a stream. */
interface NnzStreamSubs {
  /** First-time subscriptions. */
  new: number;
  /** Resubscriptions. */
  resub: number;
  /** Gifted subscriptions. */
  gift: number;
  /** All subscriptions together. */
  total: number;
}

/** Each stream metric key and the value it returns. */
interface NnzStreamMetricMap {
  /** Total bits and the top cheerers (count = bits). */
  bits: NnzStreamRanked;
  /** Who streamed: the channel's display name and profile picture, for headers and watermarks. */
  channel?: NnzStreamChannel;
  /** Chat message count and the number of different chatters. */
  chat: NnzStreamChat;
  /** Commands run in the window and the most-used ones. */
  commandsRun: NnzStreamRanked;
  /** Seconds from the start of the stream to its end (or to now while live). */
  duration: number;
  /** New followers during the stream. */
  followers: number;
  /** Gifters by gift count; anonymous gifts are merged as "Anonymous". */
  gifters: NnzStreamNamedCount[];
  /** The hype trains that ended during the stream. Absent when there was none. */
  hypeTrain?: NnzStreamHypeTrain;
  /** Display names of the viewers who followed during the stream, oldest first. */
  newFollowers: string[];
  /** The highest viewer count the stream recorded. */
  peakViewers?: number;
  /** Raids that arrived during the stream: who raided and with how many viewers. */
  raidsIn: NnzStreamRaid[];
  /** Redemption total and the top reward titles. */
  redemptions: NnzStreamRanked;
  /** Viewers who subscribed or resubscribed themselves (gift recipients excluded), in order. */
  selfSubs: string[];
  /** Song request total and the top requesters; never song titles. */
  songRequesters: NnzStreamRanked;
  /** Subscriptions during the stream: new, resubscribed, gifted and the total. */
  subs: NnzStreamSubs;
  /** The chatters with the most messages. */
  topChatters: NnzStreamNamedCount[];
}

type NnzStreamMetricKey = keyof NnzStreamMetricMap;

/** The answer of streamStats: the stream window plus the requested metrics. An optional metric (?) is absent when it has nothing to show. */
type NnzStreamStats<K extends NnzStreamMetricKey> = Pick<NnzStreamMetricMap, K> & { stream: NnzStreamWindow };

/** What to read: the stream (the latest when left out) and the metric keys. */
interface NnzStreamStatsOptions<K extends NnzStreamMetricKey> {
  /** The stream id. Leave out for the latest stream, live or ended. */
  stream?: string;
  /** The metric keys to read. */
  metrics: readonly K[];
}


/** Every template helper name, as written in a template: {name} or {name:argument}. */
type TemplateHelperName =
  | 'ad.automatic'
  | 'ad.duration'
  | 'ad.seconds'
  | 'ad.when'
  | 'also_said'
  | 'amount'
  | 'anonymous'
  | 'args'
  | 'args.<n>'
  | 'bits'
  | 'botname'
  | 'broadcaster'
  | 'catalog.item.cost'
  | 'catalog.item.id'
  | 'catalog.item.name'
  | 'catalog.purchase.id'
  | 'channel'
  | 'channel.avatar'
  | 'channel.display'
  | 'channel.game'
  | 'channel.id'
  | 'channel.login'
  | 'channel.name'
  | 'channel.platform'
  | 'channel.title'
  | 'channel.url'
  | 'clip.creator'
  | 'clip.title'
  | 'clip.url'
  | 'cost'
  | 'count'
  | 'count.<key>'
  | 'currency'
  | 'custom.<name>.<field>'
  | 'date'
  | 'date:<source>'
  | 'date:<source>|<+/-amount><unit>'
  | 'date:<source>|diff:<date>[:<unit>]'
  | 'date:<source>|end:<unit>'
  | 'date:<source>|format:<pattern>'
  | 'date:<source>|lang:<language>'
  | 'date:<source>|next:<weekday>'
  | 'date:<source>|ordinal'
  | 'date:<source>|prev:<weekday>'
  | 'date:<source>|relative'
  | 'date:<source>|since[:<unit>]'
  | 'date:<source>|start:<unit>'
  | 'date:<source>|tz:<zone>'
  | 'date:<source>|until[:<unit>]'
  | 'duration'
  | 'engagement.daysSinceLastSeen'
  | 'engagement.months'
  | 'engagement.streak'
  | 'engagement.years'
  | 'event.<field>'
  | 'followed_at'
  | 'game'
  | 'genderedTerm'
  | 'gifter'
  | 'gifter.id'
  | 'hype_train.goal'
  | 'hype_train.id'
  | 'hype_train.level'
  | 'hype_train.total'
  | 'input'
  | 'link'
  | 'list.pick.<name>'
  | 'message'
  | 'moderator'
  | 'months'
  | 'music.favorite.artist'
  | 'music.favorite.count'
  | 'music.favorite.outcome'
  | 'music.favorite.track'
  | 'name'
  | 'object'
  | 'obs.event.<field>'
  | 'playlist_id'
  | 'poll.choices'
  | 'poll.duration'
  | 'poll.id'
  | 'poll.outcome'
  | 'poll.results'
  | 'poll.status'
  | 'poll.title'
  | 'poll.winner'
  | 'poll.winner.percentage'
  | 'poll.winner.votes'
  | 'possessive'
  | 'prediction.id'
  | 'prediction.outcomes'
  | 'prediction.status'
  | 'prediction.title'
  | 'prediction.total_points'
  | 'prediction.window'
  | 'prediction.winner'
  | 'prediction.winner.points'
  | 'prediction.winner.users'
  | 'presentTense'
  | 'provider'
  | 'random.number.<min>.<max>[.<step>]'
  | 'random.number.<n>'
  | 'random.pick.<a.b.c>'
  | 'random.user'
  | 'raw.message'
  | 'reason'
  | 'redemption.id'
  | 'reward'
  | 'reward.id'
  | 'roll.<name>'
  | 'roll.<name>.<min>.<max>[.<step>]'
  | 'roll.<name>.complement'
  | 'status'
  | 'streak'
  | 'stream.game'
  | 'stream.isLive'
  | 'stream.startedAt'
  | 'stream.thumbnail'
  | 'stream.title'
  | 'stream.uptime'
  | 'stream.url'
  | 'stream.viewers'
  | 'streamer'
  | 'subject'
  | 'supporter.amount'
  | 'supporter.currency'
  | 'supporter.kind'
  | 'supporter.message'
  | 'supporter.name'
  | 'supporter.quantity'
  | 'supporter.tier'
  | 'target'
  | 'target.avgperday'
  | 'target.botpercent'
  | 'target.commands'
  | 'target.data.<key>'
  | 'target.days'
  | 'target.displayname'
  | 'target.firstseen'
  | 'target.followAge'
  | 'target.genderedTerm'
  | 'target.id'
  | 'target.known'
  | 'target.lastmessage'
  | 'target.lastmessage.full'
  | 'target.link'
  | 'target.messages'
  | 'target.name'
  | 'target.object'
  | 'target.possessive'
  | 'target.presentTense'
  | 'target.randommessage'
  | 'target.redemptions'
  | 'target.songrequests'
  | 'target.subject'
  | 'target.tense'
  | 'target.verb:<sing|plur>'
  | 'target.watchtime'
  | 'tense'
  | 'tier'
  | 'time'
  | 'time.utc'
  | 'title'
  | 'track_name'
  | 'transform.<name>:<text>'
  | 'tts.audioconnected'
  | 'user'
  | 'user.accountAge'
  | 'user.followAge'
  | 'user.genderedTerm'
  | 'user.id'
  | 'user.lastmessage'
  | 'user.link'
  | 'user.messageCount'
  | 'user.name'
  | 'user.object'
  | 'user.possessive'
  | 'user.presentTense'
  | 'user.pronouns'
  | 'user.provider'
  | 'user.subject'
  | 'user.tense'
  | 'user.verb:<sing|plur>'
  | 'verb:<sing|plur>'
  | 'viewer.avgperday'
  | 'viewer.botpercent'
  | 'viewer.commands'
  | 'viewer.data.<key>'
  | 'viewer.days'
  | 'viewer.firstseen'
  | 'viewer.messages'
  | 'viewer.name'
  | 'viewer.redemptions'
  | 'viewer.songrequests'
  | 'viewer.watchtime'
  | 'viewers'
  | 'voice.count'
  | 'voice.sticker'
  | 'voice.word'
  | 'vts.event.<field>'
  ;

/** Each template helper name and what it gives, in one line. */
interface NnzTemplateHelperMap {
  'ad.automatic': 'Whether the ad break was automatic ("true") or requester-triggered ("false")';
  'ad.duration': 'The ad break length (e.g. "3 minutes")';
  'ad.seconds': 'The length of the coming ad break in seconds (e.g. "90")';
  'ad.when': 'When the next ad starts (e.g. "in ~3 minutes")';
  'also_said': '"They also said: ..." followed by the resub message, pre-formatted with a lead-in and quotes; empty when the resubscriber didn\'t write one';
  'amount': 'What the cheer was worth, ready to read: the bits, the Kicks, or the Super Chat money';
  'anonymous': 'Whether the sender chose to stay anonymous ("true"/"false")';
  'args': 'Everything typed after the command, as one text';
  'args.<n>': 'Command argument N (e.g. {args.1} is the first word after the command)';
  'bits': 'How many bits were cheered';
  'botname': 'The bot display name';
  'broadcaster': 'The broadcaster display name (stream.online/.offline and the Discord go-live seed alias)';
  'catalog.item.cost': 'The price the viewer paid for the store item';
  'catalog.item.id': 'The id of the store item that was bought';
  'catalog.item.name': 'The name of the store item that was bought';
  'catalog.purchase.id': 'The id of the purchase';
  'channel': 'The channel login name';
  'channel.avatar': 'The link to the streamer profile picture (Discord seed alias)';
  'channel.display': 'The channel display name';
  'channel.game': 'The stream current game/category (Discord seed alias)';
  'channel.id': 'The channel platform ID';
  'channel.login': 'The channel login name used in links (Discord seed alias)';
  'channel.name': 'The channel display name (Discord seed alias)';
  'channel.platform': 'The platform the stream runs on, for example Twitch (Discord seed alias)';
  'channel.title': 'The stream current title (Discord seed alias)';
  'channel.url': 'The link to the channel on its platform (Discord seed alias)';
  'clip.creator': 'The name of the person who made the clip (e.g. "ViewerOne")';
  'clip.title': 'The title of the new clip (e.g. "Insane clutch")';
  'clip.url': 'The link to the clip (e.g. "https://clips.twitch.tv/ExampleClip")';
  'cost': 'The channel-points reward\'s cost';
  'count': 'How many were gifted (gift subscriptions)';
  'count.<key>': 'A named counter current value (e.g. {count.deaths})';
  'currency': 'The currency code of a Super Chat; empty for a bits cheer';
  'custom.<name>.<field>': 'A field from an ingested custom data source (e.g. {custom.mysource.field})';
  'date': 'Today date';
  'date:<source>': 'A date you can calculate with and format. The source is now (channel time), utc, a date such as 2026-12-25 or 2026-12-25T20:00, or a variable that holds a date (e.g. {date:{stream.startedAt}})';
  'date:<source>|<+/-amount><unit>': 'Adds or subtracts time: y years, mo months, w weeks, d days, h hours, m minutes, s seconds. Chain them, e.g. +1y-2mo|+3d';
  'date:<source>|diff:<date>[:<unit>]': 'The difference to another date, as a total (411 days) or a breakdown (1 year, 1 month, 16 days)';
  'date:<source>|end:<unit>': 'Moves to the end of the day, week, month or year (23:59:59)';
  'date:<source>|format:<pattern>': 'Formats the date with a .NET pattern (e.g. dddd d MMMM yyyy) or a standard letter (d, D, t, T, f, F, g, G, s). Write [o] for the ordinal day';
  'date:<source>|lang:<language>': 'Uses another language for month and day names, e.g. lang:en';
  'date:<source>|next:<weekday>': 'Moves to the next weekday after the date, e.g. next:friday';
  'date:<source>|ordinal': 'The day of the month as an ordinal, e.g. 26th';
  'date:<source>|prev:<weekday>': 'Moves to the previous weekday before the date, e.g. prev:monday';
  'date:<source>|relative': 'The date as relative text, e.g. 3 days ago or 2 hours from now';
  'date:<source>|since[:<unit>]': 'Time passed since the date until now. Unit: years, months, weeks, days, hours, minutes, seconds, breakdown or human (the default)';
  'date:<source>|start:<unit>': 'Moves to the start of the day, week (Monday), month or year';
  'date:<source>|tz:<zone>': 'Shows the same moment in another time zone, e.g. tz:America/New_York';
  'date:<source>|until[:<unit>]': 'Countdown from now until the date. Unit: years, months, weeks, days, hours, minutes, seconds, breakdown or human (the default)';
  'duration': '"permanent" for a ban, a length like "10 minutes" for a timeout, or the finished stream\'s length';
  'engagement.daysSinceLastSeen': 'Days since this viewer was last seen chatting';
  'engagement.months': 'How many months this moderator has moderated the channel';
  'engagement.streak': 'The viewer\'s current watch-streak count';
  'engagement.years': 'The same anniversary in years, rounded for reading aloud';
  'event.<field>': 'A value of the event that this webhook sends (e.g. {event.type})';
  'followed_at': 'When the follow happened';
  'game': 'The stream game/category (stream.online and the Discord seed alias)';
  'genderedTerm': 'A gendered term matching the person pronouns (e.g. guy/gal)';
  'gifter': 'Who gifted the sub to this viewer ("Anonymous" when the gifter stayed anonymous)';
  'gifter.id': 'The gifter\'s platform user id; empty when the gifter stayed anonymous';
  'hype_train.goal': 'The points needed for the next level';
  'hype_train.id': 'The hype train ID';
  'hype_train.level': 'The hype train level';
  'hype_train.total': 'The total points the hype train collected';
  'input': 'The viewer\'s text input on the redemption, if any';
  'link': 'A profile link - the @mention target if present, otherwise the triggering user';
  'list.pick.<name>': 'One random entry of a random response';
  'message': 'The message attached to the event (a resub or cheer message)';
  'moderator': 'The moderator\'s display name (falls back to their ID)';
  'months': 'Cumulative months subscribed';
  'music.favorite.artist': 'The artist of the viewer’s most-requested track';
  'music.favorite.count': 'How many times the viewer has requested that track';
  'music.favorite.outcome': 'What happened: queued, none, or unavailable';
  'music.favorite.track': 'The name of the viewer’s most-requested track';
  'name': 'The name shown - the @mention target if present, otherwise the triggering user';
  'object': 'The object-case pronoun (e.g. them)';
  'obs.event.<field>': 'A field from the OBS event\'s own payload (e.g. {obs.event.sceneName})';
  'playlist_id': 'The id of the playlist the track was added to';
  'poll.choices': 'Every poll choice, separated by commas';
  'poll.duration': 'How long the poll runs, as text (e.g. "5 minutes")';
  'poll.id': 'The poll ID';
  'poll.outcome': 'How the vote went: winner, tie or no_votes';
  'poll.results': 'Every choice with its votes and share, separated by |';
  'poll.status': 'How the poll ended (completed, terminated or archived)';
  'poll.title': 'The poll question';
  'poll.winner': 'The winning choice';
  'poll.winner.percentage': 'The winning share as text, like (68%), or nothing when no one voted';
  'poll.winner.votes': 'The number of votes the winning choice got';
  'possessive': 'The possessive pronoun (e.g. their)';
  'prediction.id': 'The prediction ID';
  'prediction.outcomes': 'Every outcome, separated by commas';
  'prediction.status': 'How the prediction ended (resolved or canceled)';
  'prediction.title': 'The prediction question';
  'prediction.total_points': 'All channel points predicted so far';
  'prediction.window': 'How many seconds viewers can predict';
  'prediction.winner': 'The winning outcome, or nothing when canceled';
  'prediction.winner.points': 'The channel points predicted on the winning outcome';
  'prediction.winner.users': 'The number of viewers who predicted the winning outcome';
  'presentTense': 'The present-tense to-be form (e.g. is/are)';
  'provider': 'The platform that delivered the event (e.g. twitch or kick)';
  'random.number.<min>.<max>[.<step>]': 'A random whole number between a minimum and a maximum, with an optional step (e.g. {random.number.50.990.10})';
  'random.number.<n>': 'A random whole number from 1 up to N (e.g. {random.number.100})';
  'random.pick.<a.b.c>': 'A random pick from a dot-separated list (e.g. {random.pick.a.b.c})';
  'random.user': 'A random viewer currently in the channel';
  'raw.message': 'The raw triggering chat message (Discord pipeline seed alias)';
  'reason': 'The moderation action\'s reason, if one was given';
  'redemption.id': 'The redemption\'s unique ID';
  'reward': 'The channel-points reward\'s title';
  'reward.id': 'The channel-points reward\'s Twitch ID';
  'roll.<name>': 'The value of a named roll again, so one roll can show in many places (e.g. {roll.pct})';
  'roll.<name>.<min>.<max>[.<step>]': 'A named random roll, drawn once per message: name, minimum, maximum and an optional step (e.g. {roll.pct.60.98})';
  'roll.<name>.complement': '100 minus a named roll, for two percentages that add up to 100 (e.g. {roll.pct.complement})';
  'status': 'The stream live status (live or offline)';
  'streak': 'Consecutive months subscribed';
  'stream.game': 'The stream current game/category';
  'stream.isLive': 'Whether the stream is currently live';
  'stream.startedAt': 'The timestamp the stream went live';
  'stream.thumbnail': 'The link to the live stream preview picture, empty when the platform has none (Discord seed alias)';
  'stream.title': 'The stream current title';
  'stream.uptime': 'How long the stream has been live';
  'stream.url': 'The link to the live stream on its platform (Discord seed alias)';
  'stream.viewers': 'The current viewer count';
  'streamer': 'The channel owner display name';
  'subject': 'The subject-case pronoun (e.g. they)';
  'supporter.amount': 'The supporter amount, in major currency units (e.g. "12.34")';
  'supporter.currency': 'The supporter amount\'s currency code';
  'supporter.kind': 'The kind of supporter event (tip, membership, merch, charity)';
  'supporter.message': 'The message the supporter attached, if any';
  'supporter.name': 'The supporter\'s display name';
  'supporter.quantity': 'How many of the item the supporter gave, if applicable';
  'supporter.tier': 'The supporter\'s membership tier, if any';
  'target': 'The @mention target login name';
  'target.avgperday': 'The @mention target average chat messages per day since first seen';
  'target.botpercent': 'The @mention target share of chat messages that were commands, as a whole percent';
  'target.commands': 'The @mention target total commands used';
  'target.data.<key>': 'A per-viewer data field for the @mention target (e.g. {target.data.key})';
  'target.days': 'The @mention target whole days since first seen (at least 1 once seen)';
  'target.displayname': 'The @mention target\'s stored display name, or the typed text when the user is unknown';
  'target.firstseen': 'When the @mention target was first seen in chat';
  'target.followAge': 'How long the @mention target has followed the channel';
  'target.genderedTerm': 'A gendered term for the @mention target';
  'target.id': 'The @mention target platform ID';
  'target.known': 'Whether the @mention target matches a user the bot knows (true or false)';
  'target.lastmessage': 'The @mention target most recent chat message';
  'target.lastmessage.full': 'The @mention target most recent chat message, never cut short';
  'target.link': 'A profile link for the @mention target';
  'target.messages': 'The @mention target total chat message count';
  'target.name': 'The @mention target login name';
  'target.object': 'The object-case pronoun for the @mention target';
  'target.possessive': 'The possessive pronoun for the @mention target';
  'target.presentTense': 'The present-tense to-be form for the @mention target';
  'target.randommessage': 'A random older chat message of the @mention target, fit to quote';
  'target.redemptions': 'The @mention target total channel point redemption count';
  'target.songrequests': 'The @mention target total song request count';
  'target.subject': 'The subject-case pronoun for the @mention target';
  'target.tense': 'The live/offline-aware tense for the @mention target';
  'target.verb:<sing|plur>': 'A singular/plural verb agreeing with the @mention target (e.g. {target.verb:plays|play})';
  'target.watchtime': 'The @mention target total watch time';
  'tense': 'The live/offline-aware tense (is/was)';
  'tier': 'The subscription tier (e.g. "Tier 1")';
  'time': 'The current local time';
  'time.utc': 'The current UTC time';
  'title': 'The stream title (stream.online and the Discord seed alias)';
  'track_name': 'The name of the track that was added';
  'transform.<name>:<text>': 'Applies a text transform (upper/lower/title/reverse/etc.) to the wrapped text';
  'tts.audioconnected': 'Whether an Audio widget page is open for the channel, so TTS can be heard (true or false)';
  'user': 'The triggering user login name';
  'user.accountAge': 'How long ago the triggering user account was created';
  'user.followAge': 'How long the triggering user has followed the channel';
  'user.genderedTerm': 'A gendered term for the triggering user';
  'user.id': 'The triggering user platform ID';
  'user.lastmessage': 'The triggering user most recent chat message';
  'user.link': 'A profile link for the triggering user';
  'user.messageCount': 'The triggering user total chat message count';
  'user.name': 'The triggering user display name';
  'user.object': 'The object-case pronoun for the triggering user';
  'user.possessive': 'The possessive pronoun for the triggering user';
  'user.presentTense': 'The present-tense to-be form for the triggering user';
  'user.pronouns': 'The triggering user recorded pronouns';
  'user.provider': 'The platform the triggering user connected from (e.g. twitch)';
  'user.subject': 'The subject-case pronoun for the triggering user';
  'user.tense': 'The live/offline-aware tense for the triggering user';
  'user.verb:<sing|plur>': 'A singular/plural verb agreeing with the triggering user (e.g. {user.verb:plays|play})';
  'verb:<sing|plur>': 'A singular/plural verb agreeing with the mirrored subject (e.g. {verb:plays|play})';
  'viewer.avgperday': 'The triggering user average chat messages per day since first seen';
  'viewer.botpercent': 'The triggering user share of chat messages that were commands, as a whole percent';
  'viewer.commands': 'The triggering user total commands used';
  'viewer.data.<key>': 'A per-viewer data field for the triggering user (e.g. {viewer.data.key})';
  'viewer.days': 'The triggering user whole days since first seen (at least 1 once seen)';
  'viewer.firstseen': 'When the triggering user was first seen in chat';
  'viewer.messages': 'The triggering user total chat message count';
  'viewer.name': 'The viewer\'s display name (engagement triggers)';
  'viewer.redemptions': 'The triggering user total channel point redemption count';
  'viewer.songrequests': 'The triggering user total song request count';
  'viewer.watchtime': 'The triggering user total watch time';
  'viewers': 'The viewer count carried over by a raid';
  'voice.count': 'How many times this voice trigger has fired';
  'voice.sticker': 'The voice trigger\'s sticker image URL';
  'voice.word': 'The word the voice trigger heard';
  'vts.event.<field>': 'A field from the VTube Studio event\'s own payload (e.g. {vts.event.modelName})';
}

interface NnzEventMap {
  'chat.message': NnzChatMessageReceived;
  'stream.offline': NnzChannelOffline;
  'stream.online': NnzChannelOnline;
}

/** Any JSON value: what JSON.parse returns and JSON.stringify accepts. */
type NnzJsonValue = string | number | boolean | null | NnzJsonValue[] | { [key: string]: NnzJsonValue };
/** One value of a settings form that declares no schema: a text, number or switch, a list of texts, or a group of those. Not recursive, so Vue's reactive() can unwrap it. */
type NnzOpenSettingValue = string | number | boolean | null | string[] | { [key: string]: string | number | boolean | null | string[] };

/** The parameters of every pipeline action, keyed by action type. */
interface NnzActionParams {
  'add_quote': {
    quote_text: string;
    quoted_person?: string;
  };
  'add_viewer_note': {
    user_id: string;
    note: string;
  };
  'adjust_counter': {
    key: string;
    delta?: number;
  };
  'adjust_currency': {
    user_id: string;
    direction: 'give' | 'take';
    amount: number;
    reason?: string;
  };
  'adjust_viewer_data': {
    key: string;
    delta?: number;
    target?: string;
  };
  'announce': {
    message: string;
    color?: 'primary' | 'purple' | 'blue' | 'green' | 'orange';
  };
  'answer_held_message': {
    user_id: string;
    answer: 'approve' | 'deny';
  };
  'answer_unban_request': {
    user_id: string;
    answer: 'approve' | 'deny';
    note?: string;
  };
  'ban': {
    user_id?: string;
    reason?: string;
  };
  'break': {
  };
  'cancel_live_game': {
  };
  'cancel_raid': {
  };
  'change_pick_list': {
    list: string;
    change: 'add' | 'remove';
    entry: string;
  };
  'check_balance': {
    set_var?: string;
    min?: number;
  };
  'clear_chat': {
  };
  'clear_viewer_data': {
    key: string;
  };
  'clip_to_youtube': {
    clip: string;
    title: string;
    video_description?: string;
    privacy?: 'private' | 'unlisted' | 'public';
  };
  'close_giveaway': {
    giveaway_id?: string;
  };
  'continue': {
  };
  'create_clip': {
  };
  'create_marker': {
    note?: string;
  };
  'deduct_currency': {
    amount: number;
    reason?: string;
  };
  'delete_message': {
    message_id?: string;
  };
  'delete_quote': {
    number: string;
  };
  'delete_viewer_data': {
    key: string;
    target?: string;
  };
  'discord_role': {
    change: 'give' | 'take';
    server: string;
    role: string;
    member: string;
  };
  'discord_role_button': {
    server: string;
    role: string;
    channel: string;
  };
  'dismiss_shoutout_suggestion': {
    user_id: string;
  };
  'draw_giveaway': {
    giveaway_id?: string;
  };
  'edit_quote': {
    number: string;
    quote_text?: string;
    quoted_person?: string;
  };
  'end_chat_poll': {
  };
  'end_lockdown': {
  };
  'end_poll': {
    hide_result?: boolean;
  };
  'end_prediction': {
    result: 'resolve' | 'cancel' | 'lock';
    winner?: string;
  };
  'enter_giveaway': {
    giveaway_id?: string;
  };
  'extend_lockdown': {
  };
  'freeze_wallet': {
    user_id: string;
    state: 'freeze' | 'unfreeze';
  };
  'grant_currency': {
    amount: number;
    reason?: string;
  };
  'guest_star_invite': {
    command: 'invite' | 'take_back';
    user_id: string;
  };
  'guest_star_session': {
    command: 'start' | 'stop';
  };
  'guest_star_settings': {
    group_layout?: 'TILED_LAYOUT' | 'SCREENSHARE_LAYOUT' | 'HORIZONTAL_LAYOUT' | 'VERTICAL_LAYOUT';
    slot_count?: number;
    moderator_send_live?: 'on' | 'off';
    browser_audio?: 'on' | 'off';
  };
  'guest_star_slot': {
    command: 'assign' | 'move' | 'remove';
    user_id: string;
    slot?: number;
    reinvite?: boolean;
  };
  'guest_star_slot_settings': {
    user_id: string;
    live?: 'on' | 'off';
    audio?: 'on' | 'off';
    video?: 'on' | 'off';
    volume?: number;
  };
  'jar_contribute': {
    jar_id: string;
    amount: number;
  };
  'jar_withdraw': {
    jar_id: string;
    user_id: string;
    amount: number;
  };
  'lookup_user': {
    user: string;
  };
  'media_move': {
    media_item: string;
    position: number;
  };
  'media_playback': {
    command: 'play' | 'pause' | 'stop' | 'skip' | 'seek' | 'volume' | 'replay' | 'play_now';
    value?: string;
  };
  'media_remove': {
    media_item: string;
  };
  'media_review': {
    decision: 'approve' | 'reject';
    media_item?: string;
  };
  'music_add_to_playlist': {
    playlistId: string;
    provider?: 'spotify' | 'youtube';
  };
  'music_cycle_repeat': {
  };
  'music_follow_artist': {
  };
  'music_next': {
  };
  'music_pause': {
  };
  'music_play': {
  };
  'music_play_pause': {
  };
  'music_play_playlist': {
    playlistId: string;
  };
  'music_previous': {
  };
  'music_remove_from_playlist': {
    playlistId: string;
    provider?: 'spotify' | 'youtube';
  };
  'music_save_track': {
  };
  'music_seek': {
    positionSeconds: number;
  };
  'music_set_repeat': {
    mode: 'off' | 'track' | 'context';
  };
  'music_set_shuffle': {
    enabled: boolean;
  };
  'music_set_volume': {
    volume: number;
  };
  'music_toggle_saved': {
  };
  'music_toggle_shuffle': {
  };
  'music_transfer_device': {
    deviceId?: string;
  };
  'music_unfollow_artist': {
  };
  'music_unsave_track': {
  };
  'music_volume_down': {
    step?: number;
  };
  'music_volume_mute': {
    unmuteVolume?: number;
  };
  'music_volume_up': {
    step?: number;
  };
  'obs_add_browser_source': {
    scene: string;
    source_name: string;
    url: string;
    width?: number;
    height?: number;
    control_audio?: boolean;
    shutdown_when_hidden?: boolean;
  };
  'obs_call_vendor': {
    vendor: string;
    request_type: string;
    request_data?: string;
  };
  'obs_create_scene': {
    scene_name: string;
  };
  'obs_filter': {
    source: string;
    filter: string;
    enabled?: boolean;
  };
  'obs_hotkey': {
    hotkey_name: string;
  };
  'obs_input_mute': {
    input: string;
    muted?: boolean;
    toggle?: boolean;
  };
  'obs_input_sync': {
    input: string;
    mode?: 'set' | 'add' | 'subtract';
    delay_ms: number;
  };
  'obs_input_volume': {
    input: string;
    volume_db?: number;
    volume_mul?: number;
  };
  'obs_media': {
    input: string;
    action?: 'play' | 'pause' | 'stop' | 'restart' | 'next' | 'previous';
  };
  'obs_recording': {
    action?: 'start' | 'stop' | 'toggle' | 'pause' | 'resume' | 'split';
  };
  'obs_refresh_browser': {
    input: string;
  };
  'obs_replay_buffer': {
    action?: 'start' | 'stop' | 'toggle';
  };
  'obs_request': {
    request_type: string;
    request_data?: string;
  };
  'obs_request_batch': {
    requests: string[];
    execution?: 'realtime' | 'frame' | 'parallel';
    halt_on_failure?: boolean;
  };
  'obs_save_replay': {
  };
  'obs_screenshot': {
    source: string;
    format?: 'png' | 'jpg' | 'jpeg';
  };
  'obs_set_preview_scene': {
    scene: string;
  };
  'obs_set_source': {
    scene: string;
    source: string;
    visible?: boolean;
  };
  'obs_show_nested_scene': {
    scene: string;
    visible?: boolean;
    target?: 'program' | 'preview';
  };
  'obs_streaming': {
    action?: 'start' | 'stop' | 'toggle';
  };
  'obs_switch_scene': {
    scene: string;
  };
  'obs_transition': {
    transition?: string;
    studio?: boolean;
    duration_ms?: number;
  };
  'obs_virtual_cam': {
    action?: 'start' | 'stop' | 'toggle';
  };
  'open_giveaway': {
    giveaway_id: string;
  };
  'permit': {
    target_variable?: string;
    role_or_capability: string;
    duration_minutes?: number;
  };
  'pick_from_list': {
    list: string;
    variable?: string;
  };
  'play_game': {
    game_type: string;
    bet: number;
  };
  'play_sound': {
    clip: string;
    volume?: number;
    wait_for_finish?: boolean;
    synced?: boolean;
    handle?: string;
  };
  'play_track_once': {
    track_uri: string;
  };
  'play_tts': {
    text?: string;
    segments?: string;
    voice?: string;
    provider?: string;
    share?: string;
    as?: string;
    rate?: string;
    mode?: 'async' | 'sync';
    scene_token?: string;
  };
  'playlist_add': {
    playlist_id: string;
    provider?: 'spotify' | 'youtube';
    track_uri?: string;
    message?: string;
    already_message?: string;
  };
  'post_quote': {
    number?: string;
  };
  'purchase_item': {
    item_id: string;
    input_args?: string;
  };
  'redemption_fulfill': {
    viewer?: string;
    redemption_id?: string;
  };
  'redemption_refund': {
    viewer?: string;
    redemption_id?: string;
  };
  'redemption_timer': {
    command: 'pause' | 'resume' | 'complete' | 'stop';
    viewer?: string;
    redemption_id?: string;
  };
  'redraw_giveaway': {
    giveaway_id?: string;
    target?: string;
  };
  'refund_purchase': {
    purchase_id?: string;
    reason?: string;
  };
  'replay_activity': {
  };
  'report_viewer': {
    user_id: string;
    reason: string;
  };
  'require_tier': {
    min_tier: 'free' | 'base' | 'pro' | 'premium';
    denied_message?: string;
  };
  'reset_escalation': {
    user_id: string;
  };
  'restore_follow_bots': {
  };
  'return_value': {
    value?: string;
  };
  'reward_update': {
    reward: string;
    state?: 'on' | 'off' | 'paused' | 'resumed';
    cost?: number;
  };
  'run_ad': {
    length_seconds: '30' | '60' | '90' | '120' | '150' | '180';
  };
  'run_code': {
    code_script_id: string;
  };
  'run_pipeline': {
    pipeline: string;
    mode?: 'inline' | 'detached';
    args?: string[];
    named_args?: Record<string, string>;
    wait?: boolean;
  };
  'scene_release': {
    scene_token: string;
  };
  'scene_reserve': {
    max_hold_seconds?: number;
  };
  'schedule_pipeline': {
    pipeline?: string;
    command?: string;
    action_type?: string;
    action_params?: Record<string, string>;
    delay_seconds: number;
    dedupe_key?: string;
  };
  'send_discord_message': {
    server: string;
    channel: string;
    message: string;
    embed_title?: string;
    embed_description?: string;
    embed_color?: string;
  };
  'send_discord_notification': {
    trigger_type: 'go_live' | 'follow' | 'subscription' | 'gift_subscription' | 'cheer' | 'raid' | 'stream_end' | 'resubscription' | 'poll_end' | 'prediction_resolved';
    dedupe_key?: string;
  };
  'send_message': {
    message: string;
    sender?: 'bot' | 'broadcaster';
    reply_target?: 'chat' | 'overlay' | 'both' | 'none';
    reply_html?: boolean;
  };
  'send_random_message': {
    messages: string[];
    sender?: 'bot' | 'broadcaster';
    reply_target?: 'chat' | 'overlay' | 'both' | 'none';
    reply_html?: boolean;
  };
  'send_reply': {
    message: string;
  };
  'send_webhook': {
    endpoint: string;
    event_type?: string;
  };
  'send_whisper': {
    recipient: string;
    message: string;
  };
  'set_audio_mix': {
    master_volume?: number;
    tts_volume?: number;
    music_duck_percent?: number;
    muted?: 'on' | 'off' | 'toggle';
  };
  'set_auto_shoutout': {
    state: 'on' | 'off';
  };
  'set_automod_level': {
    automod_level: number;
  };
  'set_blocked_term': {
    term: string;
    change: 'add' | 'remove';
  };
  'set_chat_color': {
    color: string;
  };
  'set_chat_mode': {
    mode: 'slow' | 'followers' | 'subscribers' | 'emotes';
    state: 'on' | 'off';
    slow_seconds?: number;
    follow_minutes?: number;
  };
  'set_counter': {
    key: string;
    value: number;
  };
  'set_moderator': {
    user_id: string;
    state: 'on' | 'off';
  };
  'set_overlay_color': {
    color?: string;
  };
  'set_pronoun': {
    username: string;
    pronoun: string;
  };
  'set_shield_mode': {
    state: 'on' | 'off';
  };
  'set_standing': {
    user_id: string;
    standing: 'muted' | 'shadowbanned' | 'blacklisted' | 'clear';
    reason?: string;
  };
  'set_stream_info': {
    title?: string;
    category?: string;
    tags?: string[];
    language?: string;
    labels_on?: ('DebatedSocialIssuesAndPolitics' | 'DrugsIntoxication' | 'SexualThemes' | 'ViolentGraphic' | 'Gambling' | 'ProfanityVulgarity')[];
    labels_off?: ('DebatedSocialIssuesAndPolitics' | 'DrugsIntoxication' | 'SexualThemes' | 'ViolentGraphic' | 'Gambling' | 'ProfanityVulgarity')[];
    branded_content?: 'on' | 'off';
  };
  'set_suspicious': {
    user_id: string;
    mark: 'monitor' | 'restrict' | 'clear';
  };
  'set_trust': {
    user_id: string;
    level: 'viewer' | 'subscriber' | 'vip' | 'moderator';
  };
  'set_variable': {
    name: string;
    value?: string;
  };
  'set_viewer_data': {
    key: string;
    value?: string;
    target?: string;
  };
  'set_vip': {
    user_id: string;
    state: 'on' | 'off';
  };
  'set_widget_setting': {
    widget_id: string;
    setting: string;
    value?: string;
  };
  'shoutout': {
    user_id: string;
    cooldown_minutes?: number;
    global_cooldown_minutes?: number;
    tts?: boolean;
    priority?: boolean;
    clip?: boolean;
    template?: string;
  };
  'show_media': {
    asset?: string;
    urls?: string[];
    x?: number;
    y?: number;
    width?: number;
    height?: number;
    fit?: 'contain' | 'cover' | 'fill';
    animation?: 'pop' | 'fade' | 'slide_up' | 'none';
    duration_ms?: number;
    volume?: number;
  };
  'show_raid_recap': {
  };
  'snooze_ad': {
  };
  'song_ban': {
    song?: string;
    reason?: string;
  };
  'song_clear_requester': {
    requester: string;
  };
  'song_current': {
  };
  'song_move': {
    song: string;
    position: number;
  };
  'song_pause': {
  };
  'song_previous': {
  };
  'song_promote': {
    song: string;
  };
  'song_queue': {
    max?: number;
  };
  'song_queue_close': {
  };
  'song_queue_open': {
  };
  'song_remove': {
    song: string;
  };
  'song_request': {
    query: string;
  };
  'song_request_favorite': {
    user_id?: string;
  };
  'song_restore': {
    song?: string;
  };
  'song_resume': {
  };
  'song_skip': {
  };
  'song_unban': {
    song?: string;
  };
  'song_volume': {
    volume: number;
  };
  'song_wrong': {
  };
  'stage_effect': {
    preset: 'confetti' | 'flash' | 'run_across' | 'shake';
    text?: string;
    duration_ms?: number;
    intensity?: number;
    color?: string;
  };
  'start_chat_poll': {
    question: string;
    options: string[];
    duration_seconds?: number;
    skip_announcement?: boolean;
  };
  'start_live_game': {
    game_type: string;
  };
  'start_lockdown': {
    reason: string;
    controls: ('ShieldMode' | 'FollowersOnly' | 'SlowMode' | 'UniqueChat' | 'SubscribersOnly' | 'StrictAutoMod')[];
  };
  'start_poll': {
    title: string;
    choices: string[];
    duration_seconds?: number;
    points_per_vote?: number;
  };
  'start_prediction': {
    title: string;
    outcomes: string[];
    window_seconds?: number;
  };
  'start_raid': {
    target: string;
    delay_seconds?: number;
    raid_window_seconds?: number;
  };
  'stop': {
  };
  'stop_sound': {
    handle?: string;
    all?: boolean;
  };
  'submit_media': {
    url: string;
  };
  'switch_builtin': {
    builtin: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_chat_trigger': {
    trigger: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_command': {
    command: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_feature': {
    feature: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_game': {
    game_type: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_greetings': {
    greeting: 'first_time' | 'returning' | 'watch_streak';
    state: 'on' | 'off' | 'toggle';
  };
  'switch_media_share': {
    state: 'on' | 'off';
  };
  'switch_sound': {
    clip: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_timer': {
    timer: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_voice_trigger': {
    voice_trigger: string;
    state: 'on' | 'off' | 'toggle';
  };
  'switch_widget': {
    widget_id: string;
    state: 'on' | 'off' | 'toggle';
  };
  'timeout': {
    user_id?: string;
    duration: number;
    reason?: string;
  };
  'transfer_currency': {
    from_user_id: string;
    to_user_id: string;
    amount: number;
    reason?: string;
  };
  'tts_clear_voice': {
    target_variable?: string;
  };
  'tts_playback': {
    command: 'pause' | 'resume' | 'skip' | 'clear';
  };
  'tts_review': {
    decision: 'approve' | 'reject';
    viewer?: string;
    line_id?: string;
  };
  'tts_set_voice': {
    voice_id: string;
    target_variable?: string;
  };
  'tts_synthesize': {
    text: string;
    voice?: string;
    rate?: number;
    pitch?: number;
    play_on_audio?: boolean;
  };
  'unban': {
    user_id: string;
  };
  'undo_spam_catch': {
    catch: 'last' | 'viewer';
    user_id?: string;
  };
  'unpermit': {
    target_variable?: string;
    role_or_capability?: string;
  };
  'unwhitelist': {
    target_variable?: string;
  };
  'vts_color_tint': {
    r: number;
    g: number;
    b: number;
    a?: number;
    art_mesh_tag?: string;
  };
  'vts_load_model': {
    model: string;
  };
  'vts_move_model': {
    x?: number;
    y?: number;
    rotation?: number;
    size?: number;
    time_seconds?: number;
    relative?: boolean;
  };
  'vts_request': {
    request_type: string;
    payload_json?: string;
  };
  'vts_set_expression': {
    expression: string;
    active?: boolean;
  };
  'vts_trigger_hotkey': {
    hotkey: string;
  };
  'wait': {
    milliseconds?: number;
    seconds?: number;
  };
  'wait_for_event': {
    event_name: string;
    timeout_seconds?: number;
  };
  'wait_until_raid_fires': {
  };
  'warn': {
    user_id?: string;
    reason: string;
  };
  'whitelist': {
    target_variable?: string;
    standing: 'subscriber' | 'vip' | 'artist' | 'moderator';
  };
  'widget_event': {
    widget_id: string;
    event_type: string;
    data?: string;
  };
}

/** The action types whose params object has no required field, so params may be left out. */
type NnzActionsWithOptionalParams = {
  [K in keyof NnzActionParams]: {} extends NnzActionParams[K] ? K : never;
}[keyof NnzActionParams];

/** Every event a widget can receive, by the name it passes to NomNomz.on(...). */
interface NnzWidgetEventMap {
  'follow': NnzFollowAlertDto;
  'subscription': NnzSubscriptionAlertDto;
  'resub': NnzResubAlertDto;
  'gift': NnzGiftSubAlertDto;
  'cheer': NnzCheerAlertDto;
  'raid': NnzRaidAlertDto;
  'raid_recap.show': NnzStreamStatsDto;
  'shoutout_clip_play': NnzShoutoutClipPayload;
  'ban': NnzModActionDto;
  'timeout': NnzModActionDto;
  'unban': NnzModActionDto;
  'ChatMessage': NnzDashboardChatMessageDto;
  'ChatCleared': NnzChatClearedDto;
  'MessageDeleted': NnzMessageDeletedDto;
  'UserMessagesCleared': NnzUserMessagesClearedDto;
  'retract': NnzRetractPayload;
  'ChatMessageEnriched': NnzChatMessageEnrichedWidgetPayload;
  'hype_train_begin': NnzHypeTrainBeganAlertDto;
  'hype_train_progress': NnzHypeTrainProgressAlertDto;
  'hype_train_end': NnzHypeTrainEndedAlertDto;
  'poll_begin': NnzPollBeganAlertDto;
  'poll_progress': NnzPollProgressAlertDto;
  'poll_end': NnzPollEndedAlertDto;
  'prediction_begin': NnzPredictionBeganAlertDto;
  'prediction_progress': NnzPredictionProgressAlertDto;
  'prediction_lock': NnzPredictionLockedAlertDto;
  'prediction_end': NnzPredictionEndedAlertDto;
  'reward_redeemed': NnzRewardRedeemedDto;
  'moderator_added': NnzRoleChangedAlertDto;
  'moderator_removed': NnzRoleChangedAlertDto;
  'vip_added': NnzRoleChangedAlertDto;
  'vip_removed': NnzRoleChangedAlertDto;
  'shoutout_sent': NnzShoutoutSentAlertDto;
  'shoutout_received': NnzShoutoutReceivedAlertDto;
  'sr_queue': NnzSrQueueWidgetPayload;
  'media_share_command': NnzMediaShareCommandWidgetPayload;
  'now_playing': NnzNowPlayingWidgetPayload;
  'music.nowPlaying': NnzNowPlayingShapeDto;
  'ad_schedule': NnzAdScheduleWidgetPayload;
  'ad_upcoming': NnzAdUpcomingWidgetPayload;
  'youtube.play': NnzYouTubePlayWidgetPayload;
  'youtube.pause': NnzYouTubeTransportWidgetPayload;
  'youtube.resume': NnzYouTubeTransportWidgetPayload;
  'youtube.stop': NnzYouTubeTransportWidgetPayload;
  'youtube.seek': NnzYouTubeSeekWidgetPayload;
  'youtube.volume': NnzYouTubeVolumeWidgetPayload;
  'track_saved_changed': NnzTrackSavedWidgetPayload;
  'tts_speak': NnzTtsSpeakWidgetPayload;
  'stage_effect': NnzStageEffectPayload;
  'media_pop_show': NnzMediaPopPayload;
  'goal': NnzGoalWidgetEventPayload;
  'count': NnzCountWidgetEventPayload;
  'supporter.tip': NnzSupporterAlertPayload;
  'supporter.membership': NnzSupporterAlertPayload;
  'supporter.merch': NnzSupporterAlertPayload;
  'supporter.charity': NnzSupporterAlertPayload;
  'voice_trigger': NnzVoiceTriggerWidgetEventPayload;
  'game.lobby': NnzGameRoundOpenFrame | NnzGameJoinFrame | NnzGameDropFrame;
  'game.running': NnzGameRoundOpenFrame | NnzGameJoinFrame | NnzGameDropFrame;
  'game.resolved': NnzGameResultsFrame | NnzGameCancelledFrame;
  'play_sound': NnzPlaySoundPayload;
  'stop_sound': NnzStopSoundPayload;
  'test': Record<string, NnzJsonValue>;
}

/** The arguments of an onAny handler: the event name, and the payload that name carries. */
type NnzWidgetAnyEvent =
  | [eventType: 'follow', data: NnzFollowAlertDto]
  | [eventType: 'subscription', data: NnzSubscriptionAlertDto]
  | [eventType: 'resub', data: NnzResubAlertDto]
  | [eventType: 'gift', data: NnzGiftSubAlertDto]
  | [eventType: 'cheer', data: NnzCheerAlertDto]
  | [eventType: 'raid', data: NnzRaidAlertDto]
  | [eventType: 'raid_recap.show', data: NnzStreamStatsDto]
  | [eventType: 'shoutout_clip_play', data: NnzShoutoutClipPayload]
  | [eventType: 'ban', data: NnzModActionDto]
  | [eventType: 'timeout', data: NnzModActionDto]
  | [eventType: 'unban', data: NnzModActionDto]
  | [eventType: 'ChatMessage', data: NnzDashboardChatMessageDto]
  | [eventType: 'ChatCleared', data: NnzChatClearedDto]
  | [eventType: 'MessageDeleted', data: NnzMessageDeletedDto]
  | [eventType: 'UserMessagesCleared', data: NnzUserMessagesClearedDto]
  | [eventType: 'retract', data: NnzRetractPayload]
  | [eventType: 'ChatMessageEnriched', data: NnzChatMessageEnrichedWidgetPayload]
  | [eventType: 'hype_train_begin', data: NnzHypeTrainBeganAlertDto]
  | [eventType: 'hype_train_progress', data: NnzHypeTrainProgressAlertDto]
  | [eventType: 'hype_train_end', data: NnzHypeTrainEndedAlertDto]
  | [eventType: 'poll_begin', data: NnzPollBeganAlertDto]
  | [eventType: 'poll_progress', data: NnzPollProgressAlertDto]
  | [eventType: 'poll_end', data: NnzPollEndedAlertDto]
  | [eventType: 'prediction_begin', data: NnzPredictionBeganAlertDto]
  | [eventType: 'prediction_progress', data: NnzPredictionProgressAlertDto]
  | [eventType: 'prediction_lock', data: NnzPredictionLockedAlertDto]
  | [eventType: 'prediction_end', data: NnzPredictionEndedAlertDto]
  | [eventType: 'reward_redeemed', data: NnzRewardRedeemedDto]
  | [eventType: 'moderator_added', data: NnzRoleChangedAlertDto]
  | [eventType: 'moderator_removed', data: NnzRoleChangedAlertDto]
  | [eventType: 'vip_added', data: NnzRoleChangedAlertDto]
  | [eventType: 'vip_removed', data: NnzRoleChangedAlertDto]
  | [eventType: 'shoutout_sent', data: NnzShoutoutSentAlertDto]
  | [eventType: 'shoutout_received', data: NnzShoutoutReceivedAlertDto]
  | [eventType: 'sr_queue', data: NnzSrQueueWidgetPayload]
  | [eventType: 'media_share_command', data: NnzMediaShareCommandWidgetPayload]
  | [eventType: 'now_playing', data: NnzNowPlayingWidgetPayload]
  | [eventType: 'music.nowPlaying', data: NnzNowPlayingShapeDto]
  | [eventType: 'ad_schedule', data: NnzAdScheduleWidgetPayload]
  | [eventType: 'ad_upcoming', data: NnzAdUpcomingWidgetPayload]
  | [eventType: 'youtube.play', data: NnzYouTubePlayWidgetPayload]
  | [eventType: 'youtube.pause', data: NnzYouTubeTransportWidgetPayload]
  | [eventType: 'youtube.resume', data: NnzYouTubeTransportWidgetPayload]
  | [eventType: 'youtube.stop', data: NnzYouTubeTransportWidgetPayload]
  | [eventType: 'youtube.seek', data: NnzYouTubeSeekWidgetPayload]
  | [eventType: 'youtube.volume', data: NnzYouTubeVolumeWidgetPayload]
  | [eventType: 'track_saved_changed', data: NnzTrackSavedWidgetPayload]
  | [eventType: 'tts_speak', data: NnzTtsSpeakWidgetPayload]
  | [eventType: 'stage_effect', data: NnzStageEffectPayload]
  | [eventType: 'media_pop_show', data: NnzMediaPopPayload]
  | [eventType: 'goal', data: NnzGoalWidgetEventPayload]
  | [eventType: 'count', data: NnzCountWidgetEventPayload]
  | [eventType: 'supporter.tip', data: NnzSupporterAlertPayload]
  | [eventType: 'supporter.membership', data: NnzSupporterAlertPayload]
  | [eventType: 'supporter.merch', data: NnzSupporterAlertPayload]
  | [eventType: 'supporter.charity', data: NnzSupporterAlertPayload]
  | [eventType: 'voice_trigger', data: NnzVoiceTriggerWidgetEventPayload]
  | [eventType: 'game.lobby', data: NnzGameRoundOpenFrame | NnzGameJoinFrame | NnzGameDropFrame]
  | [eventType: 'game.running', data: NnzGameRoundOpenFrame | NnzGameJoinFrame | NnzGameDropFrame]
  | [eventType: 'game.resolved', data: NnzGameResultsFrame | NnzGameCancelledFrame]
  | [eventType: 'play_sound', data: NnzPlaySoundPayload]
  | [eventType: 'stop_sound', data: NnzStopSoundPayload]
  | [eventType: 'test', data: Record<string, NnzJsonValue>]
  | [eventType: `custom.${string}`, data: NnzCustomDataWidgetPayload];

/** The settings of this widget; it declares no schema, so any key is allowed. */
type NnzWidgetSettings = Record<string, NnzOpenSettingValue>;

/**
 * The overlay SDK global, served as /overlay/sdk.js and installed before the widget bundle
 * runs. Event names are this widget's OWN subscription keys (see
 * WIDGET_EVENT_SUBSCRIPTIONS) — e.g. 'follow', 'tts_speak' — not the NnzEventMap wire names.
 * Every registration returns the SDK, so calls chain.
 */
/** Says whether an event is a live one or a replay of a remembered one sent on join. */
interface NnzEventMeta {
  /** True for a seed frame the bot replays on join; false for a live event. */
  replay: boolean;
  /** ISO time the replayed event really happened. Set only when replay is true. */
  occurredAt?: string;
  /** True for a dashboard test fire: show it, but never keep it as the widget's value or count. */
  test?: boolean;
}

/** What field.pick can list: things this channel has. */
type NnzSettingPicker = 'discord_channel' | 'discord_role' | 'twitch_user' | 'reward' | 'widget' | 'voice' | 'sound_clip' | 'pick_list' | 'asset' | 'script' | 'music_playlist' | 'twitch_reward' | 'obs_audio_input' | 'obs_scene' | 'obs_nested_scene' | 'obs_scene_item' | 'obs_filter' | 'obs_transition' | 'obs_input' | 'obs_hotkey' | 'vts_model' | 'vts_hotkey' | 'vts_expression' | 'game_type' | 'live_game_type' | 'pronoun' | 'music_device' | 'music_track' | 'pipeline' | 'pipeline_name' | 'command_name' | 'timer' | 'chat_trigger' | 'voice_trigger' | 'builtin_command' | 'feature' | 'action_type' | 'savings_jar' | 'giveaway' | 'quote' | 'webhook_endpoint' | 'counter_key' | 'viewer_data_key' | 'permit_token' | 'event_name' | 'widget_event_type' | 'widget_setting' | 'webhook_event_type' | 'vts_request_type' | 'vts_art_mesh_tag' | 'tts_speaker' | 'discord_user' | 'stream_category' | 'stream_language' | 'discord_server' | 'store_item';

/** A plain value inside a group of settings. */
type NnzSettingPlain = boolean | number | string | readonly NnzSettingPlain[] | NnzSettingGroup;

/** A group of settings: names with plain values, or with more groups. */
interface NnzSettingGroup {
  readonly [name: string]: NnzSettingPlain;
}

/**
 * A setting made with a field call. T is the value your code reads.
 * It has no members of its own, so the editor suggests none where you write a setting.
 */
interface NnzField<T> {
  new (): T;
}

/** What every setting can have. */
interface NnzFieldOptions {
  /** The name the streamer sees. Left out, it is made from the setting's own name. */
  label?: string;
  /** A short hint behind the info icon. */
  help?: string;
  /** The heading this setting sits under. */
  section?: string;
  /** Shows this setting only while another setting has this value: { mode: 'dark' }. */
  showWhen?: { readonly [name: string]: boolean | number | string };
}

/** The extra choices of a length of time. */
interface NnzDurationFieldOptions extends NnzFieldOptions {
  /** The shortest length allowed, in seconds. */
  min?: number;
  /** The longest length allowed, in seconds. */
  max?: number;
}

/** The extra choices of a number. */
interface NnzNumberFieldOptions extends NnzFieldOptions {
  /** The lowest number allowed. */
  min?: number;
  /** The highest number allowed. */
  max?: number;
  /** How far one press on the arrows moves the number. */
  step?: number;
}

/** The choices of a setting: ['dark', 'light'], or { dark: 'Dark', light: 'Light' } with your own words. */
type NnzSettingChoices = readonly string[] | { readonly [value: string]: string };

/** A switch: { default: true }. */
interface NnzToggleSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: boolean;
}

/** A number: { default: 5, min: 1, max: 10 }. */
interface NnzNumberSetting extends NnzNumberFieldOptions {
  /** The value it starts with. */
  default: number;
  /** A number box, or a length in seconds that the streamer types as minutes and seconds. */
  type?: 'number' | 'duration';
}

/** A number that can be empty: { default: null, type: 'number' }. Your code reads null while it is empty. */
interface NnzEmptyNumberSetting extends NnzNumberFieldOptions {
  /** It starts empty. */
  default: null;
  /** What the streamer fills in. */
  type: 'number';
}

/** A text: { default: 'Hello' }, or a color: { default: '#ff0066', type: 'color' }. */
interface NnzTextSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: string;
  /** A text box, a color picker, or a field for a time, a date, a moment or a time zone. */
  type?: 'text' | 'color' | 'time' | 'date' | 'datetime' | 'timezone';
}

/** Something the channel has, picked from a list: { default: '', pick: 'reward' }. */
interface NnzPickSetting extends NnzFieldOptions {
  /** Empty until the streamer picks one. */
  default: '';
  /** What the streamer picks from. */
  pick: NnzSettingPicker;
}

/** One choice: { default: 'dark', options: ['dark', 'light'] }. */
interface NnzSelectSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: string;
  /** The choices. */
  options: NnzSettingChoices;
}

/** A list of texts: { default: [] }. With options, any number of choices. */
interface NnzListSetting extends NnzFieldOptions {
  /** The values it starts with. */
  default: readonly string[];
  /** The choices. */
  options?: NnzSettingChoices;
}

/** A group with a label: { default: { fadeIn: 500 }, label: 'Timing' }. */
interface NnzGroupSetting extends NnzFieldOptions {
  /** The values it starts with. */
  default: NnzSettingGroup;
}

/** A setting written like a Vue prop. */
type NnzSetting =
  | NnzToggleSetting
  | NnzNumberSetting
  | NnzEmptyNumberSetting
  | NnzTextSetting
  | NnzPickSetting
  | NnzSelectSetting
  | NnzListSetting
  | NnzGroupSetting;

/** Makes a setting with limits, choices or a label: field.number(5, { min: 1 }). Use it inside defineSettings. */
declare const field: {
  /** A switch. */
  toggle(value: boolean, options?: NnzFieldOptions): NnzField<boolean>;
  /** A number, with limits if you want. */
  number(value: number, options?: NnzNumberFieldOptions): NnzField<number>;
  /** A number that starts empty: field.number(null). Your code reads null while it is empty. */
  number(value: null, options?: NnzNumberFieldOptions): NnzField<number | null>;
  /** A text box. */
  text(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A color picker. */
  color(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A time of the day, as '20:30'. Start with '' for none. */
  time(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A date, as '2026-12-31'. Start with '' for none. */
  date(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** One moment: a date and a time. Your code reads ISO text, so new Date(settings.start) works. Start with '' for none. */
  dateTime(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A time zone, as 'Europe/Amsterdam'. Start with '' for none. */
  timeZone(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A length the streamer types as minutes and seconds. Your code reads seconds: field.duration(90). */
  duration(value: number, options?: NnzDurationFieldOptions): NnzField<number>;
  /** A list of texts the streamer can add to. */
  list(value: readonly string[], options?: NnzFieldOptions): NnzField<string[]>;
  /** A group of settings under one name. */
  group<T extends NnzSettingGroup>(value: T, options?: NnzFieldOptions): NnzField<NnzSettingValue<T>>;
  /** Free JSON: field.json<{ title?: string }>({}). */
  json<T extends NnzJsonValue | object>(value: T, options?: NnzFieldOptions): NnzField<T>;
  /** One choice out of a list of values: field.select('dark', ['dark', 'light']). */
  select<const C extends string>(
    value: NoInfer<C>,
    choices: readonly C[],
    options?: NnzFieldOptions,
  ): NnzField<C>;
  /** Any number of choices out of a list of values. */
  multiselect<const C extends string>(
    value: readonly NoInfer<C>[],
    choices: readonly C[],
    options?: NnzFieldOptions,
  ): NnzField<C[]>;
  /** One choice out of a list: field.select('dark', { dark: 'Dark', light: 'Light' }). */
  select<C extends Record<string, string>>(
    value: NoInfer<keyof C & string>,
    choices: C,
    options?: NnzFieldOptions,
  ): NnzField<keyof C & string>;
  /** Any number of choices out of a list. */
  multiselect<C extends Record<string, string>>(
    value: readonly NoInfer<keyof C & string>[],
    choices: C,
    options?: NnzFieldOptions,
  ): NnzField<(keyof C & string)[]>;
  /** Something the channel has, picked from a list: field.pick('reward'). Empty until the streamer picks one. */
  pick(kind: NnzSettingPicker, options?: NnzFieldOptions): NnzField<string>;
};

/** What defineSettings takes: each setting by name, as a plain value, as { default: ... } or as a field call. */
interface NnzSettingsForm {
  readonly [name: string]:
    | boolean
    | number
    | string
    | readonly string[]
    | NnzSetting
    | (NnzSettingGroup & { readonly default?: never })
    | NnzField<NnzJsonValue | object>;
}

/** The type of one setting: the kind of its value, not the one value it starts with. */
type NnzSettingValue<V> =
  V extends NnzField<infer T> ? T
  : V extends boolean ? boolean
  : V extends number ? number
  : V extends string ? string
  : V extends readonly [] ? string[]
  : V extends readonly (infer I)[] ? NnzSettingValue<I>[]
  : { -readonly [K in keyof V]: NnzSettingValue<V[K]> };

/** One of the choices. */
type NnzSettingChoice<O> = O extends readonly (infer C)[] ? C : keyof O & string;

/** The type of one setting of the form. */
type NnzFormValue<V> =
  V extends { readonly default: infer D; readonly options: infer O }
    ? D extends readonly string[] ? NnzSettingChoice<O>[] : NnzSettingChoice<O>
  : V extends { readonly default: null } ? number | null
  : V extends { readonly default: infer D } ? NnzSettingValue<D>
  : NnzSettingValue<V>;

/** The settings your code reads, typed from the form it declares. */
type NnzDeclaredSettings<F> = { readonly [K in keyof F]: NnzFormValue<F[K]> };

/** A setting with this default does not have this option. */
interface NnzNoSuchOption {
  /** Nothing fits here, so the option gets a red line. */
  new (option: never): never;
}

/** The default must be one of the options. */
interface NnzNotOneOf<C> {
  /** No text fits here, so the default gets a red line that names the options. */
  new (choice: C): never;
}

/** The options a setting with this default can have. */
type NnzOptionName<V> =
  V extends { readonly default: null } ? keyof NnzEmptyNumberSetting
  : V extends { readonly default: number } ? keyof NnzNumberSetting
  : V extends { readonly default: boolean } ? keyof NnzToggleSetting
  : V extends { readonly default: string; readonly options: NnzSettingChoices } ? keyof NnzSelectSetting
  : V extends { readonly default: string; readonly pick: string } ? keyof NnzPickSetting
  : V extends { readonly default: string } ? keyof NnzTextSetting
  : V extends { readonly default: readonly string[] } ? keyof NnzListSetting
  : keyof NnzGroupSetting;

type NnzCheckedDefault<V> =
  V extends { readonly default: infer D; readonly options: infer O }
    ? D extends NnzSettingChoice<O> | readonly NnzSettingChoice<O>[] ? D : NnzNotOneOf<NnzSettingChoice<O>>
  : V extends { readonly default: infer D } ? D
  : never;

/** Marks a misspelled option, and a default that is not one of the options. */
type NnzCheckedForm<F> = {
  readonly [K in keyof F]: F[K] extends { readonly default: NnzSettingPlain | null }
    ? {
        readonly [P in keyof F[K]]:
          P extends 'default' ? NnzCheckedDefault<F[K]>
          : P extends NnzOptionName<F[K]> ? F[K][P]
          : NnzNoSuchOption;
      }
    : F[K];
};

interface NnzOverlaySdk {
  /** Runs the handler each time the event happens. */
  on<K extends keyof NnzWidgetEventMap>(eventType: K, handler: (data: NnzWidgetEventMap[K], eventType: K, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  on(eventType: `custom.${string}`, handler: (data: NnzCustomDataWidgetPayload, eventType: string, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  on(eventType: string, handler: (data: NnzJsonValue, eventType: string, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  /** Removes a handler registered with on() — pass the SAME function reference. */
  off<K extends keyof NnzWidgetEventMap>(eventType: K, handler: (data: NnzWidgetEventMap[K], eventType: K, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  off(eventType: `custom.${string}`, handler: (data: NnzCustomDataWidgetPayload, eventType: string, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  off(eventType: string, handler: (data: NnzJsonValue, eventType: string, meta?: NnzEventMeta) => void): NnzOverlaySdk;
  /** Runs the handler for every event this widget receives. */
  onAny(handler: (...event: [...NnzWidgetAnyEvent, meta?: NnzEventMeta]) => void): NnzOverlaySdk;
  /** Fires immediately with the injected settings, then again on every dashboard change. */
  onSettings(handler: (settings: Record<string, NnzOpenSettingValue>) => void): NnzOverlaySdk;
  /** The settings of this widget: the form the streamer fills in, and the values your code reads. Name each setting
   *  and give it a start value, or a field call for limits, choices and labels. Write values, not variables.
   *  The values work like Vue props: a change on the dashboard shows in your template at once. */
  defineSettings<const F extends NnzSettingsForm>(form: F & NnzCheckedForm<F>): NnzDeclaredSettings<F>;
  /** The size of this widget in pixels: defineCanvas({ width: 800, height: 300 }). The browser source in OBS and the
   *  preview get this size when you save. Add audio: true when the widget plays sound, and the OBS setup
   *  says to control its audio via OBS. Write values, not variables. */
  defineCanvas(size: { width: number; height: number; audio?: boolean }): void;
  /** Logs the message and reports it to the server as a widget runtime error. */
  reportError(message: string): void;
  /** The link of an image or sound in this widget's own files, by its path: asset('assets/qr.png').
   *  A file the widget does not have gives an empty text and a widget runtime error. */
  asset(path: string): string;
  /** Loads a font from Bunny Fonts (fonts.bunny.net) by its name and gives the font-family value for your style: font('Open Sans').
   *  A font file in this widget's own files needs no call: Bangers.woff2 is font-family: 'Bangers'. */
  font(family: string): string;
  /** The address of an image through the overlay image endpoint: a WebP at twice cssPx, the width the element is drawn at.
   *  Returns url unchanged when it is empty, data:, blob:, an .svg, not https, or already optimized. Use it for every img src. */
  image(url: string | null | undefined, cssPx: number): string;
  /** A YouTube player page tells the bot what it plays: state is 'PLAYING', 'PAUSED' or 'ENDED', positionMs the
   *  playhead in milliseconds. Resolves true when the bot accepted it; rejects when the overlay is offline. */
  reportYouTubePlayerState(videoId: string, state: string, positionMs: number): Promise<boolean>;
  /** The media-share page tells the bot what its player does: state is 'idle', 'playing', 'paused', 'ended' or
   *  'error'; an ended or error report moves the queue on. Resolves true when the bot accepted it. */
  reportMediaSharePlayerState(requestId: string | null, state: string, positionSeconds: number, durationSeconds: number, volume: number): Promise<boolean>;
  /** Adds the bot's clip player script once and gives the player. Rejects when the script does not load; the next call tries again. */
  loadClipPlayer(): Promise<NnzClipPlayerModule>;
  /** The settings of this widget, as the streamer saved them. */
  readonly settings: Record<string, NnzOpenSettingValue>;
  readonly actions: NnzOverlayActions;
  /** Snapshots of the channel's state. The SDK sends the overlay token itself. */
  readonly data: NnzOverlayData;
  readonly spotify: NnzOverlaySpotify;
  /** Renders a template, with any of the template helpers, for this channel. */
  readonly template: NnzOverlayTemplate;
  /** Who this page is. */
  readonly widget: NnzOverlayWidget;
}

/** What a clip widget tells the clip player to play. */
interface NnzClipRequest { slug: string; id: string; title: string; volume: number }
/** What a clip widget hears from the clip player. */
interface NnzClipHandlers {
  onPlaying(): void;
  onPause?(): void;
  onEnded(): void;
  onError(): void;
}
/** One clip player in the element with this id. */
interface NnzClipPlayer {
  play(): Promise<void>;
  pause(): Promise<void>;
  time(): number;
  time(seconds: number): Promise<void>;
  duration(): number;
  volume(): number;
  volume(level: number): Promise<void>;
}
interface NnzClipController {
  /** The video player of the clip, or undefined before the first clip. */
  player(): NnzClipPlayer | undefined;
  play(request: NnzClipRequest): Promise<void>;
  stop(): void;
}
interface NnzClipPlayerModule {
  createClipController(containerId: string, handlers: NnzClipHandlers): NnzClipController;
}

interface NnzMusicQueueItem {
  trackName: string;
  artist: string;
  imageUrl: string | null;
  durationMs: number;
  requestedBy: string | null;
  cost: number;
  code: string;
  inFlight: boolean;
  trackUri: string;
  album: string | null;
  provider: string;
  number: number;
}

/** A width and height in the pack's stage pixels. */
interface NnzDropPackSize { w: number; h: number; }

/** One picture of a pack; src is relative to the pack's own URL. */
interface NnzDropPackSlot {
  src: string;
  anchor?: string;
  size: NnzDropPackSize;
  z?: number;
  /** Payload only: how many pixels the payload hangs up into the carrier. */
  tuck?: number;
}

/** The landing band (src null: no band art). hitbox.y is where a payload stands; hitbox.w is the marker art's scoring width. */
interface NnzDropPackTarget extends Omit<NnzDropPackSlot, 'src'> {
  src: string | null;
  repeat?: 'x' | 'none';
  hitbox: { y: number; w: number };
  marker?: NnzDropPackSlot;
}

/** What stays on the ground: a stage picture by score, scaled from minScale to maxScale over growMs. A null miss leaves the payload standing. */
interface NnzDropPackLanded {
  anchor?: string;
  size: NnzDropPackSize;
  z?: number;
  growWithScore?: { minScale: number; maxScale: number };
  growMs?: number;
  stages: { minScore: number; src: string }[];
  miss?: { src: string } | null;
}

/** The pack.json of a drop-game theme pack. */
interface NnzDropPackManifest {
  id: string;
  name: string;
  version: string;
  kind: string;
  author: string;
  license: string;
  credits: string[];
  stage: NnzDropPackSize;
  motion: { carrier: string; releaseAt?: number; sway?: number; windSensitivity?: number };
  slots: {
    background: NnzDropPackSlot | null;
    foreground: NnzDropPackSlot | null;
    carrier: NnzDropPackSlot | null;
    payload: NnzDropPackSlot;
    target: NnzDropPackTarget;
    landed: NnzDropPackLanded;
  };
  effects?: { name: string; on: 'hit' | 'land' | 'miss'; src: string; size: NnzDropPackSize }[];
  sounds?: { spawn?: string; land?: string; hit?: string; miss?: string };
  labels?: { tag?: string; font?: string; colors?: { text?: string; background?: string } };
}

/** A loaded pack: the manifest and the URL its src paths resolve against. */
interface NnzDropPack {
  url: string;
  manifest: NnzDropPackManifest;
}

/** Reads of the channel's current state. Each rejects when the request fails. */
interface NnzOverlayData {
  /** The track playing now, or null when nothing plays. Use it on mount, before the next music.nowPlaying event. */
  nowPlaying(): Promise<NnzWidgetEventMap['music.nowPlaying'] | null>;
  /** The playback queue, without the track playing now. */
  queue(): Promise<NnzMusicQueueItem[]>;
  /** One value from the channel's script storage, or null when the key has no value. */
  storage(key: string): Promise<string | null>;
  /** Any metrics of one stream, by key. Rejects on an unknown key or when the channel has no such stream. */
  streamStats<K extends NnzStreamMetricKey>(options: NnzStreamStatsOptions<K>): Promise<NnzStreamStats<K>>;
  /** A drop-game theme pack by id: its manifest and the URL its art paths resolve against. An unknown id is the default pack. */
  dropPack(packId: string): Promise<NnzDropPack>;
  /** The text of one drop-pack file (an inline drawing) by the URL resolved against NnzDropPack.url. Only pack files load. */
  dropArt(url: string): Promise<string>;
}

interface NnzOverlaySpotify {
  /** A short-lived Spotify token for the Web Playback SDK. Never rejects: 'blocked' means the bot may not play
   *  here (401/403), 'error' means the request failed. Ask again whenever the Spotify player wants a token. */
  playbackToken(): Promise<{ token: string } | { error: 'blocked' | 'error' }>;
}

interface NnzOverlayTemplate {
  /** Renders the template for this channel. Write helpers as {name:argument}; the names are in TemplateHelperName.
   *  values fill the plain names of the template. Rejects when the template is empty or over 4096 characters. */
  render(template: string, values?: Record<string, string | number | boolean>): Promise<string>;
}

interface NnzOverlayWidget {
  /** The id of this widget. */
  readonly id: string;
  /** The name of this widget on the Overlays page. */
  readonly name: string;
}

/** Pipeline actions the widget runs as the channel owner, within the owner's own permissions. */
interface NnzOverlayActions {
  /** Runs one action (e.g. 'tts_synthesize', 'song_pause') with a pipeline step's parameters. Resolves with
   *  the outcome, also when the bot refuses or the action fails; rejects only when the overlay is offline. */
  invoke<T extends keyof NnzActionParams>(actionType: T, params: NnzActionParams[T], variables?: Record<string, string | number>): Promise<NnzActionResult>;
  /** Same call for an action with no required field: params may be left out. */
  invoke<T extends NnzActionsWithOptionalParams>(actionType: T, params?: NnzActionParams[T], variables?: Record<string, string | number>): Promise<NnzActionResult>;
  /** Resolves true only for the first open copy of this widget to claim the key (e.g. a redemption id), for
   *  ten minutes; false when another copy already claimed it. Claim an event before acting on it, so two OBS
   *  sources never both act.
   *  REJECTS (it never resolves false for these) when the overlay does not connect to the bot within 15 seconds
   *  (a call made while the widget loads waits for the connection) or the connection drops mid-call, and when the bot refuses the claim: not authenticated, a widget that is not this channel's
   *  (NOT_FOUND), or an empty key or one over 200 characters (VALIDATION_FAILED). Catch it, or an offline overlay
   *  surfaces as an unhandled rejection. */
  claim(key: string): Promise<boolean>;
}

interface NnzActionResult {
  success: boolean;
  output: string | null;
  error: string | null;
  /** Set when the bot refused to run it: AUTH_REQUIRED (the overlay connection is not signed in),
   *  FORBIDDEN (the token is for another widget, this widget is turned off, or the channel owner may not
   *  run actions), NOT_FOUND (no such widget on this channel, or no such action type) or RATE_LIMITED.
   *  A refusal is not exhaustive: treat an unknown code as a refusal too. */
  errorCode: string | null;
  /** The action's context after the run, e.g. tts.audioUrl and tts.durationMs. */
  variables: Record<string, string>;
}

declare const NomNomz: NnzOverlaySdk;

declare const WIDGET_SETTINGS: Record<string, NnzOpenSettingValue>;
declare const WIDGET_EVENT_SUBSCRIPTIONS: string[];

interface Window {
  NomNomz: NnzOverlaySdk;
  WIDGET_SETTINGS: Record<string, NnzOpenSettingValue>;
  WIDGET_EVENT_SUBSCRIPTIONS: string[];
}
