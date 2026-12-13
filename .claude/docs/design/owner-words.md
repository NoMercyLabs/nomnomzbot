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
