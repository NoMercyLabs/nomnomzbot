# Mass bans: research for Stoney (S-MASSBAN-RESEARCH)

Date: 2026-12-12. Code read at local master `8616138e7`. Builds on `moderation-safety-research-2026-10-10.md` ("the paper").
Stoney, 2026-12-12, verbatim: "I don't know what to do with the mass bands. They are a sensitive thing, and I don't know how we can do this right without getting people in trouble and without getting ourselves in trouble. So this needs to be completely researched."
Not legal advice. No lawyer read this. Marked "not checked" where a source could not be opened.

## 1. The result in short
- Twitch itself spreads a ban to other channels as a **restrict or a flag**, not as a ban. The other channel decides. (TechCrunch, Taylor Hatmaker, 2022-07-21: restriction is the default; a red box shows where else the user was banned. https://techcrunch.com/2022/07/21/twitch-shared-ban-list-safety-tools)
- Our code can ban in **every** channel a mod moderates through a second path that has no opt-in, no live hold, no batch record and no notice to the streamer. This path goes around all the mass-ban guards. (Section 6, path P1.)
- A cross-channel ban record is personal data about "nuisance conduct". The Dutch regulator puts such lists on its list where a DPIA (a written risk check) is required. (Section 4.)
- Recommendation (section 8): remove the direct cross-channel **ban**. Keep bulk bans in a mod's own channel. Spread a ban to other channels only as a Twitch **restrict**, only where that channel's streamer said yes, and let that channel's mods decide the ban.

## 2. Twitch
**Developer Agreement** (last modified 12/04/2024, https://legal.twitch.com/en/legal/developer-agreement/, read as raw HTML this run):
- "Your Services will not, and you will not encourage or create functionality for your end users or other third parties that violates Twitch's Terms of Service or Community Guidelines." So a tool that lets someone harass through bans puts the app at risk, not only the mod.
- Data Policy (section VI): Twitch Data "may not be sold, licensed, monetized, distributed for commercial purposes, made available to, or otherwise shared with, any affiliates or third parties for any purpose without Twitch's prior written permission." Whether another streamer on our service is a "third party" is not settled in the text. Risk: showing channel A's ban reasons to channel B's mods.
- Storage: "Do not store copies of Twitch Content ... unless you ... cache such information for only a twenty-four hour time period without further sharing it with third parties." Chat logs may not be kept "to collect information about Twitch's end users".
- Privacy (section "Privacy Obligations"): we must "provide legally adequate privacy notices to such end user" and "obtain any necessary consent".
- Representations: our services may not "contain any defamatory material". A shared ban reason ("hater", "groomer") is such a risk.
- Termination: Twitch "may immediately terminate or suspend this Agreement ... for any reason or no reason at all". Indemnity: we "defend, hold harmless, and indemnify Twitch" from third-party claims about our service.
- Deletion: we must delete an end user's data "upon Twitch's or the end user's request".

**Community Guidelines**: Twitch names "malicious brigading" as harassment, and harassment as conduct "designed to disrupt, harm and or hijack a community or stream" (Twitch blog, 2020-12-09, https://blog.twitch.tv/en/2020/12/09/introducing-our-new-hateful-conduct-harassment-policy/). A coordinated ban of one person in many channels for a private dispute fits that. The full current guidelines page: not checked (safety.twitch.tv article URL returned 404).

**Acting with a streamer's token**: allowed inside the scopes the streamer granted. Ban User takes a user token with `moderator:manage:banned_users`; the reason is at most 500 characters; 429 means too many calls "per minute for this broadcaster" (https://dev.twitch.tv/docs/api/reference/moderation#ban-user). Our owner-token path (P3) bans as the streamer, so Twitch's record names the streamer, not the mod who asked (the paper, line 1099, already found this).

**Has Twitch acted against such tools?** I found no public record that Twitch blocked Sery_Bot, CommanderRoot or a hate-raid ban list (searches this run). Twitch sued hate raiders, not tool makers (https://www.pcgamer.com/twitch-sues-hate-raiders). Sery_Bot's maker says early name lists "did result in false-positive bans" and lists are "only as reliable as the sources they come from" (https://serycodes.carrd.co/). CommanderRoot's Chat Ban Manager acts in your own channel only; it can "mass add new chat bans from a list" (https://twitch-tools.rootonline.de/chatban_manager.php, seen in search only).

**What Twitch offers** (official features only):
- Shared Ban Info: two-way consent per channel pair; restrict by default or monitor; flags show where the user was banned; mod comments can be shared; either side can stop (TechCrunch above). Cap at launch: **30** channels (TechCrunch). Current cap: not checked (help.twitch.tv/s/article/shared-ban-info returns 404). No API.
- Shared Chat: mods can ban viewers from other channels, but it "will only impact viewers in other channels for the duration of the Shared Chat" (https://blog.twitch.tv/2024/09/24/bring-your-communities-together-with-shared-chat).
- Suspicious users: Helix "Add Suspicious Status to Chat User", scope `moderator:manage:suspicious_users`, status `ACTIVE_MONITORING` or `RESTRICTED`; responses can carry type `BANNED_IN_SHARED_CHANNEL` (https://dev.twitch.tv/docs/api/reference/moderation#add-suspicious-status-to-chat-user). We already wrap it: `TwitchModerationApi.cs:971-992`.
- Community view, not Twitch staff: BarryCarlyon (2022-04-29): "You would be better off reporting the account rather than cross banning." Dist (2022-05-04): "multi-channel bans often rarely keep channels safer at all and can even lead to a false sense of security." (https://discuss.dev.twitch.com/t/api-call-to-get-a-list-of-channels-a-user-is-moderator/38208)

## 3. Kick and YouTube
- Kick, Mass harassment response guide, under "Do not retaliate": "Mass-banning followers, attacking other channels, or organising counter-action puts your account at risk" (https://help.kick.com/en/articles/15064286-mass-harassment-response-guide). Verified this run; the paper cited it second-hand.
- Kick API: moderation endpoints added 21/05/2025 (https://docs.kick.com/). Kick developer terms: not checked (no link found on docs.kick.com).
- YouTube API Developer Policies (https://developers.google.com/youtube/terms/developer-policies): III.E.3.b "must not display or allow access to Authorized Data to anyone other than the authorizing user"; III.E.3.d the user "must expressly consent to those actions prior to their actual execution"; III.I.11 no use to "defame, abuse, stalk, threaten ... or harass anyone"; deletion "within 7 calendar days". So a YouTube ban may not be shown to, or fanned out from, another channel's mods.
- Our mass-ban code is Twitch-only today: no Kick or YouTube in `Moderation/MassBan/*.cs` (grep this run).

## 4. Law (EU, where the hosted service stores data: `site/legal/i18n/en.json:32`)
- A record "X was banned in channel A for reason R, by mod M" is personal data of X and of M. A **shared** one is a blacklist. The Dutch DPA's mandatory-DPIA list includes "zwarte lijsten": data "over onrechtmatig of hinderlijk gedrag" (unlawful or nuisance conduct) (Staatscourant 2019-64418, https://zoek.officielebekendmakingen.nl/stcrt-2019-64418.pdf, seen in search; full text not opened). The EU Working Party wrote a paper on blacklists (WP65, 2002-10-03, https://Datenschutz.Hessen.de/sites/datenschutz.hessen.de/files/2022-11/wp_65.pdf); its text could not be extracted: not checked.
- Lawful basis: our policy says "legitimate interest. You can object at any time." (`site/legal/i18n/en.json:62`). Under GDPR Art 21(1), after an objection "The controller shall no longer process the personal data unless the controller demonstrates compelling legitimate grounds" (https://gdpr-info.eu/art-21-gdpr/). Stopping a hate raid is a strong ground; a private dispute is not.
- Right to know: data not obtained from the person must be told to them "at the latest within one month", with the source (Art 14(3)(a), 14(2)(f)), unless it "would involve a disproportionate effort" (Art 14(5)(b)) (https://gdpr-info.eu/art-14-gdpr/). A banned viewer is never told today.
- Who is responsible: on the hosted service NoMercy Labs decides how the cross-channel feature works, and the streamers decide to use it. That looks like joint control: the person may use their rights "against each of the controllers" (Art 26(3), https://gdpr-info.eu/art-26-gdpr/). A self-hosted copy makes its own operator the controller.
- Our policy says data is shared "with other streamers when a streamer chooses to join a shared network" (`en.json:71`). It does not name cross-channel bans or ban reasons. Our terms forbid "run mass bans or raids against people for abuse" (`en.json:146`).
- Defamation: a shared reason that calls a named person a bigot, if false, is a claim against whoever published it. Twitch's agreement makes that our breach too (section 2). Exact national law: not checked.
- NoMercy Labs' exposure, plain: (1) Twitch can cut the app off at will; (2) a viewer can demand access, objection and erasure from us; (3) a DPA can ask for the DPIA; (4) a false public label can lead to a claim. Each grows with how far a ban spreads and how automatic it is.

## 5. Harm
- Viewer: one wrong ban spreads to every switched-on channel at once. Twitch allows one unban request per channel, only if that channel turned it on (the paper, section 2.1). So the viewer has N appeals, not one.
- Moderator: a ban on the streamer's token (P3) shows the streamer as the actor on Twitch. The real asker is only in our batch table.
- Streamer: their channel bans people they never saw, for a reason they cannot check. Kick says this kind of counter-action risks the account (section 3).
- Real cases: our own 2026-10-10 incident, a mass ban the owner called "a dangerous tool that can be abused for self-gain" (the paper, section 2.2). Bluesky: "bad actors use lists to harass others" (Bluesky, 2024-09-18, https://bsky.social/about/blog/09-18-2024-trust-safety-update). Sery_Bot false positives from unvalidated submitted lists (section 2). Viewers' fear of joke bans spreading through Shared Ban Info was reported by win.gg (page now 410 Gone; seen in search only: not checked).

## 6. Our code today (master `8616138e7`)
| Path | Who | Whose token | Checks | Gaps |
|---|---|---|---|---|
| P1 `POST actions/ban` with `Scope=all_moderated` (`Api/Controllers/V1/ModerationController.cs:118`, `:130-139`) → `OperatorNetworkBanService.BanAcrossModeratedAsync` (`Infrastructure/Moderation/OperatorNetworkBanService.cs:46-74`) | any holder of `moderation:ban` (Mod floor, `ActionDefinitionSeeder.cs:245`) | the mod's own (`:57`) | Twitch decides where the mod may ban | No opt-in, no streamer refusal, no live hold, no batch row, no notice; failure is a log line (`:236-243`). Same for unban (`ModerationController.cs:451`). The dashboard sends only `this_channel` (`ViewerPanel.vue:224`), so P1 is reached by API call, an API key or a stolen session. |
| P2 `POST actions/mass-ban` (`ModerationController.cs:396-430`) → `MassBanConsentService.RequestAsync` (`MassBanConsentService.cs:90-138`) → `MassBanChannelPlanner.PlanAsync` (`MassBanChannelPlanner.cs:76-144`) | `moderation:massban`, Mod floor, Critical, not grantable (`ActionDefinitionSeeder.cs:248`) | the mod's own (`MassBanExecutor.cs:216-222`) | 1-1000 targets (`MassBanConsentService.cs:30`, `:309`); channel included only if own, attacked, owner opted in or mod opted in (`MassBanChannelPlanner.cs:223-237`); live channels wait for `!allow massban` (lead mod, level 20, `AllowBuiltin.cs:40`) or the stream end (`:240-259`); "attacked" = an open lockdown window, the body is ignored (`:50-73`) | Mod opt-in is the mod's own word: a free-text note (`MassBanConsentService.cs:159-163`, `:198`), not the streamer's. Preview and opt-in routes still check only `moderation:ban` (`ModerationController.cs:180`, `:342`, `:367`). |
| P3 owner-token leg (`MassBanChannelPlanner.cs:146-220`) | a roster mod of that channel, or a platform principal (system owner) (`:158-175`) | the **streamer's** (`MassBanExecutor.cs:208-213`) | channel owner set `AcceptsModeratorMassBans` (`:166`; set at `ModerationController.cs:2109-2128`, `moderation:massban:optout`, Broadcaster floor, `ActionDefinitionSeeder.cs:284`) | Twitch records the streamer as the banner. The system owner reaches every opted-in channel without being its mod. |
| P4 shared-chat trust web (`SharedBanService.cs`, header lines 11-17) | lead mod+, re-checked in process | channel's | accept + trusted origin + same live session | Matches Twitch's Shared Chat scope. Low risk. |
| P6 network nuke, found by Arc after the paper (`ModerationController.cs:1255` → `NetworkNukeService.cs:50`) | `moderation:nuke` | each channel's own token | channels where the actor is SuperMod (20)+, re-checked per channel; batch row; one-shot revert | No streamer opt-in; a cross-channel ban like P2. Belongs in question 1. |
| P5 admin network block (`NetworkBlockService.cs:36`, reach `NetworkBlockReach.cs:24`) | platform admin | channel's | only channels with `AcceptsNetworkBlocks`, off by default (`NetworkBlockEnforcementService.cs:67`) | A central, operator-run list: the "vendetta" shape. Outside this brief's depth; listed so it is not missed. |

Where the paper is wrong or out of date:
1. Shared Ban Info cap "50" (paper lines 37, 132): launch reporting says 30; the current value is not checked.
2. C11 / finding 3 (paper lines 418, 1095): the endpoint now checks `moderation:massban` (`ModerationController.cs:396`), not `moderation:ban`. The risk stays: its floor is still plain Mod (`ActionDefinitionSeeder.cs:248`).
3. S-MOD-ATTACKED-PROOF (plan line 1414): the "attacked from the body" half is fixed (`MassBanChannelPlanner.cs:50-73`). The free-text opt-in half is still open.
4. P1 (paper line 1073) is filed as an audit gap. It is more: it makes the S-MASSBAN-OPTIN-TOGGLES promise "a switched-off channel is never banned" false.
5. The paper has no law section and no YouTube policy check. Sections 3 and 4 fill that.

## 7. Options, safest first
Schema notes name both migration sets (Postgres `Infrastructure/Platform/Persistence/Migrations`, SQLite `NomNomzBot.Migrations.Sqlite`).
| # | Option | Protects | Risks | Fails how | Build cost, schema |
|---|---|---|---|---|---|
| O1 | **Remove cross-channel bans.** Keep bulk ban in the mod's own current channel (hate raid, follow bots). Point mods to Twitch Shared Ban Info and Shared Chat. | Viewers, streamers, us: nothing spreads; no shared list exists. | Mods of 32 channels (Stoney's own ask, plan line 1184) ban by hand per channel. | A raid that hits many channels at once is handled per channel. | Small: delete P1, P2's cross-channel legs, P3; drop `ModeratorMassBanOptIns` and `AcceptsModeratorMassBans` (migration in both sets) or leave them unused. |
| O2 | **O1 + restrict-spread (Twitch's model).** A ban in channel A sets `RESTRICTED` in channels whose **streamer** opted in, with Helix suspicious status; their mods ban or clear. | The troll gets no airtime at once; no one is banned by a stranger; matches Twitch's own default. | A wrong restrict still hides a viewer's messages until a mod clears it. Ban reason shown to other mods = data sharing (section 2, 4). | Restrict needs `moderator:manage:suspicious_users` on a token in channel B; without it the channel gets only a dashboard notice. | Medium: reuse `TwitchModerationApi.cs:971`, `LowTrustStatusService`; one opt-in row per channel set by the streamer (existing `AcceptsModeratorMassBans` can carry it); a request row with expiry (new table, both sets); privacy text + DPIA. |
| O3 | **Request + decision card** (paper S-MOD-DECISION-CARD). Like O2, plus a card with evidence and "Ban here too". | Every ban has a human in that channel who saw evidence. | Evidence = the target's messages shown in another channel: more data shared. | A channel nobody watches never decides; needs expiry. | Large: card UI, inbox, request table, expiry job, both migration sets. |
| O4 | **Today's P2/P3 with fixes**: streamer (not mod) opt-in only, Lead floor, ban budget, notice on every path, P1 removed. | Keeps the one-click power Stoney asked for. | A ban by a stranger still lands at once in many channels; Kick calls this a risk; DPIA and Art 14 notice duty grow. | A hijacked lead mod bans across all opted-in channels before anyone sees it. | Medium: seeder floor change, budget table (both sets), notice paths. |
| O5 | **Today as is.** | Fast. | P1 bypasses every guard. | Already failed once (2026-10-10). | None. Not advised. |

## 8. Recommendation
Do O2 now, built on O1.
- Delete P1 (`Scope=all_moderated` ban and unban) at once. It is the open hole.
- Keep bulk ban inside the mod's own current channel.
- Replace the cross-channel ban with a cross-channel **restrict**, only in channels whose streamer switched it on. That channel's own mods ban or clear.
- Remove P3: no ban on a streamer's token that the streamer's own mod did not ask for.
- Add one line to the privacy policy about cross-channel restricts, and write a short DPIA.
O3 can come later on top of O2 if mods want the evidence card.

Open questions only Stoney can answer:
1. Do you accept losing the one-click cross-channel **ban** (your 2026-10-10 ask), in exchange for a one-click cross-channel **restrict**?
2. Does your 2026-10-10 VETO (system owner bans in opted-in channels on the streamer's token, P3) stay, or go with this change?
3. May a ban reason travel to other channels, or only "restricted after a ban in channel A"?
4. Does the admin network block (P5) get the same review, or stay as is?
5. Do you want a lawyer or the DPIA written before O2 ships, or after?

## Checked
| Source / path | Result |
|---|---|
| Plan S-MASSBAN-RESEARCH (:51-57), S-MASSBAN-* (:1175-1275), S-MOD-ATTACKED-PROOF (:1414) | read |
| Paper lines 1-120, 259-286, 335-450, 1071-1099, plus greps | read (in part) |
| `MassBanChannelPlanner.cs`, `MassBanExecutor.cs`, `MassBanConsentService.cs`, `OperatorNetworkBanService.cs`, `ModerationController.cs` (:118-170, :180, :335-430, :451, :2085-2135), `ActionDefinitionSeeder.cs` (:245-284), `AllowBuiltin.cs`, `SharedBanService.cs` header, `NetworkBlock*.cs` (grep), `TwitchModerationApi.cs:971-992`, `dashboard/src/api/chat.ts`, `ViewerPanel.vue`, `site/legal/i18n/en.json` | read |
| `MassBanRetryPolicy.cs`, `MassBanLiveChannels.cs`, `MassBanExecutionWorker.cs`, `MassBanFailureSource.cs`, `MassBanBatch.cs`, `MassBanDtos.cs`, `MassBanArgs.cs`, `DisallowBuiltin.cs`, federation inbound | not opened (named only) |
| Twitch Developer Agreement (raw HTML), Twitch API reference (Ban User, Suspicious Status), Twitch blogs 2020-12-09 and 2024-09-24, TechCrunch 2022-07-21, Twitch dev forum 38208 and 45106 | read |
| help.twitch.tv Shared Ban Info; safety.twitch.tv harassment page; win.gg article | not checked (404 / 404 / 410) |
| Kick mass harassment guide, Kick emergency tools, docs.kick.com | read; Kick developer terms not checked (not found) |
| YouTube API Developer Policies | read |
| GDPR Art 14, 21, 26 (gdpr-info.eu); Dutch DPIA list (search only); WP65 | read / search only / not checked (PDF text not extractable) |
| Sery_Bot site, Wick 5.2.0 changelog, Bluesky 2024-09-18 post, Discord Developer Policy (2022 copy on GitHub) | read; current Discord policy 403: not checked |
| Fossabot, Nightbot, StreamElements cross-channel ban | search found none; StreamElements `!nuke` is per channel (docs.streamelements.com, search only) |
| Discord: no cross-server ban found; Developer Policy 2022: no use of API data to "profile Discord users ... or relationships with other users" | read |
