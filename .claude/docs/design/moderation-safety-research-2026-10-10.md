# Moderation and safety: conclusions and decisions (research of 2026-10-10)

Owner request, verbatim: "i like you to do deep research on moderation tooling that help streamers, moderators and viewers to keep the platform safe and fun, and cover all shortcommings of twith lacking proper oversight on its users. i want this to be a dedicated research paper in plain english terms that have all the other work folded in, and every already settled on things reevaluated and pulled out of the other docs and reorganized into one plan. leave no stone unturned"

"PLAN" means `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. It owns every open slice and its done-when. This file keeps the conclusions and the settled decisions. The raw Twitch, product and source surveys, the per-order tables and the coverage ledger were removed once the decisions existed. Slices that shipped were closed in PLAN (for example S-MOD-BANLIST, S-MOD-LOCKDOWN, S-MOD-PROTECTION-STATUS, S-MOD-ECHO-AFTER-FILTER, S-MOD-MASSBAN-FLOOR, S-MOD-OPTIN-VISIBILITY, S-MOD-OWNER-WATCH, S-MOD-YOUTUBE-GAPS, S-MOD-ROUTER-UNBAN, S-MOD-OWN-ACTION-LOG, S-MOD-PLATFORM-INBOUND-FILTER, S-MOD-TEMPLATE-ESCAPE, S-MOD-WHISPER-FALLBACK, S-SPAM-FOLLOWBOT-WIRE, S-SPAM-SEED-CORPUS; `git log --grep "close S-MOD"`).

Terms: Ban = removal from one channel with no end time. Timeout = ban with an end. Restrict = Twitch suspicious-user status RESTRICTED (only mods and streamer see the user's messages). Monitor = ACTIVE_MONITORING. Mass ban = one moderator asks for a ban of one account in many channels. Request = one mass-ban ask to one channel. Entrust = a streamer gives one named moderator the mass-ban power for their channel. Decision card = what a channel's mods see for a request: who, why, last messages, "Ban here too". Queue = chat message waiting for a mod. Lockdown = room-wide chat tightening during an attack.

## 1. The owner's words (verbatim)

The incident of 2026-10-10: a mass ban of turk_bert / not_turk_bert was done by hand through the API, and a streamer caught by that user said:

- "here is some feedback from one of the streamers caught tonight by that user, and we agree that this is a dangerous tool that can be abused for self-gain. WE MUST ENSURE THAT USERS NEVER GET BANNED FOR THE WRONG REASON" (PLAN)
- thecodedrift: "Yep, and one bad node can ruin the trust layer" / "it's the auto-ban that causes issues. But flag+notify is usually just as effective"
- thecodedrift: "if you centralize ban authority, you'll both be targeted and hated because you cannot trust every leaf in the node" / "Bluesky went through this with ban lists, where a few centralized "lists" suddenly became personal vendetta tools"
- thecodedrift: "What's missing is me knowing why someone was banned from stoney's channel, seeing the last N messages, and with one click going "yeah, fuck that guy""
- Owner VETO: "that is because i VETO'd the decition as system owner and i vouch to not abuse my powers, and stand by my community. mass bans are for accounts that only spread hate and insults or cause harm to the community"
- "dude... i want to ban someone off all channels i manage for  easily, i had tasked you with this feature"
- "mods with this power should be aware of the consequenses of abusing it" / "a dispute on someone's stream should never result in using that tool" / "so basically we need to join our heads together and decide which mods can be objective with this power"
- "a system that sends a message in chat that says: this user is marked. could work"
- "but i do want to have hate raids and follow bots and best viewer spam to be autoban"
- "i have a trust scoring system that looks at your ban status on all channels part of the system and based on that it either lets things slide or acts"
- "an established viewer mentioning "i am tired of those best viewers spam" should not trigger the ban because they say best viewers"
- "right, i think we SHOULD fill the list. just so twitch starts paying attention about the fact that we joined forces to do THEIR job"
- "streamers can "entrust" a mod with this power."
- "the powers in my hand are to make it auto cleanup permanently banned accounts"
- "that is my primary goal, close the gaps twitch leaves open."
- "i am tired of playing whack-a-mole on 32 channels"
- "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states"
- Answers 2026-10-10: "1: leadmods and up." / "2: opt outs should be an option for the broadcaster to make, and mods can use their own judgement on what channels the mass ban should cover, so the toggles should persist across sessions and changes should persist at toggle time."
- 2026-10-05: "bans happen! only when the streamer is live there is a need to hold them back. the actively botted channel will not need the allow command. bans happen when streamers are offline."
- 2026-10-08: "a streamer should never have to deal with hate raids, spam or other stuff that twitch and youtube come short when it comes to veing vigilant. it MUST be reliable, configurable and easy to reach and easy to understand. all monitoring must be flawless."

## 2. Conclusions

1. A ban across channels is a request, not a command (Kick warns that mass-banning followers and counter-action puts an account at risk; Bluesky shared lists became vendetta tools).
2. Twitch gives the "silence first" tool: Helix Add/Remove Suspicious Status (`moderator:manage:suspicious_users`; no Get). Code calls it (`ITwitchModerationApi.cs:316`, `:340`; `TwitchModerationApi.cs:937`); only the manual route uses it (`ModerationService.cs:1357`).
3. Twitch has no list of restricted users. Keep our own record from `channel.suspicious_user.*` events.
4. Twitch Shared Ban Info has no API (max 50 partner channels, consent per pair). "Fill the list" can only mean real Twitch bans.
5. Twitch hides these settings from bots: verified chat, Block Hyperlinks, permitted terms, private blocked terms, ban-evasion level, Shield Mode bundle, mod comments, Lead Moderator role, raid filters, appeals and reports. The dashboard shows "set this on Twitch" with a link and never pretends to control them (S-MOD-TWITCH-ONLY-SETTINGS).
6. AutoMod API trap: an update overwrites every field; a one-field update nulls `overall_level`. Always send the full set (S-MOD-PASSTHROUGH-TESTS). The map of 5 help categories to 8 API fields is unconfirmed by Twitch.
7. Twitch timeout cap is 1,209,600 s. Raider names are unknown until they talk.
8. Hate raids are identity attacks; scam links and impersonation are open; Block Hyperlinks exempts mods and VIPs, so our own link filter must also check VIPs.
9. Mature tools warn first and can undo: every automatic action needs a one-click "this was wrong" (S-MOD-WRONG-ACTION-REPORT).
10. Own output has gaps: the TTS censor has 24 mild words and no normalisation; alerts, command echoes, reward input, quotes, media titles and Discord text have no filter; lockdown stops Twitch chat only; a chat-filter delete must not run the command or keep the overlay line (the last is shipped).
11. Admin and security gaps: one stolen session or key can start a 1000-account batch (S-MOD-BAN-RATE-STEPUP); the nuke confirmation and "attacked" list come from the caller (S-MOD-NUKE-CAPS-AUDIT, S-MOD-ATTACKED-PROOF); act-as tokens have no limits (S-MOD-IMPERSONATION-LIMITS); streamer notice and per-leg actor audit are uneven (S-MOD-NOTICE-ALL-PATHS, S-MOD-ACTOR-AUDIT); an admin cannot revoke all sessions of a user (S-MOD-REVOKE-SESSIONS); automation keys have no brakes (S-MOD-APIKEY-LIMITS).
12. Token custody (S-TOKEN-*): a disconnect revokes locally only, not at the provider (S-TOKEN-REVOKE-ON-DISCONNECT); one root env-var key opens every tenant (S-TOKEN-KEY-CUSTODY); no kill switch (S-TOKEN-KILL-SWITCH); scopes grow with use (S-TOKEN-LEAST-SCOPE); no token-read audit or hourly validate (S-TOKEN-AUDIT, S-TOKEN-USE-AUDIT); federation sender and signing key (S-FEDERATION-SIGNED-REQUESTS). Order: revoke-on-disconnect, kill switch, key custody, audit, least scope, federation.
13. Multi-platform: Kick and YouTube have no chat-mode API, X Live has no chat-moderation API. Show "not available on this platform" with a reason, and run blocked-term logic bot-side (shipped for chat, S-MOD-PLATFORM-INBOUND-FILTER). Open: lockdown on Kick and YouTube where the API allows (S-MOD-LOCKDOWN-MULTI, S-SAFETY-ROOM-MODES), capability flags (S-MOD-CAPABILITY-FLAGS), EventSub topics with no consumer: `automod.settings.update`, `automod.terms.update`, `channel.chat_settings.update`, `channel.chat.user_message_hold`, `channel.chat.user_message_update` (S-MOD-EVENTSUB-CONSUMERS), rate-limit pacing for mass ban (S-MOD-RATE-HEADERS), cross-platform ban needs proof two accounts are one person (S-MOD-CROSS-PLATFORM-BAN), projection rebuild hard-codes Twitch (S-MOD-PROJECTION-PROVIDER, `ModerationProjectionService.cs:253`, `:296`).
14. Other harms (slices open): doxxing terms (S-MOD-DOX-TERMS, S-SAFETY-DOXX), fake names (S-SAFETY-FAKE-NAME), self-harm and minors (S-MOD-OTHER-HARMS, S-MOD-PHRASE-ALERT; alerts only, never an automatic action), clips (S-MOD-CLIP-WATCH, S-MOD-CLIP-TITLE-CHECK), redemption and poll text (S-MOD-TEXT-GATE), moderator burnout (S-MOD-MOD-LOAD). TTS incidents (Alfie 2019, Neuro-sama 2023, Nothing Forever 2023) all ended in a streamer suspension, so the filter runs before speech.
15. Direction: no mass-report automation (evidence pack for Twitch's own report flow, S-MOD-EVIDENCE-PACK); no central ban list (S-SPAM-NETWORK stays blocked, it shares signatures never bans; S-SHAREDBAN-FEDERATE-OUT delivers a published ban as a request, never a ban).

## 3. Lessons from other tools (kept as design rules)

- Shared lists turn into vendetta tools; the list title itself can harm; mass reporting is a second vendetta tool.
- Do not announce an attack repeatedly: it draws attackers (S-MOD-ANNOUNCE-RATELIMIT). Username similarity is not proof of evasion.
- Warn first; keep one meaning per word; bulk actions need a queue, progress and a report; blunt responses hurt real newcomers; escalate on repeats.
- A filter must be tested before it saves; an invalid regex is refused (S-MOD-FILTER-TEST). A removal log must persist.
- Rules must be visible and explainable (SD7). Show policy, severity and strike count in a notice; a won appeal undoes the action.
- Decide on purpose whether our bot's own posts are filtered. We must never look like Twitch.

## 4. Settled decisions

Rule: the owner's newest words win by date; the 2026-10-10 words are the newest.

- Mass ban: one switch per moderated channel, off at the start, saved at the click; the broadcaster's refusal wins (S-MASSBAN-OPTIN-TOGGLES). Being a moderator is the trust; `!allow massban` stays lead moderator and up. Entrust names who holds the power, not where it reaches (S-MASSBAN-ENTRUST).
- Mass-ban power is a named Critical grant (`moderation:nuke` for network nuke; mass ban has its own row, shipped). Two grants: origin (who may ask) and entrust per target.
- A switched-on channel bans at once, an own, attacked or offline channel bans at once, a live switched-on channel waits for `!allow massban`; a switched-off channel gets a decision card, restricted while it waits (guard h). An accepted request ends as a real Twitch ban. Every request carries evidence.
- Mass-ban reasons: hate, insults, harm only. Local actions keep all reason chips. Local bans get a 10 s Undo; a cross-channel request is undone by withdrawing it.
- System-owner VETO may skip the accept step for one batch, named and visible.
- Auto-ban only at high confidence for hate raids, "best viewers" spam and proven follow bots (S-SPAM-AUTOBAN, S-FOLLOWBOT-AUTOBAN); never for Trusted and up; established viewers only get a flag (S-SPAM-CONTEXT-TRUST, S-MOD-PASSTHROUGH-TESTS).
- A ban elsewhere may raise the watch level to Monitor, never cause a ban alone. Risk multiplies, never adds; trust weights are editable settings (S-MOD-RISK-WEIGHTS).
- Dry run is the default for 7 days; build the replay first (Q11, recommended).
- "Hold": mass ban = "waiting for a decision"; chat filters = "queue" (S-CHATFILTER-HOLD).
- One live protection card (S-SAFETY-MONITOR), one oldest-first queue (S-UF-M6a, S-MOD-QUEUE-ONE-LIST), one shared notes store (S-UF-M1a), one user hub with a floor per tab (S-USER-HUB), live everywhere (S-LIVE-EVERYWHERE), decision card as the core (S-MOD-DECISION-CARD), mass-ban history with deciding mod (S-MASSBAN-HISTORY, S-MASSBAN-REQUESTER-RECORD; nothing revokes the power on its own, the count is shown).
- Role name is LeadModerator, display "Lead Moderator". Users see role names, never numbers.
- Lockdown: S-MOD-LOCKDOWN (shipped) owns the spike banner and the automatic trigger; S-SPAM-LOCKDOWN-WIRE wires the trigger; S-MOD-LOCKDOWN-OUTPUT extends it to alerts, TTS and overlay chat.
- Safe default for a channel with no mods (S-MOD-ZERO-MOD-PRESET).
- Community data is real platform data only; a failed load never shows an empty list.

## 5. Questions

Settled: follow bots auto-ban, chatters spared (Q1); mod's own judgement per channel, streamer's word for a channel without our bot (Q3); nothing revokes the power on its own (Q5).

Recommended, not yet confirmed by Stoney:

- Q2 Who may press "Ban here too" in a target channel: LeadModerator and up, plus the streamer.
- Q4 Shared Chat: a partner may choose "accept this session's bans at once" for that session only.
- Q6 Nuke reversal: no time limit (spec said 24 h).
- Q7 A request nobody decides: restriction lifts after 7 days and the requester is told.
- Q9 A ban elsewhere may raise a viewer to Monitor here, never a ban.
- Q10 The "this user is marked" message goes to mods only.
- Q11 Spam dry run: build the replay first.
- Tokens: hosted refuses large streamers' tokens by the streamer's own choice; each self-host registers its own Twitch app; a throwaway Twitch app and test account are needed for the live revoke tests (only Stoney can make them); a cloud KMS or HSM only if hosted ever runs for third parties; a provider-revoke failure still completes the local disconnect and retries; the written incident mail to legal@twitch.tv comes from Stoney with a runbook template; a wrong root key stops the app on hosted and self-heals on self-contained (Stoney's call).

## 6. Doc lines still to change

- `user-flow-behavioral-spec-2026-10-03.md`: M5 mass ban (:573-589), undo/withdraw (:582), reason chips (:547), M7 vs lockdown (:613-622), X2 row (:1036).
- `2026-06-16-moderation.md` :16, :17, :20 (shared-chat ban propagation, shared lists, nuke authority).
- `spec/moderation.md` :392-411, ~425-445; `spec/spam-defense.md` header :26-34 (the two named slices are built), :645-668, :740-743, :756-759, section 6.1.
- Code: `MassBanChannelPlanner.cs:216-224` still follows the 2026-10-05 live-only hold rule; the 2026-10-10 rule needs a code slice.
