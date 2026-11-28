# R3 first pass: Twitch vendor coverage

Fetched: 2026-11-28. Master at ac8e7856e.
Status: first pass. R1 reflection must confirm every candidate.

## Sources
- Helix reference: https://dev.twitch.tv/docs/api/reference/
- EventSub reference: https://dev.twitch.tv/docs/eventsub/reference/

## Helix
- Code side: 217 distinct `*Async` methods across the `ITwitch*Api` facades in `Application/Contracts/Twitch`.
- A route-string grep gave false gaps. Routes live behind the facade, not as plain strings.
- Positive control: the earlier grep said `chat/pins` and the extension routes had 0 hits.
  The facade has `GetPinnedMessagesAsync`, `PinMessageAsync`, `UpdatePinnedMessageAsync`, `UnpinMessageAsync`
  (`ITwitchChatApi.cs:81-102`) and `GetInstalledExtensionsAsync`, `GetActiveExtensionsAsync`,
  `UpdateActiveExtensionsAsync` (`ITwitchUsersApi.cs:76-95`).
  So both groups are covered. They are removed from the gap list.
- Still unconfirmed Helix candidates (grep search terms: `analytics`, `entitlement`, `drop`):
  - `analytics/extensions`
  - `analytics/games`
  - `entitlements/drops`
  - `authorization/users`
  - extension-owner routes (configuration, secrets, live channels, bits products)
- Confirm each by listing facade methods plus transport calls in R1.

## EventSub
Types in the vendor list with no hit in `server/src`:
- `conduit.shard.disabled`
- `drop.entitlement.grant`
- `extension.bits_transaction.create`
- `user.authorization.grant`
- `user.authorization.revoke`

Positive control: the same search finds known types (for example `channel.follow`).
Rule: beta and restricted types are implemented with graceful degradation, never skipped.
Confirm against `EventSubConditionBuilder` and the translator registry in R1.

## Next
Link each vendor entry to a capability row in R4, or mark it a gap.
