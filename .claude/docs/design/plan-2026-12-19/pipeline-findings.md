# The pipeline editor today: a true user-flow inventory

## The result first

- The editor can show a tree, but a streamer cannot build the useful part of a tree.
- The biggest reason: no screen lets you write a check. You can add an "If" block, but you can never say what it checks.
- An "If" with no check always takes the Yes path. The editor gives no warning.
- Of the 15 jobs, 3 work well: jobs 1, 6 and 12.
- 7 work only partly: jobs 3, 4, 5, 9, 10, 11 and 14.
- 5 cannot be done as asked: jobs 2, 7, 8, 13 and 15. Job 2 has one way around it, a ready example.
- The mockup is better in three ways: it speaks in plain sentences, it lets you add a step exactly where you want it, and it shows the test result on the steps.

## How this was checked

- I read the code. I did not run the app, a build or a test.
- Step counts come from the code, not from a recording. They are the shortest way for a person who makes no mistake.
- Phone remarks come from layout code. They are marked as not seen on a real phone.
- The repository was on branch master, commit 181a66e4c.
- I looked at 6 of the 15 pictures of the other streamer's tool, Wissen Studio.

## Short names for the files

- P means `dashboard/src/views/dashboard/pipelines`.
- C means `dashboard/src/views/dashboard/pipelines/components`.
- EN means `dashboard/src/views/dashboard/pipelines/i18n/en.json`.
- MOCK means `5-workbench.html`, the mockup source in `nomercy-tv/public/posts/layout-mockups`.
- INFRA means `server/src/NomNomzBot.Infrastructure`.

# Part 1. The differences you already saw, and their cause

## A check is only a line: "Only if {args.count} is 0"

- The sentence pastes the raw left and right side of the check into "Only if {left} {operator} {right}". See `C/stepWords.ts:65-78` and `EN:167`.
- It is a small gray line on the card. See `C/StepCard.vue:175-177`.
- There are no Yes and No paths, because only real blocks draw paths. See `C/stepTree.ts:93-140`.
- The live "Roast" pipeline keeps its check on a normal step, not in an "If" block. So nothing branches on the screen.
- The mockup gives the check its own title, "If nobody is named", a sentence, and the rule in small text. See `MOCK:245-272`.

## A developer card named "Inputs" on top

- The workbench always draws the inputs editor above the start of the pipeline. See `P/WorkbenchView.vue:843`.
- It is also drawn when there are no inputs. See `C/PipelineInputsEditor.vue:113-132`.
- Its words are for coders: "Declare values a caller supplies" and "Enter JSON for number, boolean, list, and object values". See `EN:313-327`.
- It reads the typed default as JSON. See `C/PipelineInputsEditor.vue:75-86`.
- The mockup has no such card.

## Step sentences say nothing about your step

- The sentence is the fixed help text of the action. It never uses your values. See `C/stepWords.ts:56-63`.
- Only the first filled field is added, cut to one line. See `C/stepWords.ts:120-136` and `C/StepCard.vue:174`.
- The mockup has one sentence maker for each kind of step, filled with your values. See `MOCK:550-566`.

## No plus between the steps

- The list draws only the step cards. Nothing is drawn between them. See `P/WorkbenchView.vue:851-869`.
- A new step can go only to the end of the list or the end of a path. See `P/WorkbenchView.vue:329-335`.
- The add button sits under a summary, at the bottom. See `P/WorkbenchView.vue:876-887`.
- The mockup has a plus on every line between steps. It opens a small menu at that place. See `MOCK:242`, `MOCK:717` and `MOCK:747-772`.

## An empty details panel

- The panel holds one sentence until you pick a step. See `P/WorkbenchView.vue:927-938`.
- It is a fixed 480 pixels wide, so the empty space is large. See `dashboard/src/components/layout/SidePanel.vue:91`.
- The mockup always has a step selected and its panel is 300 pixels wide. See `MOCK:922` and `MOCK:13`.

## No run results on the steps

- Marks come only from a test run in this open page. See `P/WorkbenchView.vue:365-373`.
- Every change to the steps clears them. See `P/WorkbenchView.vue:379-382`.
- Save also reloads the steps, so saving clears them too. See `P/useStepDraft.ts:81-89`.
- Saved runs never mark the cards. The runs list knows only a place number, not the step itself. See `C/RunSteps.vue:35-41` and `C/RunSteps.vue:54-61`.

# Part 2. Findings

## Checks and paths

**PIPE-01** [High] You cannot write or change a check anywhere.
- The change type for a step has no field for a check. See `C/stepEdits.ts:202-207`.
- The details panel shows "Only run if" as text you cannot edit. See `C/StepInspector.vue:236-240`.
- A search for "condition" over every component finds only two places that write a real check, both ready examples. See `C/recipes.ts:79` and `C/recipes.ts:161`.

**PIPE-02** [High] A new "If" always goes the Yes way, with no warning.
- It starts with no check. See `C/newSteps.ts:31-45`.
- The server treats "no check" as true. See `INFRA/Platform/Pipeline/PipelineEngine.cs:1882-1883`.
- The panel says "This step has no settings." See `C/StepInspector.vue:207-209`.
- The warning on a card uses the action description, and a block has none. See `C/StepCard.vue:63-67` and `C/StepCard.vue:84-89`.
- So steps under No can never run, and the streamer is not told.

**PIPE-03** [High] The paths of "Choose by value" and "Random" cannot be opened.
- The path head is kept beside the path, not as a step you can select. See `C/stepTree.ts:111-123` and `C/stepTree.ts:189-192`.
- Its label is plain text. See `C/StepCard.vue:251-253`.
- The fields exist in code, but no person can reach them. See `C/stepFields.ts:272-290`.

**PIPE-04** [High] You cannot add or remove a path.
- A new choice block gets one empty case. See `C/newSteps.ts:61-75`.
- A new random block gets two equal paths. See `C/newSteps.ts:77-87`.
- The list of blocks you can add has no path. See `C/newSteps.ts:20-27`.
- The mockup can add a case. See `MOCK:644-652`.

**PIPE-05** [High] "Stop when this matches" is a dead end.
- The switch is off and tells you "Add a condition first." There is no way to add one. See `C/StepInspector.vue:121-139` and `EN:299`.
- The server also drops this setting when there is no check. See `INFRA/Commands/PipelineService.cs:400`.

**PIPE-06** [High] "Repeat while a check holds" cannot get its check.
- The choice is offered. See `C/stepFields.ts:82` and `EN:202`.
- The server uses the same empty check, which is true. See `INFRA/Platform/Pipeline/PipelineEngine.cs:2152` and `:1882-1883`.
- So the repeat goes on until the round limit stops the full run with an error. See `INFRA/Platform/Pipeline/PipelineEngine.cs:2149-2164`.

**PIPE-07** [Medium] One step can hold one check only.
- The data type has one check per step. See `dashboard/src/api/pipelines.ts:59-65`.
- Save writes one check row. See `INFRA/Commands/PipelineService.cs:407-419`.
- The engine already understands groups of checks. See `INFRA/Platform/Pipeline/PipelineEngine.cs:1893-1914`.
- The mockup has several rules with "every" or "any". See `MOCK:622-643`.

**PIPE-08** [High] A step that ends the run does not show it.
- The card draws neither "stop at a match" nor "go on after an error". See `C/StepCard.vue:168-215`.
- The flow looks as if it goes on. The mockup shows a visible "Stop" step.

**PIPE-09** [Medium] Yes and No have no meaning beside them.
- The labels are only "Yes" and "No". See `C/stepWords.ts:156-167`.
- The mockup says "Yes, no name was given".

## Waiting for chat and OBS

**PIPE-10** [High] No step can wait for an answer in chat.
- "Wait for event" offers the names in the event reply list. See `INFRA/Commands/PipelineOptions/EventNameOptionProvider.cs:53-66`.
- That list has chatter events such as "first message of the stream", but no plain chat message. See `server/src/NomNomzBot.Application/Commands/Services/EventResponsePresetCatalog.cs:167-178`.
- The only caller that wakes a waiting run is the event reply runner. See `INFRA/Platform/Eventing/EventResponseExecutor.cs:129`.
- The step also has no field for who must answer. It has only an event name and a time. See `INFRA/Platform/Pipeline/CoreActions/WaitForEventAction.cs:59-74`.

**PIPE-11** [High] The "nobody answered" path cannot be built.
- After the time is over, the run goes on with the next step. The author must add an "If" on "event.timed_out". See `INFRA/Platform/Pipeline/CoreActions/WaitForEventAction.cs:30-36`.
- That "If" cannot get a check. See PIPE-01.
- Without it, the answer steps also run when nobody answered.

**PIPE-12** [Medium] The event list shows raw names.
- The name shown is the event key itself, for example "engagement.session_first_message". See `INFRA/Commands/PipelineOptions/EventNameOptionProvider.cs:56`.

**PIPE-13** [Medium] You cannot go back to "the scene that was on before".
- "Switch scene" has one field: the new scene. It does not hand the old scene to a later step. See `INFRA/Obs/PipelineActions/ObsSceneActions.cs:26-48`.
- You must pick a fixed scene to go back to. This is wrong when the command can run in more than one scene.

**PIPE-14** [Low] A wait step stops at 30 seconds.
- The help text says so. See `dashboard/src/i18n/schema/en.json:2869`.
- A longer scene change needs several wait steps in a row.

## What starts a pipeline

**PIPE-15** [High] The start line can be wrong: it knows 4 kinds of starts.
- It counts commands, chat triggers, timers and event replies. See `server/src/NomNomzBot.Application/Commands/Dtos/PipelineDtos.cs:188-199`.
- These also hold a pipeline: rewards `Rewards/Entities/Reward.cs:139`, shop items `Economy/Entities/CatalogItem.cs:36`, giveaway prizes `Giveaways/Entities/Giveaway.cs:66`, the shoutout `Identity/Entities/Channel.cs:78`, chat filters `Moderation/Entities/ChatFilter.cs:68` and incoming webhooks `Webhooks/Entities/InboundWebhookEndpoint.cs:44`. These paths are in `server/src/NomNomzBot.Domain`.
- A pipeline used only by a reward therefore reads "Nothing starts this pipeline yet."

**PIPE-16** [High] The delete warning misses the same 6 places.
- Delete clears the link in four kinds only. See `INFRA/Commands/PipelineService.cs:463-473`.
- I did not check what the database does to the other links.

**PIPE-17** [High] The start of a pipeline is not a thing you can use.
- It is plain text. No click, no "Edit it", no "Add a start". See `P/WorkbenchView.vue:844-850`.
- The mockup opens a "Starts from" window with "Edit it" and "Use this pipeline somewhere else". See `MOCK:384-399` and `MOCK:886-909`.
- This is also where "several triggers for one pipeline" must live.

**PIPE-18** [Medium] "Nothing starts this pipeline yet." is also shown while the answer loads or fails.
- See `C/stepWords.ts:175-177` and `P/WorkbenchView.vue:165-169`.

**PIPE-19** [Medium] The role and the cooldown are not visible in the pipeline.
- They live only on the command. See `dashboard/src/views/dashboard/commands/components/CommandEditor.vue:337-349` and `:394-451`.

## Things that are lost or changed without a word

**PIPE-20** [High] Editing steps inside a command changes every other place that uses the pipeline.
- The picker shows the steps of any pipeline you pick, ready to edit. See `dashboard/src/components/layout/TargetPicker.vue:385-390`.
- It does not say who else uses it.

**PIPE-21** [High] Duplicating a command does not duplicate its pipeline.
- Both commands get the same pipeline. See `CommandEditor.vue:283-314`, line 299.
- Change the copy, and you change the original.

**PIPE-22** [High] Your unsaved steps can be replaced with no question.
- When the saved steps change, for example by a second person, the draft is overwritten and undo is cleared. See `P/useStepDraft.ts:78-89`.

**PIPE-23** [Medium] Save clears the undo history.
- See `P/useStepDraft.ts:88`. After Save you cannot go back one step.

**PIPE-24** [Medium] Changes to inputs are outside undo and outside the kept draft.
- See `P/WorkbenchView.vue:119-141`. A reload loses them.

**PIPE-25** [Medium] Cancel leaves an empty pipeline behind.
- "Create a new pipeline" in the picker makes it at once. See `TargetPicker.vue:253-258`.
- "Add actions instead" also makes and saves one at the first pick. See `dashboard/src/components/layout/ReplyModeField.vue:216-224`.
- Close the window without saving, and the pipeline stays in the list.

**PIPE-26** [Medium] Copy does not reach another pipeline.
- The clipboard lives in one draft. See `P/useStepDraft.ts:73`.
- A comment in the code promises another pipeline. See `C/stepEdits.ts:294`.

## The small editor inside commands, timers and rewards

**PIPE-27** [High] It has dead buttons.
- The panel always shows "Test this step", "Copy" and "Paste". See `C/StepInspector.vue:261-306`.
- The small editor connects none of them. See `C/PipelineStepsInline.vue:342-354`.
- Press Test or Copy, and nothing happens. Paste is always off.

**PIPE-28** [Medium] It is a weaker second editor.
- It has no test results on steps, no undo message after a removal, and no kept draft. See `C/PipelineStepsInline.vue:283` and `:142-149`.

**PIPE-29** [Medium] "Test run" beside a command tests the saved version, not what you see.
- It also sends no input. See `C/PipelineDryRunButton.vue:46-50`.
- It shows raw step names. See `C/PipelineDryRunButton.vue:113`.
- It exists for commands, chat triggers and timers. The event reply editor has its own test, and `RewardFields.vue` has none.

**PIPE-30** [Low] "Actions" opens on a choice, not on the steps.
- You see a picker "Choose a command or pipeline" first. The step list is behind "Add actions instead". See `ReplyModeField.vue:321-342`.
- The owner asked for the picker to lead, so keep it. The word for the second way can be clearer.

## Values from one step in the next

**PIPE-31** [High] Using an earlier result means raw {braces}.
- Only a field that names a result gives a {name} link. See `C/stepChain.ts:43-53`.
- The text field suggests names in braces. See `dashboard/src/components/layout/TemplateField.vue:295`.
- The mockup uses grouped plain names. See `MOCK:492-501`.

**PIPE-32** [Medium] "Use earlier text" replaces everything you typed.
- See `C/StepField.vue:79-85`.

**PIPE-33** [Medium] It offers results from a path that may not have run.
- It walks the steps as a flat list. See `C/stepChain.ts:27-31` and `C/stepChain.ts:57-76`.

**PIPE-34** [Medium] Field names are the same for every action.
- The label depends on the field only, not on the action. See `C/stepWords.ts:88-94`.
- So "Pick from list" shows "Random response" for the list and "Variable" for the name.
- The mockup says "List", "Remember the pick as" and "If it fails".

**PIPE-35** [Medium] Some fields still want code.
- Speech blocks have "Edit JSON or template", and free text for speed, pitch and voice. See `C/TtsSegmentsField.vue:98-141`.
- "For each" wants a typed list name and does not tell you the name of one item. See `C/stepFields.ts:245-247`.

## Testing and finding faults

**PIPE-36** [High] To test with input, you must know raw names.
- You type pairs such as "args.count". See `C/TestRunInput.vue:160-163` and `EN:372`.
- The mockup lets you test with "!roast @stoney_eagle". See `MOCK:337`.

**PIPE-37** [High] A test does not say which way a check went.
- The header says only "Test run: X steps ran." See `P/WorkbenchView.vue:788-806`.
- The server already records "then" or "else" for an "If". See `INFRA/Platform/Pipeline/PipelineEngine.cs:1643`.

**PIPE-38** [High] From a failed run you cannot go to the broken step.
- The run uses its own place number, not the number on the card. See `C/RunsPanel.vue:104-129` and `C/RunSteps.vue:53-73`.
- Runs and details close each other, so you never see the error and the setting together. See `P/WorkbenchView.vue:201-216`.

**PIPE-39** [Medium] A run does not say who or what started it, or with which words.
- There is no filter for failed or test runs, and no "Run again" with the same input. See `C/RunsPanel.vue:104-129`.

**PIPE-40** [Medium] Testing one step gives it no earlier results.
- The call sends no inputs and no values from earlier steps. See `P/WorkbenchView.vue:467-487`.
- A step that uses {line} cannot be tested honestly.

**PIPE-41** [Low] The changed values of each step are read but never shown.
- See `C/stepRun.ts:27` and `C/stepRun.ts:52`.
- For a repeat, only the last round is shown. See `C/stepRun.ts:56-60`.

## Finding your way

**PIPE-42** [High] The pipelines list has no groups and no useful search.
- Search reads only name and description. See `P/PipelinesView.vue:80-86`.
- You cannot search "!roast", "raid" or "sound".
- A row does not say what starts the pipeline, and hides the runs when a description exists. See `P/PipelinesView.vue:160`.
- No row says "the last run failed".

**PIPE-43** [Medium] The step list is long and has no explanations.
- Search reads title and category only. See `C/StepPalette.vue:156-165`.
- One icon is used for a whole category. See `C/stepIcons.ts:62-98`.
- A pick always goes to the end, not after the selected step. See `P/WorkbenchView.vue:329-335`.

**PIPE-44** [Medium] There is no whole-pipeline explanation that helps.
- The summary sits at the bottom of the canvas and repeats titles and raw checks. See `P/WorkbenchView.vue:873` and `C/pipelineSummary.ts:38-89`.
- "In plain words" explains one step with the same fixed text. See `C/StepInspector.vue:252-259`.
- The mockup explains the full flow, with steps you can click. See `MOCK:345-363`.

**PIPE-45** [Medium] Checks cannot be folded.
- The mockup can fold one check or all. See `MOCK:204` and `MOCK:786-801`.

**PIPE-46** [Medium] The details panel ends in five equal buttons.
- Remove looks the same as Copy. See `C/StepInspector.vue:267-315`.
- The mockup has two: Duplicate, and Remove in the danger style. See `MOCK:375-379`.

## Ready examples

**PIPE-47** [High] The numbers in the ready examples cannot be changed.
- "Every 5th time" sits in a check. See `C/recipes.ts:18` and `C/recipes.ts:79-85`.
- "One in four" sits in the path heads. See `C/recipes.ts:20-21` and `C/recipes.ts:100-108`.
- The file itself calls them "neutral defaults the streamer edits". See `C/recipes.ts:12-14`. They are not editable.

**PIPE-48** [High] No example shows the things streamers want most.
- There are 8 examples. None uses sound, speech, an overlay, OBS, a pick list or "wait for an answer". See `C/recipes.ts:71-200`.
- The raid example sends one chat message only.

**PIPE-49** [Medium] An example does not make its own start.
- After you pick one, you land on "Nothing starts this pipeline yet."

**PIPE-50** [Medium] You see only the titles before you pick.
- See `C/NewPipelineDialog.vue:101-128`. There is no picture of the steps.
- An empty name does nothing and says nothing. See `C/NewPipelineDialog.vue:71`.

# Part 3. The 15 jobs, click by click

## Job 1. A command that answers

- Short way: New command, type the name, type the reply, press Create. 4 steps, 1 decision.
- Pipeline way: choose Actions, choose or create a pipeline, add a step, pick the reply step, type the text, save. About 8 steps, 4 decisions.
- Words to know: pipeline, action.
- Braces: only when you want a name in the reply.
- Dead ends: none.
- Lost: a canceled window can leave an empty pipeline. See PIPE-25.
- Mockup: press a plus, pick "Send a message", type. The start is already there.

## Job 2. Another answer when no name is given

- By hand it cannot be done. You add "If" and stop there. See PIPE-01.
- Only way: start from the example "Answer or show a hint". See `C/recipes.ts:156-172`. About 6 steps, 2 decisions.
- The example works only for a new pipeline. You cannot add it to one you have.
- Words to know: args, condition.
- Braces: {args.count} is shown as the rule.
- Lost: the steps under No never run when you add "If" yourself.
- Mockup: pick the check, choose "a name was given" from a list, fill Yes and No. About 6 steps.

## Job 3. Raid alert with sound and overlay

- Go to Event replies, open Raid, choose Actions, make a pipeline, add a sound step, pick the sound, add an overlay step, pick the overlay, save. About 11 steps, 6 decisions.
- Words to know: pipeline, event reply, widget.
- Braces: for the raider's name and the number of raiders.
- Good: the sound picker can upload a file in place. See `C/StepPicker.vue`.
- Dead end: "only for raids above 10 people" is not possible. See PIPE-01.
- Dead end: no example for this job. See PIPE-48.
- Mockup: the same steps, but with sentences and a visible test result. The mockup shows no raid example either.

## Job 4. Pick a random line and speak it

- Add "Pick from list", pick the list, type a name for the result, add "Read aloud", place the result, save. About 8 steps, 4 decisions.
- Words to know: variable, and "Random response" for a list.
- Braces: {line} in the speech step.
- Lost: "Use earlier text" wipes the text you typed. See PIPE-32.
- Mockup: "List", "Remember the pick as", and a sentence "Says the line that was picked".

## Job 5. Use the result of one step in the next

- Works for steps that name their result. About 4 steps, 2 decisions.
- For other steps you copy the text of the earlier field, not its result. See PIPE-31.
- Words to know: variable, template.
- Braces: always.
- Lost: a result from a path that did not run. Nothing tells you. See PIPE-33.
- Mockup: you choose from grouped names.
- The other tool draws a wire for every value. One of its steps shows 16 outputs. That is the complexity the owner does not want.

## Job 6. Only mods, with a cooldown

- Open the command, set the role, unfold the limits, set the cooldown, save. 5 steps, 2 decisions.
- Words to know: cooldown.
- Braces: none.
- Dead end: the New command window has neither. See `NewCommandDialog.vue:220-264`.
- Hidden: the pipeline editor shows neither. See PIPE-19.
- Mockup: also not on the canvas, but "Edit it" opens the start.

## Job 7. Wait for a chat answer

- Cannot be done. See PIPE-10 and PIPE-11.
- What you meet: a step "Wait for event", a list of raw names, and no chat message in it.
- Words to know: event, timeout, "event.timed_out".
- Lost: when nobody answers, the run goes on as if somebody did.
- Mockup: does not show this job. It needs a new design: who may answer, how long, a path "Answered" and a path "Nobody answered".

## Job 8. Change an OBS scene and change it back

- With fixed scenes: add Switch scene, pick, add Wait, type seconds, add Switch scene, pick the first scene, save. About 9 steps, 3 decisions.
- "Back to the scene that was on" cannot be done. See PIPE-13.
- Words to know: scene. Milliseconds is also offered in the wait step.
- Braces: none.
- Dead end: a wait above 30 seconds. See PIPE-14.
- Not checked: if the scene goes back when a step in the middle fails. A step that fails and stops the run would leave the new scene on.
- Mockup: does not show OBS.

## Job 9. Test safely and see what each step did

- Press Test run. 1 step. This works, and the default is the safe test.
- With input: open Input, type raw names and values, run. About 5 steps, 2 decisions.
- Good: a live run warns you about what it really does. See `C/LiveRunConfirm.vue`.
- Dead end: you do not see which way a check went. See PIPE-37.
- Lost: one change clears all marks.
- Mockup: type what a viewer types, see a mark and an output line on each step, skipped steps faded, and a bar with "Run again".

## Job 10. Find and fix a failed live run

- Open Pipelines, guess which one failed, open Runs, open the run, read the error, close Runs, find the step by its name, change it, save. About 9 steps, 3 decisions.
- Dead end: no list shows which pipeline failed.
- Dead end: the number in the run is not the number on the card. See PIPE-38.
- Lost: who started it and what they typed. See PIPE-39.
- Mockup: Runs lists "!roast @stoney_eagle" with a sentence. It has no "go to the step" button. This is a gap in the mockup too.

## Job 11. Use a pipeline in another place

- From the other place: open it, choose Actions, search the pipeline, pick it, save. About 5 steps, 1 decision. This works.
- From the pipeline itself: not possible. See PIPE-17.
- Inside another pipeline: the step "Run pipeline" exists. See `INFRA/Platform/Pipeline/CoreActions/RunPipelineAction.cs:57`. Its inputs need the JSON card.
- Lost: an edit in one place changes all places. See PIPE-20.
- Mockup: "Use this pipeline somewhere else" in the start window.

## Job 12. Reorder, nest, duplicate, undo

- Works. Drag, Alt with the arrow keys, long press on touch, Ctrl Z and a Remove with Undo. See `C/useStepDrag.ts:49-67` and `P/WorkbenchView.vue:274-282`.
- 1 to 2 steps each.
- Dead end: no "Move to" menu for people who cannot drag into a path.
- Dead end: Duplicate is only in the details panel, not on the card.
- Lost: undo after Save. See PIPE-23.
- Mockup: has no dragging. The current editor is better here.

## Job 13. Find one of 120 pipelines

- Cannot be done unless you know its name. See PIPE-42.
- You can sort by name, last change, last run and use.
- No groups, no filter on start, no filter on failed.
- Mockup: shows only the editor, not the list. It needs a new design.

## Job 14. Job 1 on a phone

- The short way is a normal form and needs no canvas. It should work.
- In the editor the side panels become drawers. See `SidePanel.vue:96-111`.
- Each new step means: open a drawer, pick, and then open the details drawer. About 12 steps.
- The top bar holds the run kind, Input, Test run and Save in a group that may not shrink. See `P/WorkbenchView.vue:691-757`. It may be too wide. Not seen on a real phone.
- Mockup: no phone version was found in the source I read.

## Job 15. Start from a ready example

- New pipeline, type a name, choose an example, Create. 4 steps, 1 decision.
- Then you still must make the start in another page. See PIPE-49.
- Dead end: the numbers cannot be changed. See PIPE-47.
- Dead end: all 8 examples are about chat replies, waiting a few seconds and counting. See PIPE-48.
- Mockup: does not show examples. It needs a new design.

# Part 4. Mockup against current, the full list

## Present

- A search box above the step list.
- Undo and redo.
- A Save button as the main button.
- A Test run button that turns into "Clear test run".
- A start line and an end line.
- Numbered step cards with an icon.
- Yes and No paths for a real "If" block.
- A button to add a step at the end of a path.
- A list of runs.
- "What it does" for a step.
- Duplicate, and Remove with Undo.

## Different

- Top text: the mockup shows the command badge beside the name. The current editor shows a start line lower down.
- Steps and Runs: two tabs in the mockup. Now Runs is a side panel that closes the details.
- Step list: purpose groups and a plus on each row. Now A to Z categories and titles only.
- Step sentence: made from your values. Now a fixed text with the first field.
- Check: a title, a sentence and a small rule. Now one raw line.
- Paths: inside the check card, with a meaning. Now outside the card, "Yes" and "No" only.
- Test result: on the card, with the output. Now only a mark, only after a test in this page.
- Skipped steps: faded with a dashed line and "skipped this run". Now no taken or skipped path is named.
- Explanation: the full pipeline in words. Now one step at a time.
- Details panel: 300 pixels, always filled. Now 480 pixels, empty at first.
- Field labels: written for the step. Now shared by all steps.
- Remove: danger style. Now the same style as the others.

## Missing

- The plus between two steps, with its small menu at that place.
- The lines that join the steps.
- A way to write a check, with plain names and fitting words.
- Several rules in one check, with "every" or "any".
- "Add a condition" on a normal step.
- Adding a case.
- A visible "Stop" step in the flow.
- "If it fails" in plain words, visible on the card.
- Fold one check, and "Fold the checks".
- The bar at the bottom with the test input and "Run again".
- Testing with the words a viewer types.
- Which way a check went.
- "Last test run" inside the details of a step.
- The "Starts from" window, "Edit it" and "Use this pipeline somewhere else".
- A new step that puts the cursor in its first empty field, at `MOCK:734-739`. I saw no equal in the current code.

## Extra in the current editor

- Keep: dragging, a live run with a warning, pickers with pictures, the Enabled switch, the leave warning, the kept draft, and a delete that names what breaks.
- Move out of the way: the Inputs card. Show it only when another pipeline runs this one.

## Gaps in the mockup too

- A check inside a path of another check.
- Wait for an answer, with its two paths.
- A step that runs another pipeline.
- Several starts for one pipeline.
- The list of pipelines, and the ready examples.
- A jump from a failed run to the step.
- A phone version.

# Part 5. What the other streamer's tool does well

- "Test event" sits on the trigger itself.
- Each flow has a badge: Live or Pending. You know if viewers get the old or the new version.
- The top bar says "Saved", with a version number.
- The step groups show how many steps they hold.
- The role check and the cooldown are steps you can see in the flow.
- An empty canvas has one clear button.
- Do not copy: ports, wires and raw names such as "sourceChannelId" and "coolingDown".

# Part 6. Suggested order of repair

- First: a check editor with plain names, and a warning on an empty check. This fixes PIPE-01, 02, 05, 06, 11 and 47 in part.
- Second: paths you can open, add and remove. This fixes PIPE-03, 04 and the rest of 47.
- Third: the plus between steps, sentences from your values, and no Inputs card.
- Fourth: test with the words of a viewer, results on the steps, and a jump from a failed run.
- Fifth: a true start line for all kinds of starts, with "Add a start".
- Sixth: wait for a chat answer, as a block with two paths.
- Seventh: one shared editor for all places, with "also used by" shown before you change it.
- Last: ready examples that make their own start, and a list with groups and filters.
