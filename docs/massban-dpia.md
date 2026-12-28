# Privacy assessment: mass bans that reach other channels

**Owner:** NoMercy Labs.
**Date:** 2026-12-28. It describes the code on this date.
**Status:** internal assessment. It is not legal advice, and no lawyer has read it.

The comments in this file name the code behind each statement. Change this file when that code changes.
The mass ban card in the dashboard shows the short form of this text.

## 1. What it is

A moderator gives the bot a list of 1 to 1,000 Twitch accounts.

- In the moderator's own channel, the bot bans the accounts.
- In another channel the person moderates, the bot only restricts them, and only if that channel takes part.
  Twitch then hides their messages from chat until a moderator acts.

There is no central ban list. Each request makes one stored batch per channel that takes part.
A later request can reach the same accounts again.

<!-- MassBanConsentService.cs (Clean, NewBatch), MassBanChannelPlanner.cs (Action, IsIncluded), MassBanExecutor.cs (RunAsync) -->

The same choice of channels is also used by two other tools:

- The network nuke: a lead moderator bans one account in one channel and restricts it in the channels that take part.
  It skips a channel that is live, unless a lockdown is open there.
- The blocked term sweep: a lead moderator adds a blocked word to every channel that takes part.
  It does not wait while a channel is live.

<!-- NetworkNukeService.cs (RestrictInOptedInChannelsAsync, RestrictsNow), OperatorNetworkBanService.cs (FanOutAsync), ActionDefinitionSeeder.cs (moderation:nuke, moderation:blocklist:write) -->

Network blocks by an admin and shared chat bans have their own switches. This assessment does not cover them.

## 2. Which channels take part

- A streamer who uses the bot decides with one switch. It is off by default, and only the broadcaster can change it.
- For a channel that never signed up, a moderator can write down that the streamer agreed, with a note.
  The bot does not check that note with the streamer.

<!-- Channel.cs (AcceptsModeratorMassBans), ActionDefinitionSeeder.cs (moderation:massban:optout), MassBanConsentService.cs (OptInChannelAsync) -->

While a channel that takes part is live, the batch waits, unless a lockdown is open there.
The broadcaster, a lead moderator or an editor can allow or refuse it in chat.
With no answer, it runs when the stream ends.

<!-- MassBanChannelPlanner.cs (HoldsWhileLive), MassBanExecutor.cs (NextRunnableBatchAsync), AllowBuiltin.cs -->

## 3. What is stored

- **About each account on the list, once per channel:** the Twitch ID, the reason the moderator gave, whether the
  action worked, the last error, the number of attempts and the times.
- **About the moderator:** their user ID and name, and the name of the person who allowed or refused the batch.
- **About the channel:** its Twitch ID and name.
- **About a noted permission:** the moderator, the streamer's Twitch ID and name, the note and the time.
- **About a network nuke:** the account's Twitch ID and name, the reason, who started it, and one record per channel.

<!-- MassBanBatch.cs, ModeratorMassBanOptIn.cs, NetworkNukeBatch.cs, NetworkNukeService.cs (LegRecord) -->

A reason is free text. It can hold an accusation, or sensitive details about a person.

## 4. Who sees it

- **Twitch** gets the account's ID and the action. It gets the reason only for the ban in the moderator's own channel.
- **The moderator who asked** can read the result of each batch in the mod tools of the chat page.
- **The streamer** can read the batches made in their own channel the same way: who asked, the numbers, and the Twitch
  IDs of accounts the action did not work on. Restricted accounts are only counted. The reason is not shown.
  The inbox also shows how many accounts failed.
- **Viewers in chat** see the moderator's name and the number of accounts. They do not see which accounts.
- **The person on the list** gets no message from the bot.

<!-- MassBanExecutor.cs (CallBanAsync, CallRestrictAsync), MassBanConsentService.cs (ListBatchesAsync, SendNoticeAsync), MassBanFailureSource.cs, ToneTemplateCatalog.MassBan.cs -->

## 5. How long it stays

- Batches have no end date. No task deletes old ones.
- When a channel is deleted from the bot, its batches are removed after the 30 days in which it can be restored.
- A batch for a channel the bot does not serve has no such moment. It stays.
- Noted permissions stay until the moderator removes them. Network nuke batches stay after the channel is gone.

<!-- ChannelPurgeTables.cs, ChannelPurgeService.cs, ChannelDeletionPolicy.cs, MassBanBatch.cs (ChannelId) -->

## 6. What a person can do

- **Get the restriction lifted.** A moderator of that channel can lift it. The moderator who started a mass ban can
  take the whole list back in every channel with one button. The bot has no appeal for a restriction.
- **See the data.** After signing in, a person can export it. The export holds the batch rows about them, with the reason.
- **Erase the data.** The reason is cleared. Rows of an action that failed are deleted.
  Rows of an action that worked, or still waits, keep the Twitch ID. Otherwise an erasure would wipe out a ban.
- **Write to us.** The privacy policy names an address for people who cannot or do not want to sign in.

<!-- PersonDataTables.cs (MassBanBatchTarget), PersonModerationRows.cs (SpentAndKept), GdprController.cs, MassBanTakeBackService.cs, NetworkNukeService.cs (RevertAsync) -->

A streamer who switches it off stops the batches that still wait for a decision.
A batch that was already allowed, or that runs under a lockdown, goes on. Restrictions already placed stay.

<!-- ModerationController.cs (SetMassBanOptIn), MassBanConsentService.cs (DecideAsync) -->

## 7. Is it needed, and is it fair?

**Purpose:** protect a chat against attacks by many accounts, such as follow bots and hate raids.
**Basis:** the privacy policy names a legitimate interest, to keep the service safe from abuse. A person can object.

In favor:

- Other channels restrict and never ban, so a moderator there can still read the message and clear the person.
- It is off until the streamer says yes, and it waits while the stream is live.
- The reason is not passed on to other channels.
- The moderator must confirm the exact number of accounts. A moderator who acts as someone else cannot start one.

Against:

- One wrong name on a list can hide a person in many channels at once.
- The person is not told, and does not know whom to ask.
- The data has no end date.

## 8. Risks

| Risk | What limits it today | What is left |
| --- | --- | --- |
| A wrong or spiteful list | Restrict only, the yes of the streamer, the wait while live, one button that takes the whole list back | High: nobody checks the reason, and only the moderator who started the list can take it back |
| The person does not know | Nothing | High: no notice and no appeal for a restriction |
| Data stays too long | Removed with a deleted channel, reason cleared on erasure | High: no end date |
| Restricted again after a moderator lifted it | An unban and a lifted restriction are remembered | Low: the bot can only remember what it saw |
| A streamer never agreed | Streamers who use the bot decide themselves | Medium: a note by a moderator is enough for a channel that never signed up |
| A harmful reason spreads | Not shown in other channels | Low: it is still stored with each channel's batch |

## 9. Conclusion

The switch stays off by default. The limits on reach are sound.
Two points need work before the bot recommends this feature to streamers: an end date for the data, and a way for a
person to learn about a restriction and object to it.

Questions for a lawyer: who is responsible for what between NoMercy Labs and the streamers, whether and when
the people on a list must be told, and whether the data protection authority must be consulted first.

Look at this assessment again when one of these points changes, or when the feature reaches another platform.
