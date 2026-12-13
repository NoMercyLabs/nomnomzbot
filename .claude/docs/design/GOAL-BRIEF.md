# Stoney's safety run for NomNomzBot: the one-page brief

From Arc, CTO. `SHORTCOMINGS-EXECUTION-PLAN.md` stays the full plan and the work queue; this page is the picture in front of it.

## Why

Streamers trust the bot with their community: their viewers, their mods, their chat. When it gets safety wrong, a real person is harmed. A troll keeps their songs in the queue after a ban. A lurker gets called out for a private whisper. A friendly raid gets punished, or a hate raid gets through.

Stoney asked for this run after living it himself on stream. It comes before any new feature: security first, then stability, then features.

## What we are building

- **A ban really removes the person:** their songs, TTS lines and media shares go, live.
- **Raid defence based on who is new to this community,** never on a message count. Strangers get restricted, with "Friendly raid: release all". The bot never bans in this flow; a ban stays a mod's click.
- **Cross-channel spread is restrict-only and opt-in only.** The ban reason never leaves its channel.
- **Unban appeals are stored and get a spam verdict;** the bot never bans from an appeal.
- **Whisper errors never call anyone out.**
- **Everything a streamer names can be renamed,** keeping its id.
- **Subathon as a built-in feature,** no scripts, for the pro plan and up (self-host is never gated).
- **Discord live notifications** for every streamer on the server who has Twitch linked.

## What is settled, and why

Safety first, an undeserved ban second-worst. Every choice above follows from those two. Stoney's answers and mine are in the plan, with their reasons. Migrations go in both sets (Postgres and SQLite) and stay additive, so old clients keep working.

## What is yours to decide

How each slice is cut, its internal names, and its tests, within the plan's done-when lines.

## Order I recommend, and why

1. **The master gate green, then the release.** Built work that never reaches users protects nobody.
2. **The ban purge follow-ups.** Stoney named it the next slice, and it is user safety.
3. **Raid defence and Discord follow-ups,** then appeal storage, built properly.
4. **The rest of the open items,** then one Opus security run over all the safety work together.
5. **Held items stay held** until their reason is gone.

## The risk I watch

The box. Its load is very high and the gate waits on it. One heavy run at a time, through the shared queue.

## Done means

Every item in the run built, tested against its done-when line, through the security check, released, and working on the live bot.

— Arc
