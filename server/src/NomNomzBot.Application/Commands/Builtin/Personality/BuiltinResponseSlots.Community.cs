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

namespace NomNomzBot.Application.Commands.Builtin.Personality;

/// <summary>
/// Reply slots of the community built-ins (<c>!stats</c>, <c>!quote</c>, <c>!permit</c>, <c>!voice</c>,
/// <c>!media</c>) and the data-rights built-ins.
/// </summary>
public static partial class BuiltinResponseSlots
{
    /// <summary>
    /// <c>!forgetme</c> — self-service GDPR erasure (gdpr-crypto.md §9). Only the friendly completion copy is
    /// customizable; the informed-re-entry clause is appended by the built-in itself and is NOT part of any
    /// template.
    /// </summary>
    public static class Forgetme
    {
        public const string Key = "forgetme";

        /// <summary>Erasure completed — the streamer-stylable "clean slate" sentence (part 1 of the reply).</summary>
        public const string Done = "done";
    }

    /// <summary><c>!stats</c> / <c>!profile</c> — a viewer's headline stats line.</summary>
    public static class Stats
    {
        public const string Key = "stats";

        /// <summary>The composed profile line; <c>{stats.*}</c> variables are set.</summary>
        public const string Profile = "profile";

        /// <summary>The viewer (or the @mentioned name) has no recorded activity in this channel.</summary>
        public const string NotSeen = "notseen";

        /// <summary>The caller's own account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";
    }

    /// <summary><c>!poll</c> — a moderator opens or closes the chat poll; <c>{prefix}</c> is always set.</summary>
    public static class Poll
    {
        public const string Key = "poll";

        /// <summary>The words after the command are not a poll and not "close".</summary>
        public const string Usage = "usage";

        /// <summary>One poll runs at a time, and one is open.</summary>
        public const string AlreadyOpen = "alreadyopen";

        /// <summary>There is no open poll to close.</summary>
        public const string NoneOpen = "noneopen";
    }

    /// <summary><c>!points</c> / <c>!balance</c> — the caller's balance in the channel's currency.</summary>
    public static class Points
    {
        public const string Key = "points";

        /// <summary>The caller's balance; <c>{points.user}</c>, <c>{points.balance}</c> and <c>{points.currency}</c> are set.</summary>
        public const string Balance = "balance";

        /// <summary>The caller's own account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";
    }

    /// <summary>
    /// The shoutout announcement a channel posts when no custom shoutout line is set (not a command — the
    /// shoutout pipeline step and the raid response compose it).
    /// </summary>
    public static class Shoutout
    {
        public const string Key = "shoutout";

        /// <summary>The chat announcement; <c>{target.displayname}</c>, <c>{target.link}</c> and <c>{target.game}</c> are set.</summary>
        public const string Announcement = "announcement";

        /// <summary>The chat reply to a shoutout that waits for Twitch's cooldown; <c>{target.displayname}</c> is set.</summary>
        public const string Queued = "queued";
    }

    /// <summary><c>!quote</c> — the quote library in chat (quotes.md section 4).</summary>
    public static class Quote
    {
        public const string Key = "quote";

        /// <summary>A quote read back (random or by number).</summary>
        public const string Show = "show";

        /// <summary>A random read on a channel with no quotes.</summary>
        public const string Empty = "empty";

        /// <summary>A numbered quote that does not exist (read, edit or delete).</summary>
        public const string NotFound = "notfound";

        /// <summary>A quote was added.</summary>
        public const string Added = "added";

        /// <summary><c>!quote add</c> with no text and no reply target.</summary>
        public const string AddUsage = "addusage";

        /// <summary>The add failed for a reason other than invalid text.</summary>
        public const string AddFailed = "addfailed";

        /// <summary>The quote text was empty or too long.</summary>
        public const string InvalidText = "invalidtext";

        /// <summary>A quote was re-worded.</summary>
        public const string Updated = "updated";

        /// <summary><c>!quote edit</c> without a number and new text.</summary>
        public const string EditUsage = "editusage";

        /// <summary>The edit failed for a reason other than invalid text.</summary>
        public const string EditFailed = "editfailed";

        /// <summary>A quote was deleted.</summary>
        public const string Deleted = "deleted";

        /// <summary><c>!quote del</c> without a number.</summary>
        public const string DeleteUsage = "deleteusage";

        /// <summary>The caller's account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";

        /// <summary>The caller may not add quotes.</summary>
        public const string NoAddPermission = "noaddpermission";

        /// <summary>The caller may not edit quotes.</summary>
        public const string NoEditPermission = "noeditpermission";

        /// <summary>The caller may not delete quotes.</summary>
        public const string NoDeletePermission = "nodeletepermission";
    }

    /// <summary><c>!voice</c> — the viewer self-service TTS voice picker (tts.md section 6.1).</summary>
    public static class Voice
    {
        public const string Key = "voice";

        /// <summary>The viewer has their own voice.</summary>
        public const string Current = "current";

        /// <summary>The viewer uses the channel default voice, which the reply names.</summary>
        public const string CurrentDefault = "currentdefault";

        /// <summary>The viewer has no voice and the channel has no default voice either.</summary>
        public const string CurrentNone = "currentnone";

        /// <summary>The search matched several voices and none is the clear pick, so they are listed.</summary>
        public const string MultipleMatches = "multiplematches";

        /// <summary>The viewer's voice was reset to the channel default.</summary>
        public const string Cleared = "cleared";

        /// <summary>Resetting the voice failed.</summary>
        public const string ClearFailed = "clearfailed";

        /// <summary>A voice was set and it was the only match.</summary>
        public const string Set = "set";

        /// <summary>A voice was set and other voices matched too.</summary>
        public const string SetMany = "setmany";

        /// <summary>Setting the voice failed for a reason other than a lock.</summary>
        public const string SetFailed = "setfailed";

        /// <summary>No voice matched the search.</summary>
        public const string NoMatch = "nomatch";

        /// <summary>TTS or viewer voice picking is turned off on this channel.</summary>
        public const string Disabled = "disabled";

        /// <summary>Roulette picked a random voice and kept it.</summary>
        public const string Roulette = "roulette";

        /// <summary>The languages the catalogue can speak.</summary>
        public const string Languages = "languages";

        /// <summary>The voices for one language.</summary>
        public const string Voices = "voices";

        /// <summary>The voices for one language, with more not shown.</summary>
        public const string VoicesMore = "voicesmore";

        /// <summary>No voices exist for the asked language.</summary>
        public const string NoVoicesForLanguage = "novoicesforlanguage";

        /// <summary>The voice catalogue is empty or unreadable.</summary>
        public const string NoVoices = "novoices";

        /// <summary><c>!voice get</c> without a language.</summary>
        public const string GetUsage = "getusage";

        /// <summary><c>!voice set</c> without a name.</summary>
        public const string SetUsage = "setusage";

        /// <summary>A moderator set another viewer's voice.</summary>
        public const string SetFor = "setfor";

        /// <summary>A viewer without moderator rank named another viewer.</summary>
        public const string OwnVoiceOnly = "ownvoiceonly";

        /// <summary>The viewer a moderator named is not known on this channel.</summary>
        public const string UnknownViewer = "unknownviewer";

        /// <summary><c>!voice</c> without anything after it: the list of subcommands.</summary>
        public const string Usage = "usage";

        /// <summary><c>!voice &lt;word&gt;</c> where the word is no subcommand and matches no voice.</summary>
        public const string UnknownCommand = "unknowncommand";

        /// <summary>Roulette has no voices to pick from.</summary>
        public const string NoVoicesForRoulette = "novoicesforroulette";
    }

    /// <summary><c>!media</c> — submit a clip or video to the media queue (media-share.md section 4).</summary>
    public static class Media
    {
        public const string Key = "media";

        /// <summary><c>!media</c> without a link.</summary>
        public const string Usage = "usage";

        /// <summary><c>!play</c> without a link and without a replied-to message that holds one.</summary>
        public const string PlayUsage = "playusage";

        /// <summary>The caller's account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";

        /// <summary>The submission was approved and queued.</summary>
        public const string Queued = "queued";

        /// <summary>The submission waits for a moderator.</summary>
        public const string Pending = "pending";

        /// <summary>Media share is turned off on this channel.</summary>
        public const string Disabled = "disabled";

        /// <summary>The link is not an accepted clip or video.</summary>
        public const string SourceNotAllowed = "sourcenotallowed";

        /// <summary>The clip or video does not exist.</summary>
        public const string NotFound = "notfound";

        /// <summary>The clip or video is longer than the channel allows.</summary>
        public const string TooLong = "toolong";

        /// <summary>The caller may not submit (for example subscriber only).</summary>
        public const string NotEligible = "noteligible";

        /// <summary>The caller submitted too recently.</summary>
        public const string Cooldown = "cooldown";

        /// <summary>The media queue is full.</summary>
        public const string QueueFull = "queuefull";

        /// <summary>A lookup service (Twitch or YouTube) could not answer.</summary>
        public const string Unavailable = "unavailable";

        /// <summary>The submission failed for another reason (for example not enough points).</summary>
        public const string Failed = "failed";

        /// <summary>Sharing has a price, but the channel's currency is switched off.</summary>
        public const string CurrencyOff = "currencyoff";
    }

    /// <summary><c>!permit</c> — grant a temporary role or capability.</summary>
    public static class Permit
    {
        public const string Key = "permit";

        /// <summary>The command was used without the needed arguments.</summary>
        public const string Usage = "usage";

        /// <summary>The caller may not manage permits.</summary>
        public const string NotAllowed = "notallowed";

        /// <summary>The caller's account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";

        /// <summary>No user was mentioned.</summary>
        public const string NoTarget = "notarget";

        /// <summary>The mentioned user was not found on Twitch.</summary>
        public const string TargetNotFound = "targetnotfound";

        /// <summary>The mentioned user could not be resolved.</summary>
        public const string TargetUnresolved = "targetunresolved";

        /// <summary>A role was granted.</summary>
        public const string GrantedRole = "grantedrole";

        /// <summary>A capability was granted.</summary>
        public const string GrantedCapability = "grantedcapability";

        /// <summary>A grant was made to end earlier than asked, with the giver's own access.</summary>
        public const string GrantedUntil = "granteduntil";

        /// <summary>The role is above the caller's own level.</summary>
        public const string RoleTooHigh = "roletoohigh";

        /// <summary>Broadcaster belongs to the channel owner and cannot be given.</summary>
        public const string BroadcasterReserved = "broadcasterreserved";

        /// <summary>The capability does not exist, cannot be delegated, or the caller does not hold it.</summary>
        public const string CapabilityDenied = "capabilitydenied";

        /// <summary>The grant failed for another reason.</summary>
        public const string GrantFailed = "grantfailed";

        /// <summary>A held song request was admitted by a reply.</summary>
        public const string GrantedSongRequest = "grantedsongrequest";

        /// <summary>The reply target has no song request waiting for permission.</summary>
        public const string NoPendingRequest = "nopendingrequest";
    }

    /// <summary><c>!unpermit</c> — revoke temporary grants.</summary>
    public static class Unpermit
    {
        public const string Key = "unpermit";

        /// <summary>The command was used without the needed arguments.</summary>
        public const string Usage = "usage";

        /// <summary>The caller may not manage permits.</summary>
        public const string NotAllowed = "notallowed";

        /// <summary>The caller's account could not be resolved.</summary>
        public const string AccountUnresolved = "accountunresolved";

        /// <summary>No user was mentioned.</summary>
        public const string NoTarget = "notarget";

        /// <summary>The mentioned user was not found on Twitch.</summary>
        public const string TargetNotFound = "targetnotfound";

        /// <summary>The mentioned user could not be resolved.</summary>
        public const string TargetUnresolved = "targetunresolved";

        /// <summary>All of the user's grants were revoked.</summary>
        public const string RevokedAll = "revokedall";

        /// <summary>One named grant was revoked.</summary>
        public const string Revoked = "revoked";

        /// <summary>The user holds no grant that matches.</summary>
        public const string NothingToRevoke = "nothingtorevoke";

        /// <summary>The revoke failed.</summary>
        public const string RevokeFailed = "revokefailed";
    }
}
