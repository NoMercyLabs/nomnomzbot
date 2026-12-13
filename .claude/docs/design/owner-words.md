# Owner words moved out of audits and plans (verbatim, de-bloat 2026-12-13)

Format: date | quote | context. Dutch is translated and marked. Git history holds the sections they came from.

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
2026-11-28 | I want to be able to reach the full API from code files and overlays, just like the full event system. The same goes for the pipeline editor, every user surface should expose every feature we have, does that make sense? / Also expose every feature that is missing its arguments, autocompletes and dropdowns. / Yes, save it and run the whole job. | capability parity research plan, section 1 (capability-ledger/R9-slice-list.md)
2026-11-06 | Why does this not have all the action types? I have asked you multiple times now to ensure that everything can respond with all action types. There are many things that do not have all action types, and playing an audio file is also an action, it should not need a special pipeline. | every responder offers all action types (capability ledger)
2026-10-16 | "i like the music pannel to have all the buttons from the streamdeck as a pick and place with all its options like picking a playlist for the add to playlist button. lets add a grid instead of centered buttons and let the user drop in controls where they please." | music control grid (spec/music-automation-controls.md section 7)
2026-10-26 | Go for it, you may make it crazy to 1000+ but they have to be useful and nicely organized. | template helpers catalogue
2026-10-17 | Where is the custom prefix option? Are you sure you inventorized everything correctly? If you are missing something so trivial from the old UI, then the new UI is not going to be as useful even if it looks 100x better. | field parity before a page ships
2026-10-13 | Every action must be reachable from any place if the user desires this. That is why we have an SDK. It must all be exposed everywhere a user can create actions and reactions. / Everything should always be available across all features like code scripts, overlays, chat and everywhere a user may want to trigger this. | every action reachable everywhere (capability ledger)
2026-10-13 | Why are we asking? This is just a normal IAM permission or user role. | one permission key per capability, no extra approval step (capability-ledger/R9-slice-list.md)
2026-07-04 | Everything a user can do from a REST API endpoint on any external service we integrate, we let them manage with the bot. | external API full management coverage; a missing method or event is added, nothing removed
2026-06-22 | Does the API expose every screen for the user, moderator and broadcaster? And for every type of view? With every type of action sanitized, gated and protected? | API coverage per role and view (capability ledger)
