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

using NomNomzBot.Api.Hubs.Broadcasters;

namespace NomNomzBot.Api.Hubs;

/// <summary>Every <c>ChannelEvents</c> type the chat draws, with the names of the types this layer stores itself.</summary>
internal static class StoredChatEvents
{
    public const string AdBreakBegin = "channel.ad_break.begin";
    public const string AutomaticReward = "channel.channel_points_automatic_reward_redemption.add";
    public const string CharityStart = "channel.charity_campaign.start";
    public const string CharityStop = "channel.charity_campaign.stop";
    public const string CustomPowerUp = "channel.custom_power_up_redemption.add";
    public const string GoalBegin = "channel.goal.begin";
    public const string GoalEnd = "channel.goal.end";
    public const string HypeTrainBegin = "channel.hype_train.begin";
    public const string HypeTrainProgress = "channel.hype_train.progress";
    public const string PowerUp = "channel.power_up";
    public const string ShoutoutReceived = "channel.shoutout.receive";
    public const string ShoutoutSent = "channel.shoutout.create";
    public const string StreamOffline = "stream.offline";
    public const string StreamOnline = "stream.online";

    // The names the hype train alert handlers store the train and its level under.
    public const string HypeTrainIdKey = "hype_train.id";
    public const string HypeTrainLevelKey = "hype_train.level";

    // A redemption line carries its own facts, so its type names only the public-kinds list entry.
    private const string Redemption = "redemption";

    public static readonly IReadOnlyDictionary<string, StoredChatEvent> ByStoredType =
        new Dictionary<string, StoredChatEvent>(StringComparer.Ordinal)
        {
            ["channel.follow"] = new("follow")
            {
                HeldNamePlaceholder = FollowBroadcastHandler.HeldNamePlaceholder,
            },
            ["channel.subscribe"] = new("subscription"),
            ["channel.subscription.message"] = new("resub"),
            ["channel.subscription.gift"] = new("gift") { AmountKeys = ["giftCount", "count"] },
            ["channel.cheer"] = new("cheer") { AmountKeys = ["bits"] },
            ["channel.raid"] = new("raid")
            {
                AmountKeys = ["viewerCount", "viewers"],
                HeldNamePlaceholder = RaidBroadcastHandler.HeldNamePlaceholder,
            },
            [HypeTrainBegin] = HypeTrain("hype_train_begin"),
            [HypeTrainProgress] = HypeTrain("hype_train_progress"),
            ["channel.hype_train.end"] = HypeTrain("hype_train_end"),
            ["channel.poll.begin"] = Vote("poll_begin"),
            ["channel.poll.end"] = Vote("poll_end"),
            ["channel.prediction.begin"] = Vote("prediction_begin"),
            ["channel.prediction.lock"] = Vote("prediction_lock"),
            ["channel.prediction.end"] = Vote("prediction_end"),
            [AdBreakBegin] = new("ad_break_begin")
            {
                AmountKeys = ["ad.seconds"],
                IsPersonal = false,
            },
            [ShoutoutSent] = new("shoutout_sent"),
            [ShoutoutReceived] = new("shoutout_received") { AmountKeys = ["viewerCount"] },
            ["channel.moderator.add"] = new("moderator_added"),
            ["channel.moderator.remove"] = new("moderator_removed"),
            ["channel.vip.add"] = new("vip_added"),
            ["channel.vip.remove"] = new("vip_removed"),
            [StreamOnline] = Titled("stream_online"),
            [StreamOffline] = Titled("stream_offline"),
            [GoalBegin] = Titled("goal_begin") with { AmountKeys = ["targetAmount"] },
            [GoalEnd] = Titled("goal_end") with { AmountKeys = ["currentAmount"] },
            [CharityStart] = Titled("charity_start"),
            [CharityStop] = Titled("charity_stop"),
            ["channel.channel_points_custom_reward_redemption.add"] = new(Redemption)
            {
                IsRedemption = true,
            },
            [AutomaticReward] = new(Redemption) { IsRedemption = true },
            [PowerUp] = new(Redemption) { IsRedemption = true },
            [CustomPowerUp] = new(Redemption) { IsRedemption = true },
        };

    /// <summary>The stored types this audience may read. A list, so the database filters on it.</summary>
    public static List<string> TypesFor(ChatAudience audience) =>
        [
            .. ByStoredType
                .Where(entry =>
                    audience == ChatAudience.Team
                    || entry.Value.IsRedemption
                    || ViewerChatEvents.IsPublicLine(entry.Value.Type)
                )
                .Select(entry => entry.Key),
        ];

    private static StoredChatEvent HypeTrain(string type) =>
        new(type) { AmountKeys = [HypeTrainLevelKey], IsPersonal = false };

    private static StoredChatEvent Vote(string type) =>
        new(type) { TitleKeys = ["poll.title", "prediction.title"], IsPersonal = false };

    private static StoredChatEvent Titled(string type) =>
        new(type) { TitleKeys = ["title"], IsPersonal = false };
}
