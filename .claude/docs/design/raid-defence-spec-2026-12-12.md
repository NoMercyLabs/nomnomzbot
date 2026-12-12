# Raid defence: research and spec draft (S-RAID-DEFENCE-SPEC)

Read on master `8616138e7`, 2026-12-12. Writer: Arc's researcher. Nothing was built or changed.

Stoney, 2026-12-12: "A rate defense is not tied to a number. I think you have this all wrong. Like, this is also a very sensitive thing. Usually, when someone hate rates, it's someone we don't know. Like, it's not someone from the community. It's not someone we have ever seen in chat. The people in there are not part of the community. So usually it means a hate rate maybe carries 1 or 2 people that we may have seen, but everyone else is new. The raider is new. So this is also not something you can just easily brush off with something as simple as you just told it."
Stoney, 2026-10-11: "Never punish the wrong person." / "A big raid should indeed not be a false trigger either."

## 0. The core rule (one sentence)

The bot suspects a hate raid only when a wave of **strangers** (never seen in this community) shows a
**shared attack pattern** (hateful or copy-paste text, coordinated names or timing) that **known members do not
share**; then it **silences only those strangers** (restrict, hide from every output) and a person decides.

## 1. Signals: what tells a hate raid from a friendly raid

| Signal | Why it matters | Does the bot hold it? | Source |
|---|---|---|---|
| Ever chatted here before | Stoney: hate raiders are "not someone we have ever seen in chat" | Yes. Every message is stored per channel and user; spam defence already asks "has this user said anything here" | `server/src/NomNomzBot.Infrastructure/Moderation/SpamDefenseService.cs:878-899`; `Domain/Chat/Entities/ChatMessage.cs:20` |
| First seen, message count, follower, sub | Known members are safe | Yes: `FirstSeenAt`, `TotalMessages`, `IsFollower`, `IsSubscriber` | `Domain/Analytics/Entities/ViewerProfile.cs:29-39`; writer `Infrastructure/Analytics/ViewerProfileProjection.cs:90-97` |
| Days active here (hashed) | Separates a regular from a one-day visitor | Yes, per day | `Domain/Analytics/Entities/ChannelChatterDay.cs:26-47` |
| Trust tier (Untrusted to Established) | Established is immune before any scoring | Yes | `Domain/Moderation/SpamDefense/TrustTierLadder.cs:23-45`, `:90-95`, `:231` |
| Good standing in other NomNomzBot channels | A stranger here can be a known good viewer elsewhere | Yes (SemiTrusted tier) | `TrustTierLadder.cs:38`; `docs/community-safety.md:133-142` |
| Twitch low-trust flag (restricted, monitored, ban evader) | Twitch's own detector | Yes, from EventSub `channel.suspicious_user.*` | `Infrastructure/Platform/Eventing/Translators/WarningSuspiciousShieldTranslators.cs:108-133`; `TrustTierLadder.cs:134` |
| Account age of each chatter | 25% of hate-raid bots were made within 2 days of first use | Yes: Helix Get Users `created_at` | `SpamDefenseService.cs:797-799`; https://arxiv.org/html/2301.03946v1 (Han, Seering, Kumar, Hancock, Durumeric, Stanford) |
| Follow age | New follows just before the wave | Yes | `SpamDefenseService.cs:849-855` |
| Raiding channel: earlier raids, banned, network-blocked, account age | The raider's own history with us | Yes, stored per raid | `Infrastructure/Moderation/RaidAssessmentService.cs:53-75`, verdict `:122-127` |
| Who is inside a raid | Would name the raiders up front | **No.** `channel.raid` and the chat raid notice carry only the raiding channel and a count | https://dev.twitch.tv/docs/eventsub/reference/channel (Channel Raid: from/to broadcaster, `viewers`); https://dev.twitch.tv/docs/eventsub/reference/chat (raid object: user_id, user_name, user_login, viewer_count, profile_image_url) |
| First-time chatter flag on the message | Twitch shows it in its own UI | **No** field in EventSub `channel.chat.message` (chatter fields only) | https://dev.twitch.tv/docs/eventsub/reference/chat. We derive it from our own record (row 1) |
| Random-looking names | 99.6% of bot names were letter-digit strings like "y9y7n18r0g6raem" | Computable from the login | arXiv 2301.03946 (above) |
| Same text from many accounts | "canned hate", "largely identical across channels"; 98% identity attacks | Spam correlation exists (cohorts) | arXiv 2301.03946; `Infrastructure/Moderation/SpamCorrelationService.cs:53` |
| Speed | "In the majority of raids, all of the messages were sent in less than 16 seconds" | Message timestamps | arXiv 2301.03946 |

**Key finding.** The Stanford study found no direct evidence that hate raids used Twitch's raid button:
"we did not find direct evidence of this in our dataset" (arXiv 2301.03946). So the defence **cannot hang on the
raid event**. It must also open on a burst of strangers with no raid event at all.

## 2. What the platforms already offer, and how we lean on them

| Platform | Native tool | Bot access | Our use | Source |
|---|---|---|---|---|
| Twitch | Restrict (suspicious status): messages show only to mods | Yes: Helix Add/Remove Suspicious Status, scope `moderator:manage:suspicious_users` | Our "silence" action | `.claude/docs/design/moderation-safety-research-2026-10-10.md:19`, `:35`; code `Infrastructure/Moderation/ModerationService.cs:1568`, `:1601` |
| Twitch | Shield Mode bundle (chat modes, "No First-Time Chatters", verification, AutoMod level, ban terms) | On/off only; the bundle is set in Twitch UI | Turn on; never rebuild the bundle | paper `:129`; code `Infrastructure/Moderation/Lockdown/TwitchLockdownAdapter.cs:130` |
| Twitch | Verified chat (phone/email) for all, first-time chatters, or by account age 1 h to 6 mo | No API | Show "set on Twitch" with link | paper `:133`; https://blog.twitch.tv/2021/09/29/securing-your-chat-with-phone-and-email-verification (via search result; page not opened) |
| Twitch | Incoming raid filters: min/max viewers, raider channel account age, who may raid you | No API (UI only) | Recommend on the setup card | Dexerto, Dylan Horetski, 2022-08-26 https://dexerto.com/entertainment/twitch-reveals-three-new-features-to-help-combat-hate-raids-1914798; paper `:141`, `:1394` |
| Twitch | Followers-only, slow, unique chat | Yes: Update Chat Settings | Lockdown already drives them | paper `:1394`; `Domain/Moderation/SpamDefense/Lockdown.cs:55-61` |
| Kick | Followers-only (30+ day follow screens new accounts), slow, emote-only, account-age gate | No chat-mode API; no raid or host webhook event | Output silence + mod alert only | https://help.kick.com/en/articles/15065745-emergency-moderation-tools-on-kick; https://docs.kick.com/events/event-types; paper `:1258` |
| YouTube | Subscribers-only with minimum time, members-only, slow, hold inappropriate (Basic/Strict), blocked words | No raid concept; chat-mode API not offered | Output silence + mod alert only | https://support.google.com/youtube/answer/9826490; paper `:1258` |

Rule: the platform guards the door (raid filters, verified chat, Shield). The bot guards what it owns: its
overlays, alerts, TTS, rewards, games and currency, plus the Twitch restrict call.

## 3. How other tools decide, and what went wrong

| Tool | How it decides | Problem | Source |
|---|---|---|---|
| Sery_Bot | "maintains a known bot list and uses pattern detection"; hate raids "detects and stops these automatically" | No public criteria. Admits "no automated system is perfect"; fix is "Simply unban them" (punish first, undo later) | https://docs.sery.bot/understanding-protection/ |
| Wick (Discord) | Join-rate record; "heat" panic mode needs "a set number of raiders", then times out raiders on any message; "Regular members are never touched" | Kicking all new accounts "leads to a loss of genuine new members"; short timeouts get waited out | https://docs.wickbot.com/intro/features; paper `:309-310` |
| Discord | Verification levels (10 min membership), raid protection | Room-level only | paper `:1836` |
| Fossabot | No raid or hate-raid page in its docs index | not checked beyond the index | https://fossabot.com/docs/llms.txt (grep: no raid, spam or protect page) |
| Twitch | Verified chat, Shield, raid filters | All UI-only; static; streamer must pre-set them | paper `:40`, `:141` |

Lesson: every tool keys on **newness alone** (account age, join rate). That is the blunt answer our own doc forbids:
"removing every new account, drives away real newcomers" (`docs/community-safety.md:95`).

## 4. The response: silence first, decide second

Base rule: `docs/community-safety.md:105-119` (silence first), `:121` (being present is never an offence), `:126` (regulars are safe).

To **suspected strangers in a confirmed wave** the bot does:
1. Restrict on Twitch (only mods see their lines). On Kick and YouTube: no restrict exists, so step 2 only.
2. Hide them from every output: alerts, overlays, overlay chat, TTS, song requests, rewards, games, currency.
3. Hold their raid/follow alerts in a queue instead of dropping them (released on undo).
4. Turn Shield Mode on (Twitch), if the streamer allowed it. Bot-started Shield ends when the wave closes.
5. Post one short note to mods (no public chat notice that gives attackers a stage, paper `:466`).

The bot **never**: bans or times out on its own in this flow; touches a known member; acts on a stranger who only
watches or who writes normal text; acts on viewer count alone.

**Undo, one click each**: "Friendly raid: release all" (removes every restriction of the wave, releases held
alerts, ends bot-started Shield); "Release" per person on the user card; "Ban all restricted" stays a mod's
own click with a confirm (open question Q1).

## 5. False-trigger cases

| Case | What happens | Why it does not trip |
|---|---|---|
| Big friendly raid from a stranger channel (9001 viewers) | Many strangers, many first messages | Text is varied and not hostile; no shared attack pattern. Size is never a signal |
| One troll inside a friendly raid | One stranger writes hate | One account is not a wave; normal spam defence handles that one line |
| Raid from a new friend | Raider has 0 earlier raids, verdict `unknown` | `unknown` opens a watch window only; no action without the pattern |
| Viewbot | Viewer count jumps, nobody talks | Presence is never an offence; no messages, no pattern |
| Known members quote the hate to complain | Same words as the attack | Known members are excluded before scoring (`TrustTierLadder.cs:90-95`) |
| Hate raid with no raid event | Bots just join chat | Wave also opens on a stranger burst, not only on `channel.raid` |
| Raid from a banned or network-blocked channel | Verdict `hostile` | Watch window opens at strict settings; still needs the pattern to silence people |

## 6. Spec draft

**Terms.** *Known member*: chatted here before the wave, or follower older than the wave, or sub/VIP/mod, or tier
Known or higher, or SemiTrusted, or operator-granted. *Stranger*: none of these. *Wave*: a time window that opens on
`channel.raid`, on the chat raid notice, or on a burst of first-time strangers.

**Decision (pattern, not a count).** A wave becomes a suspected hate raid when all three hold:
- A. Most chatters in the wave are strangers (known members are about 1 or 2 at most, per Stoney).
- B. Two or more strangers share an attack mark: a flagged hateful line, the same or near-same text, or
  names that look generated and were created close together.
- C. Known members in the same window do not share that mark.
A `hostile` raiding channel or a Twitch low-trust flag makes B easier (one shared mark is enough); it never skips B.
Only strangers who carry the mark, or who later carry it, are silenced. Strangers who write normal text stay untouched.

**What the streamer sees.** A banner in the dashboard shell: "Possible hate raid. 14 strangers silenced. Your
community is not affected." with one primary button "Friendly raid: release all" and a secondary "Review".
Review opens the wave list: each person, why (the mark, the message), account age, release button.

**Reference mockup (Stoney 2026-12-12: "we made a mock up with how things would play out remember?").**
`https://dev.nomercy.tv/posts/layout-mockups/3-live-split.html?ch=qtkitte&practice=raid`, the "Practice run:
hate raid" on the layout C (Live split) chat page. The build follows its flow, with restrict in place of ban:
- A stage strip on the chat page: Calm, Watch, Raid, Over, with a one-line head and text per stage
  ("Hate raid in progress, held back" once Shield Mode or followers-only is on).
- Four meters: new accounts in the last minute, messages a second, follows a minute, flagged lines a minute.
- One next-step button at a time: Watch → "Turn on followers-only"; Raid → "Turn on Shield mode"; then the
  wave review ("Review N raid accounts…"). In this build the review list restricts, never bans.
- The review list is ticked by default, each row can be unticked ("Untick anyone you are not sure about"),
  so no undeserved restriction. Release all stays the one primary button of the banner.
- Held lines are reported to mods as one summary every few seconds, never one bot line per message.
- A "Practice a hate raid" entry in the chat More menu runs a made-up raid in the same view, nothing reaches
  Twitch (it uses the existing `RaidDrillService`).
- The mockup's "Mass ban…" dialog is replaced by restrict across channels only (O2, S-MASSBAN-O2-BUILD).
Sibling surfaces it must match: `dashboard/src/views/dashboard/chat/components/ModToolsPanel.vue` (already lists
raid assessments), `views/dashboard/stream/RaidRulesPanel.vue`, `views/dashboard/settings/spam-defense`,
`views/dashboard/settings/trust-policy`. Layout is a proposal, not a build.

**Settings (defaults).**

| Setting | Default |
|---|---|
| Raid defence | On |
| Watch window after a raid | 10 min (same as `RaidArrivalWindow`, `SpamDefenseService.cs:872`) |
| Stranger burst opens a wave | On |
| Turn on Shield Mode when suspected | Ask streamer once at setup (Q2) |
| Hide silenced strangers from outputs | On (cannot be turned off while restricted) |
| Auto-close a wave after quiet | 15 min with no new marked stranger (Q3) |

**Failure model.** Restrict call fails (scope missing, rate limit): output silence still applies, mods get an alert
naming the gap. Shield call fails: alert, nothing else changes. Helix Get Users fails: account age is "unknown",
which is never counted as evidence. Bot restarts mid-wave: wave and members are stored, so release still works.
EventSub raid event lost: the stranger burst still opens a wave. Kick/YouTube: output silence and mod alert only,
the dashboard says so plainly.

**Data change (both migration sets: Postgres `Infrastructure/Platform/Persistence/Migrations` and
`NomNomzBot.Migrations.Sqlite`).** New `RaidWave` (id, broadcaster, provider, opened at, trigger: raid/notice/burst,
raid assessment id nullable, state: watching/suspected/released/closed, decided by, closed at). New
`RaidWaveMember` (wave id, platform user id, known or stranger, mark, silenced at, released at, released by).
Settings: new columns on `SpamDefensePolicy` (`Domain/Moderation/Entities/SpamDefensePolicy.cs`).

**Test cases** (made-up accounts; raid payload from Twitch's documented example: from `1234`/`cool_user`, to
`1337`/`cooler_user`, `viewers` 9001, https://dev.twitch.tv/docs/eventsub/reference/channel):
1. Friendly big raid: example raid, then 40 strangers post varied friendly lines. Assert no restrict call, no held alert, wave closes `closed`.
2. Hate raid via raid: example raid, 20 strangers with generated names post the same hateful line. Assert 20 restrict calls, 20 members hidden from TTS and alerts, 0 bans, banner shows 20.
3. Known member caught in the crowd: case 2 plus 2 known members posting the same line in protest. Assert the 2 are not restricted.
4. Hate raid with no raid event: 15 strangers, same text, within 16 s. Assert a `burst` wave opens and silences them.
5. Release all: after case 2, click release. Assert 20 remove-restrict calls, held alerts released, bot-started Shield off.
6. Viewbot: example raid with 9001 viewers and no messages. Assert no action.
7. One troll in a friendly raid: case 1 plus one hateful stranger. Assert only the normal per-message filter acts; no wave suspicion.
8. Restrict fails (fake Helix 403): case 2. Assert output silence holds and one mod alert names the missing scope.
9. Restart mid-wave: case 2, rebuild services, release. Assert all 20 released.

## 7. Open questions only Stoney can answer

- Q1. Earlier you said hate raids should be auto-banned ("but i do want to have hate raids and follow bots and best viewer spam to be autoban", paper `:106`; `docs/community-safety.md:150`). This draft never bans on its own. Keep restrict-only, or ban after a mod's confirm, or ban automatically after N minutes with no release?
- Q2. May the bot turn Shield Mode on by itself, or only offer it?
- Q3. Should a wave close on its own after quiet, or only when a person closes it?
- Q4. What counts as "seen before": any message ever, or a message within the last N months?

## Checked

| Source or code path | Result |
|---|---|
| Plan `SHORTCOMINGS-EXECUTION-PLAN.md:59-63`, `:1761-1777` | read |
| `moderation-safety-research-2026-10-10.md` raid lines (grep "raid", "shield", "suspicious") | read |
| `docs/community-safety.md:95-160`, `:490-516` | read |
| Commit a906a6e12: `RaidAssessmentService.cs`, `RaidAssessment.cs`, `RaidAssessmentHandler.cs` | read |
| `ViewerProfile.cs`, `ViewerProfileProjection.cs`, `ChannelChatterDay.cs`, `TrustContext.cs`, `ChannelCommunityStanding.cs` | read |
| `TrustTierLadder.cs`, `SpamDefenseDefaults.cs`, `SpamDefenseService.cs:435-450`, `:797-899` | read |
| `WarningSuspiciousShieldTranslators.cs`, `ModerationService.cs` restrict/shield, `TwitchLockdownAdapter.cs:130` | grep |
| Dashboard siblings (`ModToolsPanel.vue`, `RaidRulesPanel.vue`, settings folders) | listed |
| Grimoira workspace_search (repo nomnomzbot) / recall "hate raid defence ..." | search: "Workspace search unavailable: set CLAUDE_PROJECT_DIR"; recall: 59 hits, only old raid-command chat, nothing on defence; grep used |
| dev.twitch.tv EventSub reference channel + chat | read (suspicious_user section not reached: not checked on the web, code used) |
| help.twitch.tv raids and Shield Mode pages | not checked (script-only page / 404); paper quotes used |
| arxiv.org/html/2301.03946v1 | read |
| docs.sery.bot understanding-protection + raids | read |
| docs.wickbot.com/intro/features | read |
| fossabot.com/docs + llms.txt | read (no raid docs) |
| help.kick.com emergency tools; docs.kick.com event types | read |
| support.google.com/youtube/answer/9826490 | read |
| Dexerto 2022-08-26 (raid filters) | read |
| Twitch blog 2021-09-29 verified chat | search summary only, page not opened |
