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

using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// The code-defined chat lines a channel's event response speaks while it follows the platform default, or while
/// its own chat row is on with no text: for each event type that ships ON, and the ad break, five tones of 1–4 varied lines written in that tone's voice (the
/// <c>ToneTemplateCatalog</c> shape, for event responses instead of built-in replies). Every line of an
/// event uses only the placeholders of that event's Informative lines, so a tone never breaks
/// <c>{user}</c>, <c>{count}</c> or <c>{also_said}</c>. The first Informative line of an event is the line
/// the platform seeded before tones existed.
/// </summary>
/// <remarks>
/// Lines are English chat content, like the built-in catalogue — chat is not dashboard copy. Resolution falls
/// back to <see cref="PersonalityTone.Informative"/> for a tone with no lines, and to nothing for an event
/// type the catalogue does not ship.
/// </remarks>
public static class EventResponseToneCatalog
{
    private static readonly IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<string, string[]>
    > Catalog = Build();

    /// <summary>The event types the catalogue ships lines for — the ones that start ON, plus the ad break.</summary>
    public static IReadOnlyList<string> EventTypes { get; } = [.. Catalog.Keys];

    /// <summary>
    /// The lines the bot picks from for <c>(<paramref name="eventType"/>, <paramref name="tone"/>)</c>. Falls
    /// back to Informative when the tone has none; empty when the event type is not in the catalogue.
    /// </summary>
    public static IReadOnlyList<string> Get(string? tone, string eventType)
    {
        if (!Catalog.TryGetValue(eventType, out IReadOnlyDictionary<string, string[]>? tones))
            return [];

        if (
            tones.TryGetValue(PersonalityTone.Normalize(tone), out string[]? lines)
            && lines.Length > 0
        )
            return lines;

        return tones.TryGetValue(PersonalityTone.Informative, out string[]? informative) switch
        {
            true => informative,
            false => [],
        };
    }

    /// <summary>One random line for the tone, never the one drawn last time, or null when there is none.</summary>
    public static string? Pick(string? tone, string eventType)
    {
        IReadOnlyList<string> lines = Get(tone, eventType);
        return (lines.Count == 0) switch
        {
            true => null,
            false => NoImmediateRepeatPicker.Pick(
                lines,
                $"event-response:{eventType}:{PersonalityTone.Normalize(tone)}"
            ),
        };
    }

    /// <summary>
    /// The lines a row that follows the platform default speaks from: the platform admin's text alone when
    /// there is one, else the catalogue lines for the channel's tone.
    /// </summary>
    public static IReadOnlyList<string> FollowingLines(
        string? platformMessage,
        string? tone,
        string eventType
    ) => string.IsNullOrWhiteSpace(platformMessage) ? Get(tone, eventType) : [platformMessage];

    /// <summary>The first Informative line — the default a channel on the default tone sees first.</summary>
    public static string? FirstInformative(string eventType) =>
        Get(PersonalityTone.Informative, eventType) is { Count: > 0 } lines ? lines[0] : null;

    /// <summary>
    /// The text a chat row really owns: null for blank text and for a copy of the event's shown Informative
    /// default. A row saved while the dashboard pre-filled that default holds it as literal text, which would
    /// freeze every channel on the Informative voice; treating it as "no text" keeps the row on its tone.
    /// </summary>
    public static string? OwnText(string eventType, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return null;

        return string.Equals(
            message.Trim(),
            FirstInformative(eventType),
            StringComparison.Ordinal
        ) switch
        {
            true => null,
            false => message,
        };
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string[]>> Build()
    {
        Dictionary<string, IReadOnlyDictionary<string, string[]>> catalog = new(
            StringComparer.Ordinal
        );

        Add(
            catalog,
            "channel.follow",
            informative:
            [
                "Welcome {user}! Thanks for the follow!",
                "Thanks for following, {user}. Welcome to the channel.",
                "{user} just followed. Welcome!",
            ],
            friendly:
            [
                "Welcome, {user}! So happy you followed. Make yourself at home!",
                "{user} followed! Thank you, you are going to fit right in!",
                "Thanks for the follow, {user}. We are glad you are here!",
            ],
            sassy:
            [
                "{user} followed. Bold of you to commit before seeing the whole stream. Welcome.",
                "Welcome {user}. The follow button is free, but I will pretend it took courage.",
                "{user} is now a follower. No refunds, no returns, lots of chat.",
            ],
            hype:
            [
                "{user} JUST FOLLOWED! WELCOME TO THE SQUAD!",
                "NEW FOLLOWER ALERT! WELCOME, {user}! LET'S GO!",
                "{user} IS IN THE HOUSE! THANKS FOR THE FOLLOW!",
            ],
            chill:
            [
                "welcome {user}, thanks for the follow.",
                "{user} followed. nice to have you.",
                "hey {user}. glad you're here.",
            ]
        );

        Add(
            catalog,
            "channel.subscribe",
            informative:
            [
                "{user} just subscribed! Thank you for the support!",
                "Thank you for subscribing, {user}!",
                "{user} is now a subscriber. Thank you!",
            ],
            friendly:
            [
                "{user} subscribed! Thank you so much, you are wonderful!",
                "Welcome to the family, {user}! Thank you for subscribing!",
                "Thanks for the sub, {user}. It means the world!",
            ],
            sassy:
            [
                "{user} subscribed. Money has changed hands and I am legally required to be grateful. Thank you!",
                "{user} just subbed. Great taste, questionable timing, zero regrets. Thanks!",
                "A sub from {user}! I would clap, but I have no hands. Thank you.",
            ],
            hype:
            [
                "{user} JUST SUBSCRIBED! THANK YOU! THE HYPE IS REAL!",
                "SUB ALERT! {user} IS IN! LET'S GOOO!",
                "{user} SUBBED AND THE CHAT JUST GOT LOUDER! THANK YOU!",
            ],
            chill:
            [
                "{user} subscribed. thanks, appreciate it.",
                "thanks for the sub, {user}.",
                "{user} is a sub now. nice.",
            ]
        );

        Add(
            catalog,
            "channel.subscription.gift",
            informative:
            [
                "{user} gifted {count} sub(s)! How generous!",
                "Thank you {user} for gifting {count} sub(s)!",
                "{user} gave {count} sub(s) to the community. Thank you!",
            ],
            friendly:
            [
                "{user} gifted {count} sub(s)! You are so generous, thank you!",
                "Wow {user}, {count} gifted sub(s). What a kind thing to do!",
                "Thank you {user} for spreading the love with {count} sub(s)!",
            ],
            sassy:
            [
                "{user} gifted {count} sub(s). Some people are just showing off, and honestly, we love it.",
                "{count} gifted sub(s) from {user}. Generosity on this scale is basically bragging. Thanks!",
                "{user} handed out {count} sub(s) like it was free. It was not. Thank you!",
            ],
            hype:
            [
                "{user} GIFTED {count} SUB(S)! ABSOLUTE LEGEND!",
                "{count} GIFTED SUB(S) FROM {user}! THE GENEROSITY IS INSANE!",
                "{user} IS GIVING AWAY {count} SUB(S)! LET'S GOOO!",
            ],
            chill:
            [
                "{user} gifted {count} sub(s). thanks, that's generous.",
                "thanks for the {count} gifted sub(s), {user}.",
                "{user} gave {count} sub(s). big.",
            ]
        );

        Add(
            catalog,
            "channel.subscription.gift.anonymous",
            informative:
            [
                "An anonymous gifter gave {count} sub(s) to the community!",
                "Thank you to our anonymous gifter for {count} sub(s)!",
                "{count} sub(s) gifted anonymously. Thank you!",
            ],
            friendly:
            [
                "A kind anonymous gifter gave {count} sub(s) to the community. Thank you, whoever you are!",
                "Someone anonymous gifted {count} sub(s). Thank you, mystery friend!",
                "{count} sub(s) from a generous secret gifter. What a gift!",
            ],
            sassy:
            [
                "An anonymous gifter dropped {count} sub(s) and vanished. Mysterious. Suspiciously generous. Thank you.",
                "{count} sub(s) from someone who will not give their name. Very cool. Very shady. Thank you!",
                "Anonymous gift: {count} sub(s). We may never know who. The mystery is part of the charm.",
            ],
            hype:
            [
                "AN ANONYMOUS GIFTER JUST DROPPED {count} SUB(S)! WHO ARE YOU?! THANK YOU!",
                "{count} SUB(S) FROM A MYSTERY LEGEND! THANK YOU, WHOEVER YOU ARE!",
                "SECRET GIFTER ALERT! {count} SUB(S) FOR THE COMMUNITY!",
            ],
            chill:
            [
                "an anonymous gifter gave {count} sub(s). thanks, whoever you are.",
                "{count} sub(s) from a mystery gifter. nice.",
                "someone gifted {count} sub(s) quietly. thank you.",
            ]
        );

        Add(
            catalog,
            "channel.subscription.gift.received",
            informative:
            [
                // The old bot's one gifted-sub sentence, kept as the only Informative line so the default speaks it every time.
                "@{user} been gifted a tier {tier} subscription!",
                "{gifter} gifted a tier {tier} sub to {user}!",
            ],
            friendly:
            [
                "{user} got a gifted tier {tier} sub from {gifter}. Welcome, and enjoy it!",
                "Welcome {user}! {gifter} just made your day with a tier {tier} sub!",
                "A gifted tier {tier} sub for {user}, thanks to {gifter}. How lovely!",
            ],
            sassy:
            [
                "{user} got a gifted tier {tier} sub from {gifter}. Free stuff, and it is not even a trap.",
                "{gifter} picked {user} for a gifted sub. Tier {tier}, no strings. Lucky day, {user}.",
                "{user} just got a tier {tier} sub for free. {gifter} just hands out good things. Rude, honestly.",
            ],
            hype:
            [
                "{user} JUST GOT A GIFTED TIER {tier} SUB FROM {gifter}! LET'S GO!",
                "A GIFTED SUB FOR {user}! {gifter} IS A LEGEND OF A GIFTER!",
                "WELCOME {user}! {gifter} HOOKED YOU UP WITH A TIER {tier} SUB!",
            ],
            chill:
            [
                "{user} got a gifted tier {tier} sub from {gifter}. enjoy.",
                "a gifted sub for {user} from {gifter}. nice.",
                "{gifter} gifted {user} a tier {tier} sub. welcome.",
            ]
        );

        Add(
            catalog,
            "channel.subscription.gift.received.anonymous",
            informative:
            [
                "An anonymous gifter gave a sub to {user}!",
                "{user} received a gifted sub from an anonymous gifter. Enjoy it!",
                "A mystery gifter subscribed {user}. Welcome!",
            ],
            friendly:
            [
                "A kind stranger gifted {user} a sub. Welcome and enjoy!",
                "{user} got a surprise gifted sub from someone anonymous. How lovely!",
                "Someone anonymous just made {user}'s day with a gifted sub!",
            ],
            sassy:
            [
                "An anonymous gifter picked {user} for a sub. No name, no note, just vibes.",
                "{user} got a sub from someone who wants no credit. Suspiciously nice.",
                "A mystery person subbed {user}. Lucky, and probably not a trap.",
            ],
            hype:
            [
                "AN ANONYMOUS GIFTER JUST HOOKED UP {user} WITH A SUB! LET'S GO!",
                "{user} GOT A MYSTERY GIFTED SUB! WELCOME!",
                "SECRET GIFTER STRIKES AGAIN! {user} IS SUBBED!",
            ],
            chill:
            [
                "an anonymous gifter gave {user} a sub. enjoy.",
                "{user} got a mystery sub. nice.",
                "someone gifted {user} a sub quietly.",
            ]
        );

        // {also_said} is a ready-made clause that starts with a space, so it always closes the line.
        Add(
            catalog,
            "channel.subscription.message",
            informative:
            [
                "{user} resubscribed for {months} months! Thank you!{also_said}",
                "Thank you {user} for {months} months of support!{also_said}",
                "{user} is back for month {months}. Thank you!{also_said}",
            ],
            friendly:
            [
                "{user} resubscribed for {months} months. Thank you so much for sticking around!{also_said}",
                "{months} months already, {user}! Thanks for being part of the community!{also_said}",
                "Welcome back, {user}! {months} months of support means the world!{also_said}",
            ],
            sassy:
            [
                "{user} resubscribed for {months} months. At this point they basically live here. Thanks!{also_said}",
                "{months} months, {user}? The commitment is strong. We are honoured and a little concerned.{also_said}",
                "{user} has been here {months} months and keeps coming back. Loyalty or a very sticky habit. Thank you!{also_said}",
            ],
            hype:
            [
                "{user} RESUBSCRIBED FOR {months} MONTHS! ABSOLUTE LEGEND!{also_said}",
                "{months} MONTHS AND STILL GOING! THANK YOU {user}!{also_said}",
                "{user} IS BACK FOR {months} MONTHS! THE LOYALTY IS INSANE!{also_said}",
            ],
            chill:
            [
                "{user} resubscribed for {months} months. thanks.{also_said}",
                "{months} months already, {user}. appreciate it.{also_said}",
                "thanks for {months} months, {user}.{also_said}",
            ]
        );

        Add(
            catalog,
            "channel.cheer",
            informative:
            [
                "{user} cheered {amount}! Thank you!{also_said}",
                "Thank you {user} for the {amount}!{also_said}",
                "{user} cheered with {amount}. Thank you for the support!{also_said}",
            ],
            friendly:
            [
                "{user} cheered {amount}. Thank you so much!{also_said}",
                "Wow, {amount} from {user}! You are the best!{also_said}",
                "Thank you {user} for {amount}. You are so kind!{also_said}",
            ],
            sassy:
            [
                "{user} cheered {amount}. Actual money for pixels. I respect it. Thank you.{also_said}",
                "{amount} from {user}. The economy of tiny animated things continues. Thank you!{also_said}",
                "{user} threw {amount} our way. Correct behaviour. Thanks!{also_said}",
            ],
            hype:
            [
                "{user} CHEERED {amount}! LET'S GOOO!{also_said}",
                "{amount} FROM {user}! THE CHAT IS SHAKING!{also_said}",
                "{user} JUST DROPPED {amount}! ABSOLUTE LEGEND!{also_said}",
            ],
            chill:
            [
                "{user} cheered {amount}. thanks.{also_said}",
                "{amount} from {user}. appreciate it.{also_said}",
                "thanks for the {amount}, {user}.{also_said}",
            ]
        );

        Add(
            catalog,
            "channel.raid",
            informative:
            [
                "{user} is raiding with {viewers} viewers! Welcome raiders!",
                "Welcome raiders! {user} brought {viewers} viewers.",
                "Incoming raid from {user} with {viewers} viewers. Welcome!",
            ],
            friendly:
            [
                "{user} raided with {viewers} viewers. Welcome, everyone, make yourselves at home!",
                "Welcome raiders! Thank you {user} for bringing {viewers} friends!",
                "{viewers} new faces from {user}'s raid. So glad you are here!",
            ],
            sassy:
            [
                "{user} raided with {viewers} viewers. Chat, act natural. Raiders, the good chairs are taken. Welcome anyway.",
                "{viewers} raiders from {user}. Please look busy. Welcome!",
                "Here comes {user} with {viewers} viewers. We were not ready. Welcome anyway.",
            ],
            hype:
            [
                "{user} IS RAIDING WITH {viewers} VIEWERS! WELCOME RAIDERS! LET'S GOOO!",
                "RAID INCOMING FROM {user}! {viewers} NEW FRIENDS! MAKE SOME NOISE!",
                "{viewers} RAIDERS FROM {user}! THE CHAT JUST EXPLODED! WELCOME!",
            ],
            chill:
            [
                "{user} raided with {viewers} viewers. welcome, raiders.",
                "welcome raiders. thanks {user} for the {viewers}.",
                "{viewers} raiders from {user}. hey all.",
            ]
        );

        Add(
            catalog,
            "channel.poll.end",
            informative:
            [
                "\U0001F4CA Poll ended: \"{poll.title}\" \u2014 {if.empty:{poll.winner}|Nobody voted.|Winner: {poll.winner}{poll.winner.percentage} \\| {poll.results}}",
            ],
            friendly:
            [
                "The poll \"{poll.title}\" is done! {if.empty:{poll.winner}|Nobody voted this time.|{poll.winner} won{poll.winner.percentage}. Thank you all for voting!}",
                "{if.empty:{poll.winner}|No votes for \"{poll.title}\" this time.|Thanks for voting! \"{poll.title}\" went to {poll.winner}{poll.winner.percentage}.}",
            ],
            sassy:
            [
                "\"{poll.title}\" is settled. {if.empty:{poll.winner}|Nobody voted. Bold of you all.|{poll.winner} won{poll.winner.percentage}. The rest of you can sulk quietly.}",
                "{if.empty:{poll.winner}|Zero votes on \"{poll.title}\". Democracy took a nap.|{poll.winner} takes the poll \"{poll.title}\"{poll.winner.percentage}. Democracy has spoken.}",
            ],
            hype:
            [
                "THE POLL IS IN! {if.empty:{poll.winner}|NOBODY VOTED! NEXT TIME!|{poll.winner} WINS \"{poll.title}\"{poll.winner.percentage}! LET'S GOOO!}",
                "{if.empty:{poll.winner}|NO VOTES THIS TIME! WE GO AGAIN!|{poll.winner} TAKES THE POLL{poll.winner.percentage}! THANK YOU FOR VOTING!}",
            ],
            chill:
            [
                "poll's done. {if.empty:{poll.winner}|nobody voted.|{poll.winner} won{poll.winner.percentage}.}",
                "{if.empty:{poll.winner}|no votes on \"{poll.title}\". all good.|\"{poll.title}\" went to {poll.winner}{poll.winner.percentage}. thanks for voting.}",
            ]
        );

        Add(
            catalog,
            "channel.ban",
            informative:
            [
                "@{user} has been banned from the channel. Reason: {reason}",
                "@{user} has been banned from the channel by {moderator}. Duration: {duration}. Reason: {reason}",
            ],
            friendly:
            [
                "{user} has been banned from the channel ({duration}). Reason: {reason}",
                "{moderator} has had to ban {user} ({duration}). Reason: {reason}",
            ],
            sassy:
            [
                "{user} has been shown the door by {moderator} ({duration}). Reason: {reason}",
                "Bye {user}. {moderator} says it is {duration}. Reason: {reason}",
            ],
            hype:
            [
                "{user} HAS BEEN BANNED BY {moderator}! DURATION: {duration}! REASON: {reason}",
                "BANHAMMER! {user} IS GONE ({duration})! REASON: {reason}",
            ],
            chill:
            [
                "{user} has been banned ({duration}). reason: {reason}",
                "{moderator} banned {user}. {duration}. {reason}",
            ]
        );

        Add(
            catalog,
            "channel.unban",
            informative:
            [
                "@{user} has been unbanned from the channel.",
                "@{user} has been unbanned by {moderator}.",
            ],
            friendly:
            [
                "{user} has been unbanned. Welcome back!",
                "{moderator} unbanned {user}. A fresh start!",
            ],
            sassy:
            [
                "{user} is unbanned. Try to behave this time.",
                "{moderator} unbanned {user}. We will be watching.",
            ],
            hype:
            [
                "{user} IS UNBANNED! WELCOME BACK!",
                "{moderator} UNBANNED {user}! THE LEGEND RETURNS!",
            ],
            chill: ["{user} is unbanned. welcome back.", "{moderator} unbanned {user}."]
        );

        Add(
            catalog,
            "channel.moderator.add",
            informative:
            [
                "@{user} has been added as a moderator in the channel.",
                "@{user} is now a moderator in the channel.",
            ],
            friendly:
            [
                "{user} is now a moderator. Thank you for helping out!",
                "Welcome to the mod team, {user}!",
            ],
            sassy:
            [
                "{user} is now a moderator. Do try not to enjoy the power too much.",
                "{user} got the sword. Chat, behave.",
            ],
            hype: ["{user} IS NOW A MODERATOR! LET'S GOOO!", "NEW MOD ALERT! WELCOME {user}!"],
            chill: ["{user} is now a moderator.", "welcome to the mod team, {user}."]
        );

        Add(
            catalog,
            "channel.moderator.remove",
            informative:
            [
                "@{user} has been removed as a moderator in the channel.",
                "@{user} is no longer a moderator in the channel.",
            ],
            friendly:
            [
                "{user} is no longer a moderator. Thank you for your help!",
                "Thanks for modding, {user}!",
            ],
            sassy:
            [
                "{user} has been relieved of their moderator duties.",
                "{user} handed back the sword.",
            ],
            hype:
            [
                "{user} IS NO LONGER A MODERATOR! THANK YOU FOR YOUR SERVICE!",
                "MOD DUTY OVER FOR {user}! RESPECT!",
            ],
            chill: ["{user} is no longer a moderator.", "thanks for modding, {user}."]
        );

        // The ad-break default ships off; these lines speak for a channel that turns its own row on and leaves
        // the text empty. {user} is empty on an automatic break, so the lines use only the duration.
        Add(
            catalog,
            "channel.ad_break.begin",
            informative: ["An ad break has started for {ad.duration}. Please stay tuned!"],
            friendly:
            [
                "Quick ad break for {ad.duration}! Grab a drink and stretch, we will see you soon!",
                "Ads for {ad.duration}, friends. Thank you for sticking around!",
                "Ads are on for {ad.duration}. Go hydrate, we will be right here!",
            ],
            sassy:
            [
                "Ads for {ad.duration}. Yes, again. Go stretch before your spine files a complaint.",
                "The ads are here for {ad.duration}. Blame capitalism, not me.",
                "{ad.duration} of ads. Perfect time to drink some water, since you clearly forgot.",
                "Ad break, {ad.duration}. Do not even think about leaving, I will know.",
            ],
            hype:
            [
                "AD BREAK FOR {ad.duration}! STRETCH, HYDRATE, COME BACK STRONGER!",
                "{ad.duration} OF ADS! GET UP, GET MOVING, WE ARE BACK SOON!",
                "ADS FOR {ad.duration}! DON'T YOU DARE LEAVE, THE HYPE CONTINUES AFTER!",
            ],
            chill:
            [
                "ads for {ad.duration}. good time to stretch.",
                "short ad break, {ad.duration}. we'll be here.",
                "ads rolling for {ad.duration}. grab some water.",
            ]
        );

        // The end of the break, said once its duration passed and the stream is still live. Only {ad.duration} is set.
        Add(
            catalog,
            "channel.ad_break.end",
            informative: ["The ad break has ended. Thanks for your patience!"],
            friendly:
            [
                "The ads are done, friends. Thank you for waiting with us!",
                "We are back! Thanks for sticking around through the ads.",
            ],
            sassy:
            [
                "The ads are over. You survived. I am proud of you.",
                "Ads done. Welcome back, I knew you would not leave.",
            ],
            hype:
            [
                "ADS ARE OVER! WE ARE BACK! THANK YOU FOR STAYING!",
                "THE ADS ARE GONE! LET'S GO!",
            ],
            chill: ["ads are done. thanks for waiting.", "we're back. thanks for hanging on."]
        );

        // A moderator anniversary ships off. These lines speak when a streamer switches it on without a text.
        Add(
            catalog,
            "engagement.modiversary",
            informative:
            [
                "{user} has been a moderator here for {engagement.months} months. Thank you!",
                "Moderator anniversary: {user}, {engagement.months} months.",
            ],
            friendly:
            [
                "{user} has been helping us for {engagement.months} months now. Thank you so much!",
                "Happy mod anniversary, {user}! {engagement.months} months already!",
            ],
            sassy:
            [
                "{user} has been a mod for {engagement.months} months. Nobody took the sword away yet.",
                "{engagement.months} months of modding, {user}. And still no pay.",
            ],
            hype:
            [
                "{engagement.months} MONTHS AS A MOD! LET'S HEAR IT FOR {user}!",
                "HAPPY MOD ANNIVERSARY {user}! {engagement.months} MONTHS! LET'S GOOO!",
            ],
            chill:
            [
                "{engagement.months} months as a mod, {user}. thanks for being here.",
                "happy mod anniversary, {user}. {engagement.months} months.",
            ]
        );

        // The stream just went live: the bot wishes the streamer a good stream. Only {broadcaster} is used, so
        // a line never shows an empty title or game.
        Add(
            catalog,
            "stream.online",
            informative:
            [
                "{broadcaster} is live! Have a great stream!",
                "We are live! Have a good stream, {broadcaster}.",
                "{broadcaster} just went live. Wishing you a great stream!",
            ],
            friendly:
            [
                "{broadcaster} is live! Have the best stream, we are right here with you!",
                "Good luck today, {broadcaster}! Have fun and enjoy the stream!",
                "And we are live! Have an awesome stream, {broadcaster}. Chat has your back!",
            ],
            sassy:
            [
                "{broadcaster} is live. Try not to break anything this time. Have a good stream.",
                "Oh look, {broadcaster} remembered to press Go Live. Have a great stream, I guess.",
                "{broadcaster} is live. I will be watching. Closely. Have fun.",
                "We are live. Good luck, {broadcaster}. You will need it.",
            ],
            hype:
            [
                "{broadcaster} IS LIVE! LET'S HAVE AN AMAZING STREAM!",
                "WE ARE LIVE! GOOD LUCK {broadcaster}, LET'S GOOO!",
                "IT'S STREAM TIME! HAVE THE BEST STREAM, {broadcaster}!",
            ],
            chill:
            [
                "{broadcaster} is live. have a good stream.",
                "we're live. enjoy the stream, {broadcaster}.",
                "stream's up. have a nice one, {broadcaster}.",
            ]
        );

        // The warning before the next ad, said once at about 3 minutes. {ad.when} reads "in ~3 minutes" and
        // {ad.seconds} is the break length in seconds.
        Add(
            catalog,
            "channel.ad_break.upcoming",
            informative:
            [
                "Heads up: an ad break is coming {ad.when} ({ad.seconds} seconds long). A good moment to stretch or grab a drink.",
            ],
            friendly:
            [
                "Friends, a short ad break is coming {ad.when} ({ad.seconds} seconds). Perfect time to refill that drink!",
                "Quick heads up: ads {ad.when} for {ad.seconds} seconds. Go stretch, we will wait for you!",
            ],
            sassy:
            [
                "Ads {ad.when} for {ad.seconds} seconds. A rare chance to touch grass. Use it wisely.",
                "{ad.seconds} seconds of ads {ad.when}. Go outside, look at the sun, come back before it gets weird.",
                "Ads {ad.when}. That is {ad.seconds} seconds to finally drink some water. I am watching.",
                "Ads {ad.when} for {ad.seconds} seconds. Your posture called. It wants a break too.",
            ],
            hype:
            [
                "ADS {ad.when}! {ad.seconds} SECONDS TO TOUCH GRASS! GO GO GO!",
                "AD BREAK {ad.when}! {ad.seconds} SECONDS! HYDRATE, STRETCH, RETURN!",
            ],
            chill:
            [
                "ads {ad.when}, {ad.seconds} seconds. good time to touch some grass.",
                "heads up, ad break {ad.when} for {ad.seconds} seconds. stretch a bit.",
            ]
        );

        // A new clip made while the channel is live. {clip.creator} made it, {clip.title} names it, {clip.url} is the link.
        Add(
            catalog,
            "channel.clip.created",
            informative: ["{clip.creator} clipped \"{clip.title}\": {clip.url}"],
            friendly:
            [
                "{clip.creator} made a new clip, \"{clip.title}\". Take a look: {clip.url}",
                "Nice one, {clip.creator}! \"{clip.title}\" is a clip now: {clip.url}",
            ],
            sassy:
            [
                "{clip.creator} clipped \"{clip.title}\". Bold choice. Watch it here: {clip.url}",
                "New clip from {clip.creator}: \"{clip.title}\". Judge it yourself: {clip.url}",
            ],
            hype:
            [
                "NEW CLIP FROM {clip.creator}! \"{clip.title}\" {clip.url}",
                "{clip.creator} JUST CLIPPED \"{clip.title}\"! WATCH IT: {clip.url}",
            ],
            chill:
            [
                "{clip.creator} clipped \"{clip.title}\". {clip.url}",
                "new clip by {clip.creator}: \"{clip.title}\" {clip.url}",
            ]
        );

        return catalog;
    }

    /// <summary>Registers one event type's five tones. Every tone is required, keeping the catalogue complete.</summary>
    private static void Add(
        Dictionary<string, IReadOnlyDictionary<string, string[]>> catalog,
        string eventType,
        string[] informative,
        string[] friendly,
        string[] sassy,
        string[] hype,
        string[] chill
    ) =>
        catalog[eventType] = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [PersonalityTone.Informative] = informative,
            [PersonalityTone.Friendly] = friendly,
            [PersonalityTone.Sassy] = sassy,
            [PersonalityTone.Hype] = hype,
            [PersonalityTone.Chill] = chill,
        };
}
