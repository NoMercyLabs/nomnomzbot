# R3b: Discord gateway events versus the code

Checked 2026-11-28. Vendor: https://docs.discord.com/developers/events/gateway-events (fetched this turn). I counted the list by hand in groups: 82 names, of which 6 are connection plumbing (HELLO, READY, RESUMED, RECONNECT, RATE_LIMITED, INVALID_SESSION) and 76 are domain events. Code: Grep `GUILD_MEMBER_ADD|MESSAGE_CREATE|INTERACTION_CREATE|IDENTIFY|Identify|DiscordGateway|wss://gateway` over `server/src`: 5 files, all OBS (`DirectObsTransport`, `IObsSocket`, `OBSRelayHub`, `IOBSRelayClient`, `ObsBridgeHostController`). No Discord file.

## Finding
- The code has no Discord gateway connection. Discord is REST only (`R3-vendor-discord-endpoints.md`: 13 of 250 operations).
- So 0 of 76 Discord domain events reach the event system. The 4 Discord events in the R1 inventory are our own events (onboarding style), not vendor events.
- Groups the vendor offers (count): auto moderation 4, channel 5, thread 6, entitlement 3, guild and members 13, role 3, scheduled events 5, soundboard 5, integration 3, invite 2, message 4, reaction 4, presence 1, stage 3, subscription 3, typing 1, user 1, voice 5, webhooks 1, poll votes 2, interactions 1, application command permissions 1. These add up to 76 (the guild group of 13 includes the audit log entry, bans, emojis, stickers, integrations and member events).

## Rule check
Project rule: implement every event. The default is expose. Some events need a gateway intent that Discord limits: message content, guild members and presence are privileged intents that a bot above 100 servers must apply for. That is graceful degradation (feature works where the intent is granted, and shows why it is off elsewhere), not `withheld`, and not a reason to skip.

## Delivery to surfaces (not built)
Each event needs: a typed event in the event ledger, an EventSub-style subscription for webhooks, overlay and script delivery, and a pipeline trigger with its fields. None exists. This is the largest single event gap found so far (76 events, one platform).

## Not done
Which intents each event needs (read from the vendor page per event). Whether to run the gateway in the API process or a separate worker. A design question for R8.
