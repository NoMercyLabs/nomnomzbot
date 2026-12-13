# Mass bans: conclusion and decision (S-MASSBAN-RESEARCH, 2026-12-12)

Builds on `moderation-safety-research-2026-10-10.md`. Not legal advice; no lawyer read this.
Stoney, 2026-12-12, verbatim: "I don't know what to do with the mass bands. They are a sensitive thing, and I don't know how we can do this right without getting people in trouble and without getting ourselves in trouble. So this needs to be completely researched."
Stoney, 2026-12-12, verbatim: "No more questions, figure out what is best for the product in the long run."

## Decision (settled by Arc on Stoney's instruction; build in S-MASSBAN-O2-BUILD)

- Bulk ban stays inside the acting mod's own channel.
- Across channels the bot only ever restricts (Twitch suspicious-user RESTRICTED), never bans, and only in channels whose streamer opted in. That channel's own mods ban or clear.
- This covers the network nuke (`NetworkNukeService.cs:50`), the admin network block and the blocked-term sweep.
- The owner-token leg (P3, a ban on the streamer's token that the streamer's mod did not ask for) is removed.
- The ban reason never travels. Another channel sees only "restricted after a ban in channel X".
- A DPIA (`massban-dpia-2026-12-12.md`) and one privacy-policy line ship in the same release. No lawyer for now.
- P1 (`Scope=all_moderated` ban and unban) is removed; it returns 400 (S-MASSBAN-P1-REMOVE closed, `ModerationControllerRemovedScopeTests.cs`).
- A request-plus-decision-card (O3, S-MOD-DECISION-CARD) may come later on top.

## Why

- Twitch itself spreads a ban as a restrict or flag, not a ban (Shared Ban Info: two-way consent per channel pair, restrict by default; no API). Shared Chat bans last only for the session.
- Twitch Developer Agreement: a tool must not create functionality that violates Twitch's Terms; Twitch Data may not be shared with third parties without permission; no defamatory material (a shared reason like "hater" is a risk); Twitch may terminate at will; delete end-user data on request. Community Guidelines name "malicious brigading" as harassment.
- Kick: "Mass-banning followers, attacking other channels, or organising counter-action puts your account at risk". YouTube API policies: Authorized Data may not be shown to anyone but the authorizing user. Our mass-ban code is Twitch-only.
- EU: a shared ban record is personal data about nuisance conduct; the Dutch DPA lists such "zwarte lijsten" as DPIA-mandatory. Our policy rests on legitimate interest, so an objection (GDPR Art 21) must be answerable; Art 14 requires telling the person within a month; hosted NoMercy Labs plus streamers look like joint controllers (Art 26).
- Harm: one wrong ban hits every switched-on channel at once and the viewer gets N appeals; a ban on the streamer's token shows the streamer as banner on Twitch; community view (Twitch forum): report the account rather than cross-ban.

## Code state that drove it (master 8616138e7)

P1 all_moderated ban (no opt-in, no hold, no batch row, no notice; removed). P2 `actions/mass-ban` (`MassBanConsentService`, `MassBanChannelPlanner`): mod opt-in is a free-text note, not the streamer's word. P3 owner-token leg (to remove). P4 shared-chat trust web (`SharedBanService`): matches Twitch scope, low risk. P5 admin network block (`NetworkBlockService.cs:36`, central operator-run list, "vendetta" shape). P6 network nuke (`NetworkNukeService.cs:50`).

## Corrections to the 2026-10-10 paper

Shared Ban Info cap: launch reporting says 30 (the paper said 50; current value not checked). The mass-ban endpoint now checks `moderation:massban` (floor still plain Mod, `ActionDefinitionSeeder.cs:248`). "Attacked from the body" is fixed (`MassBanChannelPlanner.cs:50-73`); the free-text opt-in half of S-MOD-ATTACKED-PROOF is open.

## Not checked

help.twitch.tv Shared Ban Info and safety.twitch.tv harassment pages (404), Kick developer terms, current Discord developer policy (403), WP65 text, exact national defamation law. Sources: Twitch Developer Agreement (12/04/2024), Twitch API reference (Ban User, Suspicious Status), Twitch blog 2020-12-09 and 2024-09-24, TechCrunch 2022-07-21, help.kick.com mass-harassment guide, YouTube API Developer Policies, gdpr-info.eu Art 14, 21, 26, Staatscourant 2019-64418.
