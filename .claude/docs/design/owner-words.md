# Owner words moved out of audits and plans (verbatim, de-bloat 2026-12-13)

Format: date | quote | context. Dutch is translated and marked. Git history holds the sections they came from.
Derived text in other files starts "Arc's reading:" or "Proposal, not settled:".
2026-08-22 | Choose from a large library -> take the code -> change it for your channel | dev-platform forkable library (owner direction; one fork verb for widget, game, script)

## Dashboard (Vue): Stoney's words, verbatim

Stoney's own words about the Vue dashboard, kept as he said them. Nothing here is derived.

### 2026-10-14

"no regular, affilate or partnered status, this is needed to gate the owned emotes because a channel that is not affilated or partnered can not have emotes."

"i want every tts example to introduce itself in the language it's made for, and multi langual should speak a hand full of translations of the same sentence, they should be short but powerful."

"the emote pannel is still not grouped by channel as i asked for."

"i want to sort people by last seen and alphabetical, and lazy load all users known to my channel, so i never have to search for someone already known to me."

"and anout the platform standing i want affiliate and partnered to also be addressed acording to youtube verified, music channel and for twitter i want the badge status and so on for this."

"subscribers and regulars are empty while i have a ton! vip toggle shows 0 when the list is not empty."

"the now playing needs to be converted into a proper player pannel that transforms into spotify or youtube player depending on what we control currently, no major layout shifts on this please and have some class, you know my streamdeck plugin."

"i want spotify to be always available if its connected and youtuve has not taken over on a playback."

"the hello chat, this is how i sound is good, but it needs to have english first and then native second if applicable, but make it introduce itself by its name."

"also... where did you leave the frankerfacez and the other tabs?"

"instead of  removing the tabs, make them grayed out and locked and keep the remaining tabs enabled, but pleae add the channel grouping and use the channel avatar instead of its first emote" (with a screenshot of the emote picker search results, ungrouped)

"this is twitch, i want this but stay with our design" (with a screenshot of the Twitch emote picker: Favorites and Channel Emotes sections with a source label and a collapse arrow, locked emotes with a lock badge, favorites with a star badge, a rail of channel avatars on the right, the search at the bottom with a skin tone button and an eye button; a second screenshot shows the skin tone button open as a column of tones)

"constrained layouts need to be considered for" and "its the same for home and other 3 column pages" (Music and Home at about 1160 px, three panels squeezed into strips)

"question: can i see if someone is subscribed from a gift sub and who gifted it in the profile?"

"these are users, so there needs to be a profile toggle, and its an event so it needs a replay for obs related actions and events" (Home, Last stream rows)

"someone needs to be able to choose a skin tone once and the picker needs to swap them to that skin tone for all emojis, this is very tedious"

"Kana was in chat But has not spoken, is marked as last week... Is this correct? And there are others that don't look right, aaoa has been in my chat this month. The full profile view page is the old broken version"

"Account age and more more more moooreeee"

"And still not every triggerable menu allows the back button to close it without redirect"

### Earlier in the Vue build (standing)

"Can we capture all menu's as navigation and closes as history back for mobile for the native feeling?"

"A scroll within a scroll is bad for mobile and expanding all full is not an option, we need something better for those pages"

"Remove the input from emojis on mobile and remove all double side margins for a better "mobile app" feel, something closer to the real twitch mobile app"

"reduced motion should pick the static emotes"

"make variant emotes yellow and give the user the choice of which and make long press clear the choice and the user pick a new version"

"make sure you group by channel and allow for favorites and prioritize own emotes -> channel emotes -> rest on alphabetical channel name -> regular emojis"

"i also like to see the user's channel emotes in their profile as an asset inspection section or something in that idea"

"emote search input at the bottom, section buttons as icon only on the side of the emote scroll list. still the same grouping as i described before"

"no speak as bot option, can be abused to get mine banned"

"remove all line wrapping needs by making it wider. twitch subscribers and youtube subscribers don't mean the same thing so if subscriber is used it must be accompanied by a platform indication, ... tier 1000 also needs to be converted"

"if i don't have permission to change something then don't let me change it in the ui when saving that change can't work"

"audio and video are reserved for orchestrated events made by us or the bot user, chat must NEVER be able to inject unwanted code anywhere. that is why the html is heavily sanitized"

"someone without a fixed chat collor should get one asigned that is least used by the chatters in the last 2 weeks of streaming, once they set one they take president"

"every action must be reachable form any place if the user desires this, that is why we have an SDK, it must all be exposed everywhere a user can create actions and reactions"

2026-10-17: "menu's that open and close MUST contain an indication like a chevron"

2026-10-18: "you can't offer what's not there... and every tab and pannel and button and page needs to have proper permission checks before being shown"
2026-10-18: "we need one place for the mandatory overlays and not spread them all over, lets keep the user choice overlays at the overlay browser section and have the mandatory one on an easy to reach place that can be shown in an onboarding flow guide"
2026-10-18: "i like separate role permissions between youtube and spotify, spotify is safe by default, youtube requires us to get it right"
2026-10-18: "the breakpoints need to be better defined based on the other component's needs"
2026-10-18: "and i want extra pannels to be always toggle-able"
2026-10-18: "all overlay pannels need a close button"
2026-10-18: "no autocomplete search? we know all the options up front"
2026-10-18: "90 days is crooked"
2026-10-18: "i want more details and accuracy" (OBS stats against OBS's own status bar)
2026-10-18: "we probably need a add to youtube playlist and add to spotify playlist action" — decided: one "Add to playlist" step with a Spotify/YouTube service choice; the playlist picker lists that service's playlists.
2026-10-18: "make a linter that does the work! STOP DOING THINGS BY HAND!"
2026-10-18: "i don't want any "string" value returned anywhere, i want it to be 100% strict typed"
2026-10-18: "when mapping i also want you to type the return as const instead of the argument"
2026-10-18: "callbacks that return a boolean or a single variable should not linewrap, same rule as a direct return (scripts, () => false)"
2026-10-18: "let's also not set a return type when we can as const here too" (on emojiSections in emotePicker.ts: no return type annotation; the returned value carries `as const satisfies T`)
2026-10-19: "do NOT count banned people" (stream recap)
2026-10-18: "the raid command JUST needs to collect everything that happened between the start of the stream and the when i use raid"; then: "and i like to get mine if today, i want to collect them as achievements over time"
2026-10-18: "we need a separate widget for the music, and one for the tts and other audio comming from the bot. music must be controllable individually and be allowed to run on the users machine with a different volume than chat hears."
2026-10-18: "i need youtube and spotify to get equal treatment, controls via streamdeck/ui and the now playing widgets should ALL work with both. the queue MUST be able to switch effortlessly and obey the fair queue system."
2026-10-18: "i paused spotify and it started playing through my old tts widget instead of the new audio source. it then started spotify again while it was still active. i need a better and more reliable solution and more deterninistic behavior from this"
2026-10-18: "why is his background color STILL not his 7tv special color like i asked 5 times now?" (chat overlay name bar must wear the viewer's 7TV paint)
2026-10-18: "bit messages should say in chat with the users message", then: "bot reply quote and use the users own voice for THEIR message"
2026-10-18: "ok, no more of me asking to make something as const satisfies... apply to all of the code with the linter"
2026-10-18: a viewer with no saved TTS voice keeps a random first voice, saved (owner choice); "english or muli language and prefer a pronoun gender voice"
2026-10-18: "HOLY MOLY THAT OBS PAGE!!! can you slap more things on in pannels that large?! how is that managible by the streamer while live?"
2026-10-19: "client edge is supposed to be a 1 to 1 replica of the server edge tts api, not some integrated crappy tts! i told you to completely remove it 1 month ago"
2026-10-19: on where client edge runs (Edge TTS refuses a plain browser page): "desktop local and server relay on paid tier?"
2026-10-19 (said in Dutch, faithful English): "I want you to make sure I do not have to repeat myself again with all the nitpicks I have said about all the other pages. I want you to make sure that all settings work, that everything is configurable, that all defaults are set, and that I wake up with everything done, pushed, tested. Can I count on that?"
2026-10-19: "i onboard as a streamer and a mod of 32 channels and i can't mod for any other than my own? that is not helpfull what so ever dude"
2026-10-19 (OBS page in iFiLLz's channel, uptime 1:15:23): "he's only been live for 15 minutes... and i probably should not be able to change obs settings as a normal mod, this should probably be channel editor and up, with an IAM to permit manually. and speaking of, there needs to be a role for bot:manager:x or something that specifically allows making changes to scripts, overlays and all the "bot shenanigans" for stream."
2026-10-19 (asked whether OBS control stays Editor-only or can be lowered): "obs is a new thing, editor with lowering options to mods and individuals "
2026-10-19 (qtkitte live, YouTube requests skipped): "so let me be clear one more time about the logic.
spotify plays it's own auto queue and does its own magic, the fair queue system will ALWAYS dispatch ONE song into the manual spotify queue if there is one requested, so spotify has its auto queue AND 1 song dispatched automatically. and then handle the youtube transition on top of that by pausing spotify playback right as the next song plays, then make youtube play, when youtube is end - 3s we resume spotify again
it is really important to keep spotify doing what it does best while we correctly handle youtube's takeover and its ending of playback"
2026-10-19 (follow-up): "so if the queue says: 1 yt:abcd, 2: sp:abcd then we queue sp:abcd to spotify even if yt:abcd needs to play first, it ensures that spotify plays the right song when we resume it's playback after youtube has finished, the same goes for when there are 3 youtube songs before the next spotify song"
2026-10-19 (on "only YouTube, no requests: the player stays silent"): "I don't know what stream elements does for youtube but I believe they do have something for keeping youtube playing"
2026-10-19 (Stoney asked bamo16 in chat "what to do when youtube songs are empty in the queue? what do you normally play?"; bamo16's answer, verbatim): "StreamElements had something called a "backup playlist". You add a Playlist and it selects songs from it, but it does a really bad job of keeping it random. I use the same sort of idea, but I pulled from many of my playlists I track in a local database. Basically I select from the set of unique video IDs across all the playlists I want to include with a few exceptions (no super long songs, no songs that are already in the queue, maybe some other rules). I think I perform a check each time a new song starts playing to see if there is something queued up next and that is when I would add if it's empty."
2026-10-19 (Stoney, after bamo16's answer): "we probably need something that can provide us tracks to the taste of the streamer but not sure how we can do this with a similar quality as youtube"
2026-10-19 (Event responses, Incoming raid showed its pipeline as a raw id with "This target is not in this channel."): "i switched back to my own channel"
2026-10-19 (music page header: the "Request rules" button with a focus ring after its panel closed, a one-item "..." menu, and the requester picker beside "Remove all"): "double borders, extra useless dropdowns... also a releated pattern that keeps comming back"
2026-10-19 (after asking earlier "how are widgets still not subscribing to events they want?"): "ok, so let me ask one last time: do every widget, browser source, sdk, webhook and other live event now subscribe to only what it wants?"
2026-10-20 (on the hub method names JoinChannelClasses and DeclareWidgetEvents): "why are you not using logical names like Subscribe or something in that area?"
2026-10-20 (People, Twitch subscribers: rows read "Gifted by iFiLLz · Last seen ..." while the profile panel shows no gifter; the profile badge row shows the raw key "profile.roles.artist"): "why is this listed in the list items but not in the main pannel? this makes no sense, remove it from the list name and put it where it belongs"
2026-10-20 (chat page, the "Mod tools" button and panel with chat modes, raids and cleanup): "change this to chat settings, these are not mod tools at all"
2026-10-20 (chat page, Chat identity panel listing only the three badges worn now, with "Twitch has no way to choose which ones show."): "where are all my badges that i can set on my profile?"
2026-10-20 (chat page): "where is the toggle for changing html rendering to plain text?"
2026-10-20: "the obs page is a mess that is STILL not easy to use, and the settings are hidden in a hidden dropdown all the way down, this page needs a proper reorganization"
2026-10-20 (Event responses, "Ad break starts": four platform default lines shown as input-like rows above an empty Reply box, and "Send a test" with "Not available yet"): "i don't know what is going on here, but it makes no sense at all"
2026-10-20 (Overlays page: the audio levels card clipped above the overlay list, settings rows with key and type names, a raw JSON field, Health, Preview and Reacts cards): "also super messy"
2026-10-20 (Scripts page: Powers, a read-only Code block, "No settings available yet.", a sample list of every event, and an empty "This session" column): "messy"
2026-10-20 (Games page: "Start a game" rows reading "1 to 0 players", and four mini-games): "ALL games don't work and make no sense so remove them and mark as comming soon", then: "or at least remove the seeded ones"
2026-10-20 (Quotes list: the number, the text block and the actions sit on different lines): "list items are missing visual balance"
2026-10-20: "the music settings menu needs an overhaul and be better oranized too"
2026-10-20 (account menu: "Readability" with a focus ring on open, and every item underlined like a link): "need i say more about this?"
2026-10-20 (TTS Pronunciation: every row repeats the column labels, the add row's columns do not line up with the list, and the Match picker shows Dutch on an English page): "bad alignment"
2026-10-20 (TTS voice picker, "Play sample" per voice): "all voices need to be pre-generated to speed it up"
2026-10-20 (media share queue: rows with no controls): "still no proper item controls and the whole page is just bad"
2026-10-20: "discord page is useless"
2026-10-20 (Settings › Readability): "readability is not using the right selection component for each option"
2026-10-20 (Settings, "Your channel's own bot" card with a "Sign in with the browser — Open Twitch" row): "for what would i click the login button there?"
2026-10-20 (Settings › Features): "i think we have WAY more features that are configurable"
2026-10-20 (Settings › Integrations: Spotify connected, and below it "Your own Spotify app" with Client ID and Client secret inputs): "why is spotify showing an input when i got onboarded after clicking connect?"
2026-10-20: "why is discord duplicated on main and settings?"
2026-10-20: "supporter sources is a mess"
2026-10-20 (Settings › API keys, the "Events a key can listen to" card): "serves no purpose, add it to an info button to each of the token items"
2026-10-20: "permissions is 10 miles long"
2026-10-20 (Settings › Event journal; the export took 102.7 s on the server with no progress shown): "the event journal is not providing anything useful for a user and the download button is broken"
2026-10-20 (Settings › Resource limits: "Sound clip storage 3,394,022 of 2,147,483,648", "Channel asset storage 10,735,410 of 2,147,483,648"): "you think i have that much storage? these need to be properly set based on realistic values for the 3 tiers", then: "and reorganized"
2026-10-20 (Settings › Billing › Plans: each plan lists raw keys and byte counts such as "sound_clip_storage_bytes 104857600"): "geez..."
2026-10-20 (Settings › Your data, the personal data export): "how do i only have 19k lines of json for my data? should that not be 10 times more?"
2026-10-20: "event sub health is a total mess and way too verbose"
2026-10-20: "channels and users have no info when i click"
2026-10-20: "invite codes can't be deleted and do they even work?"
2026-10-20: "i want a FULL spam detection event log to do spot validations to see how things are classified and to know when it's safe to turn on automated items"
2026-10-20: "and i don't know user ids so how am i supposed to ban someone?"
2026-10-20 (Admin › Data requests: a ledger card of six counts for one request, the export row reading "Requested by self_service" and "2738 rows changed"): "sigh..."
2026-10-20 (Admin › System: health rows named api, postgresql, pending-migrations, eventsub-handover, shutdown with "0 ms" each; Version 0.1.0.0; Memory 3758 MB; Active channels 0 of 29): "uhhhh"
2026-10-20 (Admin › Providers: every provider shows open Client ID and New client secret boxes under its stored values): "they are stored so collapse them with an edit button", then: "with modal"
2026-10-20 (Admin › Platform defaults, https://vue.nomnomz.bot/app/admin/platform-defaults): "dear god..."
2026-10-20 (the same page while "Viewing as a viewer": three sections read "No ... are listed", the voice section "could not load", and the sidebar footer still says Moderator): "guess im not viewing as viewer since im not redirected..."
2026-10-20 (in "view as viewer" on Settings › Your data, the sidebar shows only Readability and Your data): "how am i getting back to the main pages"
2026-10-20: "where are my stats, my compettitive views with other users on the channel?
how do i search other channels as a viewer, mod or broadcaster?
i want to be able to navigate to any channel and the ui reacting to my role and IAM permissions accordingly and actually view as the person visiting another channel, not as a bot tennant but as a normal viewer."
2026-10-20: "i want you to use 10 agents at the same time so we can get ui changes done fast, but they need to be done correct following all my rules and applied all the nitpicks i had to give before i have to give them again"
2026-10-20 (popout chat, the "..." menu: "Chat settings" and "Chat identity" wrap to two lines, no item shows that it opens a panel): "dropdowns, need chevron and the menu needs to be wider"
2026-10-20 01:4x (Fillz gifted usage; Fillz, 2026-10-20 (translated from Dutch): "I reset at 07:00, so you may use it until 6:55"): "we have been gifted by fillz so full stream ahead with as many sessions as the session usage allows", then: "hard stop at 6:55, no excuse for failure to comply"
2026-10-20: "i want all pages done, defer any c# work that requires a long ci job, you may directly deploy if you need to validate but preferably try to stick to ci"
2026-10-20: "increase the token limit for each agent for now too, max 300k each"
2026-10-20: "goal: use up all token budget before 6:55 and get a crap ton of work done without useless work or cycles that serve no benefit other than waste of tokens"
2026-10-26 (chat trigger editor: "Seconds between replies" sits lower than "Who can set it off"): a screenshot only; fixed in FieldInfo so a hint never makes its label row taller.
2026-10-26: "and i like you to look at the create, edit and delete buttons for things and make sure they have a stable spot in the ui, so they don't out of the blue appear on the other side and the user having to search for them. the same for the search, i want the search to be baked into the list header like pipeline and overlay"
2026-10-26: "i think i have asked for date options in templates before but there is only time and date and the formatting options are very lacking. i like ALL possible combinations possible and also have calculations possible with many combinations"
2026-10-26: "i think we can add way more template helpers right? do you have suggestions and ideas?" Then, to the nine groups offered (text tools, numbers and math, logic, stream data, viewer data, counters and lists, outside lookups such as weather, currency and dictionary, music, chat and TTS formatting): "yes to all of them, do you have more ideas?" Then, to nine more groups (multi-platform, live events, ads and schedule, chat activity, emotes, command arguments, composing templates, fun, bot and system): "go for it, you may make it crazy to 1000+ but they have to be useful and nicely organized"
2026-11-13 (phone screenshot of the channel sheet, then of Home): "These is scroll on this popup menu, it's not behaving like a mobile app", then "It's the whole page"
2026-11-13: "Also, can you embed the twitch player in the chat view, and make it look and feel like the twitch app? Player should be a toggle"
2026-11-25: "I also need to have the widget setup fixed so widgets have a real size and not all use 1920x1080. This broke my testing of the new widgets, they all need to have their smallest size listed, they all need add to scène button magic setup with proper naming using the widget name."
2026-11-25: "Oh, and before I forget, all the system overlays we designed, they also are missing some configuration options, like if they are stuck in the left corner, right corner, top corner, bottom corner, and many other settings that should be exposed to them."
2026-11-25 (on chat_box sized 660x1080): "1080 pixels is way too big for a chat window. It should also count for the amount of message bubbles that it should show. Counting 1080 pixels by default is not good enough."
2026-11-25: "We have that fancy bright yellow overlay theme, and it has a color configuration option that literally does nothing. So maybe we should make that current color the default setting, and the user can change the theme color, maybe."
2026-11-25: "I would also like a global theme color that I can, in air quotes, reset to."
2026-11-25: "I'd like you to also start working on the official Coding Garden drop game so users can actually choose it and have the real Coding Garden drop game."
2026-11-25: "So we do need to make our own version that works the exact same way, but is deterministic with a drop seed."
2026-11-25: "And the lucky feather is specific for my channel. So there needs to be a universal way to assign a certain stored value to increase the seed's chance of landing. Whatever, figure it out."
2026-11-28 (chat overlay themes): "would they pass the quality bar of aaoa? take a look at chatstyle.gg does it match the quality bar of those?", then: "i did not say meet their style, i said meet their quality standards"
2026-11-28: "i am annoyed by the fact that i keep having to correct you on style things when this should be trivial for you...  yes fix it, make the themes as they were intended and match the other overlay components with the quality bar of chatstyle and the themings of nomzbot"
2026-11-28 (chat box role stripes): "no, there are badges from twitch for that, get back to the original background color and remove that ugly colored border"
2026-11-28 (spam, "Best viewers twitch. ad (remove the space)" in moehdev, banned by hand): "ARE YOU FUCKING KIDDING ME! moeh is onboarded!!!"
2026-11-28 (spam, to a phrase pattern fix): "adding hand matches does not solve it, look at the other words and the remove the space.... new chatter, no raid participant, and a best viewer message"
2026-11-28 (spam): "and this time ensure me it runs on all channels i mod for. BE THE SERY BOT REPLACEMENT YOU PROMISED"
2026-11-28 (spam, own-name removal in moderated channels): "WHAT DO YOU MEAN WITH YOU'LL MAKE IT WORK ON EVERY CHANNEL I MODERATE NOW?! it should have done this from the start!"
2026-11-28 (spam switch, and song requests in moehdev): "but i don't have a button to set the yes... and this is another issue for moe's channel"
2026-11-28 (song requests): "can we treat all lowercase 11 characters as search term? i don't think yt has any link with just lowercase letters right"

## Moved out of audits and plans (date | quote | context)

2026-10-17 | meaning that the youtube integration is broken, this should work without oauth | YouTube song requests without OAuth or key; then, after the answer "set a platform API key": "i think you missheard me, it must work without oauth"
2026-10-17 | can we use my api keys for providing basic oauth or is everything cutting deep into my own api quota? | quota question; keyless goes first
2026-10-17 | make sure that the links are validated music links | music-only YouTube requests
2026-11-17 | can we use sponsorblock to get skip markers for the music only section? / can we oblige bamo? / the toggle favorite does not work for youtube music. | music request (said on stream)
2026-11-17 | basically for the favorite it needs to add it to the users liked videos, and when using banger for both spotify and youtube there needs to be a custom playlist creation for each individual user, so lets say Bamo16's Stream Bangers 2026 for both youtube and spotify. this needs to be a setting that the broadcaster can change. the default is just add to spotify favorites and youtube likes, and opt- (cut off in the source file) | favorites and banger target
2026-11-17 | we need to be careful with the ratelimits and may need to queue up the banger/favorite songs till the end of the stream depending on the prediction of usage (if possible) | write queue
2026-11-17 | bamo16 chat: sounds like someone needs to implement a custom crossfade for switching between Spotify and YouTube Music requests | "oblige bamo" context

2026-12-04 | I want you to dedicate yourself to meet the quality bar for the script editor and it's "IDE" features and turn it into a fully qualified code editor that meets my expectation for helping with autocomplete and all other luxuries that come with using webstorm for the bot, nothing goes untyped or guessed. Make sure the look and feel matches the bots design intended by aaoa and that the thing feels part of the bot and contains all the tools and whistles including but not limited to previews and tests. Ensure full Vue and Typescript support and get a library for importing scripts from other scripts, ensure that the sdk is finished and can correctly setup our form fields for configuration without handwriting them. | code editor IDE audit, the six asks
2026-08-24 | VS Code-for-web grade | earlier editor ask
2026-10-06 | like codepen goes vscode | earlier editor ask
2026-10-17 | i like my code editor now ... integrate the full editor into the new ui | earlier editor ask
2026-12-04 | not miss stupid things like types for settimeout or any other expectations for a proper editor | expectations ledger
2026-11-29 | I permit someone to do it, they get to do it. It's that simple. | scripts act as streamer; S-CAP-SEC-1/2 dropped
2026-12-04 | it should be wired in from the start | editor window replaces iframe wrapper
2026-12-06 | I don't like the test and run pannel, its too laborous and prone to user error. This also is the case for all other places with tests. We need to standardize all test events with realistic fake data using the official shapes, all properly browsable and filterable and orderable uniformly across all places they are used. And I want you to explain how configuration exposure works and results into options on the list screens | test-event library ask
2026-12-06 | lets put the run and test to the left side. and i want this to be easier and less prone to error | editor Part F
2026-12-06 | the sdk reference bar needs an overhaul its is not matching the quality bar on many fronts | editor Part F
2026-12-06 | i also want a command palette that is aware of the page its opened on and filled with relative actions and search items for the normal view. it should both act like a normal quick go anywhere and a proper vscode/webstorm command palette | editor Part F
2026-12-07 | Widget preview and it's event triggers based on what they actually subscribe to? | editor Part I
2026-12-07 | The widget preview should be helpful in designing it too | editor Part I
2026-12-06 | wtf is this madness? ... can you not make a proper asset file that just has an injection where it needs custom data? what is this nonsense?! how is this typesafe or testable | SdkRuntimeSurface.cs C# strings
2026-12-06 | these settings are still defined by the old system, can you convert all my scripts to use the new config system, and also make the urls not a url but a proper asset picker? | Part G, BSOD widget
2026-12-07 | And did you convert all the widgets including my custom ones to the new system like I asked for? | Part G
2026-12-07 | I think assets for an overlay should just be part of the code editor. Like, it's okay-ish what you've done. Like, it's much better than what it was, but it's super chaotic and it's now in 2 places. So I think we should just have a drag and drop system, just like VS Code, where files just become part of the code. I think that would be much better, and you just import an image. | S-PROJECT-ASSETS
2026-12-07 | plain HTML does not mean we cannot build it behind the scenes. Plain HTML is for the user. [...] The only thing that matters is how the user writes the code. | S-PROJECT-ASSETS plain HTML
2026-12-07 | I think it's better to only allow our own assets for the time being. | no external imports
2026-12-06 | Can we use that define settings methods or function also as a return type for the actual values? So it becomes both a declaration for the form and the actual value object that is fully typed. Basically how vue prop definitions work | S-SETTINGS-VALUES
2026-12-07 | i think the config input is too complicated and should be made easier, any ideas? | S-SETTINGS-VALUES
2026-12-07 | here i have the old as any and also 2 definitions, so please clean it all up | Feather Alert
2026-12-07 | my feather widget also does not display anything | preview had no holder for data.storage
2026-12-07 | please also convert the system widgets to the new code syntax | S-SETTINGS-BUILTIN
2026-12-07 | system widgets need to account for the budget constraints for the subscription. so its best to keep them in one file | one-file system widgets
2026-12-07 | please structure them in a way that is clean and organized | system widget file order
2026-12-07 | can we also add semicolon linter? | S-EDITOR-LINT
2026-12-07 | can we just apply all the strict rules, to make it easier than me nitpicking manually hahah | S-EDITOR-LINT
2026-09-24 | inventorize the bot and find every surface that is unfinished or half broken … recreate the list of todo's in a way that the bot will actually be usable by anyone. | usability inventory owner ask
2026-09-24 | it constantly fires off an error about not having a permission on Twitch and requiring me to reauth … it needs to require it when being enabled so it's there when needed. | V-A4 scopes at enable time
2026-09-24 | links listed for a streamer channel and song request page do not answer, there are probably more. | V-A5 dead links
2026-09-24 | forms, modals and all user input need to be accessible and user friendly … never open something to find out you need to exit and navigate away to add something related first. | V-A6 no hoops
2026-09-04 | "add a slice that completely overhauls the admin dashboard and gives me every tool i could ever need managing the saas, including the editing of system commands, widgets, pipelines and code scripts. and i mean everything i could ever need to configure as a saas owner/admin" | S-ADMIN admin plane request (S-ADMIN-2..9 closed)
2026-10-05 | edge tts is available everywhere and must be the standard. that lame outdated browser native tts goes away | owner decision behind S-UF-T1b; built (TtsConfig.cs:41)
2026-12-13 | stupidity asside... moeh tought it was funny to troll me... i got kicked out of the dashboard but my queued songs stayed. this is a very important issue on user safety, so plan this in the next slice | S-BAN-PURGES-VIEWER-CONTENT; closed 1f24d677a
2026-12-12 | Let's restrict with that release all button, we made a mock up with how things would play out remember? We should put safety first, prevent bans that are not deserved second. I leave this up to you. You're the smart one here | raid defence decision; built ab2795c4b
2026-12-06 | Do we not have a mono space font? | S-EDITOR-MONO; built a98cfde1f
2026-12-06 | And there are still reaction type selectors that don't have all options | S-REACTION-ALL; built e776ec3a4, 1e5bad3ec, db9e6448b
2026-10-13 | mod tools, follow and hate monitoring header should be made and contain a generic status with the number of messages or something so we can get rid of the current card header | S-CHAT-SAFETY-STATUS; built fd1117d9f
2026-10-14 | someone without a fixed chat collor should get one asigned that is least used by the chatters in the last 2 weeks of streaming, once they set one they take president | S-CHAT-ASSIGNED-COLOR; built 14b1150c6
2026-10-12 | that is impossible, my chat has a history of 14 months! / then stop / i have asked you before to merge the old bot's twitch events with the new one and replay the actions. what do you mean the chats don't exist?! | S-CHAT-HISTORY-REPLAY; built 1d32ebfc5
2026-10-29 | i am laking the ability to gift a user a sub in the admin dasboard for N months or permanent for any tier. | S-GIFT-PLAN; built (EntitlementGrant.cs:24, null ExpiresAt = forever)
2026-10-29 | i want the invite code system to be a real invite that is actually usable with a tier linked to it so i can hand out custom subscriptions with any tier attached to them. | S-INVITE-TIER; built 71c7fd014
2026-10-29 | i forgot that we did not have a free tier, can we make a free tier possible without scripts? / 25 000 chars a month / aaoa_, qtkitte, iFiLLz and me go to the unlimited tier. anda goes to the tier that makes things work for what he needs right now. my latest spank commands failed a few times just now. everyone else goes to free once they onboard with the proper permissions to function as a bot for them. / Base trial, then Free | S-FREE-TIER; built 0552eb778, fd440355d
2026-08-29 | this is not now, this is when the time is right and the system is stable to start working on this. | system-widget architecture (execution plan, FUTURE INITIATIVE)
2026-08-29 | I want to do a proper co-working session with you at that point where you ask me the ears off my head like a kid so we can make this awesome. | system-widget architecture: interview the owner first, then spec
2026-11-28 | I want to be able to reach the full API from code files and overlays, just like the full event system. The same goes for the pipeline editor, every user surface should expose every feature we have, does that make sense? / Also expose every feature that is missing its arguments, autocompletes and dropdowns. / Yes, save it and run the whole job. | capability parity research plan, section 1 (capability-ledger/capability-ledger.md, section R9)
2026-11-06 | Why does this not have all the action types? I have asked you multiple times now to ensure that everything can respond with all action types. There are many things that do not have all action types, and playing an audio file is also an action, it should not need a special pipeline. | every responder offers all action types (capability ledger)
2026-10-16 | "i like the music pannel to have all the buttons from the streamdeck as a pick and place with all its options like picking a playlist for the add to playlist button. lets add a grid instead of centered buttons and let the user drop in controls where they please." | music control grid (spec/music-automation-controls.md section 7)
2026-10-26 | Go for it, you may make it crazy to 1000+ but they have to be useful and nicely organized. | template helpers catalogue
2026-10-17 | Where is the custom prefix option? Are you sure you inventorized everything correctly? If you are missing something so trivial from the old UI, then the new UI is not going to be as useful even if it looks 100x better. | field parity before a page ships
2026-10-13 | Every action must be reachable from any place if the user desires this. That is why we have an SDK. It must all be exposed everywhere a user can create actions and reactions. / Everything should always be available across all features like code scripts, overlays, chat and everywhere a user may want to trigger this. | every action reachable everywhere (capability ledger)
2026-10-13 | Why are we asking? This is just a normal IAM permission or user role. | one permission key per capability, no extra approval step (capability-ledger/capability-ledger.md, section R9)
2026-07-04 | Everything a user can do from a REST API endpoint on any external service we integrate, we let them manage with the bot. | external API full management coverage; a missing method or event is added, nothing removed
2026-06-22 | Does the API expose every screen for the user, moderator and broadcaster? And for every type of view? With every type of action sanitized, gated and protected? | API coverage per role and view (capability ledger)
2026-10-10 | where is the place where i can enter a username and kick them off all channels? / dude... i want to ban someone off all channels i manage for  easily, i had tasked you with this feature / make sure i get to opt in channels with persistent toggle status / don't rush to a hortfix, the whole thing needs to be worked out properly including the moderation tools in the dashboard / basically we need to start listening for the !allow massban when it's needed and then leave when the stream goes offline and then only join when a massban is needed live on stream / i think we need to combine community and moderation into a tabbed interface with a main info page about user standing and actions needed, like the streamer home dashboard but everything for managing users and their roles, permissions, and EVERYTHING user account | mass ban and moderation tools request (plan: S-MASSBAN-*, S-USER-HUB)
2026-10-10 | this means that i do not get the one click ban from all channels i mod for option that i desire as a mod of 32 channels. can we at least allow this feature with channel toggles for what channels get this? or at minimum mark them. i feel that the don't ban legit users rule prevents the power we sometimes need. and i need confirmation on what we do with hate raids, follow bot infuxes and cheap viewer spam. | mass ban per-channel toggles (shared-doc line "We will not turn on a cross-channel feature for you")
2026-10-10 | 1: leadmods and up. / 2: opt outs should be an option for the broadcaster to make, and mods can use their own judgement on what channels the mass ban should cover, so the toggles should persist across sessions and changes should persist at toggle time. / 3: community and moderation are both very large pages that can be nicely folded into "een overzichtelijke" view that is easy to follow and all important information and actions are at the top of each page. we must be able to see every bit of information about the user in a proper user profile card with avatar name and everything going on with that user relative to the channel, if they are marked as suspicious and all. EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states | mass ban owner answers 1-3 (Dutch phrase "een overzichtelijke" = "a clear overview")
2026-10-10 | here is some feedback from one of the streamers caught tonight by that user, and we agree that this is a dangerous tool that can be abused for self-gain. WE MUST ENSURE THAT USERS NEVER GET BANNED FOR THE WRONG REASON | S-MASSBAN-ABUSE-GUARDS
2026-10-10 | that is because i VETO'd the decition as system owner and i vouch to not abuse my powers, and stand by my community. mass bans are for accounts that only spread hate and insults or cause harm to the community / streamers can "entrust" a mod with this power. | S-MASSBAN-ABUSE-GUARDS guards (g) and (i)
2026-10-10 | to answer in simple terms, dukasoft and i are moderators on many channels and we are entrusted with the power of being mod on all those channels, we should have the proper standing in the community to act faithfully and only mass ban when the user is objectively a net-negative for the community as a whole. twitch has shared ban lists and all that that streamers actually use for this reason. "i trust you to only ban people that i also don't want in my channel" | S-MASSBAN-ABUSE-GUARDS, why a moderator needs no second grant
2026-10-10 | (chat with thecodedrift, 19:04-19:07) the powers in my hand are to make it auto cleanup permanently banned accounts / i am considering taking the community aspect that i already have gained with all the friendly streamers a bit further. instead of just being happy to hangout with eachother and doing the whole shoutout, make it a stronger community hub / that is my primary goal, close the gaps twitch leaves open. i am tired of playing whack-a-mole on 32 channels and if i want to ban someone across all of them then i need to go to every one of them and manually do so. / right, i think we SHOULD fill the list. just so twitch starts paying attention about the fact that we joined forces to do THEIR job | mass ban purpose; thecodedrift's advice (restrict first, flag and notify, show the ban reason and last messages, "one bad node can ruin the trust layer") led to the decision card (k) and no central list (l)
2026-10-10 | (chat) mods with this power should be aware of the consequenses of abusing it / a dispute on someone's stream should never result in using that tool / a system that sends a message in chat that says: this user is marked. could work / but i do want to have hate raids and follow bots and best viewer spam to be autoban / i have a trust scoring system that looks at your ban status on all channels part of the system and based on that it either lets things slide or acts / an established viewer mentioning "i am tired of those best viewers spam" should not trigger the ban because they say best viewers | S-SPAM-AUTOBAN, S-FOLLOWBOT-AUTOBAN, S-SPAM-CONTEXT-TRUST
2026-10-10 | one thing that i am concerned about is the fact that i hold your account access with permanent refresh token cycles. i do encrypt them but i am sooo fucking scared something is going to happen and i loose control / specially if big streamers join in then i become an attack vector / the bot is build from the ground up to support 3 hosting models, self-contained into one locally run application, a split model where you host it on docker or some other server on your network or at a friend. or the saas hosted version where i do the hosting. this last one concerns me the most. / i can have webhooks and communication hooks so streamers can still self-host everything and join the community aspect of the bot but that is something i am not skilled enough for yet / i know im a badass when it comes to programming but i know enough to know that i don't know anything yet | S-TOKEN-CUSTODY-THREAT
2026-10-10 | section 7.1 makes totally no sense, someone who intents to do bad will never tie their other platforms together... | S-MOD-CROSS-PLATFORM-BAN (shared-doc cross-platform section)
2026-10-11 | do we have a proper profanity filter switch that instantly gets rid of all profanity everywhere across the system facing the user on stream and other places? | S-MOD-OUTBOUND-FILTER, one profanity switch
2026-10-23 | i've kicked the 3rd party discord bot and we need to get this fully working now | S-DISCORD-BOT-TOKEN; built b13383f5b
2026-10-23 | discord already knows who is live via its own twitch linking system so we should use that just like streamcord / (2026-12-12) we still need to trigger live notifications for every streamer in my discord server who has twitch linked and go purple status | S-DISCORD-LIVE-PRESENCE; built 42a2a59a9
2026-10-20 | i still need you to properly make this a bento grid so te pannel is placed in view and not at the bottom... use the proper new grid css like i asked for. / span the page | S-OBS-BENTO, S-OBS-LIVE-FULL-HEIGHT; built 60cc48d88, b07d349e4
2026-10-20 | the request rules pannel proably fits just fine as a 3rd  column on this breakpont and must be consistent with the other pannel behaviors. | S-PANEL-THIRD-COLUMN; built 6547b84b7
2026-10-20 | media share is still not showing any playback opportunities, it is not playing on stream either, i need full control on all fronts on this, settings pannel has the same breakpoint issue as the other one previously mentioned. | S-MEDIA-SHARE-PLAYBACK; built 9b562946f, dbd6ac421, 6547b84b7
2026-10-11 | (translated from Dutch, chat with streamer geennoob, 12:53) Section 1 is the most important. Never punish the wrong person. / A big raid should indeed not be a false trigger either. / What the bot does is look at everyone who comes along and what they say, and cross-reference that with their account age, and based on that stricter or looser rules are set for each person. If the raid gets an influx of messages that are flagged, then the action kicks in at the threshold. / If the whole raid suddenly starts with fuck you... do you want to play whack-a-mole, or would you like it if the bot, after 10 messages like that, kicks in and automatically puts your channel in shield mode and restricts the raiders in what they can do? Overlays no longer react, rewards do nothing anymore. Everything is locked for them while your friends can simply carry on with all the entertainment. (geennoob: You do not want a normal first-time viewer/raider to be flagged for a hate raid.) | S-RAID-DEFENCE-SPEC
2026-10-20 | what is the point of tts caption audio source? / what is the display size it need? / i don't need extra text to read when a green light says it all. i mean to properly educate what a widget needs to be setup as, like audio control or not, shutdown or not, and what frame size, so i am thinking of adding a information dialog button next to the copy address, or better show a connect when not setup correctly and open the dialog and when it is connected then show a configure button. just a proper title and short desciption in the list and more details in the dialog | S-OVERLAY-OBS-SETUP-HINTS; built (RequiredOverlaysPanel.vue:15, Connect/Configure setup dialog)
2026-10-20 | (translated from Dutch) Yes, not only that, but also for the bot to be able to make a transcript of the VOD. You know, professional bot stuff. | S-VOD-TRANSCRIPT (idea)
2026-10-20 | this is an idea i want to apply to keeping youtube and spotify on the same loudness level in obs so manual volume nudging is not needed in obs https://gist.github.com/Bamo16/76c46c2e45b24efdbe50d3a098dc9e9f not sure how and if we can apply it in the bot | S-MUSIC-LOUDNESS-LEVEL (idea)
2026-10-20 | (translated from Dutch) If there is a local model the user can run in the browser via Wasm, that is of course simply a top solution. | S-VOD-TRANSCRIPT (idea), model placement
2026-10-11 | usernames that are tagged should bare the color of the user, not my channel color | S-MENTION-USER-COLOR (built, MentionColorAdapter.cs)
2026-10-11 | when someone requested a song last stream and now does !wrongsong it should not reply with that it has already played, it should reply with that the user has no songs in the queue to skip | S-WRONGSONG-LAST-STREAM (built, 5ea861c9b)
2026-10-12 | i like the idea of having every user who chats be looked up to see if they are a streamer who takes it seriously and streams at least once a week for the last month, the more the higher the priority, what do you think, can we add a prompt somwhere about "hey, maybe you should give this person a shoutout, they streamed x in the last month doing x y and z"? | S-SO-SUGGEST (built, ShoutoutSuggestionService.cs)
2026-10-12 | you did a great job reorganizing! but i like the screen to be more 100vh and pannels scroll instead of the whole page, this happens on many many pages and it's kind of annoying. there are pages with multiple tab-switches, one is up top, the other folded in the middle, it feels disorganized and unstructured. i like all pages to have a structured layout where the whole bot has only 4 or 5 to pick from. something that makes the ui more stable and less shifty. can you design a few layouts that work for all the 50+ pages? please make some image mockups or html+css mockups with data from my channel so i can see how it would be before you go in and change everything. | S-LAYOUT-MOCKUPS (dropped: the Vue dashboard shipped the layouts)
2026-10-12 | (round 1 mockup review, condensed) chat is super nice, but it must be far more visible and configurable by the user; home should be a reflection of now, with no schedule or recent streams; settings should hold API, devices and supporter webhooks; the workbench must make chains with 2 or more sub-actions obvious; onboarding actions should be dialog-style, not fixed bars; i LOVE THE ADMIN SIDEBAR; be careful what a regular viewer sees (it can be used to bully others); do a full inventory of hand-rolled components so the UI is lego bricks; keep the same html files and index, no more bloat | S-LAYOUT-MOCKUPS-R2 (dropped with the KMP app)
2026-10-13 | (translated from Dutch) make sure we really plan everything well ahead, so that we do not have to rewrite 100 API calls again / It has to be performant, it has to be snappy. Things have to react immediately / Vue | go to Vue (frontend.md vue-foundation, V1)
2026-10-13 | (translated from Dutch) Can we not better go to Vue right now, take over everything we have decided so far, and lay the good base from the start? / So we go through it page by page, and we just look at what works well and what does not work well. Until we have worked out every page and every feature. While you know up front where everything ends up. / Two of my biggest annoyances with Kotlin are the long build times. And that there is simply no hot reload, so that we can spar quickly | Vue go and why (frontend.md vue-foundation)
2026-10-13 | another case for permission settings, i need to be able to reply a sr command that is held for lenght and be able to use !permit so it is queued with my permission, and mods should never be blocked using any commands just like they don't have cooldowns they should also be able to use any command that follows their permission role | S-SR-PERMIT (built, PermitBuiltinSongRequestTests.cs)
2026-10-19 | it needs to say that the music can only come from channels marked as artists or something that makes it super clear in every mood reply (YouTube music-only refusal; moved from the keyless decision)
2026-11-26 | and then there is the issue of you puttin all the system widgets as physical files in the source code, this means a change made my me is either impossible in the admin pannel or it gets reverted next update... i REALLY need you to take this more serious | admin publish wins over the shipped file (built, 6381bd75a)
2026-10-27 | A one-time database migration rewrites every saved template to the new names. No alias code stays. | template helper renamed keys are migrated, not aliased (RewriteRetiredTemplateKeys)
2026-10-30 | you should not ignore the whitespace when resolving the string template | template argument whitespace is kept exactly as written
2026-10-27 | Channel sets levels (Recommended); Keep it (Recommended) for include.builtin and chat.message.noCommand; Both, rename include (Recommended); Park until X Live exists (Recommended) | five parked template-helper questions (activity.level, include.builtin, chat.message.noCommand, command.* vs include.command, X Live helpers)
2026-10-07 | i like the drop game to be interchangable with other assets or versions, so make the logic generic and configurable and make the assets responsive and dynamically changable. for example i like a birds nest with an eagle that drops 'meat' (the user) to the nest... this is not now but needs to be prepared for / give the lucky feather holder more drop luck / look at PixelPush for their config options to see what we can onboard / do we calculate the random path with a seed or something? how do you intend to do this server side and how much would this cost saas? | drop game: theme packs, luck, seeded landing (spec/economy-engagement.md drop-game)
2026-11-27 | i told you to look at the source from godinggarden, and it does not work. the game needs to have a continuous cycle, the game is active for 90 (configurable) seconds and everyone can drop if they want, the game automatically closes after the 90 seconds after the first !drop command and then waits for the first new !drop command  (with a configurable rate limit before it can start again). the scores need to be counted across all streams to get a publicly accessible scoreboard per streamer and globally. everyone on twitch is familiar with https://www.pixelplush.dev/ so take what they do and apply our seeded luck option and make sure all their configuration options are there. as it stands using !drop does nothing in my overlay | drop game round cycle, cross-stream scores (built: LiveGameTiming round_s, restart_cooldown_s)
2026-11-26 | So the way I see it is that Heist is completely useless. It is not a proper Twitch game. And Crash is also pretty useless. Like, I don't know, these are not fun games to me. You may as well just remove them from the system. | Heist and Crash live games removed (spec/economy-engagement.md live-games)
2026-11-27 | the landing does not feel random, they all seem to land straight down | drop game: remove on-stream leaderboard, two game types, spread and server bump simulation
2026-11-05 | I don't want to limit myself to just the 6 [channels] or other NomNomzBot instances. I want an open system anyone can join, hooking up their own systems — we become a game provider others can build on. (verbatim-ish) | shared game platform: cross-deployment, open ecosystem
2026-11-05 | This is a pretty big scope... I want to go deep, I don't want to take the easy shortcut every other company takes because it doesn't pay off enough ROI. I want to think further than others, just because I enjoy it. (translated, kept close to verbatim; fair-queue music and shenanigans commands are the highest interaction on his stream) | shared game platform design philosophy: when no hard technical or security reason picks the safe option, default to the ambitious one
2026-10-11 | Always, except tech names / not when HTML is allowed but we do have a need for origin whitelisting so its not a complete wildcard | spam link rules: a bare word like asp.net counts as a link except tech names; an image URL in subscriber HTML is not a link but origins are whitelisted (spec/moderation.md spam-defense)
2026-10-12 | i moderate for aidan at least 3 months, so that qualifies him instantly as trusted. the marked for reviews are all wrong. the alt account for keira was half-correct, i posted that message first so its just a user copying my code to see what happens for them, never flag what the streamer or mods have posted in chat | spam removals marked wrong: moderated-for-3-months means trusted; never flag what the streamer or mods posted
2026-10-12 | using emoji's is not a reason to ban someone, twitch loves to do emotes and emoji's in chat. and they are inherritly not bad, but they can be abused. they should be counted but not BE the mark itself | emoji and emotes are counted, never the mark itself
2026-10-12 | my most active chatter in the last 2 months is marked as new???? how does that work? | trust tier bug: most active chatter shown as "New here" (fixed 2026-10-08, b915a1cbc, 20bb979e1)
2026-11-19 | Your own yes is enough | network nuke consent: a moderator's own yes for one channel is enough (spec/moderation.md 3.3)
2026-10-16 | feature: i want an ending raid screen with all the stats from the stream like subs. | raid recap widget origin
2026-11-02 | this is an issue tho, both because we have my personal after stream report being forced upon everyone and also that my logo does not show in the downloaded image. this needs to be a more general default with a scrolling list like many streamers have as their end screen. this should be an easy to edit default overlay. | raid recap default is a general `credits` layout, not his personal report
2026-10-16 | Some small changes for the end credits like who subbed themselves, a top leader board for what commands and such bit it's nice. It does not need to be static, so use scrolling lists that repeat to your hearts content | raid recap: self-subscribers, leaderboards, scrolling lists
2026-10-16 | no, the person who gifted and the amount, and then each user who subscribed themselves. music is a top 5, not individual titles, just user. you are trying to fit too much into this page now / please use CET | raid recap preview v2: subscriptions card, music top 5 by user, one list per card, local Amsterdam time
2026-10-16 | can you make it a bit more on brand with my overlay? / can we pick a rainbow color for 31 days and pick the color of the current stream day? | raid recap look: channel brand, hue by day of month
2026-10-16 | this needs to be more dynamic/fluid and react according to what happened every stream. i don't get 22 subs every stream. i like it but it may needs some fluid behavior. this also needs to be generated at the end of the stream live on my obs scene | raid recap preview v4: fluid grid from blocks with data, built live
2026-10-20 | i want my avatar to show up always in the left bottom card | raid recap: streamer card always bottom-left
2026-10-20 | the stream report was nice but it needs to show longer, at least 60 seconds, that leaves 30 seconds for my default ending scene. | raid recap holdSeconds defaults to 60
2026-10-20 | i want to trigger this as my ending scene triggered by the !raid command | raid recap trigger is the !raid commit pipeline
2026-10-17 | all those hand made endpoints... can we not get something simpler like one endpoint that you can ask for any metric of today's stream? / if we can fold this into the api and sdk as a single call with all the options that would be way cleaner than adding more and more endpoints and extra sdk calls | stream-stats single endpoint with IStreamMetric, one SDK call (built: 56c6f9d20)
2026-12-12 | A rate defense is not tied to a number. I think you have this all wrong. Like, this is also a very sensitive thing. Usually, when someone hate rates, it's someone we don't know. Like, it's not someone from the community. It's not someone we have ever seen in chat. The people in there are not part of the community. So usually it means a hate rate maybe carries 1 or 2 people that we may have seen, but everyone else is new. The raider is new. So this is also not something you can just easily brush off with something as simple as you just told it. | raid defence core rule: a wave of strangers, not a raid size
2026-12-12 | I don't know what to do with the mass bands. They are a sensitive thing, and I don't know how we can do this right without getting people in trouble and without getting ourselves in trouble. So this needs to be completely researched. / No more questions, figure out what is best for the product in the long run. | mass-ban policy research (decision O2: restrict across channels, never ban)
2026-10-05 | i like you to do deep research on moderation tooling that help streamers, moderators and viewers to keep the platform safe and fun, and cover all shortcommings of twith lacking proper oversight on its users. i want this to be a dedicated research paper in plain english terms that have all the other work folded in, and every already settled on things reevaluated and pulled out of the other docs and reorganized into one plan. leave no stone unturned | moderation safety research request (date approximate, see spec/moderation.md)
2026-10-12 | if you centralize ban authority, you'll both be targeted and hated because you cannot trust every leaf in the node / Bluesky went through this with ban lists, where a few centralized "lists" suddenly became personal vendetta tools / What's missing is me knowing why someone was banned from stoney's channel, seeing the last N messages, and with one click going "yeah, fuck that guy" (thecodedrift) | shared ban authority risk and the missing "why was this banned" view
2026-10-05 | bans happen! only when the streamer is live there is a need to hold them back. the actively botted channel will not need the allow command. bans happen when streamers are offline. | mass-ban holds apply only while live
2026-10-08 | a streamer should never have to deal with hate raids, spam or other stuff that twitch and youtube come short when it comes to veing vigilant. it MUST be reliable, configurable and easy to reach and easy to understand. all monitoring must be flawless. | moderation goal statement
2026-10-12 | Yep, and one bad node can ruin the trust layer / it's the auto-ban that causes issues. But flag+notify is usually just as effective (thecodedrift) | mass-ban incident feedback (date approximate)
