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

using FluentAssertions;
using NomNomzBot.Api.Hubs.Broadcasters;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A widget event payload carries the whole object the bot holds, never a trimmed copy. This lists every payload type
/// the registry names, with the fields each one carries today. Taking a field away fails here; a new payload type
/// fails until it is listed. Adding a field is allowed: add it to the list.
/// </summary>
public sealed class WidgetEventPayloadFullObjectsGuardTests
{
    private const string Inventory = """
        AdScheduleWidgetPayload: DurationSeconds, LastAdAt, NextAdAt, PrerollFreeTimeSeconds, SnoozeCount, SnoozeRefreshAt, TimeUntilNextAdSeconds
        AdUpcomingWidgetPayload: DurationSeconds, NextAdAt, SecondsUntilAd, ThresholdSeconds
        ChatClearedDto: ClearedByUserId, KeepsMessages
        ChatMessageEnrichedWidgetPayload: Description, ImageUrl, LinkUrl, MessageId, Provider, Title, UserDisplayName, UserLogin
        CheerAlertDto: Amount, AmountDisplay, Anonymous, Bits, DisplayName, ImageUrl, LeaderboardHidden, Message, Provider, User, UserId
        CountWidgetEventPayload: Metric, Value
        CustomDataWidgetPayload: Fields
        DashboardChatMessageDto: AnimationId, AnnouncementColor, AvatarUrl, Badges, BitsAmount, ChannelId, Color, CumulativeMonths, DisplayName, Fragments, GiftCount, HeldStatus, Hints, Id, IsArtist, IsBroadcaster, IsCheer, IsCommand, IsModerator, IsSubscriber, IsVip, Kind, Message, MessageType, NoticeType, OverlayLine, Paint, Pronouns, Provider, RaidViewerCount, RecipientDisplayName, RecipientUserId, Removed, ReplyParentMessageBody, ReplyParentUserName, ReplyThreadParentMessageId, ReplyToMessageId, SourceBadges, SourceChannelAvatarUrl, SourceChannelId, SourceChannelName, SubTier, SystemText, Timestamp, UserId, UserType, Username
        FollowAlertDto: AvatarUrl, CommunityStanding, DisplayName, FollowedAt, Login, Pronouns, Provider, User, UserId
        GameCancelledFrame: Cancelled, Kind, Reason
        GameDropFrame: Bumped, Distance, DropId, FlightMs, Hit, Image, Kind, Landed, LandingX, Path, Player, RawLandingX, Score, Seed, SpawnX
        GameJoinFrame: Entrants, Kind, Player, Pot, Stake
        GameResultsFrame: Kind, Payout, Pot, Radius, Results, Target, Winner
        GameRoundOpenFrame: GameType, Kind, LobbySeconds, Radius, Target
        GiftSubAlertDto: Amount, Anonymous, Count, GifterDisplayName, GifterId, Provider, Tier, User
        GoalWidgetEventPayload: Description, GoalId, Metric, Target, Value
        HypeTrainBeganAlertDto: ExpiresAt, Goal, HypeTrainId, Level, Progress, TopContributions, Total
        HypeTrainEndedAlertDto: EndedAt, HypeTrainId, Level, TopContributions, Total
        HypeTrainProgressAlertDto: ExpiresAt, Goal, HypeTrainId, Level, Progress, TopContributions, Total
        MediaPopPayload: Animation, DurationMs, Fit, Height, Kind, Url, Volume, Width, X, Y
        MediaShareCommandWidgetPayload: Command, DurationSeconds, MediaRef, PositionSeconds, RequestId, SourceType, SourceUrl, Title, Volume
        MessageDeletedDto: DeletedByDisplayName, DeletedByUserId, MessageId, TargetUserId
        ModActionDto: Action, BroadcasterId, DurationSeconds, ModeratorDisplayName, ModeratorId, Reason, TargetAvatarUrl, TargetCommunityStanding, TargetDisplayName, TargetPlatform, TargetPronouns, TargetUserId, Timestamp
        NowPlayingShapeDto: AlbumArtUrl, Artists, BlockedReason, DurationMs, Engine, IsPlaying, ItemId, Muted, ProgressMs, RequestedBy, State, Title, Volume
        NowPlayingWidgetPayload: ArtUrl, Artist, DurationMs, IsPlaying, ObservedAt, ProgressMs, Provider, RequestedBy, RequestedByColor, Track, TrackUri
        PlaySoundPayload: Handle, PlaybackUrl, Synced, Volume
        PollBeganAlertDto: Choices, DurationSeconds, EndsAt, PollId, Title
        PollEndedAlertDto: Choices, PollId, Status, Title, WinningChoiceId
        PollProgressAlertDto: Choices, EndsAt, PollId, Title
        PredictionBeganAlertDto: LocksAt, Outcomes, PredictionId, Title, WindowSeconds
        PredictionEndedAlertDto: Outcomes, PredictionId, Status, Title, WinningOutcomeId
        PredictionLockedAlertDto: Outcomes, PredictionId, Title
        PredictionProgressAlertDto: LocksAt, Outcomes, PredictionId, Title
        RaidAlertDto: FromDisplayName, FromLogin, FromUserId, User, ViewerCount, Viewers
        ResubAlertDto: DisplayName, Message, Months, Provider, Streak, Tier, User, UserId
        RetractPayload: AuthorPlatform, AuthorUserId, BroadcasterId, Reason, SourceMessageId
        RewardRedeemedDto: AvatarUrl, BroadcasterId, CommunityStanding, Cost, EventId, Pronouns, RedemptionId, RewardId, RewardTitle, Timestamp, UserColor, UserDisplayName, UserId, UserInput
        RoleChangedAlertDto: AvatarUrl, CommunityStanding, Pronouns, UserDisplayName, UserId, UserLogin
        ShoutoutClipPayload: BroadcasterName, ClipId, CreatorName, DurationSeconds, EmbedUrl, Title
        ShoutoutReceivedAlertDto: AvatarUrl, CommunityStanding, FromBroadcasterDisplayName, FromBroadcasterId, FromBroadcasterLogin, Pronouns, ViewerCount
        ShoutoutSentAlertDto: ToDisplayName, ToUserId
        SrQueueWidgetPayload: Items
        StageEffectPayload: Color, DurationMs, Intensity, Preset, Text
        StopSoundPayload: All, Handle
        StreamStatsDto: Bits, Channel, Chat, CommandsRun, Duration, Followers, Gifters, HypeTrain, NewFollowers, PeakViewers, RaidsIn, Redemptions, SelfSubs, SongRequesters, Stream, Subs, TopChatters
        SubscriptionAlertDto: DisplayName, Provider, Tier, User, UserId
        SupporterAlertPayload: Amount, AmountMinor, Currency, IsRecurring, Kind, MessageText, Quantity, SupporterDisplayName, Tier, User
        TrackSavedWidgetPayload: Artist, IsSaved, Track, TrackUri
        TtsSpeakWidgetPayload: AudioUrl, DurationMs, Text, User, Voice
        UserMessagesClearedDto: TargetPlatform, TargetUserDisplayName, TargetUserId, TargetUserLogin
        VoiceTriggerWidgetEventPayload: Count, StickerImageUrl, VoiceTriggerId, Word
        YouTubePlayWidgetPayload: EndSeconds, StartSeconds, TrackUri, VideoId
        YouTubeSeekWidgetPayload: PositionMs
        YouTubeTransportWidgetPayload:
        YouTubeVolumeWidgetPayload: FadeMs, Percent
        """;

    private static Dictionary<string, string[]> Carried() =>
        Inventory
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(':', 2))
            .ToDictionary(
                parts => parts[0],
                parts =>
                    parts[1]
                        .Split(
                            ',',
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                        )
            );

    private static Dictionary<string, Type> RegistryTypes()
    {
        WidgetEventPayloadRegistry registry = new();
        return registry
            .Events.SelectMany(entry =>
                entry.Variants is { Count: > 0 } ? entry.Variants
                : entry.PayloadType is null ? []
                : [entry.PayloadType]
            )
            .Append(registry.CustomEventPayloadType)
            .DistinctBy(type => type.Name)
            .ToDictionary(type => type.Name);
    }

    [Fact]
    public void Every_payload_type_the_registry_names_is_listed_with_its_fields()
    {
        string[] unlisted = RegistryTypes()
            .Keys.Except(Carried().Keys)
            .Order(StringComparer.Ordinal)
            .ToArray();

        unlisted
            .Should()
            .BeEmpty("list the fields of a new payload type here: " + string.Join(", ", unlisted));
    }

    [Fact]
    public void No_listed_payload_type_has_lost_a_field()
    {
        Dictionary<string, Type> types = RegistryTypes();
        List<string> trimmed = [];

        foreach ((string name, string[] fields) in Carried())
        {
            if (!types.TryGetValue(name, out Type? type))
            {
                trimmed.Add($"{name}: no longer in the registry");
                continue;
            }

            string[] missing = fields
                .Except(type.GetProperties().Select(property => property.Name))
                .ToArray();
            if (missing.Length > 0)
                trimmed.Add($"{name}: lost {string.Join(", ", missing)}");
        }

        trimmed.Should().BeEmpty(string.Join("; ", trimmed));
    }
}
