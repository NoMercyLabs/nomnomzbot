# The pipeline editor: design and build order

The order of the slices stands in `../SHORTCOMINGS-EXECUTION-PLAN.md`. Where this file and the plan differ, the plan wins. PE-23 is the first part of PE-13 (PIPE-22), built early.

## The short answer

- Keep the editor. Change it in place until it looks and reads like the mockup.
- A check becomes a card with a Yes lane and a No lane inside it.
- A value is picked by name, from a list. Nobody types braces or draws a wire.
- A test shows its result on each step, and shows which lane was taken.
- There are 22 slices, PE-01 to PE-22. PE-22 comes right after PE-08.
- All 167 findings have a place: 153 in a slice, 14 "not now" with a reason.

## How this was checked

- I read both inventories, the mockup source, the mockup screenshot, and 15 of 15 Wissen Studio pictures.
- I opened each code place that is named here, except where the line says "from the inventory".
- Nothing was run. No build, no test, no browser.
- I did not count how many live pipelines use a step with its own "only if". PE-01 must count them first.

## Short names for paths

- P is `dashboard/src/views/dashboard/pipelines`.
- C is `dashboard/src/views/dashboard/pipelines/components`.
- T is `dashboard/src/views/dashboard/pipelines/__tests__`.
- WORDS is `P/i18n/en.json` and `P/i18n/nl.json`.
- INF is `server/src/NomNomzBot.Infrastructure`.
- APP is `server/src/NomNomzBot.Application`.
- DOM is `server/src/NomNomzBot.Domain`.
- API is `server/src/NomNomzBot.Api/Controllers/V1`.
- TESTS is `server/tests/NomNomzBot.Infrastructure.Tests`.
- ENGINE is `INF/Platform/Pipeline/PipelineEngine.cs`.
- VALIDATOR is `INF/Platform/Pipeline/CommandConfigValidator.cs`.
- SVC is `INF/Commands/PipelineService.cs`.
- MOCK is `5-workbench.html` in `C:/Projects/NoMercy/saas/nomercy-tv/public/posts/layout-mockups`.
- CONTRACT means: refresh `server/openapi/v1.json`, then make `dashboard/src/api/schema.d.ts` again.
- BOTH MIGRATIONS means: one in `INF/Platform/Persistence/Migrations` and one in `server/src/NomNomzBot.Migrations.Sqlite/Migrations`.

# Part 1. What is wrong, in five lines

- You cannot write a check. So a new "If" always goes the Yes way. (C/stepEdits.ts:202-207, ENGINE:1882-1883)
- You see code words: braces, "args.count", JSON, and event keys. (C/stepWords.ts:65-78)
- You cannot put a step where you want it, because there is no plus between steps. (P/WorkbenchView.vue:329-360)
- A test or a failed run does not show which step or which lane. (P/WorkbenchView.vue:365-382)
- The start of the pipeline is only a line of text, and it can be wrong. (C/stepWords.ts:175-188)

# Part 2. The screen after the change

- Left: the step library, about 248 pixels. It can fold away. (MOCK:13)
- Middle: the start on top, then the steps, then the end.
- Right: the details of the chosen step, about 300 pixels. A step is always chosen.
- Top: the name, the state "Live" or "Not saved", undo, redo, Test, and Save. Save is the one main button.
- Two tabs above the middle: Steps and Runs.
- Every line between two steps has a plus. It also works at the start and the end of a lane.
- The "Inputs" card is gone from the canvas. Inputs show at the start, only when another pipeline runs this one.

# Part 3. The 15 jobs after the change

A number counts each click or each thing typed. "Was" comes from the inventory. The new numbers are a plan. Each slice must prove its own number.

## Job 1. A command that answers. Was 4, stays 4

- New command. Type the name. Type the reply. Press Create.
- In the pipeline editor it was about 8. It becomes 6.
- New pipeline, choose "a command", type its name, press the offered "Send a message", type the message, Save.

## Job 2. Another answer when no name is given. Was impossible by hand, becomes 10

- Press the plus. Pick "Check".
- Pick "A name was given". The sentence is ready.
- Press the plus under Yes. Pick "Send a message". Type the hint.
- Press the plus under No. Pick "Send a message". Type the normal message.
- Save.
- The last steps used are offered first in the list.

## Job 3. Raid alert with sound and overlay. Was about 11, becomes 7

- New pipeline. Pick the example "Raid alert".
- Pick the sound. Pick the overlay. Change the text if you want.
- Press Test. Press Save.
- "Only above 10 people" is a number field in the example.

## Job 4. Pick a random line and speak it. Was about 8, stays 8

- Plus, "Pick from a list". Pick the list.
- Plus, "Read aloud". Press "Add a value" and choose "The picked line".
- Save.
- The number of presses is the same. The gain is that you type no name and no brace. The result already has a name.

## Job 5. Use a result in a later step. Was about 4, becomes 2

- Press "Add a value" in the field. Pick the value.

## Job 6. Only mods, with a cooldown. Was 5, becomes 4

- Press the start. Set "Who can use it". Set the cooldown. Save.
- The start then reads: "When a moderator types !so. Once every 30 seconds."

## Job 7. Wait for a chat answer. Was impossible, becomes about 11

- Plus, "Wait for an answer". Choose who may answer. Choose how long.
- Under "Answered": plus, pick a step, fill it.
- Under "Nobody answered": plus, pick a step, fill it. Save.

## Job 8. Change the scene and change it back. Was about 9, stays 9

- Plus, "Switch scene", pick the scene.
- Plus, "Wait", type the time.
- Plus, "Go back to the scene before". Save.
- The gain is that you can go back to the scene before. That was impossible.

## Job 9. Test safely. Was 1, and about 5 with input. Becomes 1, and 2 with input

- Press Test. It uses a ready sample for this start.
- With input: type what a viewer types, such as "!roast @name", and press Test.

## Job 10. Find and fix a failed run. Was about 9, becomes 5

- The list shows "Last run failed". Press it.
- The pipeline opens on that run, with the broken step chosen.
- Read the error. Change the setting. Save.

## Job 11. Use it in another place. Was about 5 from the other place only. Becomes 4 from the pipeline

- Press "Add a start". Choose the kind. Choose or type the thing. Save.

## Job 12. Reorder, nest, duplicate, undo. Was 1 to 2, stays 1 to 2

- Drag stays. The mockup has no drag, so ours is better here.
- Each card gets a menu: Duplicate, Copy, Move to, Turn off, Remove.
- Undo still works after Save.

## Job 13. Find one of 120 pipelines. Was impossible without the name, becomes 2

- Open the list. Type a word, or press a filter.
- Search also finds the command, the start, and the words inside the steps.

## Job 14. Job 1 on a phone. Was about 12 in the editor, becomes 7

- The steps fill the screen. The plus opens one full-height list.
- After you pick a step, its details open at once. You do not open a second drawer.

## Job 15. Start from an example. Was 4, and the start was made elsewhere. Becomes 5, all done

- New pipeline. Choose the example. Fill the blanks. Press Create. Press Test.
- The example makes its own start.

# Part 4. How a value moves between steps

## What the user sees

- A text field holds normal text and small labels called chips.
- A chip reads: "Viewer name", "The picked line", or "Payout from Play a game".
- "Add a value" opens a list. Typing an opening brace opens the same list, for people who know it.
- Each row in the list has a plain name, an icon and word for the type, and a sample.
- The types are: text, number, yes or no, person, and list.
- A number field shows only numbers first. "Show the rest" is below.
- Every field takes a typed value or a picked value.

## How the list is built

The list has four groups, in this order.

- **From the start.** A command gives: who typed it, the first word, the person named, everything after. A raid gives: the raider and the number of people.
- **From the steps before.** Each step shows the results it gives, under its own name.
- **From this repeat.** The item and the round number. Shown only inside that repeat.
- **About the viewer, the channel and the stream.** This is the helper list that exists today.

Where the facts come from:

- Samples for each start already exist, with keys and values. See `APP/Contracts/CustomCode/TriggerSampleContracts.cs:19-47`. Only code scripts use them today.
- An action must say what it gives. It cannot do that today. `APP/Abstractions/Pipeline/ICommandAction.cs` has no list of results.
- A helper today has only a key, a description key and a sample. See `APP/Abstractions/Templating/TemplateHelperDto.cs`. It gets a name, a type and a group.

The editor, not the server, works out which steps come before. It knows the unsaved tree.

## When a value is sure, and when it is not

- A step before this one, in the same lane or in a lane around it: sure.
- A step inside a lane of an earlier check: maybe. The row says "Only if step 4 ran". These rows come last.
- A step after this one, or in the other lane of the same check: not in the list.
- A repeat value outside its repeat: not in the list.
- A step after a failure that goes on: maybe. The row says "Empty if step 4 failed".
- With several starts, a value that only a raid gives says: "Only when a raid starts this".

## How it is stored

- Choice: a picked result is stored as `{steps.<id>.<result>}`. The id is the step id without hyphens.
- Reason: the link stays right when you move the step, rename it, or have two equal steps.
- The text engine should accept this with no change. A value that the run already holds wins first. See `INF/Platform/Templating/TemplateResolver.cs:24-27` and `:163-168`.
- This is read from code, not run. PE-07 must prove it with a test.
- One thing does not work by itself. A key that has no value is shown as written. See `INF/Platform/Templating/TemplateResolver.cs:22-28`. So a step that did not run would put raw braces in chat. PE-07 makes an unset `steps.` value empty text.
- Save refuses an unknown name today. See VALIDATOR:104-115. For a `steps.` name this must be a warning.
- Only text fields take a picked value today. The engine fills in text fields only (ENGINE:1085-1180). A number field ignores text (`APP/Abstractions/Pipeline/ActionDefinition.cs:73-80`). A picker refuses what is not an id (VALIDATOR:186-210). PE-22 adds these fields.
- Every action also keeps writing its old names. So old text keeps working.
- Values from the start and from helpers keep the names they have now, such as `{user}`.
- This needs step ids that stay. Today each save deletes all steps and makes new ids. See SVC:340-367 and SVC:389-404.

## What happens when the source step changes

- **It moves, and still comes first:** nothing changes. The chip shows the new step number.
- **It moves below the step that uses it:** the chip stays and turns into a warning. It offers "Move it back" and "Pick another value".
- **It moves into another lane:** the chip stays. It says "Only if step 4 ran". If it can never run first, it gives the warning above.
- **It is deleted:** it goes at once, and a message says "2 steps used this. Undo". Their chips read "Missing: The picked line".
- **It is renamed:** the chips follow.
- **It is duplicated with the steps that use it:** links inside the copy point to the copy.
- **It is pasted into another pipeline:** links to steps that did not come along read "Pick a value".
- **Two steps have the same name:** the chip adds the number, such as "Picked line, step 3".

A missing value does not block Save. Reason: a half-finished change must not be lost. Save counts the problems and jumps to the first one. A test stops at that step with a plain error.

## Old text with braces

- Nothing saved is rewritten.
- `{user}` shows as the chip "Viewer name".
- `{payout}` shows as "Payout from Play a game", when one earlier step gives it. With two, it names the last one before this step.
- `{args.1}` shows as "First word after the command".
- A name nobody knows shows as a gray chip with the raw text. It stays as it was.
- A longer expression, such as a date with a format, also stays one gray chip. You can open it as text.
- "Show as text" is in the field menu for people who like code. It changes nothing by itself.
- When you open and save without a change, the stored text must be the same, letter for letter.

## The text field itself

- Choice: use the tiptap editor. It is already in the dashboard for chat. See `dashboard/src/views/dashboard/chat/components/ChatComposer.vue`.
- Reason: no new package, and chips inside text already work there.
- The current field with brace help is `dashboard/src/components/layout/TemplateField.vue:47-150`. It stays the one shared field. Its inside changes. So commands, timers and event replies get the same chips.

# Part 5. Checks as Yes and No lanes

## One way to write a check

- A check is one or more rules. A rule is: a value, a comparison, and something to compare with.
- The comparisons fit the type. Text has "is", "contains", "starts with", "is empty". A number has "is more than", "is at least".
- Two more rules are ready: "The viewer is at least a moderator" and "Chance of 20 percent".
- Two or more rules get the choice "Every rule" or "Any rule".
- Common checks come ready made: "A name was given", "The viewer is a mod", "It is their first message".
- The same editor serves three places: the Check step, "Repeat while", and "Only do this step if".

The database already has room for groups. See `DOM/Commands/Entities/PipelineStepCondition.cs:33` and `:40`. The tree engine already reads them. See ENGINE:1893-1957. Save writes only one row today. See SVC:407-422.

## How a check looks

- A card with a diamond, a number and a title: "If nobody is named".
- Below it one sentence. Then small text: "Rule: the first word is empty".
- The Yes lane and the No lane are inside the card. Each has its meaning: "Yes. No name was given".
- An empty No lane says: "Nothing extra. Goes on to the next step."
- A lane that ends the run shows the line "Stops here".
- The card folds to one line: "Yes: Send a message, then stop. No: goes on."
- "Fold all checks" is in the top bar.
- On a wide screen the lanes are side by side. On a small screen, and deep inside another check, they are under each other.

## An empty check

- A new check reads: "Rule: not set yet." It has a red mark.
- Choice: Save refuses a new empty check and jumps to it. The draft stays on this computer.
- Reason: today the engine treats "no rule" as Yes. See ENGINE:1882-1883. That would run the Yes lane for every viewer, live.
- An empty check that was saved before keeps its meaning. It shows: "No rule. Always goes the Yes way." Save does not refuse it until you change that check.

## Existing steps with their own "only if"

This is the most used form today, for example in the "Roast" pipeline.

- Choice: draw them as a check. Do not change what is stored.
- The card reads: "If nobody is named". The step sits in the Yes lane.
- The No lane reads: "Skips this step. Goes on."
- If the step also stops the run, the Yes lane ends with "Stops here". The engine does that today. See ENGINE:973-982.
- The drawing is made when the page shows. It sends nothing to the server.
- Opening and saving such a pipeline must send the same steps back. A test proves this.

When does it become a real check?

- Only when the user asks for something the old form cannot hold.
- That is: a step in the No lane, or a second step in the Yes lane.
- The editor then makes a real check, in one change. One undo takes it back.
- First the step, then a Stop step when it had "stop".
- A plain Stop step is not the same. Today the old form stops only when the step worked. See ENGINE:973-982. With "go on after an error", a failed step does not stop the run. A plain Stop step would.
- So the Stop step that the editor makes carries its own rule: "only if the step before worked". PE-04 tests it.

Reasons:

- No migration of other people's pipelines.
- The engine takes another route as soon as one real block exists. See ENGINE:262-271. So a silent change for all pipelines is a real risk.
- The two routes are not equal. A step with unreadable settings is skipped in the plain route (near ENGINE:1295). It fails the whole run in the tree route (ENGINE:1741-1755). PE-01 must make both routes do the same.
- Two steps in a row with the same "only if" stay two checks. The first step may change the value that the second one reads. Joining them could change the result.

## Faults that must be fixed first

- "Not" is stored but not read in a pipeline without blocks. See ENGINE:1316 and ENGINE:1007-1027.
- A role rule and a chance rule lose their settings at save. See SVC:407-422 and `INF/Platform/Pipeline/UserRoleCondition.cs:30-38`.
- A wait in a plain pipeline does not pause. A choice on `{name}` finds no case.
- Fixing these changes how five kinds of stored pipeline run: a "Not", a role rule, a chance rule, a wait in a plain pipeline, and a choice on `{name}`. They will then do what their maker wrote.
- So PE-01 first counts all five, read-only. If there are any, the release note names them.
- The lost role and percent are still in the saved copy of the graph. See SVC:645-655. PE-01 must fill the new column from that copy. Without it, old pipelines stay wrong until somebody saves them again.

# Part 6. Waiting for an answer

- A new block: "Wait for an answer in chat". Two lanes: "Answered" and "Nobody answered".
- Settings: who may answer, how long, and which words count. The last one may stay empty.
- Who may answer: the same viewer, anyone, or a mod. The first one is the default.
- Values in the "Answered" lane: the answer, and who answered.
- "Wait for an event" gets the same two lanes: "It happened" and "It did not happen".
- Old "wait for an event" steps keep going to the next step, as now. Only new ones have lanes.
- Today a waiting run matches on the event name only. See ENGINE:718-726. So a chat message from anybody would wake it. The run must also store who it waits for.
- Today only stream events wake a waiting run. See `INF/Platform/Eventing/EventResponseExecutor.cs:120-134`. Chat must do it too.
- If one viewer has two waiting runs, one message answers the newest one only. Reason: one answer must not do two things.
- Chat is busy. So the bot keeps the waiting runs in memory, and does not ask the database for each message.
- The time limit is checked every 30 seconds today, by `INF/Platform/Pipeline/WaitForEventTimeoutSweepWorker.cs`. A 20 second wait needs an exact timer. The worker stays as the safety net.
- A waiting run ends when the stream ends. This stays. The editor says it. See `INF/Platform/Pipeline/CoreActions/WaitForEventAction.cs:39`.
- A safe test does not wait. It asks: "Answered" or "Nobody answered".
- The answer still counts as normal chat. A command inside an answer runs as a command and does not answer.

# Part 7. Results on the steps

- After a test each step shows one word: Done, Skipped, Failed or Waiting.
- Below it is one line with the result, such as "Picked: Nice try".
- A check shows "This run: no". The lane that did not run is faded and says "Skipped this run".
- A repeat shows "Ran 5 times". You can page through the rounds.
- The bar at the bottom says it in a sentence: "Test with !roast @name. The check said no. Steps 3 to 5 ran."
- Results stay when you edit. The changed step loses its result. The others say "From before your change".
- Results and details are visible together. Today one closes the other. See P/WorkbenchView.vue:201-216.

What a test uses:

- A command start: a field "What a viewer types".
- Another start: a list of samples, such as "Raid with 25 people".
- Several starts: you choose which one to test.
- A safe test makes up the results of actions it does not do. Each action gives a sample. So a later check has something to read.
- Four actions do really work in a safe test. See `INF/Platform/Pipeline/PipelineTestRunService.cs:53-61`. The result line says so: "This one really ran".

What a saved run shows:

- Open a run in the Runs tab and the same marks appear on the steps.
- "Go to the step" opens the broken one.
- It says who started it and with which words.
- It does not store the output text. The code leaves it out on purpose, for privacy. See ENGINE:2547-2569. This stays.
- If the pipeline changed after the run, a line says so. A removed step is listed as "This step no longer exists".

# Part 8. Starts

- The start area lists every start of this pipeline, one line each.
- Each line has: what it is, who can use it, the cooldown, and "Edit it".
- "Add a start" offers: a command, words in chat, a stream event, a reward, a timer, a schedule, a shop item, a giveaway, a web call, or another pipeline.
- Choice: the command, the reward and the timer keep their own record. The pipeline only reads them. It writes through their own services.
- Reason: one fact in one place. A copy in the pipeline would go out of step.
- Where no own record exists, such as a voice word, the existing start table is used. See `DOM/Commands/Entities/PipelineTrigger.cs:25-49`.
- 11 kinds of record can point to a pipeline today. The editor knows four. See `APP/Commands/Dtos/PipelineDtos.cs:188-199`.
- The other seven are: reward, shop item, giveaway, channel shoutout, chat filter, web call and schedule.
- The delete warning uses the same list. So both are right, or both are wrong. One test covers both.
- While the list loads it says "Loading". When it fails it says so. It never says "Nothing starts this" without an answer.

# Part 9. Saving

- One Save. It goes live at once. This is the rule already planned as S-UF-A7a.
- Choice: no separate Deploy button. Reason: two buttons mean two versions to understand.
- The badge says "Live" or "Not saved. Viewers still get the old version."
- The draft stays on this computer until you save or throw it away. This includes the inputs.
- If somebody else saves first, your draft stays. You choose: keep mine, take theirs, or look at both.
- "Earlier versions" lets you go back to a saved version. This is the safety net that Deploy gives them.
- A problem list says "2 problems". Each one jumps to its step. Today the server stops at the first problem and names no step. See VALIDATOR:242-292.

# Part 10. What we take from Wissen Studio

Take:

- A test button on the start, with a sample event.
- A clear state: live or not yet.
- Your own name for a step, such as "No song".
- A short line under the name, with the main setting.
- A library with groups and counts, and a search on the slash key. Ours also knows other words for the same thing.
- A cooldown step with a lane "Still cooling down".
- "Create clip", with the link as a result.
- "Now playing", with title, artist, cover and length as results.
- Setting the values of a widget, one row for each value. We show the widget name, not an id.
- Several starts in one flow.
- A flow made from a scene or a layer.
- An empty screen with one clear button.

Leave:

- Wires, ports, colors for wires, zoom, a small map, and "Clean up".
- The row of tabs. It adds a second way to move around.
- A separate step to format text. Our fields mix text and values.
- A timer every 5 seconds to refresh a widget. Our widgets must get the change by themselves.
- Text boxes for roles and people. Ours are pickers.
- A red delete button between harmless buttons.

The reason in one example: their "now playing" flow has 4 blocks and 11 wires. With us it is one step and two picked values.

# Part 11. Decisions for the owner

There are no open decisions that stop the work. These choices were made here. Each one has its reason above.

- Save refuses a new empty check.
- A missing value is a warning, not a block.
- Old "only if" steps are drawn as checks, and are not converted.
- One Save and "Earlier versions", and no Deploy button.

One thing needs a yes later, when the count is known:

- If PE-01 finds live pipelines with one of the five faults, fixing it changes what they do. My advice is: fix it, and name them in the release note.

# Work

## Rules for every slice

- Change the current editor in place. No second editor and no switch.
- All words go in WORDS, in English and Dutch.
- Load the Sleak skill before the screen work.
- One main button per group. Remove gets the danger style.
- An old pipeline that is opened and saved without a change must stay the same.
- Contract changes only add. No field is removed or renamed.
- "Look" in "done when" means: checked in a real browser, with a screenshot.

## Order with the overlay editor

Both designs change some of the same files. This order stops clashes. The same order is in `spec/overlay-editor.md`.

- `C/recipes.ts` and `C/NewPipelineDialog.vue`: PE-17, then PE-21. OE-18 comes after PE-21 and does not touch them.
- `INF/Obs/ObsControlService.cs`: OE-02, OE-15, PE-14, OE-10, OE-11, OE-22. One at a time.
- The words of the actions, `dashboard/src/i18n/schema`: PE-02, PE-05, PE-15, then OE-18.
- CONTRACT files: one slice at a time lands. The next one makes them again. Never merge them by hand.
- Migrations: PE-01, PE-06, PE-10, PE-12, PE-16, PE-18, PE-19 and OE-08 each add one. One at a time, on both sides.

## First stage: checks work, and it looks like the mockup

### PE-01 Saved checks and waits do what they say

- **After it:** a role check, a chance check, "Not", and a wait work after Save, in every pipeline.
- **Contract:** the condition on a step also takes its settings, such as the role and the percent. Added only.
- **Schema:** one new column `ConfigJson` on the step condition. BOTH MIGRATIONS.
- **How:** one function reads a condition, for both routes in the engine. A pipeline with a wait takes the tree route. A choice and a repeat read `{name}` as well as `{{name}}`. The new column is filled once from the saved copy of each graph. Both routes treat unreadable settings the same way.
- **Files:** ENGINE, SVC, INF/Commands/PipelineGraphBuilder.cs, INF/Commands/PipelineGraphCacheHealer.cs, INF/Commands/PipelineTreeCompatibilityService.cs, INF/Content/Commands/CommandFlowImporter.cs, INF/Platform/Pipeline/PipelineDraftRows.cs, INF/Platform/Pipeline/UserRoleCondition.cs, INF/Platform/Pipeline/CoreActions/RandomCondition.cs, DOM/Commands/Entities/PipelineStepCondition.cs, APP/Abstractions/Pipeline/PipelineStepDefinition.cs, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineEngineTests.cs, PipelineRunStateSuspendResumeTests.cs, UserRoleConditionTests.cs, TESTS/Commands/PipelineServiceWriteSymmetryTests.cs.
- **Depends on:** nothing.
- **Done when:** five tests fail before the change and pass after it: a wait in a plain pipeline pauses, "Not" turns the answer around, a viewer fails a saved mod check, a saved chance of 0 never runs, and a choice on `{name}` finds its case. An old role rule works without a new save. One set of pipelines gives the same result in both routes. A read-only count of all five kinds is in the report.
- **Size:** M

### PE-02 Steps say what they give, and Save accepts it

- **After it:** you can save "You won {payout}" after a game. Save lists every problem, not only the first.
- **Contract:** each action gets a list of results: name, plain name, type and sample. A save problem carries the step id and the field name.
- **Schema:** none.
- **How:** the list is needed for every action that writes a named value, about 24 of 132 (from the inventory). The other actions declare an empty list. A guard test keeps it true.
- **Files:** APP/Abstractions/Pipeline/ICommandAction.cs, new APP/Abstractions/Pipeline/PipelineActionOutputDescriptor.cs, VALIDATOR, SVC, API/PipelinesController.cs, APP/Commands/Dtos/PipelineDtos.cs, the writing actions in `INF/*/PipelineActions` and INF/Platform/Pipeline/CoreActions, dashboard/src/i18n/schema/en.json and nl.json, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineActionFieldSchemaGuardTests.cs, TESTS/Commands/PipelineServiceValidationTests.cs, TESTS/Commands/PipelineInputBindingTests.cs.
- **Depends on:** nothing.
- **Done when:** a test runs each writing action and compares the names it wrote with the names it declares. Saving `{payout}`, an input name and a webhook name works. A graph with three faults returns three problems with three step ids.
- **Size:** L

### PE-03 Write a check without code

- **After it:** you make "If the viewer is a mod" or "more than 10 people" with three choices. "Repeat while" and "Only do this if" use the same editor.
- **Contract:** a step takes a group of rules with "every" or "any". Each rule kind describes its own fields.
- **Schema:** none. The columns exist.
- **Files:** new C/CheckEditor.vue, new C/checkRules.ts, C/StepInspector.vue, C/stepEdits.ts, C/newSteps.ts, C/stepFields.ts, C/stepWords.ts, dashboard/src/api/pipelines.ts, WORDS, APP/Abstractions/Pipeline/ICommandCondition.cs, INF/Platform/Pipeline/CoreActions/ComparisonCondition.cs, RandomCondition.cs, INF/Platform/Pipeline/UserRoleCondition.cs, SVC, INF/Commands/PipelineGraphBuilder.cs, VALIDATOR, ENGINE, API/PipelinesController.cs, CONTRACT. Tests: new T/CheckEditor.spec.ts, T/StepInspector.spec.ts, T/stepEdits.spec.ts, TESTS/Platform/Pipeline/PipelineEngineTreeExecutionTests.cs.
- **Depends on:** PE-01.
- **Done when:** a test builds a check with two rules and "any", saves it, loads it, and gets the same rules. A run takes the right lane for all four answers. A new empty check is refused with a jump to the card. An old empty check still saves and still goes Yes.
- **Size:** L. Make two commits: the server contract first, then the editor.

### PE-04 Yes and No lanes inside the card

- **After it:** you see both lanes, what they mean, and where the run stops. You can add and remove paths of a choice. Old "only if" steps look the same as checks.
- **Contract:** none.
- **Schema:** none.
- **Files:** C/StepCard.vue, C/stepTree.ts, new C/CheckLanes.vue, new C/onlyIfLanes.ts, C/stepWords.ts, C/stepEdits.ts, C/StepInspector.vue, P/WorkbenchView.vue, WORDS. Tests: T/stepTree.spec.ts, T/stepEdits.spec.ts, T/stepMove.spec.ts, new T/onlyIfLanes.spec.ts, T/WorkbenchView.spec.ts.
- **Depends on:** PE-03.
- **Done when:** a pipeline with an "only if" opens, is saved, and sends the same data. Adding a step under No makes a real check, and one undo takes it back. The old form and the real check end the same in all four cases: rule yes or no, step works or fails, with "stop" and "go on after an error" on. Paths of "Random" take percents that must add up to 100. A look beside the mockup shows the same parts: diamond, sentence, rule, lanes, meanings and fold.
- **Size:** L

### PE-05 A plus between the steps, and a library that explains

- **After it:** you add a step exactly where you want it, by the plus or by dragging. The library has groups by purpose, with counts and a sentence for each step.
- **Contract:** each action gets search words and a purpose group. Added only.
- **Schema:** none.
- **Files:** new C/InsertPoint.vue, C/StepPalette.vue, C/stepGroups.ts, C/stepIcons.ts, C/newSteps.ts, C/useStepDrag.ts, P/WorkbenchView.vue, WORDS, APP/Abstractions/Pipeline/ICommandAction.cs, API/PipelinesController.cs, dashboard/src/i18n/schema/en.json and nl.json, CONTRACT. Tests: T/StepPaletteSort.spec.ts, new T/InsertPoint.spec.ts, T/WorkbenchView.spec.ts.
- **Depends on:** PE-04.
- **Done when:** a test inserts a step first, between two steps, and in an empty lane, and checks the order. A new step is chosen, and its first empty field has the focus. Search for "shout", "say" and "play song" finds the right step first. Slash opens the search.
- **Size:** M

### PE-06 Cards and details that speak about your step

- **After it:** a card says "Says: Hi Viewer name", not a help text. You can name a step, add a note, or turn it off. The details are always filled.
- **Contract:** a step takes a name, a note, and on or off.
- **Schema:** two new columns, `Name` and `Note`, on the step. BOTH MIGRATIONS. On or off exists already. See DOM/Commands/Entities/PipelineStep.cs:91.
- **How:** the engine already skips a step that is off, with its children. See ENGINE:1246-1252 and ENGINE:1520-1541. Do not build that again. Only save, read and the draft need work: save always writes "on" today (SVC:403). One sentence maker for each of the common actions, and a general one for the rest. Remove goes alone, in the danger style. Duplicate is next to it. The rest goes in the menu of the card. The "Inputs" card leaves the canvas. A step that acts as the streamer says so.
- **Files:** C/stepWords.ts, new C/stepSentences.ts, C/StepCard.vue, C/StepInspector.vue, C/PipelineSummary.vue, C/pipelineSummary.ts, C/PipelineInputsEditor.vue, P/WorkbenchView.vue, dashboard/src/components/layout/SidePanel.vue, dashboard/src/api/pipelines.ts, WORDS, APP/Abstractions/Pipeline/PipelineStepDefinition.cs, DOM/Commands/Entities/PipelineStep.cs, SVC, INF/Commands/PipelineGraphBuilder.cs, INF/Platform/Pipeline/PipelineDraftRows.cs, ENGINE, CONTRACT. Tests: new T/stepSentences.spec.ts, T/StepInspector.spec.ts, T/pipelineSummary.spec.ts, TESTS/Commands/PipelineServiceWriteSymmetryTests.cs.
- **Depends on:** PE-05.
- **Done when:** a name and a note survive a save. A check that is off is skipped with all steps in its lanes, in both routes of the engine. No field shows a shared label that means something else in this step. A look shows the same parts as the mockup.
- **Size:** L. Make two commits: name, note and off first, then the sentences and the details.

## Second stage: values and results

### PE-07 A step keeps its identity

- **After it:** a run that waits survives a Save. Two equal steps do not overwrite each other's result.
- **Contract:** the save takes the step ids it gets, and returns them.
- **Schema:** none.
- **How:** Save updates, adds and removes steps by id. An id that belongs to another pipeline gets a new id, and the links inside this pipeline change with it. The run writes each result under its step as well as under the old name. "Look up a viewer" gets a setting to leave the person who started the run alone. New steps have it on.
- **How, reading:** the read must also give the stored ids. Today the editor gets the saved copy with other ids than the rows (SVC:353-367), and a step without an id gets a new one at each load (P/useStepDraft.ts). Without this, the first save still loses a waiting run. PipelineGraphBuilder already gives the stored ids.
- **How, values:** an unset `steps.` value gives empty text. An unknown `steps.` name is a warning at save. A repeat writes its item and round under its own step id, so an inner repeat does not overwrite the outer one. The old `loop.item` stays.
- **How, waiting:** if the step a run waits on is gone or off, the run ends with that reason. Today it is logged as completed. See ENGINE:1582-1605.
- **Files:** SVC, INF/Commands/PipelineGraphBuilder.cs, INF/Commands/PipelineGraphCacheHealer.cs, P/useStepDraft.ts, ENGINE, VALIDATOR, INF/Platform/Templating/TemplateResolver.cs, INF/Identity/PipelineActions/LookupUserAction.cs, dashboard/src/api/pipelines.ts. Tests: TESTS/Commands/PipelineServiceWriteSymmetryTests.cs, TESTS/Platform/Pipeline/PipelineRunStateSuspendResumeTests.cs, PipelineEngineTemplateResolutionTests.cs.
- **Depends on:** PE-02.
- **Done when:** an old pipeline keeps its stored ids after the first save and the second. A waiting run goes on after an edit to another step. A value from a lane that did not run sends no braces to chat. A repeat inside a repeat keeps both items. Two "Pick from a list" steps give two different lines in one message. An id from another channel is never reused or changed.
- **Size:** L

### PE-08 Pick a value, see a chip

- **After it:** you use a result or a viewer name with two presses, in every text field and in a check. You see no braces. Number, picker and map fields come in PE-22.
- **Contract:** a read "start values" for one pipeline. Helpers get a plain name, a type and a group.
- **Schema:** none.
- **Files:** dashboard/src/components/layout/TemplateField.vue, HelperPanel.vue, templatePlaceholders.ts in the same folder, new dashboard/src/components/layout/ValuePicker.vue, new C/valueScope.ts, C/stepChain.ts, C/StepField.vue, C/TtsSegmentsField.vue, C/CheckEditor.vue, P/WorkbenchView.vue, WORDS, APP/Abstractions/Templating/TemplateHelperDto.cs, APP/Abstractions/Templating/TemplateHelperRegistry.cs, APP/Contracts/CustomCode/TriggerSampleContracts.cs, INF/CustomCode/CodeScriptTriggerResolver.cs, API/PipelinesController.cs, API/TemplatesController.cs, CONTRACT. Tests: new T/valueScope.spec.ts, T/stepChain.spec.ts, T/StepFieldAutocomplete.spec.ts, T/ttsSegments.spec.ts.
- **Depends on:** PE-02, PE-07.
- **Done when:** tests cover each case in "When a value is sure" and "When the source step changes". Every text in the seeded pipelines opens as chips and comes back the same, letter for letter. Adding a value never removes typed text.
- **Size:** L. Make three commits: the contract, the list of values, then the chips in the shared field.

### PE-22 A picked value in a number, picker or map field

- **After it:** "Give the payout" takes the number of an earlier step. No field asks for JSON, unless you choose "Show as text".
- **Contract:** a field says which types it takes, and if it takes a picked value. Added only.
- **Schema:** none.
- **How:** the engine fills in the value before it reads the number or the id. If the value does not fit, the step fails with a plain reason that names the field. A fixed number or id is read as before.
- **Files:** APP/Abstractions/Pipeline/ActionDefinition.cs, APP/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs, ENGINE, VALIDATOR, C/StepField.vue, C/MapField.vue, C/stepFields.ts, WORDS, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineEngineTemplateResolutionTests.cs, TESTS/Platform/Pipeline/PipelineActionFieldSchemaGuardTests.cs, T/StepFieldAutocomplete.spec.ts.
- **Depends on:** PE-08.
- **Done when:** a picked number reaches the action as that number. "abc" in a number field fails with a plain sentence. An id from another channel is refused, also when it comes from a value at run time. Old steps run as before.
- **Size:** M

### PE-09 Test with what a viewer types, results on the steps

- **After it:** you type "!roast @name", press Test, and read what each step did and which way each check went.
- **Contract:** the test takes a viewer message or a sample id. Each step in the answer carries its step id and lane. A test of one step takes the earlier results.
- **Schema:** none.
- **Files:** C/TestRunInput.vue, C/stepRun.ts, C/StepCard.vue, C/CheckLanes.vue, new C/RunBar.vue, P/WorkbenchView.vue, WORDS, APP/Commands/Dtos/PipelineDtos.cs, APP/Abstractions/Pipeline/PipelineTraceCollector.cs, INF/Platform/Pipeline/PipelineTestRunService.cs, TestRunTrigger.cs and CapturingCommandAction.cs in the same folder, ENGINE, API/PipelinesController.cs, CONTRACT. Tests: T/stepRun.spec.ts, T/WorkbenchView.spec.ts, TESTS/Platform/Pipeline/PipelineTestRunServiceTests.cs.
- **Depends on:** PE-04, PE-08.
- **Done when:** a test with and without a name takes two different lanes, and the screen shows both answers. A "Choose by value" step shows its path. An edit fades the other results and clears only its own. A sample raid fills the raider and the number. A safe test sends nothing to chat.
- **Size:** L

### PE-10 From a failed run to the broken step

- **After it:** you open a failed run, see it on your steps, and press "Go to the step". You see who started it and with which words. You can run it again as a test.
- **Contract:** a saved run gives the step id and lane for each step, the kind of start, the person and the typed words. The run list takes the filters failed and test.
- **Schema:** one new column on the run for the typed words. BOTH MIGRATIONS. The person, the kind of start and the JSON step log have a place already. See DOM/Commands/Entities/PipelineExecution.cs:32-64. The words are deleted when the run is deleted.
- **Files:** DOM/Commands/Entities/PipelineExecution.cs, ENGINE, APP/Commands/Dtos/PipelineExecutionDtos.cs, API/PipelineExecutionsController.cs, C/RunsPanel.vue, C/RunSteps.vue, C/stepRun.ts, P/WorkbenchView.vue, WORDS, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineExecutionPersistenceTests.cs, TESTS/Commands/PipelineExecutionQueryServiceTests.cs, T/WorkbenchView.spec.ts.
- **Depends on:** PE-07, PE-09.
- **Done when:** a run that fails inside a lane opens with that step chosen and the error beside it. The steps after a wait are in the history too. Today they are not. Old runs without step ids still open as a list. The output text is not in the saved row. "Run again" starts a safe test, never a live run.
- **Size:** M

## Third stage: starts, waiting and safety

### PE-11 Starts you can see, edit and add

- **After it:** you see every start, change who may use it and its cooldown, and add a new start, all from the pipeline. The delete warning is complete.
- **Contract:** the "what uses this" read covers all 11 kinds and the start table, with a link for each. Events get a plain name.
- **Schema:** none.
- **Files:** new C/StartArea.vue, new C/AddStartDialog.vue, C/stepWords.ts, P/WorkbenchView.vue, P/PipelinesView.vue, dashboard/src/views/dashboard/commands/components/CommandEditor.vue, WORDS, APP/Commands/Dtos/PipelineDtos.cs, SVC, INF/Commands/PipelineOptions/EventNameOptionProvider.cs, API/PipelinesController.cs, CONTRACT. Tests: TESTS/Commands/PipelineServiceBlastRadiusTests.cs, new T/StartArea.spec.ts.
- **Depends on:** PE-05.
- **Done when:** one test per kind links a pipeline and finds it in the start list and in the delete warning. The test fails when a new record type points to a pipeline and is not listed. "Loading" and "could not load" never show as "nothing starts this". No event key is visible.
- **Size:** L

### PE-12 Wait for an answer in chat

- **After it:** the bot asks a question, waits for that viewer, and has a lane for an answer and a lane for no answer.
- **Contract:** one new block kind, "wait", with the lanes "answered" and "nobody".
- **Schema:** the waiting run stores who may answer, which words count, the platform and viewer id of the person who started it, the message id and the reward use id. One JSON column on the run state, BOTH MIGRATIONS.
- **Why the viewer id:** the field that exists (DOM/Commands/Entities/PipelineRunState.cs:50) is filled only when the id is one of our own ids. See ENGINE:483-487. Chat passes the id of the platform, so it stays empty. The message id and the reward use id are lost after a wait today. See ENGINE:594-602.
- **How:** waking a run is one database change that only one caller can win. Today it reads first and writes later. See ENGINE:546-557. The waiting runs of a channel are also kept in memory. The list is filled again after a restart.
- **Files:** DOM/Commands/Entities/PipelineRunState.cs, ENGINE, INF/Platform/Pipeline/PipelineTreeTypes.cs, INF/Platform/Pipeline/CoreActions/WaitForEventAction.cs, INF/Platform/Pipeline/WaitForEventTimeoutSweepWorker.cs, INF/Platform/Pipeline/PipelineTestRunService.cs, INF/Chat/EventHandlers/ChatMessageHandler.cs, VALIDATOR, C/newSteps.ts, C/stepTree.ts, C/stepFields.ts, C/stepWords.ts, WORDS, CONTRACT. Tests: TESTS/Platform/Pipeline/WaitForEventActionTests.cs, WaitForEventProductionWiringTests.cs, WaitForEventTimeoutSweepWorkerTests.cs, T/stepTree.spec.ts.
- **Depends on:** PE-01, PE-04, PE-07.
- **Done when:** the right viewer's message wakes the run once, on Twitch, YouTube and Kick. A message from another viewer does not. After 20 seconds without an answer the other lane runs, at most 2 seconds late. A reply after the wait still replies to the right message. A chat message makes no database question when nothing waits. A wait inside an inner pipeline is refused at save with a plain reason, until PE-16. A save during the wait does not lose the run. Two messages at the same moment wake it once. An old wait step still runs as before.
- **Size:** L

### PE-13 One editor everywhere, and no lost work

- **After it:** the steps inside a command look and work the same as on the pipeline page. You are told when other places use them. Your unsaved work is never replaced.
- **Contract:** the save takes the version it started from, and says when somebody else saved first. Duplicating a command can copy its pipeline.
- **Schema:** none. The pipeline already has a change time. See DOM/Platform/BaseEntity.cs:19.
- **Files:** C/PipelineStepsInline.vue, new C/StepCanvas.vue taken out of P/WorkbenchView.vue, C/PipelineDryRunButton.vue, P/useStepDraft.ts, P/WorkbenchView.vue, dashboard/src/components/layout/TargetPicker.vue, ReplyModeField.vue in the same folder, dashboard/src/views/dashboard/commands/components/CommandEditor.vue, WORDS, SVC, API/PipelinesController.cs, CONTRACT. Tests: T/PipelineStepsInline.spec.ts, T/useStepDraft.spec.ts, T/PipelineDryRunButton.spec.ts.
- **Depends on:** PE-06, PE-09, PE-11.
- **Done when:** every button in the inline editor does something. A shared pipeline says "Also used by 3 others" and offers "Make my own copy". Cancel leaves no empty pipeline. Undo works after Save and includes inputs. Copy in one pipeline and paste in another works. A save by another person leaves the draft alone and asks.
- **Size:** L

## Fourth stage: the steps streamers miss

### PE-14 Scenes that go back, longer waits and a cooldown

- **After it:** you change the scene for one minute and go back to the scene that was on. You can put a cooldown on part of a pipeline.
- **Contract:** "Switch scene" gives the scene before as a result. A new step, "Go back to the scene before". A new block, "Cooldown", with the lanes "Ready" and "Still cooling down". Plain text settings become pickers where a list exists.
- **How:** the cooldown uses the cooldown part that exists, APP/Abstractions/RateLimiting/ICooldownManager.cs. It counts per channel, per name and per viewer (lines 23-35). So the step id works as the name. It lives in memory only (INF/Platform/RateLimiting/CooldownManager.cs), so a cooldown starts again after a restart. The editor says this for a cooldown longer than one hour.
- **Schema:** none. A wait above 30 seconds uses the waiting run of PE-12, so it does not hold a place in the engine. The saved scene name must be in the stored values of that run, so it is still there after a restart.
- **Files:** INF/Obs/PipelineActions/ObsSceneActions.cs, INF/Obs/ObsControlService.cs, INF/Platform/Pipeline/CoreActions/WaitAction.cs, ENGINE, INF/Platform/Pipeline/PipelineTreeTypes.cs, VALIDATOR, C/newSteps.ts, C/stepTree.ts, C/stepFields.ts, WORDS, the action files that ENG-42 names, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineEngineTreeExecutionTests.cs and the OBS action tests.
- **Depends on:** PE-02, PE-12.
- **Done when:** a test with a fake OBS goes from scene A to B and back to A. If OBS is not connected, the step fails with a plain reason. If a step in the middle fails inside a Try block, "Go back" after that block still runs. A second use inside the cooldown takes the other lane. A one-minute wait survives a restart.
- **Size:** L

### PE-15 Song, clip, widget and points steps

- **After it:** you use the song title and cover, make a clip and share its link, set the values of a widget by name, and move points from one viewer to another in one step.
- **Contract:** four new actions, each with declared results.
- **Schema:** none.
- **How:** "Move points" takes and gives in one database change. It may never take without giving.
- **Files:** new INF/Music/PipelineActions/NowPlayingAction.cs, new INF/Stream/PipelineActions/CreateClipAction.cs, new INF/Widgets/PipelineActions/SetWidgetValuesAction.cs, new INF/Economy/PipelineActions/TransferCurrencyAction.cs, INF/Platform/Pipeline/OverlayOutputActions.cs, C/stepSentences.ts, C/stepIcons.ts, dashboard/src/i18n/schema/en.json and nl.json, CONTRACT. One test file for each action in TESTS.
- **Depends on:** PE-02, PE-08.
- **Done when:** "Now playing" works for Spotify and YouTube, and goes to a lane "Nothing is playing". The clip test gives a link from a fake Twitch answer. A widget is picked by name, and shows one row per value. A failed "Move points" leaves both balances as they were.
- **Size:** L

### PE-16 When something fails, and results from another pipeline

- **After it:** a step can have the lanes "If this fails" and "If nothing was found". A pipeline you run from another one gives its result back, with its real error.
- **Contract:** a step result can say "nothing found". A pipeline can name its results. The existing Try block stays the engine part for failure.
- **Schema:** the named results of a pipeline are kept as JSON on the pipeline. One column, BOTH MIGRATIONS.
- **Files:** ENGINE, INF/Platform/Pipeline/CoreActions/RunPipelineAction.cs, INF/Platform/Pipeline/CoreActions/ReturnValueAction.cs, DOM/Commands/Entities/Pipeline.cs, APP/Commands/Dtos/PipelineDtos.cs, SVC, C/stepTree.ts, C/stepEdits.ts, C/StepInspector.vue, WORDS, CONTRACT. Tests: TESTS/Platform/Pipeline/PipelineOutcomeVariableTests.cs, PipelineRunFailureShapeTests.cs, PipelineEngineTreeExecutionTests.cs.
- **Depends on:** PE-04, PE-08, PE-12.
- **Done when:** a wait inside an inner pipeline pauses the outer one too, and both go on after it. Today the inner one ends early and reports success. See ENGINE:1478-1501. A failed inner step shows its own error in the outer run. The result of the inner pipeline is in the value list. "If this fails" runs only on a failure. An old step with "go on after an error" runs as before.
- **Size:** L. Make three commits: the fail lanes, the named results, the wait inside an inner pipeline.

### PE-17 Ready examples that are finished

- **After it:** you pick "Raid alert", see its steps, fill the blanks, and it works. It has its own start.
- **Contract:** none. The start is made through the existing services.
- **Schema:** none.
- **How:** the examples are: raid alert with sound and overlay, random line read aloud, ask and wait for an answer, change the scene and go back, mods only with a cooldown, every 5th time, song now playing, and an empty one. Keep the 8 that exist where they still help.
- **Files:** C/recipes.ts, C/NewPipelineDialog.vue, new C/RecipePreview.vue, P/WorkbenchView.vue, P/PipelinesView.vue, WORDS. Tests: T/recipes.spec.ts, T/PipelinesView.spec.ts.
- **Depends on:** PE-03, PE-11, PE-12, PE-14, PE-15.
- **Done when:** a test makes each example, saves it with no problem, and runs a safe test to the end. Every number in an example is a field. If making the start fails, no half pipeline is left. An empty pipeline shows one button: "Choose what starts it".
- **Size:** M

## Fifth stage: many pipelines, many screens

### PE-18 Find it in a list of 120

- **After it:** you search by command, start or text. You filter on failed, not used, or kind of start. You can make groups. Inside the editor the title opens a list of recent pipelines.
- **Contract:** the list gives the starts, the last result and the group. Search looks in the steps too.
- **Schema:** one group name on the pipeline. BOTH MIGRATIONS.
- **Files:** P/PipelinesView.vue, P/WorkbenchView.vue, new C/PipelineSwitcher.vue, WORDS, APP/Commands/Dtos/PipelineDtos.cs, SVC, DOM/Commands/Entities/Pipeline.cs, API/PipelinesController.cs, CONTRACT. Tests: T/PipelinesView.spec.ts and a service test in TESTS/Commands.
- **Depends on:** PE-10, PE-11.
- **Done when:** with 120 made-up pipelines in a test, a search for a word in a message finds the one that says it. The failed filter shows only failed ones. The order stays the same after a reload. The editor shows Live or Not saved, and the number of problems.
- **Size:** M

### PE-19 Go back to an earlier version

- **After it:** you open "Earlier versions", look at one, and put it back.
- **Contract:** list versions, read one, put one back.
- **Schema:** one new table with the pipeline, the steps as JSON, who saved it and when. Keep the last 50. BOTH MIGRATIONS.
- **Files:** new DOM/Commands/Entities/PipelineVersion.cs, SVC, APP/Commands/Dtos/PipelineDtos.cs, API/PipelinesController.cs, new C/VersionsPanel.vue, P/WorkbenchView.vue, WORDS, CONTRACT. Tests: new TESTS/Commands/PipelineVersionTests.cs, new T/VersionsPanel.spec.ts.
- **Depends on:** PE-07.
- **Done when:** putting a version back gives the same steps and the same ids. It is itself a new version, so you can undo it. A version that uses a removed sound shows that as a problem. Another channel cannot read it.
- **Size:** M

### PE-20 It works on a phone

- **After it:** you add a step and fill it with one hand.
- **Contract:** none. **Schema:** none.
- **Files:** P/WorkbenchView.vue, C/StepCanvas.vue, C/InsertPoint.vue, C/StepPalette.vue, C/StepInspector.vue, C/CheckLanes.vue, dashboard/src/components/layout/SidePanel.vue. Tests: T/WorkbenchView.spec.ts.
- **Depends on:** PE-13.
- **Done when:** a look at 390 pixels wide shows no sideways scroll. Job 14 takes 7 steps. "Move to" works without dragging. Every button is at least 44 pixels high for touch. The main button stays visible with the keyboard open.
- **Size:** M

### PE-21 Make a pipeline from a scene or a layer

- **After it:** a link can open a new pipeline with its start and its first step filled in. OE-18 then puts the buttons "React to this" and "When this scene goes live" on the canvas.
- **Contract:** a new pipeline can be opened with a start and a first step already filled.
- **Schema:** none.
- **Files:** C/NewPipelineDialog.vue, C/recipes.ts, P/route.ts, P/WorkbenchView.vue, WORDS. The canvas side is slice OE-18 in `spec/overlay-editor.md`. This slice comes first. OE-18 uses it.
- **Depends on:** PE-11, PE-14, PE-17.
- **Done when:** one test opens the link with a raid start and a layer, saves, and runs it for a fake raid. No id is shown. A layer that no longer exists gives a problem on the step. A link with an unknown start opens an empty pipeline and says why.
- **Size:** S

# Where each finding goes

## The current editor, PIPE-01 to PIPE-50

- PE-03: PIPE-01, PIPE-02, PIPE-05, PIPE-06, PIPE-07.
- PE-04: PIPE-03, PIPE-04, PIPE-08, PIPE-09, PIPE-45.
- PE-05: PIPE-43.
- PE-06: PIPE-34, PIPE-44, PIPE-46.
- PE-08: PIPE-31, PIPE-32, PIPE-33, PIPE-35.
- PE-09: PIPE-36, PIPE-37, PIPE-40, PIPE-41.
- PE-10: PIPE-38, PIPE-39.
- PE-11: PIPE-12, PIPE-15, PIPE-16, PIPE-17, PIPE-18, PIPE-19.
- PE-12: PIPE-10, PIPE-11.
- PE-13: PIPE-20, PIPE-21, PIPE-22, PIPE-23, PIPE-24, PIPE-25, PIPE-26, PIPE-27, PIPE-28, PIPE-29, PIPE-30.
- PE-14: PIPE-13, PIPE-14.
- PE-17: PIPE-47, PIPE-48, PIPE-49, PIPE-50.
- PE-18: PIPE-42.
- Mapped: 50 of 50. Not now: none.

## The engine and Wissen Studio, ENG-01 to ENG-181

- PE-01: ENG-03, ENG-04, ENG-05, ENG-06, ENG-07.
- PE-02: ENG-01, ENG-02, ENG-30, ENG-31, ENG-32, ENG-33, ENG-34, ENG-35, ENG-36, ENG-37, ENG-38, ENG-39, ENG-40, ENG-41, ENG-60, ENG-70, ENG-80, ENG-81. The numbers 30 to 41 are the list of actions. This slice gives them their results.
- PE-03: ENG-20, ENG-21, ENG-22, ENG-77, ENG-85, ENG-161, ENG-162.
- PE-05: ENG-110, ENG-111, ENG-112, ENG-113, ENG-114, ENG-115.
- PE-06: ENG-131, ENG-140, ENG-141, ENG-143, ENG-144, ENG-150.
- PE-07: ENG-08, ENG-09, ENG-51, ENG-53, ENG-74, ENG-75, ENG-84.
- PE-22: ENG-73, ENG-79.
- PE-08: ENG-10, ENG-11, ENG-12, ENG-13, ENG-14, ENG-15, ENG-16, ENG-17, ENG-19, ENG-50, ENG-52, ENG-71, ENG-72, ENG-76, ENG-82, ENG-83, ENG-86, ENG-122, ENG-124, ENG-125, ENG-126, ENG-164.
- PE-09: ENG-56, ENG-57, ENG-58, ENG-142.
- PE-10: ENG-59.
- PE-11: ENG-18, ENG-61, ENG-151, ENG-152, ENG-169. From ENG-61 this slice takes the role and the cooldown. "Run one at a time" stays with the planned slice S-PIPE-RUN-LOCKS.
- PE-12: ENG-55.
- PE-13: ENG-104.
- PE-14: ENG-42, ENG-160.
- PE-15: ENG-43, ENG-165, ENG-166, ENG-167, ENG-172. The scene and cooldown parts of ENG-43 are in PE-14.
- PE-16: ENG-54, ENG-78, ENG-145.
- PE-17: ENG-132.
- PE-18: ENG-101, ENG-105, ENG-106, ENG-107.
- PE-19: ENG-103.
- PE-21: ENG-180, ENG-181.
- In a slice: 103 of 117.

## Not now, with the reason

- ENG-100, tabs for open flows: the recent list in PE-18 does the job with less.
- ENG-102, a separate Deploy: one Save is simpler. PE-19 gives the safety.
- ENG-120, free canvas with wires: the owner chose a list.
- ENG-121, ports: the owner chose no ports.
- ENG-123, hide unused ports: we have no ports.
- ENG-127, canvas and list switch: we have only the list.
- ENG-128, groups of steps: folding, step names and notes come first. See then if it is still missed.
- ENG-129, clean up the layout: a list is always tidy.
- ENG-130, zoom and small map: a list scrolls.
- ENG-133, red delete beside the tools: it is a mistake we do not copy.
- ENG-163, a step to format text: fields already mix text and values.
- ENG-168, a fast timer for widgets: widgets must get the change by themselves.
- ENG-170, rare chat events: low value now. Add them as events later, not as editor work.
- ENG-171, AI steps: a new product choice, not a repair of the editor.
- Not now: 14 of 117.

## The count

- 167 of 167 findings have a place.
- 153 are in a slice. 14 are not now.
- PE-20 has no finding number. It comes from job 14.

# What replaces the old plan lines

These planned slices are inside this design. Remove the old line when the new slice is taken over, so that no work is done twice. The source is `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`.

- S-PIPE-TYPED-FIELDS and S-PIPE-STEP-IO: PE-02, PE-08 and PE-22.
- S-UF-A7g, one searchable "Add step" list: PE-05.
- S-UF-A7c, test the draft with a sample form: PE-09.
- S-UF-A7e, a new pipeline opens in the editor: PE-17.
- S-PIPE-EDIT-ERRORS: PE-02.
- S-PIPE-RANDOM-PERCENT: PE-04.
- S-PIPE-BLOCK-HELP: PE-05.
- S-PIPE-STEP-TOGGLE: PE-06.
- S-PIPE-SIMULATE-EVENT, S-PIPE-PLAY-BUTTON and S-PIPE-DEBUG-PANEL: PE-09.
- S-PIPE-RERUN: PE-10.
- S-PIPE-TRIGGER-PANEL: PE-11.
- S-PIPE-UNDO-DUPLICATE, S-UF-A7a, S-UF-A7b and S-UF-A7d: PE-13. Check each A7 line for parts outside this editor.
- S-PIPE-ERROR-ROUTE: PE-16.
- S-PIPE-EXAMPLES and S-UF-A7f: PE-17.
- S-PIPE-FOLDERS: PE-18.
- These stay as they are: S-PIPE-TEST-CASES, S-PIPE-MACROS, S-PIPE-RUN-LOCKS, S-PIPE-SETUPS, S-PIPE-QUEUES, S-PIPE-EXPORT, S-PIPE-INLINE-CREATE.

# What can go wrong

- **An old pipeline runs differently.** PE-01 does this on purpose, for a stored "Not", a role rule, a chance rule, a wait in a plain pipeline, and a choice on `{name}`. PE-12 also changes one thing for old waits: the reply target is kept. Every other slice has a test that says "opened and saved, still the same".
- **The long text key is refused somewhere.** PE-07 proves it before PE-08 builds on it.
- **Declared results become wrong over time.** The guard test in PE-02 runs the actions and compares.
- **Chips break text in commands and timers.** They share the same field. PE-08 runs the "letter for letter" test on those too.
- **PE-04 and PE-06 both change the card.** Build them one after the other, not at the same time.
- **Most slices change P/WorkbenchView.vue, ENGINE or SVC.** So two pipeline slices can run side by side only when their file lists do not share one of these.

# Review

A second reader tried to break this design. Nothing was run. All checks are reading of code.

## What was checked

- Every finding marked High was opened in the code, plus more than 25 others. All were true in the current code.
- The mapping was counted by a script: 50 of 50 PIPE findings and 117 of 117 ENG findings, each in one place.
- Every file path exists, or is made by an earlier slice.
- The reader opened 2 of the 15 Wissen Studio pictures. They match the text.

## What was wrong and is now changed

- The press counts of jobs 1, 2, 4, 7 and 8 were too low. Jobs 4 and 8 save no presses. Their gain is something else.
- "The result runs the same" was not true for an old step with "stop" that fails. The Stop step now carries a rule.
- "Only Not and waits change" was not true. Five kinds of pipeline change in PE-01.
- "A missing value does not block Save" was not true today. The save check refuses unknown names. PE-07 changes it.
- "Empty if step 4 failed" was not true today. Viewers would see raw braces. PE-07 changes it.
- PE-21 and OE-18 waited for each other. PE-21 is now first.
- The rules of the cooldown part are now read and written down.

## What was added

- PE-22, picked values in number, picker and map fields. It was hidden inside PE-08.
- An order with the overlay editor.
- PE-01: repair of old role and chance rules, and equal behavior of both routes.
- PE-07: the read gives the stored ids. A waiting run says why it ended. Inner repeats do not clash.
- PE-12: the viewer id, the message id, one winner for each wake, an exact timer, and a list in memory.
- PE-10: steps after a wait are in the history. PE-16: a wait inside an inner pipeline.
- Three old plan lines: S-UF-A7c, A7e and A7g.

## Do the 15 jobs still show a port, an id or a brace?

- No port and no id in any of the 15 jobs, after all slices.
- A brace shows only when a person asks for "Show as text".
- Until PE-14 the widget data field still shows raw data. That is ENG-42. It is not in the 15 jobs.

## What stays uncertain

- How many live pipelines have one of the five faults. PE-01 counts them.
- The new press counts. They are counted on paper. Jobs 3, 10 and 14 were not counted again step by step.
- A list is split on commas today, so an item with a comma breaks in two. See ENGINE:2115-2125. No slice repairs it. It may need one if people meet it.
- If the same wake rule works on every chat platform. The code was not followed for each one.
