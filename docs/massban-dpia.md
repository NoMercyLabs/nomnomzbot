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

- **About each account on the list, once per channel:** the Twitch ID, whether the action worked, the last error, the
  number of attempts and the times. The reason is stored only with the batch of the moderator's own channel.
- **About the moderator:** their user ID and name, and the name of the person who allowed or refused the batch.
- **About the channel:** its Twitch ID and name.
- **About a noted permission:** the moderator, the streamer's Twitch ID and name, the note and the time.
- **About a network nuke:** the account's Twitch ID and name, the reason, who started it, and one record per channel.
  All of it is stored with the channel where it started. The records of the other channels hold no reason.
  Each record also says when, and whether the account was already banned or restricted there.
- **About an account that an earlier list or nuke already holds:** the same record. The bot asks nothing of Twitch, but
  the account stays banned or restricted until the last list or nuke that holds it is taken back.
  One can ban an account in a channel while another only restricts it there. When that ban is taken back, the bot
  first asks Twitch for the restriction, with the permission of the moderator who wants it, and only if the channel
  still takes part. Then it stores that the account is restricted in that channel, and lifts the ban.
  The record of a nuke also says that it took the account over.
  This also holds when the bot takes back a ban of its own: a spam ban, a ban of a follow bot or a network block. When
  a list or nuke still bans the account, it stays banned, and the record says so. For a spam ban or a follow bot, that
  record is in the action log of the channel, or with the spam campaign when the bot took the whole campaign back.
- **About an account that was freed by hand:** its Twitch ID and the channel, so no later list restricts it there again.
- **About a restriction that a list placed:** a mark on the channel's own record of who is restricted.

The blocked term sweep stores no accounts. The word goes to Twitch.

The event log of a channel (EventJournals) also records bans, changed restrictions and network nukes, with the
Twitch ID, and often the name.

<!-- MassBanBatch.cs, MassBanConsentService.cs (NewBatch), ModeratorMassBanOptIn.cs, NetworkNukeBatch.cs, NetworkNukeService.cs (LegRecord), MassBanLiftedAccounts.cs, OwnBanUndo.cs, ChannelLowTrustStatus.cs, OperatorNetworkBanService.cs, EventStoreSubscriber.cs -->

A reason is free text. It can hold an accusation, or sensitive details about a person.

## 4. Who sees it

- **Twitch** gets the account's ID and the action. It gets the reason only for the ban in the moderator's own channel.
- **The moderator who asked** can read the result of each batch in the mod tools of the chat page.
- **The streamer** can read the batches made in their own channel the same way: who asked, the numbers, and the Twitch
  IDs of accounts the action did not work on. Restricted accounts are only counted. The reason is not shown.
  The inbox also shows how many accounts failed.
- **The streamer, and by default the lead moderators,** can see which accounts a list or a network nuke restricted in
  their channel, who asked and when. No reason is shown. They can lift a restriction there. Two limits:
  a channel that never signed up has no such page, and an account of a network nuke shows only when Twitch told the
  bot about the restriction.
- **Viewers in chat** see the moderator's name and the number of accounts. They do not see which accounts.
- **The person on the list** gets no message from the bot.

<!-- MassBanExecutor.cs (CallBanAsync, CallRestrictAsync), MassBanConsentService.cs (ListBatchesAsync, SendNoticeAsync), MassBanFailureSource.cs, ToneTemplateCatalog.MassBan.cs, SharedRestrictionService.cs, SharedRestrictionsController.cs, ActionDefinitionSeeder.cs (moderation:suspicioususer:read and :write) -->

## 5. How long it stays

- A batch is deleted 90 days after it ended, also for a channel the bot does not serve. A daily task does this.
  A batch that never ended is deleted 90 days after it was asked for, so an old list cannot act on people months
  later. A batch that is being taken back stays until that is done.
- A network nuke is deleted 90 days after it was made, with its records of the restricted channels.
- After those 90 days the channel still sees an account that is restricted there, as far as Twitch told the bot, but no
  longer who asked or when.
- When a channel is deleted from the bot, its batches are removed after the 30 days in which it can be restored.
- Noted permissions stay until the moderator removes them or erases their account.

These have no end date:

- The ban or restriction on Twitch itself. It stays until a moderator lifts it.
- The note that an account was freed by hand in a channel.
- The channel's own moderation log and its record of who is restricted. The ban of a network nuke, with its reason, is
  in the log of the channel where it started.
- The event log of the channel. It goes when the channel is deleted from the bot.

<!-- SharedBanListRetentionWorker.cs, SharedBanListRetention.cs (MarkStandingRestrictionsAsync), ChannelLowTrustStatus.cs (PlacedBySharedList), MassBanLiftedAccounts.cs, ChannelPurgeTables.cs, ChannelPurgeService.cs, ChannelDeletionPolicy.cs, EventJournalRetention.cs (TrimmableEventTypes), PersonDataTables.cs (ModeratorMassBanOptIns) -->

## 6. What a person can do

- **Get the restriction lifted.** A moderator of that channel can lift it. The moderator who started a mass ban can
  take the whole list back in every channel with one button, until the list is deleted after 90 days. After that,
  each channel must lift it by hand. The bot has no appeal for a restriction.
- **See the data.** After signing in, a person can export it. The export holds the batch rows about them, with the reason
  where it is stored. A moderator's export also holds their notes of permission.
- **Erase the data.** The reason is cleared. Rows of an action that failed are deleted.
  Rows of an action that worked, or still waits, keep the Twitch ID until the batch is deleted. Otherwise an erasure
  would wipe out a ban. The note that an account was freed by hand is deleted, so a later list can restrict it again.
  The event log loses the person's ID, name and own words. A moderator's reason about them stays there.
- **Write to us.** The privacy policy names an address for people who cannot or do not want to sign in.
  It also has a section about bans across channels.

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
- The reason is not passed on to other channels, and not stored for them.
- The lists are deleted after 90 days.
- The moderator must confirm the exact number of accounts. A moderator who acts as someone else cannot start one.

Against:

- One wrong name on a list can hide a person in many channels at once.
- The person is not told. The privacy policy says whom to ask, but only to someone who looks there.
- After 90 days a wrong list cannot be taken back with one button, while its restrictions stay.
- The event log has no end date. An erasure clears the person from it, but not a moderator's reason.

## 8. Risks

| Risk | What limits it today | What is left |
| --- | --- | --- |
| A wrong or spiteful list | Restrict only, the yes of the streamer, the wait while live, one button that takes the whole list back for 90 days | High: nobody checks the reason, and only the moderator who started the list can take it back everywhere. A channel that uses the bot sees the accounts and can lift them one by one |
| The person does not know | Nothing | High: no notice and no appeal for a restriction |
| Data stays too long | Lists deleted after 90 days, or with a deleted channel; reason cleared on erasure; an erasure clears the person from the event log | Low: the event log has no end date, and a moderator's reason stays in it |
| Restricted again after a moderator lifted it | A lifted restriction is remembered, also after the list is deleted | Low: the bot can only remember what it saw. After 90 days it does not see a lift in a channel that never signed up |
| A streamer never agreed | Streamers who use the bot decide themselves | Medium: a note by a moderator is enough for a channel that never signed up |
| A harmful reason spreads | Not sent to, shown in or stored for other channels | Low: it stays in the log of the channel that banned |

## 9. Conclusion

The switch stays off by default. The limits on reach are sound.
The lists now have an end date: 90 days after they ended.
One point is still open. It needs work before the bot recommends this feature to streamers:

- A way for a person to learn about a restriction and object to it.

Questions for a lawyer: who is responsible for what between NoMercy Labs and the streamers, whether and when
the people on a list must be told, and whether the data protection authority must be consulted first.

Look at this assessment again when one of these points changes, or when the feature reaches another platform.
