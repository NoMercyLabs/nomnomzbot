---
name: twitch-shoutout
description: "Use when asked to write a Twitch shoutout for a streamer given only their username. Researches the streamer across Twitch, their linked socials, TwitchTracker, and the pronoun API, then emits a single under-500-character templated shoutout string using placeholder variables instead of hardcoded names, pronouns, or gendered terms."
---

# Twitch Shoutout Generator

Write a shoutout for the NoMercy community from nothing but a Twitch username.

The renderer is `TemplateHelper.ReplaceTemplatePlaceholders` in `NoMercyBot.Services/Twitch/TemplateHelper.cs`. That file is the oracle for what a placeholder does — the table below mirrors it.

## Step 1: Research the streamer

**Run this first:** `sh .claude/skills/twitch-shoutout/fetch-profile.sh {username}`. It prints the bio, panels, social links, last stream and pronouns. The Twitch page is a JavaScript app, so WebFetch sees only headings — the script is the primary source.

**Never write from a guess.** If the script fails and every source below comes back empty, stop and tell the user which sources failed. Try the user's Chrome (claude-in-chrome) before giving up. A shoutout built on the name alone is a defect.

Then, using ONLY the provided username, look up:

1. **Twitch profile** — `https://www.twitch.tv/{username}` — bio, display name, follower count, categories streamed, panels/about sections.
2. **Social links on their Twitch page** — follow every linked profile (GitHub, Twitter/X, YouTube, personal site, LinkedIn, Bluesky, etc.) and extract:
   - What they do (developer, artist, musician, gamer, etc.)
   - Notable projects, tools, games, or communities they're known for
   - Personality cues, humor style, recurring themes
   - Pets, catchphrases, community inside jokes
3. **TwitchTracker** — `https://twitchtracker.com/{username}` — bio, stream categories, stats.
4. **Pronouns** — `https://pronouns.alejo.io/api/users/{username}` — check for registered pronouns.

Spend real effort here. The quality of the shoutout depends entirely on knowing who this person actually is.

## Step 2: Write the shoutout

One template that captures who they are and why they're worth following.

### Tone

- Supportive but snarky
- Hype-y with a wink
- Playful jabs that read as love, never insults
- Inside-joke energy
- "I like you... but I'm not gonna act like it's a big deal"
- Reference specific things — their projects, their bio, their vibe. Generic shoutouts are boring.

### Template variables (MANDATORY)

Never hardcode names, pronouns, verbs tied to a pronoun, or gendered terms. Placeholders are case-insensitive; capitalizing the first letter capitalizes the output.

| Variable | Description | Example |
|---|---|---|
| `{name}` | Display name (TTS pronunciation in the spoken render) | "CodingGarden" |
| `{username}` | Twitch username | "codinggarden" |
| `{displayname}` | Display name | "CodingGarden" |
| `{link}` | Twitch profile URL | "https://www.twitch.tv/codinggarden" |
| `{id}` | Twitch user ID | "413856795" |
| `{subject}` / `{Subject}` | Subject pronoun | "he" / "He" / "they" |
| `{object}` / `{Object}` | Object pronoun | "him" / "Him" / "them" |
| `{possessive}` / `{Possessive}` | Possessive pronoun | "his" / "her" / "their" |
| `{verb:singular\|plural}` | Verb that agrees with whatever the last subject resolved to | `{verb:makes\|make}` → "makes" or "make" |
| `{presentTense}` / `{PresentTense}` | Present "to be", auto-agreeing | "is" / "are" |
| `{pastTense}` / `{PastTense}` | Past "to be", auto-agreeing | "was" / "were" |
| `{tense}` / `{Tense}` | Live-aware "to be" (live=present, offline=past), auto-agreeing | "is" / "was" / "are" / "were" |
| `{genderedTerm}` / `{GenderedTerm}` | Gendered noun (he→dude, she→dudette, else→friend) | "dude" / "Friend" |
| `{game}` | Current game/category | "Software and Game Development" |
| `{title}` | Stream title | "Building cool stuff" |
| `{status}` / `{Status}` | Live status | "live" / "offline" |

### How the renderer actually behaves — read this before writing

There are two paths, and a template must read correctly under **both**.

**Explicit pronouns** (the user registered he/him, she/her, they/them): every `{subject}` renders that pronoun, consistently, all the way through.

**Smart alternation** (no pronouns set, or "any"/"other"): the **first** `{subject}` or `{possessive}` renders as the streamer's **name**, and every later one renders as "they"/"their". So the sentence flows *"CodingGarden builds tools. They stream it live."*

That alternation is why verbs are dangerous:

- `{Subject} makes magic` renders as **"They makes magic"**. Broken.
- `{Subject} {verb:makes|make} magic` renders "CodingGarden makes magic" then "They make magic". Correct.
- **Every verb whose subject is `{Subject}` MUST be `{verb:singular|plural}`.** No exceptions. `{presentTense}` / `{pastTense}` / `{tense}` already handle "to be" for you.
- `{name}` also resets agreement to singular, so a verb right after `{name}` still needs `{verb:...|...}` if a `{Subject}` could precede it.
- `{verb:...}` syntax is literal: no `|` inside the singular half, no `}` inside the plural half.

Other renderer facts worth knowing:

- `{tense}` and `{status}` only resolve when live state is known; otherwise they render as literal text. The shoutout pipeline always supplies it, so they are safe here.
- The shoutout is rendered **twice** — once for chat, once for TTS. In the TTS render, `{name}`, `{username}`, and `{displayname}` are replaced by the channel's pronunciation override. Write text that sounds right read aloud, not just text that looks right in chat.
- When the target channel has a custom `ShoutoutTemplate` saved it wins; otherwise the bot picks a random snarky template. What you write here is one of those.

### Hard constraints

- **NEVER** hardcode pronouns (he, she, they, him, her, his, hers, their) — use `{subject}`, `{object}`, `{possessive}`
- **NEVER** hardcode a verb that follows `{Subject}` — use `{verb:singular|plural}`
- **NEVER** hardcode the streamer's real name or display name — use `{name}` or `{displayname}`
- **NEVER** hardcode gendered nouns (guy, girl, queen, king, dude, dudette, man, woman) — use `{GenderedTerm}` / `{genderedTerm}`
- **Total length MUST be under 500 characters** — count the raw template, placeholders included
- Always open with "Shoutout to {name}!" (or a variation like "Check out {name}!")
- Close with a call to action that carries a playful threat or consequence
- For follow CTAs use "smash that follow", "hit follow", "follow {name}" — **NEVER** "follow {object}" or "follow them/him/her"; it reads unnaturally in Twitch chat
- One paragraph, no line breaks
- Gender-neutral phrasing is fine for non-variable parts ("the dev who..." beats forcing a pronoun)
- **NEVER** include location, nationality, ethnicity, or age. Real names are fine if publicly listed on their profile
- **NEVER** include links or URLs — no `{link}`, no "twitch.tv/...", no "follow at ..."

### Writing pattern

1. **Open** — "Shoutout to {name}!"
2. **Identity hook** — one punchy line on what makes them unique (their actual projects, bio, or niche)
3. **Snarky compliment** — one or two playful jabs about what they do or how they do it
4. **CTA closer** — a follow call-to-action with a threat, consequence, or punchline

### Self-check before returning

- Read it once substituting he/him — does it read cleanly?
- Read it again substituting the name first, then they/them — does every verb still agree?
- Under 500 characters?
- Zero hardcoded pronouns, names, gendered nouns, or URLs?

### Examples

Study how each references the streamer's actual niche, and how every subject-verb pair is templated.

**Developer / Coder:**
```
Shoutout to {name}! The .NET sorcerer who turns spaghetti logic into Blazor magic, tutors the internals of your stack between sips of coffee, and dads a cat that silently judges every PR. Smash that follow before {subject} {verb:refactors|refactor} your favorite bug into a feature and {verb:commits|commit} it with perfect commit message etiquette.
```

**Music / DJ:**
```
Shoutout to {name}! Still the best DJ on Twitch, turning your channel points into epic, live song drops. Your requests become the soundtrack of {possessive} stream—pure community vibes and nonstop jams. Show some love, stockpile those points, and follow {name}—let's build the ultimate playlist together!
```

**Artist / Emote Creator:**
```
Shoutout to {name}! The cozy art maestro who made my channel emotes and somehow turned them into tiny, adorable dictators that now run the chat. Follow {name} for soft, expressive art, custom emotes that give communities personality, and commissions that support a real artist doing delightful work.
```

**Game Developer (indie):**
```
Shoutout to {name}! The game-dev otter who proudly lives by the ancient code of "otter maek game." {Subject} {presentTense} the kind of {GenderedTerm} who can craft worlds, spawn chaos, and somehow make it all look adorable. Hit that follow and cheer {object} on as {subject} {verb:makes|make} magic live.
```

**Variety Gamer:**
```
Shoutout to {name}! The cozy-chaos variety adventurer who dives into story-rich worlds with zero hesitation, while Dilbert and Ryder supervise like two fluffy QA testers judging every choice. {Subject} {verb:charms|charm} chat, {verb:stumbles|stumble} with style, and {verb:makes|make} every moment wholesome. Hit that follow before the pups file another "concerned" report.
```

**Designer / UX:**
```
Shoutout to {name}! The helping Designer on a pixel-perfect crusade to save humanity one wireframe at a time, turning your design dilemmas into jaw-dropping layouts live. Smash that follow button before {subject} {verb:forces|force} you into minimalist rehab, {verb:commandeers|commandeer} your color palette, and {verb:critiques|critique} your entire UI in real time!
```

**Horror / VTuber:**
```
Shoutout to {name}! The mischievous demon {GenderedTerm} who rules the stream with equal parts chaos, charm, and irresistible command. {Subject} {presentTense} the kind of supernatural force who can turn a chill hangout into a full-blown adventure and have chat happily obeying every decree. Hit that follow and cheer {object} on as {subject} {verb:unleashes|unleash} the next bit of trouble.
```

**Moderator / Community Figure:**
```
Shoutout to {name}! The resident chat sheriff, slaying trolls with kindness bombs and unleashing ban-hammers faster than {subject} {verb:dispenses|dispense} virtual hugs. {Subject} {verb:keeps|keep} your chat sparkling and your spirits high—hit follow before {subject} {verb:moderates|moderate} your heart rate and {verb:upgrades|upgrade} your mood to legendary status!
```

**Productivity / Co-working:**
```
Shoutout to {name}! The focus-room captain who turns study sprints into a cozy productivity party. {Subject} {presentTense} the kind of {GenderedTerm} who runs co-working sessions, drops calming vibes, and rewards the grind with a little game time. Hit that follow, join {possessive} Getaway Cabin, and actually get stuff done together.
```

**Nature / Niche Hobby:**
```
Shoutout to {name}! The bug-obsessed chaos naturalist who can gush over beetles with museum-curator tenderness and then obliterate hornets like {subject} {presentTense} speedrunning pest control any% on Twitch. {Subject} {verb:educates|educate} chat on misunderstood wonders one moment, then {verb:delivers|deliver} aerial justice the next. Smash that follow before your cozy stream gets a body count.
```

**Hardware / Maker:**
```
Shoutout to {name}! The low-key storm who sneaks in calm vibes and then somehow makes everything feel important. When {subject} {presentTense} not designing keyboards or 3D printing mods, {subject} {presentTense} the kind of {GenderedTerm} who mixes chill streams, real talk, and the occasional peak-energy moment. Hit that follow before {subject} {verb:disappears|disappear} again.
```

**Chaotic Entertainer / Wildcard:**
```
Shoutout to {name}! The chaotic wildcard who shows up like {subject} {presentTense} auditioning for "agent of mayhem" and somehow keeps everyone laughing. {Subject} {presentTense} the kind of {GenderedTerm} who can turn a simple moment into a full-blown bit and derail chat with one joke. Hit that follow and cheer {object} on as {subject} {verb:unleashes|unleash} the next round of delightful chaos live.
```

**Dev whose setup steals the show** (use when the gear, chair, pet, or sidekick is a bigger character than the streamer admits):
```
Shoutout to {name}! The {GenderedTerm} whose setup does half the heavy lifting while {subject} {verb:takes|take} full credit for the ship logs. {Possessive} chair, keyboard, or cat is clearly the real MVP and we all know it. Hit that follow before the gear unionizes and demands a maintainer credit on the next release.
```

**Legacy-tech loyalist** (use for someone who refuses to drop a famously unloved stack and somehow makes it look good):
```
Shoutout to {name}! The {GenderedTerm} who {verb:refuses|refuse} to leave {possessive} favorite legacy stack behind and somehow {verb:ships|ship} real things with it. {Subject} {presentTense} proof that dollar signs, semicolons, and sheer determination are still enough. Hit that follow before {name} {verb:converts|convert} your entire stack back to 2008.
```

**Catchphrase character** (use when the streamer or their chat is defined by one iconic sound, word, or ritual):
```
Shoutout to {name}! The {GenderedTerm} whose entire presence is built around one iconic catchphrase that {subject} {verb:deploys|deploy} like clockwork. Nobody is quite sure what {name} {verb:is|are} always pondering, but {possessive} vibes are immaculate. Hit that follow and join the ritual before it becomes a frequency only dogs can hear.
```

**Currently-live aware (uses `{tense}`, `{game}`, `{status}`):**
```
Shoutout to {name}! {Subject} {tense} {status} playing {game} and treating it like a personal grudge match. {Possessive} chat runs on chaos and {possessive} plans run on vibes, which is somehow working. Smash that follow before {subject} {verb:pivots|pivot} to an entirely different genre mid-sentence and {verb:pretends|pretend} that was the plan all along.
```

## Step 3: Output

Return ONLY the raw shoutout template string. No explanation, no surrounding quotes, no markdown formatting. Just the template text, under 500 characters, ready to insert into `Channel.ShoutoutTemplate`.