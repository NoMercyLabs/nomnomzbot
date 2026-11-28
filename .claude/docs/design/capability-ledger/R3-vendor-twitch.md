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
- R3b confirmation (2026-11-28). Vendor list re-read: about 160 endpoints in 29 categories, Guest Star all Beta.
  Each endpoint concept was searched in the facade interfaces (`ITwitch*Api.cs`, case-insensitive). Positive controls found: Shield 11, UnbanRequest 8, Teams 8, Suspicious 11, `GetClipDownloadUrlsAsync`, `AssignSlotAsync`, `DeleteSlotAsync`, `UpdateSlotAsync`, `UpdateSlotSettingsAsync`.
  **Confirmed gaps, 17 endpoints with 0 facade hits:**
  1. Get Extension Analytics
  2. Get Game Analytics
  3. Get Extension Transactions
  4. Get Drops Entitlements
  5. Update Drops Entitlements
  6. Get Extension Bits Products
  7. Update Extension Bits Product
  8. Send Extension Chat Message
  9. Get Extension Configuration Segment
  10. Set Extension Configuration Segment
  11. Get Extension Secrets
  12. Create Extension Secret
  13. Get Extension Live Channels
  14. Send Extension PubSub Message
  15. Get Released Extensions
  16. Set Extension Required Configuration
  17. Get Authorization By User
  Note: the extension-owner group (6 to 16) needs an extension JWT or app token, not a channel token. Build it with graceful degradation, per the project rule. Do not skip it.
  The earlier grep false alarms stay corrected: pins and the three user-extension endpoints are covered.
- Not yet compared one by one: the other roughly 145 endpoints were checked by concept keyword only for the list above. A full method-to-endpoint map is part of R4.

## EventSub
Types in the vendor list with no hit in `server/src`:
- `conduit.shard.disabled`
- `drop.entitlement.grant`
- `extension.bits_transaction.create`
- `user.authorization.grant`
- `user.authorization.revoke`

Positive control: the same search finds known types (for example `channel.follow`).
R3b confirmation (2026-11-28): the vendor reference lists 83 entries (79 distinct type names; 4 V2 variants share a name; 4 Guest Star types are Beta).
Script diff against the R1 dump (75 subscribed types): 5 vendor types are not subscribed. They are exactly the 5 above, so the earlier grep was right.
`channel.chat_settings.update` is the vendor name (my first typed guess had a dot) and is subscribed.
`channel.raid.outgoing` is in the code and not a vendor type: it is a second raid subscription with the other side's condition. Keep.
Beta types stay in scope (graceful degradation).
Rule: beta and restricted types are implemented with graceful degradation, never skipped.
Confirm against `EventSubConditionBuilder` and the translator registry in R1.

## Next
Link each vendor entry to a capability row in R4, or mark it a gap.
